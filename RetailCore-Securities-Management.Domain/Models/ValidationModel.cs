using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class ValidationModel
    {
        public List<ValidationResult> Errors { get; set; }
    }
}
