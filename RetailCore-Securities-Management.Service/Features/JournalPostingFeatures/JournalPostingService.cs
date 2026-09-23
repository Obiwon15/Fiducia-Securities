using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures
{
    public class JournalPostingService : IJournalPostService
    {
        private readonly IHttpHelper _client;
        private readonly ILogger<JournalPostingService> _logger;
        //  private readonly IServiceKey _serviceKey;
        public JournalPostingService(IHttpHelper client, ILogger<JournalPostingService> logger)
        {
            _client = client;
            _logger = logger;
        }
        // A transient DB failure at the central journal service is safe to re-post: the failed transaction
        // is rolled back and the model (same requestId) is unchanged, so no double-post. Under EOD
        // concurrency many journals hit the same GL rows (e.g. the shared FairValue/OCI-Reserve or
        // interest-income accounts), so Postgres kills deadlock victims ("40P01") — retrying the victim is
        // the standard remedy. Business/validation failures are NOT transient and throw immediately.
        private const int MaxJournalPostAttempts = 3;

        public async Task<JournalPostResponse> PostJournal(JournalPostModel model, AppUser user, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            var requestPayload = JsonConvert.SerializeObject(model);
            _logger.LogInformation($" JournalPost Request: {requestPayload}");

            for (int attempt = 1; ; attempt++)
            {
                var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, token, "", true);
                _logger.LogInformation($" JournalPost Response: {JsonConvert.SerializeObject(result)}");

                if (result.status && result.data != null && result.data.IsSuccess)
                    return result.data;

                // Retry only TRANSIENT DB failures (deadlock 40P01, serialization 40001, timeouts).
                var errorText = $"{result.message} {result.data?.ErrorMessage}";
                var isTransient =
                    errorText.Contains("deadlock", StringComparison.OrdinalIgnoreCase) ||
                    errorText.Contains("40P01", StringComparison.OrdinalIgnoreCase) ||
                    errorText.Contains("40001", StringComparison.OrdinalIgnoreCase) ||
                    errorText.Contains("timeout", StringComparison.OrdinalIgnoreCase);

                if (isTransient && attempt < MaxJournalPostAttempts)
                {
                    var backoff = TimeSpan.FromMilliseconds(200 * attempt + Random.Shared.Next(0, 300));
                    _logger.LogWarning(
                        "Journal post transient failure (attempt {Attempt}/{Max}) — retrying in {Backoff}ms. " +
                        "requestId={RequestId}, reason={Reason}",
                        attempt, MaxJournalPostAttempts, backoff.TotalMilliseconds, model.requestId, errorText.Trim());
                    await Task.Delay(backoff);
                    continue;
                }

                // Permanent failure, or retries exhausted — preserve the original error behavior, but carry
                // the serialized request/response on the exception (Exception.Data) so a caller that never
                // gets a JournalPostResponse back (e.g. SettlementProcessor's catch block) can still persist
                // what was actually sent/received instead of losing it on the failure path.
                var exception = !result.status
                    ? new ValidationException(result.message)
                    : new ValidationException($"{result.data.ErrorMessage} {string.Join(",", result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}");
                exception.Data["JournalRequestPayload"] = requestPayload;
                exception.Data["JournalResponsePayload"] = JsonConvert.SerializeObject(result);
                throw exception;
            }
        }
    }
}


/*
 using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures
{
    public class JournalPostingService: IJournalPostService
    {
        private readonly IHttpHelper _client;
        private readonly ILogger<JournalPostingService> _logger;
        //  private readonly IServiceKey _serviceKey;
        public JournalPostingService(IHttpHelper client, ILogger<JournalPostingService> logger)
        {
            _client = client;
            _logger = logger;
        }
        public async Task<JournalPostResponse> PostJournal(JournalPostModel model, AppUser user, string token)
        {

            // model.JournalDefaults(user,user);
            //var baseUrl = "https://dev-peerless-seabaas-centraljournalposting.sterling.ng";
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);

            var url = $"{baseUrl}/postjournal";

            _logger.LogInformation($" JournalPost Request: {JsonConvert.SerializeObject(model)}");


            //#if DEBUG

            //            return new JournalPostResponse() { hasError = false, IsSuccess = true };
            //#endif


            //     var getservicekey = await _serviceKey.GetSavedKey(token, user, "Journal posting");

            var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, token, "", true);
            _logger.LogInformation($" JournalPost Response: {JsonConvert.SerializeObject(result)}");
            if (!result.status)
                throw new ValidationException(result.message);

            if (!result.data.IsSuccess)
                throw new ValidationException($"{result.data.ErrorMessage} {string.Join(",", result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}");


            return result.data;
        }
    }
}
*/