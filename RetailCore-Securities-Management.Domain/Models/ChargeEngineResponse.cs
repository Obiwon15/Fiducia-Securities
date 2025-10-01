using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
        public class ChargeEngineResponse
        {
            public string status { get; set; }
            public string message { get; set; }
            public Data data { get; set; }
        }

        public class Data
        {
            public string created_by_id { get; set; }
            public string created_by { get; set; }
            public string last_modified_by_id { get; set; }
            public string last_modified_by { get; set; }
            public object deleted_at { get; set; }
            public string tenant_id { get; set; }
            public string branch { get; set; }
            public string charge_id { get; set; }
            public string name { get; set; }
            public string code { get; set; }
            public object justification { get; set; }
            public string currency_id { get; set; }
            public string currency { get; set; }
            public string recently_updated_column { get; set; }
            public string description { get; set; }
            public string state { get; set; }
            public bool hasPendingRequest { get; set; }
            public string approver { get; set; }
            public string approver_id { get; set; }
            public string approver_branch { get; set; }
            public bool effective_date_isConfigured { get; set; }
            public object scheduled_date { get; set; }
            public DateTime created_at { get; set; }
            public DateTime updated_at { get; set; }
            public string request_id { get; set; }
            public Charge_Value[] charge_value { get; set; }
            public Charge_Impacted_Ledgers[] charge_impacted_ledgers { get; set; }
            public object[] charge_applicable_tax { get; set; }
        }

        public class Charge_Value
        {
            public object created_by_id { get; set; }
            public object created_by { get; set; }
            public string last_modified_by_id { get; set; }
            public string last_modified_by { get; set; }
            public object deleted_at { get; set; }
            public object tenant_id { get; set; }
            public object branch { get; set; }
            public string charge_value_id { get; set; }
            public string charge_type { get; set; }
            public string charge_amount { get; set; }
            public bool charge_interval { get; set; }
            public string charge_interval_value { get; set; }
            public string charge_amount_type { get; set; }
            public object compare_charge_parameter { get; set; }
            public object minimum_transaction_value { get; set; }
            public object maximum_transaction_value { get; set; }
            public object compare_charge_percentage_value { get; set; }
            public object compare_charge_currency_value { get; set; }
            public DateTime created_at { get; set; }
            public DateTime updated_at { get; set; }
            public string charge_id { get; set; }
        }

        public class Charge_Impacted_Ledgers
        {
            public string created_by_id { get; set; }
            public string created_by { get; set; }
            public string last_modified_by_id { get; set; }
            public string last_modified_by { get; set; }
            public object deleted_at { get; set; }
            public object tenant_id { get; set; }
            public object branch { get; set; }
            public string charge_impacted_ledger_id { get; set; }
            public string gl_class { get; set; }
            public string ledger_id { get; set; }
            public string ledger_name { get; set; }
            public string ledger_code { get; set; }
            public string balance_impact { get; set; }
            public string allocation { get; set; }
            public DateTime created_at { get; set; }
            public DateTime updated_at { get; set; }
            public string charge_id { get; set; }
        }
}
