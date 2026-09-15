using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    /// <summary>
    /// Collects the collaborators <see cref="SecurityBookingRequestService"/> needs into a
    /// single injected object.
    ///
    /// Trade capture legitimately touches a lot of the system — repositories for the booking,
    /// request, product, transaction, sub-account, coupon schedule, customer holding, pledge
    /// and GL mapping, plus the accounting, calculation, journal-posting, customer-portfolio
    /// and customer-trade services. Listing all of those as individual constructor parameters
    /// pushed the constructor past every reasonable readability threshold.
    ///
    /// This type carries exactly the same dependencies with no behavioural change: the DI
    /// container resolves it the same way it resolved the individual parameters, because each
    /// property is populated from a constructor parameter of the same registered type.
    /// </summary>
    public class SecurityBookingRequestServiceDependencies
    {
        public SecurityBookingRequestServiceDependencies(
            IGenericRepository<SecurityBooking> securityBookingRepository,
            IGenericRepository<SecurityBookingRequest> securityBookingRequestRepository,
            IGenericRepository<Product> repoProduct,
            IGenericRepository<SecurityTransaction> repoTransaction,
            IGenericRepository<SubAccount> repoSubAccount,
            IGenericRepository<CouponSchedule> securityCouponDates,
            IGenericRepository<CustomerSecurityBooking> customerBooking,
            IGenericRepository<PledgeInstrument> repoPledgeInstruments,
            IGenericRepository<PortfolioCategory> repoPortfolioCategory,
            ISecurityActivityLogService activitylogService,
            IAccountEntry accountingEntry,
            IDiscountAccountEntry discountAccountEntry,
            IBondCalculationService calculator,
            IDiscountCalculatorService discountCalc,
            IJournalPostService journalPostService,
            ICustomerPortfolioService customerPortfolioService,
            ICustomerTradeService customerTradeService,
            IHttpHelper httpHelper,
            ILogger<SecurityBookingRequestService> logger,
            SecurityDbContext dbContext)
        {
            SecurityBookingRepository = securityBookingRepository;
            SecurityBookingRequestRepository = securityBookingRequestRepository;
            RepoProduct = repoProduct;
            RepoTransaction = repoTransaction;
            RepoSubAccount = repoSubAccount;
            SecurityCouponDates = securityCouponDates;
            CustomerBooking = customerBooking;
            RepoPledgeInstruments = repoPledgeInstruments;
            RepoPortfolioCategory = repoPortfolioCategory;
            ActivityLogService = activitylogService;
            AccountingEntry = accountingEntry;
            DiscountAccountEntry = discountAccountEntry;
            Calculator = calculator;
            DiscountCalc = discountCalc;
            JournalPostService = journalPostService;
            CustomerPortfolioService = customerPortfolioService;
            CustomerTradeService = customerTradeService;
            HttpHelper = httpHelper;
            Logger = logger;
            DbContext = dbContext;
        }

        public IGenericRepository<SecurityBooking> SecurityBookingRepository { get; }
        public IGenericRepository<SecurityBookingRequest> SecurityBookingRequestRepository { get; }
        public IGenericRepository<Product> RepoProduct { get; }
        public IGenericRepository<SecurityTransaction> RepoTransaction { get; }
        public IGenericRepository<SubAccount> RepoSubAccount { get; }
        public IGenericRepository<CouponSchedule> SecurityCouponDates { get; }
        public IGenericRepository<CustomerSecurityBooking> CustomerBooking { get; }
        public IGenericRepository<PledgeInstrument> RepoPledgeInstruments { get; }
        public IGenericRepository<PortfolioCategory> RepoPortfolioCategory { get; }

        public ISecurityActivityLogService ActivityLogService { get; }
        public IAccountEntry AccountingEntry { get; }
        public IDiscountAccountEntry DiscountAccountEntry { get; }
        public IBondCalculationService Calculator { get; }
        public IDiscountCalculatorService DiscountCalc { get; }
        public IJournalPostService JournalPostService { get; }
        public ICustomerPortfolioService CustomerPortfolioService { get; }
        public ICustomerTradeService CustomerTradeService { get; }
        public IHttpHelper HttpHelper { get; }
        public ILogger<SecurityBookingRequestService> Logger { get; }

        /// <summary>
        /// SEC-288: shared scoped DbContext used to make the whole approval atomic.
        /// </summary>
        public SecurityDbContext DbContext { get; }
    }
}
