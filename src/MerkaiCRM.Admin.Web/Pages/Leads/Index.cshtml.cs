// =====================================================================
// LEADS INDEX - BACKEND
// Location: MerkaiCRM.Admin.Web/Pages/Leads/Index.cshtml.cs
//
// FIXES APPLIED:
//   1. ICurrentTenantService injected
//   2. TenantCurrencySymbol + FormatCurrency exposed for list view
//   3. FormatDate() exposed — date column shows tenant local date
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Leads;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using MerkaiCRM.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MerkaiCRM.Admin.Web.Pages.Leads
{
    public class IndexModel : AppPageModel
    {
        private readonly ILeadService _leadService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICurrentTenantService _tenantService;
        private readonly ILogger<IndexModel> _logger;

        public IndexModel(
            ILeadService leadService,
            ICurrentUserService currentUserService,
            ICurrentTenantService tenantService,
            ILogger<IndexModel> logger) : base(logger)
        {
            _leadService = leadService;
            _currentUserService = currentUserService;
            _tenantService = tenantService;
            _logger = logger;
        }

        public PaginatedResult<LeadListItem> PaginatedLeads { get; set; }
            = new PaginatedResult<LeadListItem>();

        public LeadStatsDto Stats { get; set; } = new LeadStatsDto(0, 0, 0, 0, 0, 0, 0, 0);

        // Tenant context — use these in the view, never hardcode
        public string TenantCurrencySymbol { get; private set; } = "₹";
        public string TenantCurrency { get; private set; } = "INR";

        [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
        [BindProperty(SupportsGet = true)] public string? SearchTerm { get; set; }
        [BindProperty(SupportsGet = true)] public string? StatusFilter { get; set; }
        [BindProperty(SupportsGet = true)] public string? AssignedToFilter { get; set; }

        [TempData] public string? SuccessMessage { get; set; }
        [TempData] public string? ErrorMessage { get; set; }

        public int TotalLeads => PaginatedLeads.TotalCount;

        public SelectList StatusOptions => new SelectList(
            Enum.GetValues<LeadStatus>().Select(s => new SelectListItem
            {
                Value = s.ToString(),
                Text = s.ToString(),
                Selected = s.ToString() == StatusFilter
            }),
            "Value", "Text", StatusFilter);

        public async Task OnGetAsync()
        {
            try
            {
                // Load tenant context first — needed by view helpers
                TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
                TenantCurrency = _tenantService.GetCurrencyCode();

                var tenantId = _currentUserService.GetCurrentTenantId();

                PaginatedLeads = await _leadService.GetPaginatedAsync(
                    tenantId: tenantId,
                    pageNumber: PageNumber,
                    pageSize: 10,
                    searchTerm: SearchTerm,
                    status: StatusFilter,
                    assignedTo: AssignedToFilter
                );

                try
                {
                    Stats = await _leadService.GetStatsAsync(tenantId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not load lead stats");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading leads");
                ErrorMessage = "Failed to load leads. Please try again.";
                PaginatedLeads = new PaginatedResult<LeadListItem>
                {
                    Items = new List<LeadListItem>(),
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 0
                };
            }
        }

        public async Task<IActionResult> OnPostDeleteAsync(Guid id)
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();

                // Guard: fetch lead first, block delete if Converted
                var lead = await _leadService.GetByIdAsync(tenantId, id);
                if (lead == null)
                {
                    TempData["ErrorMessage"] = "Lead not found.";
                    return RedirectToPage();
                }
                if (lead.Status == "Converted")
                {
                    TempData["ErrorMessage"] = "Converted leads cannot be deleted. Manage this record via the associated Deal.";
                    return RedirectToPage();
                }

                await _leadService.DeleteAsync(tenantId, id);
                TempData["SuccessMessage"] = "Lead deleted successfully!";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting lead {Id}", id);
                TempData["ErrorMessage"] = "Failed to delete lead. Please try again.";
            }
            return RedirectToPage();
        }

        // ── View helpers — call these in cshtml, never format inline ──

        /// <summary>Use: @Model.FormatDate(item.CreatedAtUtc)</summary>
        public string FormatDate(DateTime utcDateTime)
            => _tenantService.FormatDate(utcDateTime);

        /// <summary>Use: @Model.FormatCurrency(item.EstimatedValue)</summary>
        public string FormatCurrency(decimal amount)
            => _tenantService.FormatCurrency(amount);

        public string GetStatusBadgeClass(string status) => status switch
        {
            "New" => "bg-primary",
            "Contacted" => "bg-info",
            "Qualified" => "bg-success",
            "Unqualified" => "bg-secondary",
            "Converted" => "bg-warning text-dark",
            _ => "bg-dark"
        };
    }
}
