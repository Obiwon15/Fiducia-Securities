using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using System.Security.Claims;

namespace RetailCore_Securities_Management.Api.Controllers
{
    [ApiController]
    [Route("v{version:apiVersion}/[controller]")]
    public class BaseApiController : ControllerBase
    {

        public AppUser CurrentUser
        {
            get
            {
                return new AppUser(User as ClaimsPrincipal);
            }
        }

        protected string GetBearerToken()
        {
            var token = HttpContext.Request.Headers["Authorization"].ToString();
            if (string.IsNullOrWhiteSpace(token))
                throw new UnauthorizedAccessException("No token was passed!");
            return token.ToString().Trim();
        }

        protected string GetOrigin()
        {
            var origin = Request.HttpContext.Request.Host.Value;
            var result = $"{Request.HttpContext.Request.Scheme}://{origin}";
            return result;
        }
    }
}
