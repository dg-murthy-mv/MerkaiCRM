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

namespace MerkaiCRM.Admin.Web.Pages.Reports.SalesFunnel
{
    public class IndexModel : ReportBaseModel
    {
        public IndexModel(
            IReportService r, IMetaService m,
            ICurrentUserService u, ICurrentTenantService t)
            : base(r, m, u, t) { }

        public SalesFunnelReportDto? Data { get; private set; }
        public string DataJson { get; private set; } = "null";

        public async Task OnGetAsync()
        {
            await InitAsync("funnel");
            try
            {
                Data = await ReportService.GetSalesFunnelAsync(FromDate, ToDate, Vertical);
                DataJson = ToJson(Data);
            }
            catch (Exception) { ErrorMessage = "Failed to load report data."; }
        }

        public async Task<IActionResult> OnGetExportAsync()
        {
            // Sales funnel is chart-only, no Excel export needed
            return RedirectToPage();
        }
    }
}