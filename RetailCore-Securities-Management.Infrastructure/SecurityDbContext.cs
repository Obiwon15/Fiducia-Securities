using Microsoft.AspNetCore.Identity.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure
{
    public class SecurityDbContext : DbContext
    {
        public SecurityDbContext(DbContextOptions<SecurityDbContext> options) : base(options)
        {
            ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            ChangeTracker.LazyLoadingEnabled = false;
        }


        public DbSet<Product> Products { get; set; }
        public DbSet<ProductRequest> ProductRequests { get; set; }
        public DbSet<ProductActivityLog> ProductActivityLogs { get; set; }

        public DbSet<PortfolioCategory> PortfolioCategories { get; set; }
        public DbSet<PortfolioCategoryRequest> PortfolioCategoryRequests { get; set; }
        public DbSet<PortfolioActivitylog> PortfolioCategoryActivityLogs { get; set; }

        public DbSet<CustomerTradeGLMapping> CustomerTradeGLMappings { get; set; }
        public DbSet<CustomerTradeGLMappingRequest> CustomerTradeGLMappingRequests { get; set; }

        public DbSet<CustomerSecuritiesHolding> CustomerSecuritiesHoldings { get; set; }
        public DbSet<CustomerPortfolio> CustomerPortfolios { get; set; }
        public DbSet<CustomerPortfolioRequest> CustomerPortfolioRequests { get; set; }

        public DbSet<CouponAccrualAndAmortizationEod> CouponAccrualAndAmortizationEods { get; set; }

        public DbSet<SecurityBooking> SecurityBookings { get; set; }
        public DbSet<SecurityBookingRequest> SecurityBookingRequests { get; set; }
        public DbSet<SecurityActivityLog> SecurityBookingActivityLogs { get; set; }
        public DbSet<SubAccount> SubAccounts { get; set; }
        public DbSet<SubAccountRequest> SubAccountRequests { get; set; }
        public DbSet<SubPortfolio> SubPortfolios { get; set; }
        public DbSet<SubPortfolioRequest> SubPortfolioRequests { get; set; }

        public DbSet<SecurityTransaction> SecurityTransactions { get; set; }   
        public DbSet<CorporateCoupon> CorporateCoupons { get; set; }
        public DbSet<CouponSchedule> CouponSchedules { get; set; }
        public DbSet<CustomerMaturityRequest> CustomerMaturityRequests { get; set; }
        public DbSet<CustomerCouponRequest> CustomerCouponRequests { get; set; }
        public DbSet<CustomerCoupon> CustomerCoupons { get; set; }
        public DbSet<CustomerSecurityBooking> CustomerSecurityBookings { get; set; }
        public DbSet<MarkToMarketRequest> MarkToMarketRequests { get; set; }
        public DbSet<MarkToMarketInstrument> MarkToMarketInstruments { get; set; }
        public DbSet<MarketDataSnapshot> MarketDataSnapshots { get; set; }
        public DbSet<SecurityValuationEodEntry> SecurityValuationEodEntries { get; set; }
        public DbSet<PledgeInstrument> PledgeInstruments { get; set; }
        public DbSet<InterestAccrual> InterestAccruals { get; set; }
        public DbSet<CouponPayment> CouponPayments { get; set; }
        public DbSet<SecurityMaturityEodJob> SecurityMaturityEodJobs { get; set; }
        public DbSet<SecurityAmortization> SecurityAmortization { get; set; }
        public DbSet<SecurityAmortizationProcessing> SecurityAmortizationProcessing { get; set; }
        public DbSet<EirRecomputeAuditLog> EirRecomputeAuditLogs { get; set; }
        public DbSet<OciRecyclingRecord> OciRecyclingRecords { get; set; }
        public DbSet<CouponPaymentEodRecord> CouponPaymentEodRecords { get; set; }
        public DbSet<PositionSnapshot> PositionSnapshots { get; set; }
        public DbSet<PortfolioSnapshot> PortfolioSnapshots { get; set; }
        public DbSet<SubPortfolioSnapshot> SubPortfolioSnapshots { get; set; }
        public DbSet<GlAccountSnapshot> GlAccountSnapshots { get; set; }
        public DbSet<BusinessDateFreeze> BusinessDateFreezes { get; set; }
        public DbSet<EodStageCompletion> EodStageCompletions { get; set; }
        public IDbConnection Connection => Database.GetDbConnection();


        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken())
        {
            foreach (var entry in ChangeTracker.Entries<BaseEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.Created_At = DateTime.UtcNow;
                        break;
                    case EntityState.Modified:
                        entry.Entity.Updated_At = DateTime.UtcNow;
                        break;
                }
            }
            return base.SaveChangesAsync(cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Product>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<ProductRequest>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<ProductActivityLog>().HasQueryFilter(s => !s.Deleted);

            modelBuilder.Entity<PortfolioCategory>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<PortfolioCategoryRequest>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<PortfolioActivitylog>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<CouponAccrualAndAmortizationEod>().HasQueryFilter(s => !s.Deleted);


            modelBuilder.Entity<CustomerSecuritiesHolding>().HasQueryFilter(s => !s.Deleted);

            modelBuilder.Entity<CustomerSecuritiesHolding>().HasIndex(i => i.CustomerId);
            modelBuilder.Entity<CustomerSecuritiesHolding>().HasIndex(i => new { i.CustomerId, i.InstrumentId });

            modelBuilder.Entity<SecurityBooking>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<SecurityBookingRequest>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<SubPortfolioRequest>().HasQueryFilter(s => !s.Deleted);

            modelBuilder.Entity<SecurityBooking>().Property(c=>c.Yield).HasColumnType("decimal(18,4)");
            modelBuilder.Entity<SecurityBooking>().Property(c => c.DirtyPrice).HasColumnType("decimal(18,4)");
            modelBuilder.Entity<SecurityBooking>().Property(c => c.AccruedInterest).HasColumnType("decimal(18,4)");



            modelBuilder.Entity<Product>().HasIndex(i => i.SecurityCode);
            modelBuilder.Entity<Product>().HasIndex(i => i.SecurityName);
            modelBuilder.Entity<Product>().HasIndex(i => i.Created_At);

            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.SecurityCode);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.SecurityName);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.Created_At);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.Created_By);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.ProductId);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.SubPortfolioId);
            modelBuilder.Entity<SecurityBooking>().HasIndex(i => i.Portfolio_Type_Category);

            modelBuilder.Entity<MarkToMarketInstrument>().HasIndex(i => i.InstrumentName);
            modelBuilder.Entity<MarkToMarketInstrument>().HasIndex(i => new { i.ProductType, i.Updated_At });

            modelBuilder.Entity<SecurityBookingRequest>().HasIndex(i => i.Request);
            modelBuilder.Entity<SecurityBookingRequest>().HasIndex(i => i.Created_At);
            modelBuilder.Entity<SecurityBookingRequest>().HasIndex(i => i.Created_By);

            modelBuilder.Entity<CustomerPortfolio>().HasIndex(i => i.AccountName);

            modelBuilder.Entity<SubPortfolio>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<SubPortfolio>().HasIndex(i => i.SubPortfolioCode).IsUnique();
            modelBuilder.Entity<SubPortfolio>().HasIndex(i => i.PortfolioCategory);
            modelBuilder.Entity<SubPortfolio>().HasIndex(i => i.SubPortfolioCurrency);
            modelBuilder.Entity<SubPortfolio>().HasIndex(i => i.Status);

            modelBuilder.Entity<SecurityValuationEodEntry>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<SecurityValuationEodEntry>().HasIndex(i => i.RunId);
            modelBuilder.Entity<SecurityValuationEodEntry>().HasIndex(i => i.SecurityBookingId);
            modelBuilder.Entity<SecurityValuationEodEntry>().HasIndex(i => i.BusinessDate);

            modelBuilder.Entity<OciRecyclingRecord>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<OciRecyclingRecord>().HasIndex(i => i.RunId);
            modelBuilder.Entity<OciRecyclingRecord>().HasIndex(i => i.BookingId);
            modelBuilder.Entity<OciRecyclingRecord>().HasIndex(i => i.SellTransactionId);
            modelBuilder.Entity<OciRecyclingRecord>().HasIndex(i => i.ProcessingDate);

            modelBuilder.Entity<CouponPaymentEodRecord>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<CouponPaymentEodRecord>().HasIndex(i => i.RunId);
            modelBuilder.Entity<CouponPaymentEodRecord>().HasIndex(i => i.BookingId);
            modelBuilder.Entity<CouponPaymentEodRecord>().HasIndex(i => i.CouponScheduleId);
            modelBuilder.Entity<CouponPaymentEodRecord>().HasIndex(i => i.ProcessingDate);
            modelBuilder.Entity<CouponPaymentEodRecord>().HasIndex(i => i.SecurityCode);

            modelBuilder.Entity<PositionSnapshot>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<PositionSnapshot>().HasIndex(i => i.RunId);
            modelBuilder.Entity<PositionSnapshot>().HasIndex(i => i.SecurityBookingId);
            modelBuilder.Entity<PositionSnapshot>().HasIndex(i => i.BusinessDate);
            modelBuilder.Entity<PositionSnapshot>().HasIndex(i => new { i.SecurityBookingId, i.BusinessDate });

            modelBuilder.Entity<PortfolioSnapshot>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<PortfolioSnapshot>().HasIndex(i => i.RunId);
            modelBuilder.Entity<PortfolioSnapshot>().HasIndex(i => i.BusinessDate);
            modelBuilder.Entity<PortfolioSnapshot>().HasIndex(i => new { i.Portfolio, i.BusinessDate });

            modelBuilder.Entity<SubPortfolioSnapshot>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<SubPortfolioSnapshot>().HasIndex(i => i.RunId);
            modelBuilder.Entity<SubPortfolioSnapshot>().HasIndex(i => i.BusinessDate);
            modelBuilder.Entity<SubPortfolioSnapshot>().HasIndex(i => new { i.SubPortfolioId, i.BusinessDate });

            modelBuilder.Entity<GlAccountSnapshot>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<GlAccountSnapshot>().HasIndex(i => i.RunId);
            modelBuilder.Entity<GlAccountSnapshot>().HasIndex(i => i.BusinessDate);

            modelBuilder.Entity<BusinessDateFreeze>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<BusinessDateFreeze>().HasIndex(i => i.BusinessDate).IsUnique();
            modelBuilder.Entity<BusinessDateFreeze>().HasIndex(i => i.FreezeStatus);

            modelBuilder.Entity<EodStageCompletion>().HasQueryFilter(s => !s.Deleted);
            modelBuilder.Entity<EodStageCompletion>().HasIndex(i => new { i.Stage, i.BusinessDate });
            modelBuilder.Entity<EodStageCompletion>().HasIndex(i => i.BusinessDate);
            modelBuilder.Entity<EodStageCompletion>().HasIndex(i => i.RunId);
            //  modelBuilder.Entity<CustomerPortfolio>().HasIndex(i => i.Created_By);

            //modelBuilder.Entity<CustomerPortfolio>()
            //       .Property(e => e.SubAccounts)
            //       .HasConversion(
            //                  v => JsonSerializer.Serialize(v, (JsonSerializerOptions)null),
            //                  v => string.IsNullOrEmpty(v) ? new List<SubAccount>() : JsonSerializer.Deserialize<List<SubAccount>>(v, (JsonSerializerOptions)null)
            //                    );

            //modelBuilder.Entity<CustomerPortfolio>()
            //       .Property(e => e.SubAccounts)
            //       .HasConversion(
            //                  v => JsonSerializer.Serialize(v, (JsonSerializerOptions)null),
            //                  v => string.IsNullOrEmpty(v) ? new List<SubAccount>() : JsonSerializer.Deserialize<List<SubAccount>>(v, (JsonSerializerOptions)null)
            //                    );


            //var keywordsConverter = new ValueConverter<List<SubAccount>, string>(
            //    v => JsonSerializer.Serialize(v, (JsonSerializerOptions)null), 
            //    v => JsonSerializer.Deserialize<List<SubAccount>>(v, (JsonSerializerOptions)null) ?? new List<SubAccount>() 
            //);

            //var keywordsComparer = new ValueComparer<List<SubAccount>>(
            //    (c1, c2) => c1 != null && c2 != null && c1.SequenceEqual(c2), 
            //    c => c.Aggregate(0, (a, v) => HashCode.Combine(a, v.GetHashCode())), 
            //    c => c.ToList() 
            //);

            //modelBuilder.Entity<CustomerPortfolio>()
            //    .Property(p => p.SubAccounts)
            //    .HasConversion(keywordsConverter)
            //    .Metadata.SetValueComparer(keywordsComparer);

            base.OnModelCreating(modelBuilder);
        }
    }
}
