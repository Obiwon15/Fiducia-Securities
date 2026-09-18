using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;


namespace RetailCore_Securities_Management.Service.Features.CustomerTradeFeature
{
    public class CustomerTradeService : ICustomerTradeService
    {
        private readonly IGenericRepository<CustomerSecuritiesHolding> _holdingRepo;
        private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<CustomerTradeGLMapping> _glMappingRepo;
        private readonly IGenericRepository<CustomerPortfolio> _customerPortfolioRepo;
        private readonly IGenericRepository<SubAccount> _subAccountRepo;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IBondCalculationService _bondCalc;
        private readonly IAccountEntry _accountEntry;
        private readonly ISecurityActivityLogService _activityLog;

        public CustomerTradeService(
            IGenericRepository<CustomerSecuritiesHolding> holdingRepo,
            IGenericRepository<SecurityTransaction> transactionRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<CustomerTradeGLMapping> glMappingRepo,
            IGenericRepository<CustomerPortfolio> customerPortfolioRepo,
            IGenericRepository<SubAccount> subAccountRepo,
            IGenericRepository<SecurityBooking> securityBookingRepo,
            IBondCalculationService bondCalc,
            IAccountEntry accountEntry,
            ISecurityActivityLogService activityLog)
        {
            _holdingRepo           = holdingRepo;
            _transactionRepo       = transactionRepo;
            _productRepo           = productRepo;
            _subPortfolioRepo      = subPortfolioRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _glMappingRepo         = glMappingRepo;
            _customerPortfolioRepo = customerPortfolioRepo;
            _subAccountRepo        = subAccountRepo;
            _securityBookingRepo   = securityBookingRepo;
            _bondCalc              = bondCalc;
            _accountEntry          = accountEntry;
            _activityLog           = activityLog;
        }

        public async Task ApproveFromBookingRequestAsync(
            SecurityBookingRequest request, AppUser user, string token)
        {
            // Guard the null/blank case explicitly: JsonSerializer.Deserialize throws a raw
            // ArgumentNullException on a null string, so the "?? throw" below only ever catches a
            // literal "null" JSON payload — not a genuinely missing MetaInfo.
            if (string.IsNullOrWhiteSpace(request.MetaInfo))
                throw new ValidationException("Booking request payload is missing.");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options)
                ?? throw new ValidationException("Booking request payload is missing.");

            if (!model.IsCasaInterestBearingCustomerTrade())
                throw new ValidationException("This booking request is not a CASA customer interest-bearing trade.");

            //// CASA trade direction is reversed: an incoming BUY is processed as a SELL and vice
            //// versa. Flipping the transaction type once here means every downstream step —
            //// validations, calculations, GL postings, holding / sub-portfolio updates and the
            //// persisted transaction type — follows the switched direction.
            //model.BookingTransactionType = model.BookingTransactionType == BookingTransactionType.Buy
            //    ? BookingTransactionType.Sell
            //    : BookingTransactionType.Buy;

            if (request.Created_By_Id == user.UserId && user.Is_Super?.ToLower() != "true")
                throw new ValidationException("The maker and checker cannot be the same user.");

            var product = await _productRepo.GetByIdAsync(model.ProductId!.Value)
                ?? throw new ValidationException($"Instrument '{model.ProductId}' not found.");

            var customerId = await ResolveCustomerIdAsync(model);
            var category   = product.InterestBearingInstrumentType
                ?? throw new ValidationException($"Instrument '{product.SecurityName}' has no security category configured.");

            Validate(model, product);
            EnsureCustomerAccountPresent(model);

            // Validate that the selected account belongs to this customer — guards against
            // a stale or tampered MetaInfo payload reaching the approval step with a
            // foreign account number. Does not block accounts that are not in the sub-account
            // list but exist as the portfolio's primary account.
            await EnsureAccountBelongsToCustomerAsync(model.CustomerAccountNo, model.CustomerPortfolioId!.Value);

            var isBuy        = model.BookingTransactionType == BookingTransactionType.Buy;
            var valueDate    = model.ValueDate!.Value;
            var calc         = Calculate(product, model, valueDate);
            var gl           = await ResolveGlAccountsOrThrow(category);
            var tradeAccrual = TradeAccruedInterest(calc);
            var dirtyValue   = DirtyValue(calc);

