using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Util
{
    public interface IHttpHelper
    {
        Task<(bool status, string message, T? data)> PostData<T>(object model, string url, string token);
        Task<T?> GetData<T>(string url, string token, string? methodName);

        Task<T?> GetDatawithkey<T>(string url, string token, string apikey);
        Task<(bool status, string message, T data)> PostDatawithkey<T>(object model, string url, string token, string apikey, bool journalPost);
    }
}
