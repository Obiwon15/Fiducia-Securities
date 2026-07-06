using Microsoft.EntityFrameworkCore;
using Npgsql;
using Securities_Amortization;
using Securities_CouponAccrual_Amortization_And_EIR;
using Securities_Maturity_Processing;
using Securities_Revaluation_Job;
using System.Data;
using Securities_Coupon_Pay_Processing_Job;
using Securities_Daily_Interest_Accruals_Job;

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

        if (runAll || argsLower.Contains("Securities-Amortization"))
            services.AddHostedService<AmortizationWorker>();

        if (runAll || argsLower.Contains("Securities-Coupon"))
            services.AddHostedService<CouponPayProcessingWorker>();

        if (runAll || argsLower.Contains("Securities-Daily-Interest"))
            services.AddHostedService<DailyInterestAccrualsWorker>();

        if (runAll || argsLower.Contains("securities-couponaccrual-amortization-and-eir") || argsLower.Contains("securities-eir-interest"))
            services.AddHostedService<EirInterestWorker>();

        if (runAll || argsLower.Contains("Securities-Maturity"))
            services.AddHostedService<MaturityProcessingWorker>();

        if (runAll || argsLower.Contains("Securities-Revaluation"))
            services.AddHostedService<MarketDataRefreshService>();

        if (runAll || argsLower.Contains("Securities-OCI-Recycling"))
            services.AddHostedService<OciRecyclingWorker>();
    })
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddConsole();
    });

await builder.Build().RunAsync();