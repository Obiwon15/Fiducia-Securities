using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Api.Middlewares
{
    public class ClientInfoMiddleware
    {
        private readonly RequestDelegate _next;

        public ClientInfoMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, IClientInfoService clientInfoService)
        {
            var ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
            var userAgent = context.Request.Headers["User-Agent"].ToString();

            ((ClientInfoService)clientInfoService).Update(ipAddress, userAgent);

            await _next(context);
        }
    }
}
