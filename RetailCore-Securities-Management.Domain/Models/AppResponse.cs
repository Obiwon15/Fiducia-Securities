using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class AppResponse<T>
    {
        public AppResponse()
        {
        }
        public AppResponse(T data, string message = null, string auditValues = "")
        {
            Succeeded = true;
            Message = message;
            Data = data;
            AuditValues = auditValues;
        }
        public AppResponse(string message)
        {
            Succeeded = false;
            Message = message;          
        }
        public bool Succeeded { get; set; }
        public string Message { get; set; }
        public ValidationModel Errors { get; set; }
        public T Data { get; set; }
        [JsonIgnore]
        public string AuditValues { get; set; }
    }
}
