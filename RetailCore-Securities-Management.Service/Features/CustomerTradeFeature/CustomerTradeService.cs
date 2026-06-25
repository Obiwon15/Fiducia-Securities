using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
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
        private readonly IJournalPostService _journalPost;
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
            IJournalPostService journalPost,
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
            _journalPost           = journalPost;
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

            try
            {
                if (isBuy)
                    await PostBuyAsync(model, product, customerId, category, calc, dirtyValue, gl, tradeRef, user, token);
                else
                    await PostSellAsync(model, product, customerId, category, calc, dirtyValue, gl, tradeRef, user, token);

                await _transactionRepo.AddAsync(new SecurityTransaction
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
                    IsFutureTransaction      = valueDate > DateOnly.FromDateTime(DateTime.Now.Date),
                    SettlementStatus         = valueDate > DateOnly.FromDateTime(DateTime.Now.Date)
                        ? SettlementStatus.UnSettled : SettlementStatus.Settled,
                    Created_By               = request.Created_By,
                    Created_By_Id            = request.Created_By_Id,
                    Created_By_Branch        = request.Created_By_Branch,
                    Approved_By              = user.FullName,
                    Approved_By_Id           = user.UserId,
                    Approved_By_Branch_Id    = user.BranchCode,
                    ApprovedOn               = DateTime.UtcNow
                });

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
            string tradeRef, AppUser user, string token)
        {
            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            var journal = NewJournal(product, TransactionSubSource.PURCHASEOFSECURITIES,
                $"Customer BUY — {product.SecurityName} — {tradeRef}");

            journal
                .AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.CustomerSecuritiesAssetAccount,
                    debitAmount        = calc.CleanValue,
                    debitNarration     = $"Securities asset — BUY {product.SecurityName}"
                })
                .AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.CustomerAccruedInterestAccount,
                    debitAmount        = calc.AccruedInterest,
                    debitNarration     = $"Trade accrued interest — BUY {product.SecurityName}"
                })
                .AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = model.CustomerAccountNo,
                    creditAmount        = dirtyValue,
                    creditNarration     = $"Customer funding debit — BUY {product.SecurityName}"
                });

            AddTreasuryDisposalEntries(journal, gl, portfolioCategory, sub.PortfolioCategory,
                model.FaceValue!.Value, calc, dirtyValue, premiumDiscount);

            journal.ValidateJournal(user);
            await _journalPost.PostJournal(journal, user, token);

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
            string tradeRef, AppUser user, string token)
        {
            var holding = await GetActiveHoldingOrThrow(customerId, product.Id);
            var proRata = ProRata(holding, model.FaceValue!.Value);
            var valueDate = model.ValueDate!.Value.ToDateTime(TimeOnly.MinValue);

            var journal = NewJournal(product, TransactionSubSource.SALEOFSECURITIES,
                $"Customer SELL — {product.SecurityName} — {tradeRef}");

            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = model.CustomerAccountNo,
                debitAmount        = dirtyValue,
                debitNarration     = $"Customer proceeds — SELL {product.SecurityName}"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = gl.CustomerSecuritiesAssetAccount,
                creditAmount        = proRata,
                creditNarration     = $"Securities asset reduction — SELL {product.SecurityName}"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = gl.CustomerAccruedInterestAccount,
                creditAmount        = calc.AccruedInterest,
                creditNarration     = $"Trade accrued interest clearance — SELL {product.SecurityName}"
            });

            var realisedDiff = calc.CleanValue - proRata;
            if (realisedDiff > 0)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = gl.SuspenseAccount,
                    creditAmount        = realisedDiff,
                    creditNarration     = $"Customer realised gain on sale — {product.SecurityName}"
                });
            else if (realisedDiff < 0)
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.SuspenseAccount,
                    debitAmount        = Math.Abs(realisedDiff),
                    debitNarration     = $"Customer realised loss on sale — {product.SecurityName}"
                });

            var sub = await _subPortfolioRepo.GetByIdAsync(model.SubPortfolioId!.Value)
                ?? throw new ValidationException($"Treasury sub-portfolio '{model.SubPortfolioId}' not found.");

            var portfolioCategory = await ResolvePortfolioCategoryOrThrow(sub, category);
            var premiumDiscount   = ProRataPremiumDiscount(sub, model.FaceValue!.Value);

            AddTreasuryPurchaseEntries(journal, gl, portfolioCategory, sub.PortfolioCategory,
                model.FaceValue!.Value, calc, dirtyValue, premiumDiscount);

            journal.ValidateJournal(user);
            await _journalPost.PostJournal(journal, user, token);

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

        private static void AddTreasuryDisposalEntries(
            JournalPostModel journal, CustomerTradeGLMapping gl, PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType, decimal faceValue, CalcInvestmentBondResponse calc,
            decimal dirtyValue, (decimal Premium, decimal Discount) premiumDiscount)
        {
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = gl.CustomerSettlementControlAccount,
                debitAmount        = dirtyValue,
                debitNarration     = "Settlement control — customer BUY"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = portfolioCategory.FaceValueAccount,
                creditAmount        = faceValue,
                creditNarration     = "Treasury securities disposed"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = portfolioCategory.CouponRecievableAccount,
                creditAmount        = calc.AccruedInterest,
                creditNarration     = "Accrued interest receivable — disposal"
            });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PremiumAccount,
                        creditAmount        = premiumDiscount.Premium,
                        creditNarration     = "Premium unwind — treasury disposal"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        debitAmount        = premiumDiscount.Discount,
                        debitNarration     = "Discount unwind — treasury disposal"
                    });

                var pl = calc.CleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddPorLEntry(journal, portfolioCategory, pl, "Treasury disposal");
            }
            else
            {
                AddPorLEntry(journal, portfolioCategory, calc.CleanValue - faceValue, "Treasury disposal");
            }
        }

        private static void AddTreasuryPurchaseEntries(
            JournalPostModel journal, CustomerTradeGLMapping gl, PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType, decimal faceValue, CalcInvestmentBondResponse calc,
            decimal dirtyValue, (decimal Premium, decimal Discount) premiumDiscount)
        {
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = portfolioCategory.FaceValueAccount,
                debitAmount        = faceValue,
                debitNarration     = "Treasury securities received"
            });
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = portfolioCategory.CouponRecievableAccount,
                debitAmount        = calc.AccruedInterest,
                debitNarration     = "Accrued interest receivable — inventory return"
            });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PremiumAccount,
                        debitAmount        = premiumDiscount.Premium,
                        debitNarration     = "Premium on treasury purchase"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        creditAmount        = premiumDiscount.Discount,
                        creditNarration     = "Discount on treasury purchase"
                    });

                var pl = calc.CleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddPorLEntry(journal, portfolioCategory, pl, "Treasury purchase", invert: true);
            }
            else
            {
                AddPorLEntry(journal, portfolioCategory, calc.CleanValue - faceValue, "Treasury purchase", invert: true);
            }

            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = gl.CustomerSettlementControlAccount,
                creditAmount        = dirtyValue,
                creditNarration     = "Settlement control — customer SELL"
            });
        }

        private static void AddPorLEntry(
            JournalPostModel journal, PortfolioCategory portfolioCategory, decimal amount,
            string context, bool invert = false)
        {
            if (amount == 0) return;

            var isGain = invert ? amount < 0 : amount > 0;
            var entryAmount = Math.Abs(amount);

            if (isGain)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = portfolioCategory.PorLAccount,
                    creditAmount        = entryAmount,
                    creditNarration     = $"Gain on {context}"
                });
            else
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = portfolioCategory.PorLAccount,
                    debitAmount        = entryAmount,
                    debitNarration     = $"Loss on {context}"
                });
        }

        private static JournalPostModel NewJournal(
            Product product, TransactionSubSource subSource, string remarks)
            => new()
            {
                currencyCode         = string.IsNullOrWhiteSpace(product.Currency) ? "NGN" : product.Currency.Trim(),
                transactionSubSource = subSource,
                reconciliationRemarks = remarks
            };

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

            var valueDate = model.ValueDate!.Value.ToDateTime(TimeOnly.MinValue);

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
