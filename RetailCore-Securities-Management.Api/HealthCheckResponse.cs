using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Text.Json;

namespace RetailCore_Securities_Management.Api
{
    public class HealthCheckResponse
    {
        public HealthCheckResponse() { }

        public static async Task WriteHealthCheckResponse(HttpContext context, HealthReport report)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("HealthCheckEndpoint");

            LogHealthCheckReport(logger, report);

            var result = report.Status == HealthStatus.Healthy ? 200 : 503;
            var statusMessage = string.Empty;
            if (report.Entries.Count > 0)
            {
                statusMessage = report.Status == HealthStatus.Healthy ? "Service is ready to accept traffic" : "Service is not ready to accept traffic";
            }
            else
            {
                statusMessage = report.Status == HealthStatus.Healthy ? "Service is live" : "Service is not live, orchestration system should be restarted";
            }
            context.Response.ContentType = "application/json";

            var response = new
            {
                status = result,
                message = statusMessage,
                totalDuration = report.TotalDuration.ToString(),
                entries = report.Entries.Select(e => new
                {
                    key = e.Key,
                    data = e.Value.Data,
                    duration = e.Value.Duration.ToString(),
                    status = e.Value.Status == HealthStatus.Healthy ? 200 : 503,
                    message = e.Value.Status == HealthStatus.Healthy ? "Service is ready" : "Service is not ready to a, orchestration system should be restarted",
                    tags = e.Value.Tags
                })
            };

            context.Response.StatusCode = result;
            await context.Response.WriteAsync(JsonSerializer.Serialize(response));
        }

        public static void LogHealthCheckReport(ILogger logger, HealthReport report)
        {
            if (report.Entries.Count > 0)
            {
                foreach (var entry in report.Entries)
                {
                    var logLevel = entry.Value.Status switch
                    {
                        HealthStatus.Healthy => LogLevel.Information,
                        HealthStatus.Degraded => LogLevel.Warning,
                        HealthStatus.Unhealthy => LogLevel.Error,
                        _ => LogLevel.Error // Default to Information level for unknown status
                    };

                    var message = $"Health check '{entry.Key}' returned status: {entry.Value.Status}.";
                    logger.Log(logLevel, message);
                }
            }
            else
            {
                var logLevel = report.Status switch
                {
                    HealthStatus.Healthy => LogLevel.Information,
                    HealthStatus.Degraded => LogLevel.Warning,
                    HealthStatus.Unhealthy => LogLevel.Error,
                    _ => LogLevel.Error // Default to Information level for unknown status
                };
                var message = $"Health check for liveness returned status: {report.Status}.";
                logger.Log(logLevel, message);
            }

        }

    }
}
