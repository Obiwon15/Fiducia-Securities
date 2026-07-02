using Microsoft.Extensions.Configuration;

namespace RetailCore_Securities_Management.Domain.Common
{
    public class EnvNames
    {
        /// <summary>
        /// Reads from environment variable first (QA/prod).
        /// Falls back to IConfiguration (appsettings.json) for local dev.
        /// </summary>
        public static string Get(string key, IConfiguration configuration = null, string fallback = null)
            => Environment.GetEnvironmentVariable(key)
               ?? configuration?[key]
               ?? fallback;

        public const string CustomerUrl = "CUSTOMER_MGMT_API_URL";
        public const string AccountBalanceUrl = "AccountBalanceUrl";
        public const string journalPostingUrl = "CAMS_POST_JOURNAL_API_URL";
        public const string AuditLogUrl = "AUDIT_LOGGER_API_URL";
        public const string EodUser = "EodUser";
        public const string ServiceKey = "Service_Key";
        public const string EodPassword = "SystemUserPassword";
        public const string AuthUrl = "AUTH_SERVICE_API_URL";
        public const string CurrencyUrl = "CURRENCY_API_URL";
        public const string TaxandCharges = "CHARGE_ENGINE_API_URL";
        public const string NotificationUrl = "NOTIFICATION_SVC_API_URL";
        public const string AccountLookup = "CAMS_ACCOUNT_ENQUIRIES_API_URL";
        public const string TreasuryTrade = "TREASURY_TRADE_API_URL";


        public const string AutoMigrate = "AutoMigrate";

        public const string EnableSwagger = "PUBLISH_API_SWAGGER";
        public const string EocUrl = "EOC_ACTIVITY_LOG_URL";
        public const string OpenBulkInternalAccountsUrl = "CAMS_ACCOUNT_OPENING_API_URL";
        public const string AccountsGLUrl = "CHART_OF_ACCOUNTING_API_URL";

        public const string Journal_Post_Api_Id = "Journal_Post_App_Id";
        public const string Journal_Post_Api_Key = "Journal_Post_Api_Key";

        public const string EndOfCycleApiUrl = "ENDOFCYCLE_API_URL";

        public const string EocPubTopic = "EOC-ACTIVITY-LOG";
        public const string KAFKA_URL = "KAFKA_URL";

        public const string Allowed_Domains = "ALLOWED_DOMAINS";
        public const string Fiscal_Period_Url = "Fiscal_Period_Url";
        public const string SecurityAssetGl = "SecurityAssetGl";
        public const string InterestIncomeGl = "InterestIncomeGl";
        
        public const string FiscalPeriodUrl = "FiscalPeriodUrl";

    }

}
