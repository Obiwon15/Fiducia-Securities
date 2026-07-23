using Dapper;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using RetailCore_Securities_Management.Api;
using RetailCore_Securities_Management.Api.Extentions;
using RetailCore_Securities_Management.Api.Middlewares;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Service.Features.EirRecomputeFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities_Amortization.Services;
using Securities_Coupon_Pay_Processing_Job;
using Securities_Daily_Interest_Accruals_Job;
using Securities_Daily_Interest_Accruals_Job.Repositories;
using Securities_Interest_Engine.Services;
using Securities_Maturity_Processing.Services;
using Securities_OCI_Recycling_Job.Services;
using Securities_Revaluation_Job.Services;
using Serilog;
using Settlement_Processor.Service;
using Swashbuckle.AspNetCore.SwaggerUI;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

// Access IWebHostEnvironment from builder
var env = builder.Environment;

// Ensure WebRootPath is not null (defaults to "wwwroot")
if (string.IsNullOrWhiteSpace(builder.Environment.WebRootPath))
{
    builder.Environment.WebRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
}

// Ensure the directory exists
var downloadPath = Path.Combine(builder.Environment.WebRootPath, "downloads");
if (!Directory.Exists(downloadPath))
    Directory.CreateDirectory(downloadPath);

var logger = new LoggerConfiguration()
              .ReadFrom.Configuration(builder.Configuration).Enrich.FromLogContext().CreateLogger();


builder.Logging.AddSerilog(logger);
builder.Host.UseSerilog(logger);
//var config = new ConfigurationBuilder()

//               .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
//               .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")}.json", optional: true)
//               .Build();
////Configure Serilog from appsettings.json
//builder.Host.UseSerilog((context, configuration) =>
//    configuration.ReadFrom.Configuration(context.Configuration)
//                 .Enrich.FromLogContext()
//.WriteTo.Console(outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
//.WriteTo.File("logs/log.txt", rollingInterval: RollingInterval.Day, outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
//.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(new Uri(config.GetSection("ElasticConfigurationUri").Value))
//{
//    AutoRegisterTemplate = true,
//    AutoRegisterTemplateVersion = AutoRegisterTemplateVersion.ESv7,
//    IndexFormat = $"investment-{Assembly.GetExecutingAssembly().GetName().Name?.ToLower().Replace('.', '-')}-{config.GetSection("ASPNETCORE_ENVIRONMENT").Value.ToLower()}-{DateTime.UtcNow:yyyy-MM}",
//    // FailureCallback = e => Console.WriteLine($"Failed to write to Elasticsearch: {e.Message}"),
//    EmitEventFailure = EmitEventFailureHandling.WriteToSelfLog |
//  EmitEventFailureHandling.RaiseCallback |
//  EmitEventFailureHandling.ThrowException
// }
//  )
// );
SqlMapper.AddTypeHandler(new DateOnlyTypeHandler());
// Add services to the container.
builder.Services.AddHttpClient<IHttpHelper, HttpHelper>()
    .ConfigurePrimaryHttpMessageHandler(() =>
        new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
        });

// Add AutoMapper service
builder.Services.AddAutoMapper(typeof(AutoMapperProfile));


builder.Services.AddControllers();
// Register the custom logging service

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddHealthChecks();

var allowedOrigins = builder.Configuration.GetSection("ALLOWED_DOMAINS").Value;
var allowedList = allowedOrigins.Split(',');

//builder.Services.AddCors(options =>
//{
//    options.AddPolicy("CorsPolicy",
//        builder => builder
//        .AllowAnyOrigin()
//       // .WithOrigins(allowedList)
//        .AllowAnyHeader()
//        .AllowAnyMethod()
//        .AllowCredentials()
//        // .WithMethods("GET", "PUT", "DELETE", "POST")
//        );
//});

builder.Services.AddCurrentUser();

