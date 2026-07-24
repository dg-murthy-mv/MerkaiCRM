// =====================================================================
// Reports Landing Page
// Location: MerkaiCRM.Admin.Web/Pages/Reports/Index.cshtml.cs
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Admin.Web.Services.Reports;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MerkaiCRM.Admin.Web.Pages.Reports.Revenue
{
    public class IndexModel : ReportBaseModel
    {
        public IndexModel(
            IReportService r, IMetaService m,
            ICurrentUserService u, ICurrentTenantService t)
            : base(r, m, u, t) { }

        public RevenueByPeriodReportDto? Data { get; private set; }
        public string DataJson { get; private set; } = "null";

        public async Task OnGetAsync()
        {
            await InitAsync("revenue");
            try
            {
                Data = await ReportService.GetRevenueByPeriodAsync(FromDate, ToDate, Vertical);
                DataJson = ToJson(Data);
            }
            catch (Exception) { ErrorMessage = "Failed to load report data."; }
        }

        public async Task<IActionResult> OnGetExportAsync()
        {
            var bytes = await ReportService.ExportRevenueAsync(FromDate, ToDate, Vertical);
            return ExcelFile(bytes, "RevenueByPeriod");
        }
    }
}