            if (isBuy)
                await EnsureSubPortfolioSufficiencyAsync(model.SubPortfolioId!.Value, product, model.FaceValue!.Value);
            else
                await EnsureSubPortfolioActiveAsync(model.SubPortfolioId!.Value);

            var tradeRef = $"CT-{(isBuy ? "BUY" : "SELL")}-{request.Id}";
            var isFuture = valueDate > DateOnly.FromDateTime(DateTime.Now.Date);

            var st = new SecurityTransaction
            {
                SecurityBookingId        = Guid.Empty,
                SecurityBookingRequestId = request.Id,
                BookingType              = BookingType.Customer,
                BookingTransactionType   = model.BookingTransactionType,
                CustomerTransactionType  = model.BookingTransactionType,
                TradeDirection           = isBuy ? TradeDirection.Buy : TradeDirection.Sell,
                FaceValue                = model.FaceValue!.Value,
                Price                    = model.Price!.Value,
                Consideration            = dirtyValue,
                AccruedInterest          = tradeAccrual,
                DirtyPrice               = calc.DirtyPrice,
                Yield                    = calc.YieldRate,
                CouponRate               = product.CouponRate ?? 0,
                TradeDate                = model.TradeDate!.Value,
                ValueDate                = valueDate,
                SecurityCode             = product.SecurityCode,
                SecurityName             = product.SecurityName,
                Currency                 = product.Currency,
                CustomerPortfolioId      = model.CustomerPortfolioId!.Value.ToString(),
                OwnerId                  = customerId,
                SubAccountId             = model.SubAccountId?.ToString(),
                CustomerAccountNumber    = model.CustomerAccountNo,
                IsCompleted              = true,
                IsJournalPosted          = true,
                IsFutureTransaction      = isFuture,
                SettlementStatus         = isFuture ? SettlementStatus.UnSettled : SettlementStatus.Settled,
                SettleDate               = isFuture ? null : valueDate,
                BookValue                = calc.CleanValue,
                Discount_Premium         = calc.DiscountPremiumAmount,
                Premium                  = calc.Premium,
                Discount                 = calc.Discount,
                Created_By               = request.Created_By,
                Created_By_Id            = request.Created_By_Id,
                Created_By_Branch        = request.Created_By_Branch,
                Created_By_BranchName    = request.Created_By_BranchName,
                Approved_By              = user.FullName,
                Approved_By_Id           = user.UserId,
                Approved_By_Branch_Id    = user.BranchCode,
                ApprovedOn               = DateTime.UtcNow
            };

            try
            {
                if (isBuy)
                    await PostBuyAsync(model, product, customerId, category, calc, tradeAccrual, dirtyValue, gl, tradeRef, st, user, token);
                else
                    await PostSellAsync(model, product, customerId, category, calc, tradeAccrual, dirtyValue, gl, tradeRef, st, user, token);

                await _transactionRepo.AddAsync(st);

                request.LastComment = $"Customer trade approved and settled by {user.FullName}";
                await Log(request.Id, request.LastComment, user);
            }
            catch (Exception ex)
            {
                await Log(request.Id, $"Customer trade approval failed: {ex.Message}", user);
                throw;
            }
        }

        public async Task<AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>> GetHoldingsAsync(string customerId)
        {
            var holdings = await _holdingRepo.GetAsync(
                h => h.CustomerId == customerId && h.Status == ProductState.Active);
            return new AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>(holdings, "Customer holdings");
        }

