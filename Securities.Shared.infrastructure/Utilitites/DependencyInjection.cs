using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Securities.Shared.infrastructure.Persistence;
using Securities.Shared.infrastructure.Persistence.RepoDb;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Shared.infrastructure.Utilitites
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
        {
            services.AddScoped(typeof(IGenericRepoDb<>), typeof(GenericRepoDb<>));

            services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql("Server=172.20.110.19;Port=6432;Database=Investment_Security1;User Id=investment_user;Password=Branchdb65#er"));

            // Add other shared services if needed
            return services;
        }
    }
}
