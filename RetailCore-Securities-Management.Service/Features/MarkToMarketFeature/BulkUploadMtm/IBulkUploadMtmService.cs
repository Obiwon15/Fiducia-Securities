using Microsoft.AspNetCore.Http;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm
{
    public interface IBulkUploadMtmService
    {
        List<BulkMtmImportModel> GetBulkUploadTemplateData();

        byte[] GenerateBulkUploadTemplateExcel();

        byte[] GenerateBulkUploadTemplateCsv();

        List<BulkMtmImportModel> ReadBulkImportModels(IFormFile file);

        Task<List<BulkMtmImportResponseModel>> Validate(List<BulkMtmImportModel> model);

        Task<List<BulkMtmImportResponseModel>> ValidateForSubmit(List<BulkMtmImportModel> model);

        Task<List<MarkToMarketModel>> ToValidatedMtmModels(List<BulkMtmImportModel> model);

        Task<AppResponse<Guid>> AddMtmBulkUpload(List<BulkMtmImportResponseModel> request, ProductType productType, AppUser user,string comment);
    }
}
