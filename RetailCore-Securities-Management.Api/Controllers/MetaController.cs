using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace RetailCore_Securities_Management.Api.Controllers
{
    public class MetaController : ControllerBase
    {
        private readonly ILogger<MetaController> _logger;

        public MetaController(ILogger<MetaController> logger)
        {
            _logger = logger;

        }
        [HttpGet("/info")]
        public ActionResult<string> Info()
        {
            var assembly = typeof(Program).Assembly;

            var lastUpdate = System.IO.File.GetLastWriteTime(assembly.Location);
            var version = FileVersionInfo.GetVersionInfo(assembly.Location).ProductVersion;
            _logger.LogWarning($"Version: {version}, Last Updated: {lastUpdate}");
            return Ok($"Version: {version}, Last Updated: {lastUpdate}");
        }
       





    }
}
