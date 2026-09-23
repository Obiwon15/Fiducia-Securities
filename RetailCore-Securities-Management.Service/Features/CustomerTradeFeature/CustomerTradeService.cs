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
using RetailCore_Securities_Management.Service.Features.BookingFeature;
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

            // CASA trade direction is reversed: an incoming BUY is processed as a SELL and vice
            // versa. The FE type is the TREASURY's side (FE Buy = treasury buys from the customer),
            // so effectiveType is the CUSTOMER's side. BookingTransactionType and TradeDirection
            // store the FE / treasury side; CustomerTransactionType stores the customer's side
            // (effectiveType). Every processing step (validations, calculations, GL postings,
            // holding / sub-portfolio updates) follows effectiveType. SettleDeferredTradeAsync
            // re-derives the switch from the persisted FE type in the same way.
            var effectiveType = model.BookingTransactionType == BookingTransactionType.Buy
                ? BookingTransactionType.Sell
                : BookingTransactionType.Buy;

            if (request.Created_By_Id == user.UserId && user.Is_Super?.ToLower() != "true")
                throw new ValidationException("The maker and checker cannot be the same user.");

            var product = await _productRepo.GetByIdAsync(model.ProductId!.Value)
                ?? throw new ValidationException($"Instrument '{model.ProductId}' not found.");

            var customerId = await ResolveCustomerIdAsync(model.CustomerPortfolioId!.Value);
            var category   = product.InterestBearingInstrumentType
                ?? throw new ValidationException($"Instrument '{product.SecurityName}' has no security category configured.");

            Validate(model, product);
            EnsureCustomerAccountPresent(model);

            // Validate that the selected account belongs to this customer — guards against
            // a stale or tampered MetaInfo payload reaching the approval step with a
            // foreign account number. Does not block accounts that are not in the sub-account
            // list but exist as the portfolio's primary account.
            await EnsureAccountBelongsToCustomerAsync(model.CustomerAccountNo, model.CustomerPortfolioId!.Value);

            var isBuy        = effectiveType == BookingTransactionType.Buy;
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

            // Resolved up front (read-only) so a future-dated trade can be anchored to the
            // treasury booking and validated without mutating anything — the actual GL
            // posting / position updates are deferred to SettleDeferredTradeAsync, which the
            // EOD SettlementProcessor calls on the trade's value date.
            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");
            var treasuryBooking = await GetTreasuryBookingOrThrow(product, sub);

            CustomerSecuritiesHolding holding = null;
            if (!isBuy)
                holding = await EnsureCustomerHoldingSufficiencyAsync(customerId, product.Id, model.FaceValue!.Value);
            else
                if (isFuture)
                    await SubAccountChecks(model.SubAccountId!.Value, model.FaceValue!.Value, effectiveType);

            // Same reference format as the counterparty flow (SecurityBookingRequestService.
            // GenerateJournalPostId): {InstrumentType}-{TxnTypeCode}-{BearingTypeCode}-{initials}-{timestamp}.
            // A CASA trade has no SecurityBooking tied to the customer (treasuryBooking is the bank's own
            // aggregate position, not the customer's), so the identifier comes from the customer's own
            // account name instead of booking.CounterPartyName.
            var customerPortfolio = await _customerPortfolioRepo.GetByIdAsync(model.CustomerPortfolioId!.Value);
            var customerIdentifierName = !string.IsNullOrWhiteSpace(customerPortfolio?.AccountName)
                ? customerPortfolio.AccountName
                : $"{customerPortfolio?.FirstName} {customerPortfolio?.LastName}";
            // effectiveType (not the raw FE-facing model.BookingTransactionType), matching tradeRef just
            // below: the reference should describe which side actually got posted (CustomerTrade_Buy vs
            // _Sell), and CASA direction is reversed from what the FE sent.
            var journalPostingReference = SecurityBookingRequestService.GenerateJournalPostId(
                effectiveType, product, customerIdentifierName);

            var st = new SecurityTransaction
            {
                SecurityBookingId        = treasuryBooking.Id,
                JournalPostingReference  = journalPostingReference,
                SecurityBookingRequestId = request.Id,
                BookingType              = BookingType.Customer,
                BookingTransactionType   = model.BookingTransactionType,
                //CustomerTransactionType  = model.BookingTransactionType,
                CustomerTransactionType  = effectiveType, // customer's side: FE Buy → customer Sell
                TradeDirection           = model.BookingTransactionType == BookingTransactionType.Buy ? TradeDirection.Buy : TradeDirection.Sell,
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
                IsCasaCustomerTrade      = true,
                IsCompleted              = true,
                IsJournalPosted          = false,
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
                // Future-dated CASA trades: do NOT post the GL journal or mutate the treasury
                // booking / customer holding / sub-account at approval time. The EOD
                // SettlementProcessor picks these up on their value date (via the
                // !IsJournalPosted filter, same convention as the non-CASA booking flow) and
                // calls SettleDeferredTradeAsync to do exactly what PostBuyAsync/PostSellAsync
                // would have done here.
                if (!isFuture)
                {
                    if (isBuy)
                        await PostBuyAsync(product, sub, treasuryBooking, customerId, category, model.FaceValue!.Value, calc.CleanValue, tradeAccrual, dirtyValue, valueDate, model.SubAccountId!.Value, model.CustomerAccountNo, gl, tradeRef, st, user, token);
                    else
                        await PostSellAsync(product, sub, treasuryBooking, holding!, customerId, category, model.FaceValue!.Value, calc.CleanValue, tradeAccrual, dirtyValue, valueDate, model.SubAccountId!.Value, model.CustomerAccountNo, gl, tradeRef, st, user, token);

                    st.IsJournalPosted = true;
                }

                await _transactionRepo.AddAsync(st);

                request.LastComment = isFuture
                    ? $"Customer trade approved by {user.FullName}; deferred to settlement on {valueDate:yyyy-MM-dd}"
                    : $"Customer trade approved and settled by {user.FullName}";
                await Log(request.Id, request.LastComment, user);
            }
            catch (Exception ex)
            {
                await Log(request.Id, $"Customer trade approval failed: {ex.Message}", user);
                throw;
            }
        }

        /// <summary>
        /// Called by the EOD SettlementProcessor on a CASA customer trade's value date to do
        /// what ApproveFromBookingRequestAsync deferred at approval time: post the GL journal
        /// and apply the treasury-booking / customer-holding / sub-account updates. Reuses the
        /// scalars already priced and validated on <paramref name="trade"/> at booking time
        /// rather than recomputing bond math, but re-resolves GL mappings and the pro-rata
        /// premium/discount fresh against the treasury sub-portfolio's current totals.
        /// </summary>
        public async Task SettleDeferredTradeAsync(SecurityTransaction trade, AppUser user, string token)
        {
            var treasuryBooking = await _securityBookingRepo.GetByIdAsync(trade.SecurityBookingId)
                ?? throw new ValidationException($"Treasury booking {trade.SecurityBookingId} not found for deferred CASA settlement.");

            var product = await _productRepo.GetByIdAsync(treasuryBooking.ProductId)
                ?? throw new ValidationException($"Instrument {treasuryBooking.ProductId} not found for deferred CASA settlement.");

            var category = product.InterestBearingInstrumentType
                ?? throw new ValidationException($"Instrument '{product.SecurityName}' has no security category configured.");

            if (!treasuryBooking.SubPortfolioId.HasValue)
                throw new ValidationException($"Treasury booking {treasuryBooking.Id} has no sub-portfolio.");

            var sub = await _subPortfolioRepo.GetByIdAsync(treasuryBooking.SubPortfolioId.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{treasuryBooking.SubPortfolioId}' not found.");

            var customerId    = await ResolveCustomerIdAsync(Guid.Parse(trade.CustomerPortfolioId));
            var gl            = await ResolveGlAccountsOrThrow(category);
            var subAccountId  = Guid.Parse(trade.SubAccountId!);
            // trade.BookingTransactionType is the unswitched FE value. CASA direction is reversed
            // (same switch as ApproveFromBookingRequestAsync): an FE Sell is processed as a Buy.
            var isBuy         = trade.BookingTransactionType == BookingTransactionType.Sell;
            var tradeRef      = $"CT-{(isBuy ? "BUY" : "SELL")}-{trade.SecurityBookingRequestId}";

            if (isBuy)
            {
                await PostBuyAsync(product, sub, treasuryBooking, customerId, category,
                    trade.FaceValue, trade.BookValue, trade.AccruedInterest, trade.Consideration, trade.ValueDate,
                    subAccountId, trade.CustomerAccountNumber, gl, tradeRef, trade, user, token);
            }
            else
            {
                var holding = await EnsureCustomerHoldingSufficiencyAsync(customerId, product.Id, trade.FaceValue);
                await PostSellAsync(product, sub, treasuryBooking, holding, customerId, category,
                    trade.FaceValue, trade.BookValue, trade.AccruedInterest, trade.Consideration, trade.ValueDate,
                    subAccountId, trade.CustomerAccountNumber, gl, tradeRef, trade, user, token);
            }

            // Mirrors SettlementProcessor.ProcessBucket's STEP 7 EIR-recompute-flag rule for
            // counter-party/generic-customer trades, applied here to the treasury booking a
            // CASA trade settles against.
            if (isBuy && treasuryBooking.FaceValue > 0)
            {
                treasuryBooking.EIR_Recompute_Flag = true;
            }
            else if (treasuryBooking.FaceValue <= 0)
            {
                treasuryBooking.EIR_Recompute_Flag = false;
                treasuryBooking.PortfolioEIR = 0;
            }
            await _securityBookingRepo.UpdateAsync(treasuryBooking);

            trade.IsJournalPosted = true;
        }

        public async Task<AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>> GetHoldingsAsync(string customerId)
        {
            var holdings = await _holdingRepo.GetAsync(
                h => h.CustomerId == customerId && h.Status == ProductState.Active);
            return new AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>(holdings, "Customer holdings");
        }

        private async Task PostBuyAsync(
            Product product, SubPortfolio sub, SecurityBooking treasuryBooking, string customerId, Security_Category category,
            decimal faceValue, decimal cleanValue, decimal tradeAccrual, decimal dirtyValue, DateOnly valueDate,
            Guid subAccountId, string customerAccountNo, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, faceValue);

            // sub.TotalFaceValue -= faceValue;
            // sub.TotalBookValue -= cleanValue;
            // sub.TotalPremium   -= premiumDiscount.Premium;
            // sub.TotalDiscount  -= premiumDiscount.Discount;
            // await _subPortfolioRepo.UpdateAsync(sub);

            // Customer buys from treasury, so treasury's own position shrinks — mirrors
            // PortFolioBalancing.porfolioUpdateForSell, applied directly to this security's
            // booking instead of the sub-portfolio aggregate.
            treasuryBooking.FaceValue -= faceValue;
            treasuryBooking.BookValue -= cleanValue;
            treasuryBooking.Premium   -= premiumDiscount.Premium;
            treasuryBooking.Discount  -= premiumDiscount.Discount;
            await _securityBookingRepo.UpdateAsync(treasuryBooking);

            await UpsertHoldingAsync(customerId, product.Id, category, faceValue, cleanValue, tradeAccrual, valueDate, user);

            // The direction was already switched at approval (see ApproveFromBookingRequestAsync),
            // so the journal is the straight match for the direction this method processes.
            await _accountEntry.CustomerTrade_Buy(
                gl, portfolioCategory, sub.PortfolioCategory,
                customerAccountNo, product.Currency,
                cleanValue, tradeAccrual, dirtyValue,
                faceValue, premiumDiscount,
                product.SecurityName, tradeRef, st, user, token);

            await UpdateSubAccount(subAccountId, faceValue, BookingTransactionType.Buy);
        }

        private async Task PostSellAsync(
            Product product, SubPortfolio sub, SecurityBooking treasuryBooking, CustomerSecuritiesHolding holding,
            string customerId, Security_Category category,
            decimal faceValue, decimal cleanValue, decimal tradeAccrual, decimal dirtyValue, DateOnly valueDate,
            Guid subAccountId, string customerAccountNo, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var valueDateUtc = DateTime.SpecifyKind(valueDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            // No short selling (doc §5.2) — enforced by EnsureCustomerHoldingSufficiencyAsync
            // before this method is ever called, whether from the immediate approval path or
            // from SettleDeferredTradeAsync at EOD.
            var proRata = ProRata(holding, faceValue);
            holding.FaceValue            -= faceValue;
            holding.AcquisitionCost      -= proRata;
            holding.TradeAccruedInterest -= tradeAccrual;
            holding.LastAccrualCutoffDate = valueDateUtc;
            if (holding.FaceValue <= 0)
            {
                holding.FaceValue = holding.AcquisitionCost = holding.TradeAccruedInterest = 0;
                holding.Status    = ProductState.Inactive;
            }
            await _holdingRepo.UpdateAsync(holding);

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, faceValue);

            // sub.TotalFaceValue += faceValue;
            // sub.TotalBookValue += cleanValue;
            // sub.TotalPremium   += premiumDiscount.Premium;
            // sub.TotalDiscount  += premiumDiscount.Discount;
            // await _subPortfolioRepo.UpdateAsync(sub);

            // Customer sells to treasury, so treasury's own position grows — mirrors the
            // CounterParty branch of PortFolioBalancing.porfolioUpdateForBuy, applied directly
            // to this security's booking instead of the sub-portfolio aggregate.
            treasuryBooking.FaceValue += faceValue;
            treasuryBooking.BookValue += cleanValue;
            treasuryBooking.Premium   += premiumDiscount.Premium;
            treasuryBooking.Discount  += premiumDiscount.Discount;
            await _securityBookingRepo.UpdateAsync(treasuryBooking);

            // The direction was already switched at approval (see ApproveFromBookingRequestAsync),
            // so the journal is the straight match for the direction this method processes. The
            // holding above is genuinely disposed of, so its pro-rata cost basis is available
            // to realise a gain/loss against.
            await _accountEntry.CustomerTrade_Sell(
                gl, portfolioCategory, sub.PortfolioCategory,
                customerAccountNo, product.Currency,
                cleanValue, tradeAccrual, dirtyValue,
                proRata, faceValue, premiumDiscount,
                postRealisedGainLoss: true,
                product.SecurityName, tradeRef, st, user, token);

            await UpdateSubAccount(subAccountId, faceValue, BookingTransactionType.Sell);
        }

        /// <summary>
        /// Resolves the treasury SecurityBooking a CASA customer trade settles against.
        /// Read-only — used both to anchor a future-dated trade's SecurityBookingId at
        /// approval time and to mutate it at settlement time.
        /// </summary>
        private async Task<SecurityBooking> GetTreasuryBookingOrThrow(Product product, SubPortfolio sub)
            => await _securityBookingRepo.GetBy(b =>
                    b.ProductId == product.Id
                    && b.SubPortfolioId == sub.Id
                    && b.Portfolio_Type_Category == sub.PortfolioCategory)
                ?? throw new ValidationException(
                    $"Treasury booking for '{product.SecurityName}' not found in sub-portfolio '{sub.SubPortfolioName}'.");

        /// <summary>
        /// No short selling (doc §5.2). Read-only — safe to call for validation alone (the
        /// future-dated approval path) or immediately before PostSellAsync mutates the
        /// returned holding.
        /// </summary>
        private async Task<CustomerSecuritiesHolding> EnsureCustomerHoldingSufficiencyAsync(
            string customerId, Guid productId, decimal faceValue)
        {
            var holding = await _holdingRepo.GetBy(
                h => h.CustomerId == customerId && h.InstrumentId == productId && h.Status == ProductState.Active);

            if (holding is null)
                throw new ValidationException(
                    "Customer holds no active position in this instrument; short selling is not allowed.");

            if (holding.FaceValue < faceValue)
                throw new ValidationException(
                    $"Sell quantity ({faceValue:N2}) exceeds the customer's held face value ({holding.FaceValue:N2}); short selling is not allowed.");

            return holding;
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
            decimal faceValue, decimal cleanValue, decimal tradeAccrual, DateOnly valueDateOnly, AppUser user)
        {
            var existing = await _holdingRepo.GetBy(
                h => h.CustomerId == customerId && h.InstrumentId == instrumentId && h.Status == ProductState.Active);

            var valueDate = DateTime.SpecifyKind(valueDateOnly.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            if (existing is null)
            {
                await _holdingRepo.AddAsync(new CustomerSecuritiesHolding
                {
                    CustomerId                = customerId,
                    InstrumentId              = instrumentId,
                    SecurityCategory          = category,
                    FaceValue                 = faceValue,
                    AcquisitionCost           = cleanValue,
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
                existing.FaceValue             += faceValue;
                existing.AcquisitionCost       += cleanValue;
                existing.TradeAccruedInterest  += tradeAccrual;
                existing.LastAccrualCutoffDate  = valueDate;
                await _holdingRepo.UpdateAsync(existing);
            }
        }

        private async Task<string> ResolveCustomerIdAsync(Guid customerPortfolioId)
        {
            var portfolio = await _customerPortfolioRepo.GetByIdAsync(customerPortfolioId)
                ?? throw new ValidationException($"Customer portfolio '{customerPortfolioId}' not found.");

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
