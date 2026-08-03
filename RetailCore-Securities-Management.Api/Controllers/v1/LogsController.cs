using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class LogsController : BaseApiController
    {
        [HttpGet]
        public async Task<IActionResult> GET(string name)
        {
          
                string path = Path.Combine(Directory.GetCurrentDirectory(), "logs", $"{name}");
                // byte[] data = System.IO.File.ReadAllBytes(path); //Exception thrown here

                Stream stream = System.IO.File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                byte[] data = ReadFully(stream);

                return File(data, "application/json",name);
            
           // return BadRequest("You are not authorized");
        }
        private static byte[] ReadFully(Stream input)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                input.CopyTo(ms);
                return ms.ToArray();
            }
        }

        [HttpGet("list")]
        public async Task<IActionResult> List()
        { 
           // if (CurrentUser.Is_Super.ToLower() == "true")
           // {
                string path = Path.Combine(Directory.GetCurrentDirectory(), "logs");
                var files = Directory.GetFiles(path);
                return Ok(files);
           // }
           // return BadRequest("You are not authorized");
        }
    }
}
