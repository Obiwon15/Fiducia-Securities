using Microsoft.EntityFrameworkCore;
using Npgsql;
using Securities.Shared.infrastructure.Persistence;
using Securities.Shared.infrastructure.Persistence.RepoDb;
using Securities.Shared.infrastructure.Utilitites;
using Securities_Amortization;
using Securities_Coupon_Pay_Processing_Job;
using Securities_Daily_Interest_Accruals_Job;
using Securities_Maturity_Processing;
using Securities_Revaluation_Job;
using Securities_Revaluation_Job.Services;
using System.Data;

var argsLower = args.Select(a => a.ToLower()).ToList();
var runAll = argsLower.Contains("all") || args.Length == 0;

var builder = Host.CreateDefaultBuilder(args)
    .ConfigureServices((context, services) =>
    {
        var configuration = context.Configuration;
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        var dataSource = new NpgsqlDataSourceBuilder(connectionString)
            .EnableDynamicJson()
            .Build();

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(dataSource, npgsqlOptions =>
            {
                npgsqlOptions
                    .EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null)
                    .MigrationsAssembly("Securities_Jobs.Persistence");
            }),
            ServiceLifetime.Transient);

        services.AddTransient<IDbConnection>(sp =>
            new NpgsqlConnection(connectionString));

        services.AddSharedInfrastructure();

        if (runAll || argsLower.Contains("Securities-Amortization"))
            services.AddHostedService<AmortizationWorker>();

        if (runAll || argsLower.Contains("Securities-Coupon"))
            services.AddHostedService<CouponPayProcessingWorker>();

        if (runAll || argsLower.Contains("Securities-Daily-Interest"))
            services.AddHostedService<DailyInterestAccrualsWorker>();

        if (runAll || argsLower.Contains("Securities-Maturity"))
            services.AddHostedService<MaturityProcessingWorker>();

        if (runAll || argsLower.Contains("Securities-Revaluation"))
            services.AddHostedService<MarketDataRefreshService>();
    })
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddConsole();
    });

await builder.Build().RunAsync();