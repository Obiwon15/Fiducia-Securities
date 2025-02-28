using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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
        public DbSet<CustomerPortfolio> CustomerPortfolios { get; set; }
        public DbSet<CustomerPortfolioRequest> CustomerPortfolioRequests { get; set; }

        public DbSet<SecurityBooking> SecurityBookings { get; set; }
        public DbSet<SecurityBookingRequest> SecurityBookingRequests { get; set; }
        public DbSet<SecurityActivityLog> SecurityBookingActivityLogs { get; set; }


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

            base.OnModelCreating(modelBuilder);
        }
    }
}
