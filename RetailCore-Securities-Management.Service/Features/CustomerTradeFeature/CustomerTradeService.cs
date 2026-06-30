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
            _bondCalc              = bondCalc;
            _accountEntry          = accountEntry;
            _activityLog           = activityLog;
        }

        public async Task ApproveFromBookingRequestAsync(
            SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options)
                ?? throw new ValidationException("Booking request payload is missing.");

            if (!model.IsCasaInterestBearingCustomerTrade())
                throw new ValidationException("This booking request is not a CASA customer interest-bearing trade.");

            if (request.Created_By_Id == user.UserId && user.Is_Super?.ToLower() != "true")
                throw new ValidationException("The maker and checker cannot be the same user.");

            var product = await _productRepo.GetByIdAsync(model.ProductId!.Value)
                ?? throw new ValidationException($"Instrument '{model.ProductId}' not found.");

            var customerId = await ResolveCustomerIdAsync(model);
            var category   = product.InterestBearingInstrumentType
                ?? throw new ValidationException($"Instrument '{product.SecurityName}' has no security category configured.");

            Validate(model, product);

            var isBuy     = model.BookingTransactionType == BookingTransactionType.Buy;
            var valueDate = model.ValueDate!.Value;
            var calc      = Calculate(product, model, valueDate);
            var gl        = await ResolveGlAccountsOrThrow(category);

            if (isBuy)
                await EnsureSubPortfolioSufficiencyAsync(model.SubPortfolioId!.Value, model.FaceValue!.Value);
            else
            {
                await EnsureSellHoldingAsync(customerId, product.Id, model.FaceValue!.Value);
                await EnsureSubPortfolioActiveAsync(model.SubPortfolioId!.Value);
            }

            var dirtyValue = calc.CleanValue + calc.AccruedInterest;
            var tradeRef   = $"CT-{(isBuy ? "BUY" : "SELL")}-{request.Id}";
            var isFuture   = valueDate > DateOnly.FromDateTime(DateTime.Now.Date);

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
                AccruedInterest          = calc.AccruedInterest,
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
                    await PostBuyAsync(model, product, customerId, category, calc, dirtyValue, gl, tradeRef, st, user, token);
                else
                    await PostSellAsync(model, product, customerId, category, calc, dirtyValue, gl, tradeRef, st, user, token);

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
            CalcInvestmentBondResponse calc, decimal dirtyValue, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            await _accountEntry.CustomerTrade_Buy(
                gl, portfolioCategory, sub.PortfolioCategory,
                model.CustomerAccountNo, product.Currency,
                calc.CleanValue, calc.AccruedInterest, dirtyValue,
                model.FaceValue!.Value, premiumDiscount,
                product.SecurityName, tradeRef, st, user, token);

            sub.TotalFaceValue -= model.FaceValue!.Value;
            sub.TotalBookValue -= calc.CleanValue;
            sub.TotalPremium   -= premiumDiscount.Premium;
            sub.TotalDiscount  -= premiumDiscount.Discount;
            await _subPortfolioRepo.UpdateAsync(sub);

            await UpsertHoldingAsync(customerId, product.Id, category, model, calc, user);
        }

        private async Task PostSellAsync(
            NewBookingModel model, Product product, string customerId, Security_Category category,
            CalcInvestmentBondResponse calc, decimal dirtyValue, CustomerTradeGLMapping gl,
            string tradeRef, SecurityTransaction st, AppUser user, string token)
        {
            var holding   = await GetActiveHoldingOrThrow(customerId, product.Id);
            var proRata   = ProRata(holding, model.FaceValue!.Value);
            var valueDate = DateTime.SpecifyKind(model.ValueDate!.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            await _accountEntry.CustomerTrade_Sell(
                gl, portfolioCategory, sub.PortfolioCategory,
                model.CustomerAccountNo, product.Currency,
                calc.CleanValue, calc.AccruedInterest, dirtyValue,
                proRata, model.FaceValue!.Value, premiumDiscount,
                product.SecurityName, tradeRef, st, user, token);

            sub.TotalFaceValue += model.FaceValue!.Value;
            sub.TotalBookValue += calc.CleanValue;
            sub.TotalPremium   += premiumDiscount.Premium;
            sub.TotalDiscount  += premiumDiscount.Discount;
            await _subPortfolioRepo.UpdateAsync(sub);

            holding.FaceValue            -= model.FaceValue!.Value;
            holding.AcquisitionCost      -= proRata;
            holding.TradeAccruedInterest -= calc.AccruedInterest;
            holding.LastAccrualCutoffDate = valueDate;
            if (holding.FaceValue <= 0)
            {
                holding.FaceValue = holding.AcquisitionCost = holding.TradeAccruedInterest = 0;
                holding.Status    = ProductState.Inactive;
            }
            await _holdingRepo.UpdateAsync(holding);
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
            NewBookingModel model, CalcInvestmentBondResponse calc, AppUser user)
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
                    TradeAccruedInterest      = calc.AccruedInterest,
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
                existing.TradeAccruedInterest  += calc.AccruedInterest;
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

        private async Task EnsureSubPortfolioSufficiencyAsync(Guid subPortfolioId, decimal faceValue)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(subPortfolioId)
                ?? throw new ValidationException($"Treasury sub-portfolio '{subPortfolioId}' not found.");

            if (sub.Status != SubPortfolioStatus.Active)
                throw new ValidationException($"Treasury sub-portfolio '{sub.SubPortfolioName}' is not active.");
            if (sub.TotalFaceValue < faceValue)
                throw new ValidationException(
                    $"Treasury sub-portfolio '{sub.SubPortfolioName}' has insufficient face value.");
        }

        private async Task EnsureSellHoldingAsync(string customerId, Guid instrumentId, decimal faceValue)
        {
            var holding = await GetActiveHoldingOrThrow(customerId, instrumentId);
            if (holding.FaceValue < faceValue)
                throw new ValidationException(
                    $"Insufficient holding. Available: {holding.FaceValue:N2}, Requested: {faceValue:N2}.");
        }

        private CalcInvestmentBondResponse Calculate(Product product, NewBookingModel model, DateOnly valueDate)
        {
            var result = _bondCalc.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue     = model.FaceValue!.Value,
                CleanPrice    = model.Price!.Value,
                CouponRate    = product.CouponRate,
                ValueDate     = valueDate,
                MaturityDate  = product.MaturityDate,
                Interval      = product.CouponFrequency,
                DayCountBasis = product.CountBasis
            });

            if (!result.Succeeded || result.Data is null)
                throw new ValidationException($"Trade value calculation failed: {result.Message}");

            return result.Data;
        }

        private async Task<CustomerSecuritiesHolding> GetActiveHoldingOrThrow(string customerId, Guid instrumentId)
            => await _holdingRepo.GetBy(
                   h => h.CustomerId == customerId && h.InstrumentId == instrumentId && h.Status == ProductState.Active)
               ?? throw new ValidationException(
                   $"No active holding for customer '{customerId}' on instrument '{instrumentId}'.");

        private static decimal ProRata(CustomerSecuritiesHolding holding, decimal faceValueSold)
            => holding.FaceValue > 0
                ? Math.Round((faceValueSold / holding.FaceValue) * holding.AcquisitionCost, 2) : 0m;

        private async Task Log(Guid requestId, string description, AppUser user)
            => await _activityLog.AddLog(new NewSecurityBookingLogModel
            {
                SecurityBookingRequestId = requestId,
                Description              = description,
                MakerId                  = user.UserId,
                MakerName                = user.FullName
            });
    }
}