        private async Task PostBuyAsync(
            NewBookingModel model, Product product, string customerId, Security_Category category,
            CalcInvestmentBondResponse calc, decimal tradeAccrual, decimal dirtyValue, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            // sub.TotalFaceValue -= model.FaceValue!.Value;
            // sub.TotalBookValue -= calc.CleanValue;
            // sub.TotalPremium   -= premiumDiscount.Premium;
            // sub.TotalDiscount  -= premiumDiscount.Discount;
            // await _subPortfolioRepo.UpdateAsync(sub);

            // Customer buys from treasury, so treasury's own position shrinks — mirrors
            // PortFolioBalancing.porfolioUpdateForSell, applied directly to this security's
            // booking instead of the sub-portfolio aggregate.
            var treasuryBooking = await _securityBookingRepo.GetBy(b =>
                b.ProductId == product.Id && b.SubPortfolioId == sub.Id)
                ?? throw new ValidationException(
                    $"Treasury booking for '{product.SecurityName}' not found in sub-portfolio '{sub.SubPortfolioName}'.");

            treasuryBooking.FaceValue -= model.FaceValue!.Value;
            treasuryBooking.BookValue -= calc.CleanValue;
            treasuryBooking.Premium   -= premiumDiscount.Premium;
            treasuryBooking.Discount  -= premiumDiscount.Discount;
            await _securityBookingRepo.UpdateAsync(treasuryBooking);

            // SEC-236: anchor the customer trade's counter-party leg to the treasury booking so its trade
            // row and GL surface on Overview V2's Instrument → Trade drill-down, exactly like a proprietary
            // counter-party trade. Position totals are unaffected (they come from the booking fields updated
            // above, not from summing transactions) — this only makes the existing leg visible.
            st.SecurityBookingId = treasuryBooking.Id;

            await UpsertHoldingAsync(customerId, product.Id, category, model, calc, tradeAccrual, user);

            // PostBuyAsync posts the Sell-side journal (CASA trade direction is reversed — see
            // doc §5.2). There's no existing holding being disposed of here (UpsertHoldingAsync
            // above is an accumulation, not a reduction), so there's no pro-rata cost basis to
            // realise a gain/loss against; proRata is passed as cleanValue with
            // postRealisedGainLoss: false so no P&L entry is generated for this leg.
            await _accountEntry.CustomerTrade_Buy(
                gl, portfolioCategory, sub.PortfolioCategory,
                model.CustomerAccountNo, product.Currency,
                calc.CleanValue, tradeAccrual, dirtyValue,
                calc.CleanValue, model.FaceValue!.Value, premiumDiscount,
                postRealisedGainLoss: false,
                product.SecurityName, tradeRef, st, user, token);

            await UpdateSubAccount(model.SubAccountId!.Value, model.FaceValue!.Value, model.BookingTransactionType);
        }

