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

namespace MerkaiCRM.Admin.Web.Pages.Reports.Outstanding
{
    public class IndexModel : ReportBaseModel
    {
        public IndexModel(
            IReportService r, IMetaService m,
            ICurrentUserService u, ICurrentTenantService t)
            : base(r, m, u, t) { }

        public OutstandingInvoicesReportDto? Data { get; private set; }
        public string DataJson { get; private set; } = "null";

        public async Task OnGetAsync()
        {
            await InitAsync("outstanding");
            try
            {
                Data = await ReportService.GetOutstandingInvoicesAsync(FromDate, ToDate, Vertical);
                DataJson = ToJson(Data);
            }
            catch (Exception) { ErrorMessage = "Failed to load report data."; }
        }

        public async Task<IActionResult> OnGetExportAsync()
        {
            var bytes = await ReportService.ExportOutstandingAsync(FromDate, ToDate, Vertical);
            return ExcelFile(bytes, "OutstandingInvoices");
        }
    }
}
