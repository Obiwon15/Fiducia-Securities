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
            var baseUrl = "https://dev-peerless-seabaas-centraljournalposting.sterling.ng";
            //var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

            var url = $"{baseUrl}/postjournal/investment";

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
