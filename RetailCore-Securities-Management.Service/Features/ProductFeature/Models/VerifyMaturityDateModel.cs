using System;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature.Models
{
    public class VerifyMaturityDateModel
    {
        public DateOnly MaturityDate { get; set; }
        public string ProductName { get; set; }
    }
} 