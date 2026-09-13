using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Infrastructure
{
    public static class ServiceRegistration
    {
        public static void AddPersistenceInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {

            var connectionstring = "";
#if DEBUG
            connectionstring = configuration.GetSection("ConnectionStrings:DefaultConnection").Value;
#else
            connectionstring = Environment.GetEnvironmentVariable("Dbconstring");
#endif


            if (string.IsNullOrEmpty(connectionstring))
            {
                throw new ArgumentNullException("Environmental variable Dbconstring was not found");
            }

            services.AddDbContext<SecurityDbContext>(options =>

            options.UseNpgsql(
               connectionstring,
               b => b.MigrationsAssembly(typeof(SecurityDbContext).Assembly.FullName)));
            #region Repositories
            services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
            #endregion

            #region Health Check
            services.AddHealthChecks()
                .AddNpgSql(connectionstring, tags: new[] { "readiness" })
                .AddDbContextCheck<SecurityDbContext>(tags: new[] { "readiness" });
            #endregion

            #region Notifications
            services.AddScoped<IEmailService, EmailService>();
            #endregion


        }
    }
}