        private async Task PostSellAsync(
            NewBookingModel model, Product product, string customerId, Security_Category category,
            CalcInvestmentBondResponse calc, decimal tradeAccrual, decimal dirtyValue, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var holding = await _holdingRepo.GetBy(
                h => h.CustomerId == customerId && h.InstrumentId == product.Id && h.Status == ProductState.Active);

            var valueDate = DateTime.SpecifyKind(model.ValueDate!.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            // No short selling (doc §5.2). PostSellAsync is the holding-reduction path (under the crossed
            // CASA dispatch an incoming BUY routes here), so the rule lives here rather than in the
            // approval branch — it then holds no matter which incoming direction is routed through.
            // Checked before any state change / CAMS call, so a rejected trade posts nothing and creates
            // no placeholder holding.
            if (holding is null)
                throw new ValidationException(
                    "Customer holds no active position in this instrument; short selling is not allowed.");

            if (holding.FaceValue < model.FaceValue!.Value)
                throw new ValidationException(
                    $"Sell quantity ({model.FaceValue!.Value:N2}) exceeds the customer's held face value ({holding.FaceValue:N2}); short selling is not allowed.");

            var proRata = ProRata(holding, model.FaceValue!.Value);
            holding.FaceValue            -= model.FaceValue!.Value;
            holding.AcquisitionCost      -= proRata;
            holding.TradeAccruedInterest -= tradeAccrual;
            holding.LastAccrualCutoffDate = valueDate;
            if (holding.FaceValue <= 0)
            {
                holding.FaceValue = holding.AcquisitionCost = holding.TradeAccruedInterest = 0;
                holding.Status    = ProductState.Inactive;
            }
            await _holdingRepo.UpdateAsync(holding);

            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            // sub.TotalFaceValue += model.FaceValue!.Value;
            // sub.TotalBookValue += calc.CleanValue;
            // sub.TotalPremium   += premiumDiscount.Premium;
            // sub.TotalDiscount  += premiumDiscount.Discount;
            // await _subPortfolioRepo.UpdateAsync(sub);

            // Customer sells to treasury, so treasury's own position grows — mirrors the
            // CounterParty branch of PortFolioBalancing.porfolioUpdateForBuy, applied directly
            // to this security's booking instead of the sub-portfolio aggregate.
            var treasuryBooking = await _securityBookingRepo.GetBy(b =>
                b.ProductId == product.Id && b.SubPortfolioId == sub.Id)
                ?? throw new ValidationException(
                    $"Treasury booking for '{product.SecurityName}' not found in sub-portfolio '{sub.SubPortfolioName}'.");

            treasuryBooking.FaceValue += model.FaceValue!.Value;
            treasuryBooking.BookValue += calc.CleanValue;
            treasuryBooking.Premium   += premiumDiscount.Premium;
            treasuryBooking.Discount  += premiumDiscount.Discount;
            await _securityBookingRepo.UpdateAsync(treasuryBooking);

            // SEC-236: anchor the customer trade's counter-party leg to the treasury booking so its trade
            // row and GL surface on the Overview V2 Instrument → Trade drill-down (see PostBuyAsync note).
            st.SecurityBookingId = treasuryBooking.Id;

            // PostSellAsync posts the Buy-side journal (CASA trade direction is reversed — see
            // doc §5.2).
            await _accountEntry.CustomerTrade_Sell(
                gl, portfolioCategory, sub.PortfolioCategory,
                model.CustomerAccountNo, product.Currency,
                calc.CleanValue, tradeAccrual, dirtyValue,
                model.FaceValue!.Value, premiumDiscount,
                product.SecurityName, tradeRef, st, user, token);

            await UpdateSubAccount(model.SubAccountId!.Value, model.FaceValue!.Value, model.BookingTransactionType);
        }

        private async Task<SubAccount> SubAccountChecks(Guid subAccountId, decimal amount, BookingTransactionType bookingTransactionType)
        {
            var record = await _subAccountRepo.GetBy(c => c.Id == subAccountId);
            if (record is null)
                throw new ValidationException("Sub Account not found");

            if (bookingTransactionType == BookingTransactionType.Sell)
                amount = -amount;

            var balance = record.Amount + amount;
            if (balance < 0)
                throw new ValidationException($"Insufficient balance in subaccount {record.Name},{record.Currency} {record.Amount}");

            return record;
        }

        private async Task UpdateSubAccount(Guid subAccountId, decimal faceValue, BookingTransactionType bookingTransactionType)
        {
            var subAccount = await SubAccountChecks(subAccountId, faceValue, bookingTransactionType);

            if (bookingTransactionType == BookingTransactionType.Sell)
                faceValue = -faceValue;

            subAccount.Amount += faceValue;
            await _subAccountRepo.UpdateAsync(subAccount);
        }

        private static (decimal Premium, decimal Discount) ProRataPremiumDiscount(
            SubPortfolio sub, decimal faceValue)
        {
            if (sub.TotalFaceValue <= 0) return (0, 0);
            var ratio = faceValue / sub.TotalFaceValue;
            return (
                Math.Round(sub.TotalPremium * ratio, 2),
                Math.Round(sub.TotalDiscount * ratio, 2));
        }

        private async Task UpsertHoldingAsync(
            string customerId, Guid instrumentId, Security_Category category,
            NewBookingModel model, CalcInvestmentBondResponse calc, decimal tradeAccrual, AppUser user)
        {
            var existing = await _holdingRepo.GetBy(
                h => h.CustomerId == customerId && h.InstrumentId == instrumentId && h.Status == ProductState.Active);

            var valueDate = DateTime.SpecifyKind(model.ValueDate!.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            if (existing is null)
            {
                await _holdingRepo.AddAsync(new CustomerSecuritiesHolding
                {
                    CustomerId                = customerId,
                    InstrumentId              = instrumentId,
                    SecurityCategory          = category,
                    FaceValue                 = model.FaceValue!.Value,
                    AcquisitionCost           = calc.CleanValue,
                    TradeAccruedInterest      = tradeAccrual,
                    HoldingStartDate          = valueDate,
                    LastAccrualCutoffDate     = valueDate,
                    IsAccrualBearing          = true,
                    IsCorporateActionEligible = true,
                    Status                    = ProductState.Active,
                    Created_By                = user.FullName,
                    Created_By_Id             = user.UserId,
                    Created_By_Branch         = user.Branch,
                    Created_By_BranchName     = user.BranchName
                });
            }
            else
            {
                existing.FaceValue             += model.FaceValue!.Value;
                existing.AcquisitionCost       += calc.CleanValue;
                existing.TradeAccruedInterest  += tradeAccrual;
                existing.LastAccrualCutoffDate  = valueDate;
                await _holdingRepo.UpdateAsync(existing);
            }
        }

        private async Task<string> ResolveCustomerIdAsync(NewBookingModel model)
        {
            var portfolio = await _customerPortfolioRepo.GetByIdAsync(model.CustomerPortfolioId!.Value)
                ?? throw new ValidationException($"Customer portfolio '{model.CustomerPortfolioId}' not found.");

            var customerId = !string.IsNullOrWhiteSpace(portfolio.CustomerId)
                ? portfolio.CustomerId : portfolio.CustomerNumber;

            if (string.IsNullOrWhiteSpace(customerId))
                throw new ValidationException("Customer ID could not be resolved from the customer portfolio.");

            return customerId;
        }

        private static void EnsureCustomerAccountPresent(NewBookingModel model)
        {
            if (string.IsNullOrWhiteSpace(model.CustomerAccountNo))
                throw new ValidationException("Customer funding/settlement account is required.");
        }

        private async Task<PortfolioCategory> ResolvePortfolioCategoryOrThrow(
            SubPortfolio sub, Security_Category category)
            => await _portfolioCategoryRepo.GetBy(
                   p => p.Category == sub.PortfolioCategory && p.Sub_Category == category && p.State == ProductState.Active)
               ?? throw new ValidationException(
                   $"No active treasury GL mapping for '{sub.PortfolioCategory}' / '{category}'.");

        private async Task<CustomerTradeGLMapping> ResolveGlAccountsOrThrow(Security_Category category)
        {
            var mapping = await _glMappingRepo.GetBy(
                m => m.SecurityCategory == category && m.State == ProductState.Active)
                ?? throw new ValidationException(
                    $"No active Customer Trade GL Mapping found for '{category}'.");

            if (string.IsNullOrWhiteSpace(mapping.CustomerSecuritiesAssetAccount)
                || string.IsNullOrWhiteSpace(mapping.CustomerAccruedInterestAccount)
                || string.IsNullOrWhiteSpace(mapping.CustomerSettlementControlAccount)
                || string.IsNullOrWhiteSpace(mapping.SuspenseAccount))
                throw new ValidationException($"GL Mapping for '{category}' is incomplete.");

            return mapping;
        }

        private static void Validate(NewBookingModel model, Product product)
        {
            if (product.ProductType != ProductType.InterestBearing)
                throw new ValidationException($"Instrument '{product.SecurityName}' is not interest-bearing.");

            if (model.TradeDate > model.ValueDate)
                throw new ValidationException("Trade Date must not be after Value Date.");

            if (product.State != ProductState.Active)
                throw new ValidationException($"Instrument '{product.SecurityName}' is not active.");

            if (product.MaturityDate < model.ValueDate!.Value)
                throw new ValidationException($"Instrument '{product.SecurityName}' has matured.");
        }

        private async Task EnsureSubPortfolioActiveAsync(Guid subPortfolioId)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(subPortfolioId)
                ?? throw new ValidationException($"Treasury sub-portfolio '{subPortfolioId}' not found.");

            if (sub.Status != SubPortfolioStatus.Active)
                throw new ValidationException($"Treasury sub-portfolio '{sub.SubPortfolioName}' is not active.");
        }

        private async Task EnsureSubPortfolioSufficiencyAsync(Guid subPortfolioId, Product product, decimal faceValue)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(subPortfolioId)
                ?? throw new ValidationException($"Treasury sub-portfolio '{subPortfolioId}' not found.");

            if (sub.Status != SubPortfolioStatus.Active)
                throw new ValidationException($"Treasury sub-portfolio '{sub.SubPortfolioName}' is not active.");

            var treasuryBooking = await _securityBookingRepo.GetBy(b =>
                b.ProductId == product.Id && b.SubPortfolioId == sub.Id)
                ?? throw new ValidationException(
                    $"Treasury booking for '{product.SecurityName}' not found in sub-portfolio '{sub.SubPortfolioName}'.");

            if (treasuryBooking.FaceValue < faceValue)
                throw new ValidationException(
                    $"Treasury sub-portfolio '{sub.SubPortfolioName}' has insufficient face value.");
        }