builder.Services.AddCors(cors => cors
                .AddDefaultPolicy(policy => policy
                .AllowAnyOrigin() // For demo purposes only. Use a specific origin instead.
                .AllowAnyHeader()
                .AllowAnyMethod()));




builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problemDetails = new ValidationProblemDetails(context.ModelState)
        {
            Instance = context.HttpContext.Request.Path,
            Status = (int)HttpStatusCode.BadRequest,
            Detail = "Please refer to the errors property for additional details"
        };

        return new BadRequestObjectResult(new AppResponse<object>(problemDetails.Errors))
        {

        };
    };

});


// Add the processing server as IHostedServiceF

builder.Services.AddSwaggerServices();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
builder.Services.AddPersistenceInfrastructure(builder.Configuration);
builder.Services.AddLogicServices(builder.Configuration);

////hangfire
//builder.Services.AddHangfire(configuration => configuration
//.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
//.UseSimpleAssemblyNameTypeSerializer()
//.UseRecommendedSerializerSettings().UseInMemoryStorage());

////hangfire — uses PostgreSQL for persistent job storage so the schedule and job
//// history survive application restarts and crashes (unlike in-memory storage).
//var hangfireConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
//    ?? throw new InvalidOperationException("DefaultConnection is required for Hangfire PostgreSQL storage.");

//builder.Services.AddHangfire(configuration => configuration
//    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
//    .UseSimpleAssemblyNameTypeSerializer()
//    .UseRecommendedSerializerSettings()
//    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnectionString)));

// ── Hangfire storage selection ────────────────────────────────────────────────
// "HangfireStorage": "postgresql" → persistent (recommended for production)
// "HangfireStorage": "memory"     → in-memory (default; safe for local dev)
// Set HangfireStorage = "postgresql" in your production environment config.
var hangfireStorage = builder.Configuration.GetValue<string>("HangfireStorage") ?? "memory";
var hangfireConnectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;

var usePostgres = hangfireStorage.Equals("postgresql", StringComparison.OrdinalIgnoreCase)
    && !string.IsNullOrEmpty(hangfireConnectionString);

if (usePostgres)
{
    try
    {
        builder.Services.AddHangfire(configuration => configuration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(options =>
                options.UseNpgsqlConnection(hangfireConnectionString)));

        Log.Information("Hangfire: using PostgreSQL persistent storage.");
    }
    catch (Exception ex)
    {
        // Database unreachable at startup (e.g. firewall, VPN).
        // Fall back to in-memory so the application can still start.
        Log.Warning(ex,
            "Hangfire: PostgreSQL storage unavailable — falling back to in-memory. " +
            "Jobs will NOT persist across restarts. Fix the DB connection for production.");

        builder.Services.AddHangfire(configuration => configuration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseInMemoryStorage());
    }
}
else
{
    builder.Services.AddHangfire(configuration => configuration
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UseInMemoryStorage());

    if (!usePostgres && hangfireStorage.Equals("postgresql", StringComparison.OrdinalIgnoreCase))
        Log.Warning("Hangfire: HangfireStorage=postgresql but DefaultConnection is empty — using in-memory.");
    else
        Log.Information("Hangfire: using in-memory storage (HangfireStorage={Storage}).", hangfireStorage);
}

builder.Services.AddHangfireServer();

