using Microsoft.AspNetCore.Http.HttpResults;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Api.Exceptions;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Exceptions;
using System.ComponentModel.DataAnnotations;
using System.Net;

namespace RetailCore_Securities_Management.Api.Middlewares
{
    public class ErrorHandlerMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ErrorHandlerMiddleware> _logger;

        public ErrorHandlerMiddleware(
            RequestDelegate next
            , ILogger<ErrorHandlerMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception error)
            {
                var response = context.Response;
                response.ContentType = "application/json";
                var responseModel = new AppResponse<object>(error.Message ?? "An error occurred");
                switch (error)
                {
                    case ModelException e:

                        responseModel.Succeeded = false;
                        responseModel.Errors = e.Error;
                        response.StatusCode = (int)HttpStatusCode.BadRequest;
                        _logger.LogError(error, error.Message ?? error.InnerException?.Message ?? "Invalid Request", "Invalid Request");
                        break;
                    //case InvalidOperationException e:
                    //    responseModel.Succeeded = false;
                    //    responseModel.Data = e.Data;                        
                    //    break;

                    case ArgumentNullException e:
                        responseModel.Succeeded = false;
                        responseModel.Data = e.Data;
                        
                        break;
                  

                    case ValidationException e:

                        responseModel.Succeeded = false;
                        responseModel.Data = e.Data;

                        response.StatusCode = (int)HttpStatusCode.BadRequest;
                        _logger.LogError(error, error.Message ?? error.InnerException?.Message ?? "Invalid Request", "Invalid Request");
                        break;
                    case KeyNotFoundException:
                        // not found error
                        responseModel.Succeeded = false;
                        break;
                    case UnauthorizedAccessException:
                        _logger.LogError(error, error.Message ?? error.InnerException?.Message ?? "Unauthorized", "Unauthorised");
                        response.StatusCode = (int)HttpStatusCode.Unauthorized;
                        break;

                    case PermissionException:
                        response.StatusCode = (int)HttpStatusCode.BadRequest;

                        break;
                    default:
                        // unhandled error
                        response.StatusCode = (int)HttpStatusCode.InternalServerError;
                        _logger.LogError(error, error.Message ?? error.InnerException?.Message ?? "An internal error occurred");

                        break;
                }
                var result = JsonConvert.SerializeObject(responseModel);
                await response.WriteAsync(result);
            }
        }
    }
}