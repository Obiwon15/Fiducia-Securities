using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi.Models;
using RetailCore_Securities_Management.Api.Middlewares;
using Serilog.Sinks.Elasticsearch;
using Serilog;
using System.Reflection;
using System.Security.Claims;
using RetailCore_Securities_Management.Domain.Models;
using Microsoft.Extensions.Configuration;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using Securities_Amortization.Services;


namespace RetailCore_Securities_Management.Api
{
    public static class ServiceExtension
    {
        public static void AddSwaggerServices(this IServiceCollection services)
        {
            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen();


            services.AddSwaggerGen
                (g =>
                {
                    g.SwaggerDoc("v1", new OpenApiInfo
                    {
                        Version = "v1",
                        Title = "Retailcore Investment Management API",
                        Description = "Documentation for  Investment Management API",
                        Contact = new OpenApiContact
                        {
                            Name = "AppQuest",
                            Email = "info@appquest.com.ng",
                            Url = new Uri("http://appquest.com.ng"),
                        },

                    });
                    g.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                    {
                        Name = "Authorization",
                        In = ParameterLocation.Header,
                        Type = SecuritySchemeType.Http,
                        Scheme = "Bearer",
                        BearerFormat = "JWT",
                        Description = "Input your Bearer token in this format - Bearer {your token here} to access this API",

                    });
                    g.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    {
                        new OpenApiSecurityScheme
                        {
                            Reference = new OpenApiReference
                            {
                                Type = ReferenceType.SecurityScheme,
                                Id = "Bearer",
                            },
                            Scheme = "Bearer",
                            Name = "Bearer",
                            In = ParameterLocation.Header,
                        }, new List<string>()
                    },
                });


                });

            services.AddApiVersioning();
        }


        public static void AddCurrentUser(this IServiceCollection services)
        {
            services.AddAuthentication(MyAuthenticationOptions.DefaultScheme)
                                        .AddScheme<MyAuthenticationOptions, MyAuthenticationHandler>
                                        (MyAuthenticationOptions.DefaultScheme,
                                                                              options =>
                                                                              {

                                                                              });

            services.AddHttpContextAccessor();
            services.AddScoped<AppUser>((serviceProvider) =>
            {
                var httpContext = serviceProvider.GetRequiredService<IHttpContextAccessor>();
                return new AppUser(httpContext?.HttpContext?.User as ClaimsPrincipal);
            });

            services.AddAuthorization();
            services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionAuthorizationPolicyProvider>();

        }

        public static void AddElasticsearch(this IServiceCollection services)
        {
            var configuration = new ConfigurationBuilder()

               .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
               .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")}.json", optional: true)
               .Build();
            //var environment = Environment.GetEnvironmentVariable(EnvNames.ASPNETCORE_ENVIRONMENT);
            var environment = configuration.GetSection("ASPNETCORE_ENVIRONMENT").Value;
            Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("@version", "1") // Add version field to all logs
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithThreadId()
            .WriteTo.Debug()
            .WriteTo.Console()
            .WriteTo.Elasticsearch(new ElasticsearchSinkOptions(new Uri(Environment.GetEnvironmentVariable("ElasticConfigurationUri")!))
            {
                AutoRegisterTemplate = true,
                NumberOfReplicas = 1,
                NumberOfShards = 2,
                AutoRegisterTemplateVersion = AutoRegisterTemplateVersion.ESv7,
                IndexFormat = $"investmentapi- {environment}-{Assembly.GetExecutingAssembly().GetName().Name?.ToLower().Replace('.', '-')}-logs-{DateTime.UtcNow:yyyy-MM}",
                // ModifyConnectionSettings = x => x.BasicAuthentication("bulkjour", "bulkjour"), // Optional for secured clusters
                // FailureCallback = e => Console.WriteLine($"Failed to write to Elasticsearch: {e.Message}"),
                EmitEventFailure = EmitEventFailureHandling.WriteToSelfLog |
                               EmitEventFailureHandling.RaiseCallback |
                               EmitEventFailureHandling.ThrowException
            })
            .Enrich.WithProperty("Enviroment", environment)
            .ReadFrom.Configuration(configuration)
            .CreateLogger();

        }
    }
}