//background Jobs DI
builder.Services.AddScoped<IMarkToMarketProcessor, MarkToMarketProcessor>();
builder.Services.AddScoped<IOciRecyclingService, OciRecyclingService>();
builder.Services.AddScoped<IAmortizationService, AmortizationService>();
builder.Services.AddScoped<IEodRepository, EodRepository>();
builder.Services.AddScoped<IInterestAccrualService, InterestAccrualService>();
builder.Services.AddScoped<IInterestAccrualRepository, InterestAccrualRepository>();
builder.Services.AddScoped<ICouponPaymentEodService, CouponPaymentEodService>();
builder.Services.AddScoped<ICouponPaymentService, CouponPaymentService>();
builder.Services.AddScoped<IMaturityProcessorService, MaturityProcessingService>();
builder.Services.AddScoped<IGenericRepository<CouponSchedule>, GenericRepository<CouponSchedule>>();
builder.Services.AddScoped<IGenericRepository<SecurityValuationEodEntry>, GenericRepository<SecurityValuationEodEntry>>();
builder.Services.AddScoped<ISettlementProcessor, SettlementProcessor>();
builder.Services.AddScoped<IInterestEngineService, InterestEngineService>();
builder.Services.AddScoped<IEirRecomputeService, EirRecomputeService>();

// NOTE: SSL and Build are called by the build-in services already.

var app = builder.Build();

// Configure the HTTP request pipeline.
int isSwaggerEnabled = builder.Configuration.GetValue<int>("PUBLISH_API_SWAGGER");
//var enableSwagger = Environment.GetEnvironmentVariable(EnvNames.EnableSwagger) ?? "1";
//if (isSwaggerEnabled == 1)
//{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.DefaultModelsExpandDepth(1);
        options.DocExpansion(DocExpansion.None);
        options.EnableTryItOutByDefault();
    });
//}



app.UseMiddleware<ErrorHandlerMiddleware>();
//app.UseCors("CorsPolicy");
app.UseCors(x => x
             .AllowAnyMethod()
             .AllowAnyHeader()
             .SetIsOriginAllowed(origin => true) // allow any origin
             .AllowCredentials());

//  app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();

app.MapControllers();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthCheckResponse.WriteHealthCheckResponse
}).RequireAuthorization();

app.MapHealthChecks("/health/ready", new HealthCheckOptions()
{
    Predicate = (check) => check.Tags.Contains("readiness"),
    ResponseWriter = HealthCheckResponse.WriteHealthCheckResponse
}).RequireAuthorization();

app.UseStaticFiles(); // Serves wwwroot

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(downloadPath),
    RequestPath = "/downloads"
});

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var loggerFactory = services.GetRequiredService<ILoggerFactory>();

    try
    {
        Log.Information("Connecting to Db");
        if (scope.ServiceProvider.GetRequiredService<SecurityDbContext>().Database.CanConnect())
        {
            Log.Information("Starting Db Migration");

            var autoMigrate = builder.Configuration.GetValue<string>("AutoMigrate") ?? "true";
            if (autoMigrate == "true")
            {
                scope.ServiceProvider.GetRequiredService<SecurityDbContext>().Database.Migrate();
                Log.Information("Db Migration Completed");
            }

        }
        else
        {
            Log.Error("Could not connect to Database");
        }

        Log.Information("Application Starting");
    }
    catch (Exception ex)
    {
        Log.Error(ex, "An error occurred seeding the DB");
    }
    finally
    {
        Log.CloseAndFlush();
    }
}

app.UseMiddleware<ClientInfoMiddleware>();

using (var scope = app.Services.CreateScope())
{
    var recurringJobs = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

    // Read cron from config — default: 17:00 (5 PM) every weekday.
    // Override in appsettings.json → CronExpressions:EodSettlementCron.
    // Examples: "0 17 * * 1-5" = 5 PM Mon-Fri | "0 * * * *" = every hour.
    var settlementCron = builder.Configuration.GetValue<string>("CronExpressions:EodSettlementCron")
        ?? "0 17 * * 1-5";

    recurringJobs.AddOrUpdate<ISettlementProcessor>(
        "EOD-Settlement-Job",
        x => x.ProcessAsync(null),
        settlementCron

    //recurringJobs.AddOrUpdate<ISettlementProcessor>(
    //    "EOD-Settlement-Job",
    //    x => x.ProcessAsync(null),
    //    Cron.Hourly // runs every 2 hours, every day
    );
}

app.UseHangfireDashboard("/hangfire");

app.Run();