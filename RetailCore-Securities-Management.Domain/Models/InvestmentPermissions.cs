using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class InvestmentPermissions
    {
        public const string CREATE_INVESTMENT_PRODUCT = "CREATE_INVESTMENT_PRODUCT";
        public const string VIEW_ALL_INVESTMENT_PRODUCT_RECORDS = "VIEW_ALL_INVESTMENT_PRODUCT_RECORDS";
        public const string VIEW_ALL_INVESTMENT_PRODUCT_REQUESTS = "VIEW_ALL_INVESTMENT_PRODUCT_REQUESTS";
        public const string AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS = "AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS";

        public const string VIEW_ALL_INVESTMENT_RECORDS = "VIEW_ALL_INVESTMENT_RECORDS";
        public const string VIEW_ALL_INVESTMENT_REQUESTS = "VIEW_ALL_INVESTMENT_REQUESTS";
        public const string BOOK_INVESTMENT = "BOOK_INVESTMENT";
        public const string LIQUIDATE_INVESTMENT = "LIQUIDATE_INVESTMENT";
        public const string AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS = "AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS";
        public const string FAKE = "FAKE";


        public const string AUTHORIZE_INVESTMENT = "AUTHORIZE_INVESTMENT";
        public const string VIEW_BOOKED_INVESTMENTS = "VIEW_BOOKED_INVESTMENTS";

        public const string AUTHORIZE_SECURITIES = "AUTHORIZE_SECURITIES";
        public const string VIEW_BOOKED_SECURITIES = "VIEW_BOOKED_SECURITIES";
        public const string BOOK_SECURITIES = "BOOK_SECURITIES";

        #region Customer360Permissions
        public const string VIEW_ALL_CORPORATE_CUSTOMER_RECORDS = "VIEW_ALL_CORPORATE_CUSTOMER_RECORDS";
        public const string VIEW_ALL_INDIVIDUAL_CUSTOMER_RECORDS = "VIEW_ALL_INDIVIDUAL_CUSTOMER_RECORDS";
        #endregion

        #region Placement and Takings
        public const string AUTHORIZE_FX_TAKINGS_TRANSACTION = "AUTHORIZE_FX_TAKINGS_TRANSACTION";
        public const string AUTHORIZE_NAIRA_TAKINGS_TRANSACTION = "AUTHORIZE_NAIRA_TAKINGS_TRANSACTION";
        #endregion


        #region Securities Permissions
        public const string CREATE_SECURITIES = "CREATE_SECURITIES";
        public const string APPROVE_SECURITIES = "APPROVE_SECURITIES";
        public const string VIEW_ALL_SECURITIES = "VIEW_ALL_SECURITIES";
        public const string VIEW_ALL_SECURITIES_REQUEST = "VIEW_ALL_SECURITIES_REQUEST";
        public const string MODIFY_SECURITIES = "MODIFY_SECURITIES";



        public const string CREATE_PORTFOLIO_MAPPING = "CREATE_PORTFOLIO_MAPPING";
        public const string APPROVE_PORTFOLIO_MAPPING = "APPROVE_PORTFOLIO_MAPPING";
        public const string AUTHORISE_BANK_COUPON = "AUTHORISE_BANK_COUPON";
        public const string INITIATE_CUSTOMER_COUPON = "INITIATE_CUSTOMER_COUPON";
        public const string APPROVE_CUSTOMER_COUPON = "APPROVE_CUSTOMER_COUPON";


        public const string CREATE_PURCHASE_AND_SALE_SECURITIES = "CREATE_PURCHASE_AND_SALE_SECURITIES";
        public const string APPROVE_PURCHASE_AND_SALE_SECURITIES = "APPROVE_PURCHASE_AND_SALE_SECURITIES";
        public const string CREATE_PLEDGE_INSTRUMENT = "CREATE_PLEDGE_INSTRUMENT";
        public const string APPROVE_PLEDGE_INSTRUMENT = "APPROVE_PLEDGE_INSTRUMENT";


        public const string CREATE_CUSTOMER_PORTFOLIO = "CREATE_CUSTOMER_PORTFOLIO";
        public const string APPROVE_CUSTOMER_PORTFOLIO = "APPROVE_CUSTOMER_PORTFOLIO";

        public const string CREATE_CUSTOMER_TRADE_GL_MAPPING = "CREATE_CUSTOMER_TRADE_GL_MAPPING";
        public const string APPROVE_CUSTOMER_TRADE_GL_MAPPING = "APPROVE_CUSTOMER_TRADE_GL_MAPPING";


        #endregion

        public static List<string> GetPermissions()
        {
            var result = new List<string>();
            result.Add(CREATE_INVESTMENT_PRODUCT);
            result.Add(VIEW_ALL_INVESTMENT_PRODUCT_RECORDS);
            result.Add(VIEW_ALL_INVESTMENT_PRODUCT_REQUESTS);
            result.Add(AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS);
            result.Add(VIEW_ALL_INVESTMENT_PRODUCT_RECORDS);
            result.Add(VIEW_ALL_INVESTMENT_REQUESTS);
            result.Add(BOOK_INVESTMENT);
            result.Add(LIQUIDATE_INVESTMENT);
            result.Add(AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS);
            result.Add(VIEW_ALL_CORPORATE_CUSTOMER_RECORDS);
            result.Add(VIEW_ALL_INDIVIDUAL_CUSTOMER_RECORDS);

            result.Add(AUTHORIZE_FX_TAKINGS_TRANSACTION);
            result.Add(AUTHORIZE_NAIRA_TAKINGS_TRANSACTION);

            result.Add(AUTHORIZE_INVESTMENT);
            result.Add(VIEW_BOOKED_INVESTMENTS);

            result.Add(AUTHORIZE_SECURITIES);
            result.Add(VIEW_BOOKED_SECURITIES);
            result.Add(BOOK_SECURITIES);


            result.Add(CREATE_SECURITIES);
            result.Add(APPROVE_SECURITIES);
            result.Add(VIEW_ALL_SECURITIES);
            result.Add(VIEW_ALL_SECURITIES_REQUEST);
            result.Add(MODIFY_SECURITIES);

            result.Add(CREATE_PORTFOLIO_MAPPING);
            result.Add(APPROVE_PORTFOLIO_MAPPING);

            result.Add(AUTHORISE_BANK_COUPON);
            result.Add(INITIATE_CUSTOMER_COUPON);
            result.Add(APPROVE_CUSTOMER_COUPON);

            result.Add(CREATE_PURCHASE_AND_SALE_SECURITIES);
            result.Add(APPROVE_PURCHASE_AND_SALE_SECURITIES);
            result.Add(CREATE_PLEDGE_INSTRUMENT);
            result.Add(APPROVE_PLEDGE_INSTRUMENT);
          

            result.Add(CREATE_CUSTOMER_PORTFOLIO);
            result.Add(APPROVE_CUSTOMER_PORTFOLIO);

            result.Add(CREATE_CUSTOMER_TRADE_GL_MAPPING);
            result.Add(APPROVE_CUSTOMER_TRADE_GL_MAPPING);



            return result;
        }
    }
}