        private CalcInvestmentBondResponse Calculate(Product product, NewBookingModel model, DateOnly valueDate)
        {
            // isSystem: true -> keep full (12 dp) precision on the stored holding / transaction
            // values (AcquisitionCost, BookValue, Consideration, AccruedInterest). Without it the
            // response is rounded to 2 dp, truncating the customer's carrying cost (SEC-225 / SEC-274).
            var result = _bondCalc.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue     = model.FaceValue!.Value,
                CleanPrice    = model.Price!.Value,
                CouponRate    = product.CouponRate,
                ValueDate     = valueDate,
                MaturityDate  = product.MaturityDate,
                Interval      = product.CouponFrequency,
                DayCountBasis = product.CountBasis
            }, isSystem: true);

            if (!result.Succeeded || result.Data is null)
                throw new ValidationException($"Trade value calculation failed: {result.Message}");

            return result.Data;
        }

        private static decimal ProRata(CustomerSecuritiesHolding holding, decimal faceValueSold)
            => holding.FaceValue > 0
                ? Math.Round((faceValueSold / holding.FaceValue) * holding.AcquisitionCost, 2) : 0m;

        private static decimal TradeAccruedInterest(CalcInvestmentBondResponse calc) => calc.CouponReceivable;

        private static decimal DirtyValue(CalcInvestmentBondResponse calc) => calc.BondConsideration;

        private async Task Log(Guid requestId, string description, AppUser user)
            => await _activityLog.AddLog(new NewSecurityBookingLogModel
            {
                SecurityBookingRequestId = requestId,
                Description              = description,
                MakerId                  = user.UserId,
                MakerName                = user.FullName
            });

        /// <summary>
        /// Confirms the supplied account number is associated with the customer identified
        /// by <paramref name="customerPortfolioId"/>. The account is considered valid if it:
        /// <list type="bullet">
        ///   <item>matches the primary account on the <see cref="CustomerPortfolio"/>, or</item>
        ///   <item>matches the <see cref="SubAccount.AccountNumber"/> of any sub-account
        ///         belonging to that portfolio.</item>
        /// </list>
        /// An override account (i.e. one that differs from the sub-account default) is
        /// still accepted as long as it is linked to the same customer profile. This satisfies
        /// Business Rule 5 — "the selected account must belong to the same customer associated
        /// with the trade" — without preventing legitimate overrides.
        /// </summary>
        private async Task EnsureAccountBelongsToCustomerAsync(
            string accountNumber, Guid customerPortfolioId)
        {
            var portfolio = await _customerPortfolioRepo.GetByIdAsync(customerPortfolioId)
                ?? throw new ValidationException("Customer portfolio not found.");

            // Fast path: the account matches the portfolio's primary account
            if (portfolio.AccountNumber == accountNumber)
                return;

            // Check all sub-accounts under this portfolio
            var subAccounts = await _subAccountRepo.GetAllQueryable(
                s => s.CustomerPortfolioId == customerPortfolioId, null, null);

            if (subAccounts.Any(s => s.AccountNumber == accountNumber))
                return;

            throw new ValidationException(
                $"Invalid Account: The selected account '{accountNumber}' is not associated with the customer profile.");
        }
    }
}
