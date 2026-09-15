using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodInfrastructure;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryRequestServices;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm;
using RetailCore_Securities_Management.Service.Features.NotificationFeature;
using RetailCore_Securities_Management.Service.Features.PermissionFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.UserFeature;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service
{
    public static class ServiceExtension
    {
        public static void AddLogicServices(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddTransient<IHttpHelper, HttpHelper>();
            services.AddSingleton<IClientInfoService, ClientInfoService>();
            services.AddTransient<IPermissionService, PermissionService>();
            services.AddTransient<IUserService, UserServices>();

            services.AddTransient<IProductActivityLog, ProductActivityLogService>();
            services.AddTransient<IProductService, ProductService>();
            services.AddTransient<IProductRequestService, ProductRequestService>();

            services.AddTransient<INotifierService, NotifierService>();


            services.AddTransient<IPortfolioActivityLogService, PortfolioActivityLogService>();
            services.AddTransient<IPortfolioCategoryService, PortfolioCategoryService>();
            services.AddTransient<IPortfolioCategoryRequestService, PortfolioCategoryRequestService>();

            services.AddTransient<ICustomerTradeGLMappingService, CustomerTradeGLMappingService>();
            services.AddTransient<ICustomerTradeGLMappingRequestService, CustomerTradeGLMappingRequestService>();
            services.AddTransient<ICustomerTradeService, CustomerTradeService>();
            services.AddTransient<ICustomerPortfolioRequestService, CustomerPortfolioRequestService>();
            services.AddTransient<ICustomerPortfolioService, CustomerPortfolioService>();
            services.AddTransient<ISubPortfolioService, SubPortfolioService>();
            services.AddTransient<ISubPortfolioRequestService, SubPortfolioRequestService>();

            services.AddTransient<IJournalPostService,JournalPostingService>();
            services.AddTransient<IServiceKey, ServiceKeyService>();

            services.AddTransient<ISecurityActivityLogService, SecurityActivityLogService>();
            services.AddTransient<ISecurityBookingService, SecurityBookingService>();
            // Registered alongside the service it feeds: SecurityBookingRequestService takes
            // its collaborators as this single object rather than twenty parameters.
            services.AddTransient<SecurityBookingRequestServiceDependencies>();
            services.AddTransient<ISecurityBookingRequestService, SecurityBookingRequestService>();
            services.AddTransient<IBondCalculationService, BondCalculationService>();
            services.AddTransient<IAccountEntry, AccountEntry>();
            services.AddTransient<IDiscountAccountEntry, DiscountAccountEntry>();


            services.AddTransient<IGenerateCouponService, GenerateCouponService>();
            services.AddTransient<ICorpRedemptionService, CorpRedemptionService>();
            services.AddTransient<ICorporateCouponService, CorporateCouponService>();

            services.AddTransient<ICustomerCouponservice, CustomerCouponservice>();
            services.AddTransient<IDiscountCalculatorService, DiscountCalculatorService>();
            services.AddTransient<IMarkToMarketService, MarkToMarketService>();
            services.AddTransient<IBulkUploadMtmService, BulkUploadMtmService>();
            services.AddTransient<IFiscalPeriod, FiscalPeriod>();
            services.AddTransient<ILoginService, LoginService>();
            services.AddTransient<IEodAuditLogService, EodAuditLogService>();
            services.AddTransient<IAuditLog, AuditLogService>();
            services.AddTransient<IEocLogService, EocLogService>();
            services.AddTransient<IEodDependencyChecker, EodDependencyChecker>();

            




        }
    }
}
