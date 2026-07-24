// =====================================================================
// COMPANIES INDEX - BACKEND
// Location: MerkaiCRM.Admin.Web/Pages/Companies/Index.cshtml.cs
//
// TENANT FIXES:
//   - ICurrentTenantService injected
//   - FormatDate / FormatDateTime / FormatCurrency helpers exposed
//   - TenantCountryCode / TenantCurrencySymbol exposed to view
//   - Stats endpoint no longer passes ?tenantId= (controller resolves it)
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Companies;
using MerkaiCRM.Admin.Web.Services.Countries;
using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Application.Commands.Meta;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MerkaiCRM.Admin.Web.Pages.Companies
{
    public class IndexModel : AppPageModel
    {
        private readonly ICompanyService         _companyService;
        private readonly ICountryService         _countryService;
        private readonly IMetaService _metaService;
        private readonly ICurrentUserService     _currentUserService;
        private readonly ICurrentTenantService   _tenantService;    // ✅ ADDED
        private readonly ILogger<IndexModel>     _logger;

        public IndexModel(
            ICompanyService         companyService,
            ICountryService         countryService,
            IMetaService metaService,
            ICurrentUserService     currentUserService,
            ICurrentTenantService   tenantService,                  // ✅ ADDED
            ILogger<IndexModel> logger) : base(logger)
        {
            _companyService     = companyService;
            _countryService     = countryService;
            _metaService        = metaService;
            _currentUserService = currentUserService;
            _tenantService      = tenantService;                    // ✅ ADDED
            _logger             = logger;
        }

        public PaginatedResult<CompanyListItem> PaginatedCompanies { get; set; } = new();
        public CompanyStatsDto Stats { get; set; } = null!;
        public List<CountryListItem> Countries { get; set; } = new();
        public List<VerticalDto> Verticals { get; set; } = new();

        // ✅ TENANT: exposed to view
        public string TenantCountryCode    { get; private set; } = string.Empty;
        public string TenantCountryName    { get; private set; } = string.Empty;
        public string TenantCurrencySymbol { get; private set; } = string.Empty;
        public string TenantCurrencyCode   { get; private set; } = string.Empty;

        [BindProperty(SupportsGet = true)] public int Page { get; set; } = 1;
        [BindProperty(SupportsGet = true)] public int PageSize { get; set; } = 25;
        [BindProperty(SupportsGet = true)] public string? SearchTerm { get; set; }
        [BindProperty(SupportsGet = true)] public string? VerticalFilter { get; set; }
        [BindProperty(SupportsGet = true)] public string? CountryFilter { get; set; }

        public async Task OnGetAsync()
        {
            if (PageSize < 5)  PageSize = 5;
            if (PageSize > 100) PageSize = 100;

            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();

                // ✅ TENANT: resolve once per request
                TenantCountryCode    = _tenantService.GetCountryCode();
                TenantCountryName    = _tenantService.GetCountryName();
                TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
                TenantCurrencyCode   = _tenantService.GetCurrencyCode();

                Stats = await _companyService.GetStatsAsync(tenantId);

                PaginatedCompanies = await _companyService.GetAllAsync(
                    tenantId:      tenantId,
                    pageNumber:    Page,
                    pageSize:      PageSize,
                    searchTerm:    SearchTerm,
                    verticalFilter: VerticalFilter,
                    countryFilter: CountryFilter);

                Countries = await _countryService.GetActiveAsync();
                Verticals = await _metaService.GetVerticalsAsync();

                _logger.LogInformation(
                    "Loaded page {Page} with {Count} companies (Total: {Total})",
                    Page, PaginatedCompanies.Items.Count, PaginatedCompanies.TotalCount);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading companies");
                TempData["ErrorMessage"] = "Failed to load companies. Please try again.";

                Stats              = new CompanyStatsDto(0, 0, 0, 0);
                PaginatedCompanies = new PaginatedResult<CompanyListItem>
                {
                    Items      = new List<CompanyListItem>(),
                    Page       = 1,
                    PageSize   = PageSize,
                    TotalCount = 0
                };
                Countries = new List<CountryListItem>();
                Verticals = new List<VerticalDto>();
            }
        }

        public async Task<IActionResult> OnPostDeleteAsync(Guid id)
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();
                await _companyService.DeleteAsync(tenantId, id);
                TempData["SuccessMessage"] = "Company deleted successfully!";
                return RedirectToPage();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting company {Id}", id);
                TempData["ErrorMessage"] = "Failed to delete company. Please try again.";
                return RedirectToPage();
            }
        }

        // ✅ TENANT: format helpers for the view
        public string FormatDate(DateTime utcDate)     => _tenantService.FormatDate(utcDate);
        public string FormatDateTime(DateTime utcDate) => _tenantService.FormatDateTime(utcDate);
        public string FormatCurrency(decimal amount)   => _tenantService.FormatCurrency(amount);

        public SelectList GetVerticalFilterOptions()
        {
            var items = new List<SelectListItem>
            {
                new SelectListItem { Value = "", Text = "All Verticals" }
            };
            items.AddRange(Verticals.Select(v =>
                new SelectListItem { Value = v.Name, Text = v.Name }));
            return new SelectList(items, "Value", "Text", VerticalFilter);
        }

        public SelectList GetCountryFilterOptions()
        {
            var items = new List<SelectListItem>
            {
                new SelectListItem { Value = "", Text = "All Countries" }
            };
            items.AddRange(Countries.Select(c =>
                new SelectListItem { Value = c.Code, Text = c.Name }));
            return new SelectList(items, "Value", "Text", CountryFilter);
        }

        public string GetCountryName(string code)
            => Countries.FirstOrDefault(c => c.Code == code)?.Name ?? code;
    }
}
