// =====================================================================
// DETAIL COMPANY - BACKEND
// Location: MerkaiCRM.Admin.Web/Pages/Companies/Detail.cshtml.cs
//
// TENANT FIXES:
//   - ICurrentTenantService injected
//   - FormatDate / FormatDateTime / FormatCurrency helpers exposed
//   - GetRelativeTime uses tenant timezone (not raw UtcNow)
//   - CurrencySymbol / TenantCountry exposed to view
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Companies;
using MerkaiCRM.Admin.Web.Services.Contacts;
using MerkaiCRM.Admin.Web.Services.Countries;
using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Application.Commands.Meta;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MerkaiCRM.Admin.Web.Pages.Companies
{
    public class DetailModel : AppPageModel
    {
        private readonly ICompanyService         _companyService;
        private readonly IContactService         _contactService;
        private readonly ICountryService         _countryService;
        private readonly IMetaService _metaService;
        private readonly ICurrentUserService     _currentUserService;
        private readonly ICurrentTenantService   _tenantService;    // ✅ ADDED
        private readonly ILogger<DetailModel>    _logger;

        public DetailModel(
            ICompanyService         companyService,
            IContactService         contactService,
            ICountryService         countryService,
            IMetaService metaService,
            ICurrentUserService     currentUserService,
            ICurrentTenantService   tenantService,                  // ✅ ADDED
            ILogger<DetailModel> logger) : base(logger)  // ✅ ADDED : base(logger)
        {
            _companyService     = companyService;
            _contactService     = contactService;
            _countryService     = countryService;
            _metaService        = metaService;
            _currentUserService = currentUserService;
            _tenantService      = tenantService;                    // ✅ ADDED
            _logger             = logger;
        }

        public CompanyDto Company { get; set; } = null!;
        public List<ContactListItem> Contacts { get; set; } = new();
        public string CountryName          { get; set; } = string.Empty;
        public string VerticalDisplayName  { get; set; } = string.Empty;

        // ✅ TENANT: exposed to view
        public string TenantCurrencySymbol { get; private set; } = string.Empty;
        public string TenantCurrencyCode   { get; private set; } = string.Empty;
        public string TenantCountryName    { get; private set; } = string.Empty;

        [TempData] public string? SuccessMessage { get; set; }
        [TempData] public string? ErrorMessage   { get; set; }

        public async Task<IActionResult> OnGetAsync(Guid id)
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();

                // ✅ TENANT: resolve once per request
                TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
                TenantCurrencyCode   = _tenantService.GetCurrencyCode();
                TenantCountryName    = _tenantService.GetCountryName();

                Company = await _companyService.GetByIdAsync(tenantId, id);

                try
                {
                    Contacts = await _contactService.GetByCompanyAsync(tenantId, id);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not load contacts for company {Id}", id);
                    Contacts = new List<ContactListItem>();
                }

                try
                {
                    var countries = await _countryService.GetActiveAsync();
                    CountryName = countries.FirstOrDefault(c => c.Code == Company.Country)?.Name
                                  ?? Company.Country;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not load country info");
                    CountryName = Company.Country;
                }

                try
                {
                    var verticals = await _metaService.GetVerticalsAsync();
                    VerticalDisplayName = verticals.FirstOrDefault(v => v.Name == Company.Vertical)?.Name
                                         ?? Company.Vertical;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not load vertical info");
                    VerticalDisplayName = Company.Vertical;
                }

                return Page();
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Company not found.";
                return RedirectToPage("./Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading company {Id}", id);
                TempData["ErrorMessage"] = "Failed to load company. Please try again.";
                return RedirectToPage("./Index");
            }
        }

        public async Task<IActionResult> OnPostDeleteAsync(Guid id)
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();
                await _companyService.DeleteAsync(tenantId, id);
                TempData["SuccessMessage"] = "Company deleted successfully!";
                return RedirectToPage("./Index");
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Company not found.";
                return RedirectToPage("./Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting company {Id}", id);
                ErrorMessage = "Failed to delete company. Please try again.";
                return Page();
            }
        }

        // ✅ TENANT: format UTC dates using tenant timezone + date format
        public string FormatDate(DateTime utcDate)     => _tenantService.FormatDate(utcDate);
        public string FormatDateTime(DateTime utcDate) => _tenantService.FormatDateTime(utcDate);
        public string FormatCurrency(decimal amount)   => _tenantService.FormatCurrency(amount);

        // ✅ TENANT: relative time uses tenant local time, not server UTC
        public string GetRelativeTime(DateTime utcDateTime)
        {
            var localNow  = _tenantService.UtcToLocal(DateTime.UtcNow);
            var localTime = _tenantService.UtcToLocal(utcDateTime);
            var timeSpan  = localNow - localTime;

            if (timeSpan.TotalMinutes < 1)   return "just now";
            if (timeSpan.TotalMinutes < 60)  return $"{(int)timeSpan.TotalMinutes} minutes ago";
            if (timeSpan.TotalHours   < 24)  return $"{(int)timeSpan.TotalHours} hours ago";
            if (timeSpan.TotalDays    < 7)   return $"{(int)timeSpan.TotalDays} days ago";
            if (timeSpan.TotalDays    < 30)  return $"{(int)(timeSpan.TotalDays / 7)} weeks ago";
            if (timeSpan.TotalDays    < 365) return $"{(int)(timeSpan.TotalDays / 30)} months ago";
            return $"{(int)(timeSpan.TotalDays / 365)} years ago";
        }

        public string GetVerticalBadgeClass(string vertical) => vertical switch
        {
            "Healthcare"    => "bg-danger",
            "Finance"       => "bg-success",
            "Technology"    => "bg-primary",
            "Manufacturing" => "bg-info",
            "Retail"        => "bg-warning",
            "Education"     => "bg-secondary",
            _               => "bg-dark"
        };
    }
}
