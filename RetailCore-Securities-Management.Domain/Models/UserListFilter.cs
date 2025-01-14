using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class UserListFilter
    {
        public string Search { get; set; }
        public string state { get; set; } = "ACTIVE";
        public string permission { get; set; }
    }
}
