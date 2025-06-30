using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class LoginModel
    {
        [JsonPropertyName("email")]
        public string email { get; set; }
        public string password { get; set; }
        public string token { get; set; }
    }

    public class LoginModel2
    {
        [JsonPropertyName("email")]
        public string email { get; set; }
        [JsonPropertyName("password")]
        public string password { get; set; }
    }
}
