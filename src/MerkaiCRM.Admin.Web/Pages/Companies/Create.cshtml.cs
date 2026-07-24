// =====================================================================
// CREATE COMPANY - BACKEND
// Location: MerkaiCRM.Admin.Web/Pages/Companies/Create.cshtml.cs
//
// TENANT FIXES:
//   - ICurrentTenantService injected
//   - Input.Country defaults to tenant country code on GET
//   - TenantCountryCode / TenantCurrencyCode exposed to view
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
using System.ComponentModel.DataAnnotations;

namespace MerkaiCRM.Admin.Web.Pages.Companies
{
    public class CreateModel : PageModel
    {
        private readonly ICompanyService         _companyService;
        private readonly ICountryService         _countryService;
        private readonly IMetaService _metaService;
        private readonly ICurrentUserService     _currentUserService;
        private readonly ICurrentTenantService   _tenantService;    // ✅ ADDED
        private readonly ILogger<CreateModel>    _logger;

        public CreateModel(
            ICompanyService         companyService,
            ICountryService         countryService,
            IMetaService metaService,
            ICurrentUserService     currentUserService,
            ICurrentTenantService   tenantService,                  // ✅ ADDED
            ILogger<CreateModel>    logger)
        {
            _companyService     = companyService;
            _countryService     = countryService;
            _metaService        = metaService;
            _currentUserService = currentUserService;
            _tenantService      = tenantService;                    // ✅ ADDED
            _logger             = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public SelectList CountryOptions  { get; set; } = new SelectList(Enumerable.Empty<SelectListItem>());
        public SelectList VerticalOptions { get; set; } = new SelectList(Enumerable.Empty<SelectListItem>());

        // ✅ TENANT: exposed to view
        public string TenantCountryCode  { get; private set; } = string.Empty;
        public string TenantCurrencyCode { get; private set; } = string.Empty;

        [TempData]
        public string? ErrorMessage { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Company name is required")]
            [StringLength(200)]
            public string Name { get; set; } = string.Empty;

            [Required(ErrorMessage = "Please select a vertical")]
            public string? Vertical { get; set; }

            [Required(ErrorMessage = "Please select a country")]
            [StringLength(5)]
            public string? Country { get; set; }  // ✅ TENANT: defaulted in OnGetAsync

            [StringLength(64)]
            public string? TaxId { get; set; }
        }

        public async Task OnGetAsync()
        {
            // ✅ TENANT: pre-fill country with tenant default
            TenantCountryCode  = _tenantService.GetCountryCode();
            TenantCurrencyCode = _tenantService.GetCurrencyCode();
            Input.Country      = TenantCountryCode;

            await LoadDropdownsAsync();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TenantCountryCode  = _tenantService.GetCountryCode();
                    TenantCurrencyCode = _tenantService.GetCurrencyCode();
                    await LoadDropdownsAsync();
                    return Page();
                }

                var tenantId    = _currentUserService.GetCurrentTenantId();
                var currentUser = await _currentUserService.GetCurrentUserAsync();

                var dto = new CreateCompanyDto
                {
                    TenantId  = tenantId,
                    Name      = Input.Name.Trim(),
                    Vertical  = Input.Vertical!,
                    Country   = Input.Country!,
                    TaxId     = Input.TaxId?.Trim(),
                    CreatedBy = currentUser.FullName
                };

                var company = await _companyService.CreateAsync(dto);
                TempData["SuccessMessage"] = $"Company '{company.Name}' created successfully!";
                return RedirectToPage("./Index");
            }
            catch (InvalidOperationException ex)
            {
                ErrorMessage = ex.Message;
                TenantCountryCode  = _tenantService.GetCountryCode();
                TenantCurrencyCode = _tenantService.GetCurrencyCode();
                await LoadDropdownsAsync();
                return Page();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating company");
                ErrorMessage = "Failed to create company. Please try again.";
                TenantCountryCode  = _tenantService.GetCountryCode();
                TenantCurrencyCode = _tenantService.GetCurrencyCode();
                await LoadDropdownsAsync();
                return Page();
            }
        }

        private async Task LoadDropdownsAsync()
        {
            try
            {
                var countries = await _countryService.GetActiveAsync();
                CountryOptions = new SelectList(
                    countries.OrderBy(c => c.Name),
                    nameof(CountryListItem.Code),
                    nameof(CountryListItem.Name),
                    Input.Country);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load countries");
                CountryOptions = new SelectList(Enumerable.Empty<SelectListItem>());
            }

            try
            {
                var tenantId  = _currentUserService.GetCurrentTenantId();
                var verticals = await _metaService.GetVerticalsAsync();
                VerticalOptions = new SelectList(
                    verticals.OrderBy(v => v.Name),
                    nameof(VerticalDto.Name),
                    nameof(VerticalDto.Name),
                    Input.Vertical);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load verticals");
                VerticalOptions = new SelectList(Enumerable.Empty<SelectListItem>());
            }
        }
    }
}
