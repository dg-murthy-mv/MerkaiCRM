// =====================================================================
// CREATE LEAD - Backend
// Location: MerkaiCRM.Admin.Web/Pages/Leads/Create.cshtml.cs
//
// FIXES APPLIED:
//   1. ICurrentTenantService injected
//   2. Country/Currency pre-filled from tenant defaults on GET
//   3. GetCurrencySymbol() removed — use TenantCurrencySymbol property
//   4. TenantCurrencySymbol exposed for view (no switch statement in view)
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Leads;
using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Application.Commands.Meta;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace MerkaiCRM.Admin.Web.Pages.Leads
{
    public class CreateModel : PageModel
    {
        private readonly ILeadService _leadService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICurrentTenantService _tenantService;     // FIX 1
        private readonly ILogger<CreateModel> _logger;
        private readonly IMetaService _metaService;
        public CreateModel(
            ILeadService leadService,
            ICurrentUserService currentUserService,
            ICurrentTenantService tenantService,
            IMetaService metaService,
            ILogger<CreateModel> logger)
        {
            _leadService = leadService;
            _currentUserService = currentUserService;
            _tenantService = tenantService;
            _metaService = metaService;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();
        public string CountryCodesJson { get; set; } = "{}";
        
        public List<SelectListItem> VerticalOptions { get; set; } = new();
        public List<SelectListItem> ChannelOptions { get; set; } = new();
        public List<SelectListItem> SourceOptions { get; set; } = new();
        public List<SelectListItem> SalesTeamOptions { get; set; } = new();
        public List<SelectListItem> CountryOptions { get; set; } = new();
        public List<SelectListItem> CurrencyOptions { get; set; } = new();

        // FIX 3: Exposed as property — no switch statement anywhere
        public string TenantCurrencySymbol { get; private set; } = "₹";
        public string TenantCurrency { get; private set; } = "INR";
        public string TenantCountryCode { get; private set; } = "IN";

        [TempData] public string? ErrorMessage { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Full name is required")]
            [StringLength(200)]
            public string FullName { get; set; } = string.Empty;

            [EmailAddress]
            [StringLength(320)]
            public string? Email { get; set; }

            [StringLength(32)]
            public string? Phone { get; set; }

            [StringLength(200)]
            public string? CompanyName { get; set; }

            [StringLength(500)]
            public string? Address { get; set; }

            [Required(ErrorMessage = "Country is required")]
            public Guid? CountryId { get; set; }

            [Required(ErrorMessage = "Currency is required")]
            public string? CurrencyId { get; set; }

            [Required(ErrorMessage = "Channel is required")]
            public Guid? ChannelId { get; set; }

            public Guid? SourceId { get; set; }

            [Range(0, double.MaxValue)]
            public decimal? EstimatedValue { get; set; }
            public Guid? VerticalId { get; set; }
            public string? OwnerUserId { get; set; }
        }

        public async Task OnGetAsync()
        {
            try
            {
                // FIX 2: Pre-fill country/currency from tenant defaults
                LoadTenantContext();

                await LoadDropdownsAsync();

                // Set tenant defaults on the form — user can override
                Input.CurrencyId = TenantCurrency;
                // CountryId will be selected via dropdown match on TenantCountryCode
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading form");
                ErrorMessage = $"Failed to load form: {ex.Message}";
            }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            try
            {
                LoadTenantContext();

                if (!ModelState.IsValid)
                {
                    await LoadDropdownsAsync();
                    return Page();
                }

                var currentUserId = _currentUserService.GetCurrentUserId();

                var dto = new CreateLeadDto(
                    TenantId: _currentUserService.GetCurrentTenantId(),
                    FullName: Input.FullName,
                    Email: Input.Email,
                    Phone: Input.Phone,
                    CompanyName: Input.CompanyName,
                    Address: Input.Address,
                    CountryId: Input.CountryId,
                    Currency: Input.CurrencyId,
                    ChannelId: Input.ChannelId,
                    SourceId: Input.SourceId,
                    VerticalId: Input.VerticalId,
                    EstimatedValue: Input.EstimatedValue,
                    OwnerUserId: Input.OwnerUserId,
                    CreatedBy: currentUserId.ToString()
                );

                var lead = await _leadService.CreateAsync(dto);

                TempData["SuccessMessage"] = $"Lead '{lead.FullName}' created successfully!";
                return RedirectToPage("./Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating lead");
                ErrorMessage = $"Failed to create lead: {ex.Message}";
                LoadTenantContext();
                await LoadDropdownsAsync();
                return Page();
            }
        }

        private void LoadTenantContext()
        {
            TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
            TenantCurrency = _tenantService.GetCurrencyCode();
            TenantCountryCode = _tenantService.GetCountryCode();
        }

        private async Task LoadDropdownsAsync()
        {
            var tenantId = _currentUserService.GetCurrentTenantId();

            try
            {
                var channels = await _leadService.GetChannelsAsync(tenantId);
                ChannelOptions = channels.Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.Name,
                    Selected = c.Id == Input.ChannelId
                }).ToList();
            }
            catch (Exception ex) { _logger.LogError(ex, "Failed to load channels"); }

            try
            {
                var sources = await _leadService.GetSourcesAsync(tenantId);
                SourceOptions = sources.Select(s => new SelectListItem
                {
                    Value = s.Id.ToString(),
                    Text = s.Name,
                    Selected = s.Id == Input.SourceId
                }).ToList();
            }
            catch (Exception ex) { _logger.LogError(ex, "Failed to load sources"); }
            // Load verticals
            try
            {
                var verticals = await _metaService.GetVerticalsAsync();
                VerticalOptions = verticals.Select(v => new SelectListItem
                {
                    Value = v.Id.ToString(),
                    Text = v.Name
                }).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load verticals");
            }
            try
            {
                var countries = await _leadService.GetCountriesAsync();

                CountryOptions = countries.Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.Name,
                    Selected = c.Id == Input.CountryId ||
                               (!Input.CountryId.HasValue && c.Code == TenantCountryCode)
                }).ToList();

                // Auto-set CountryId default from tenant if not already set
                if (!Input.CountryId.HasValue)
                {
                    var tenantCountry = countries.FirstOrDefault(c => c.Code == TenantCountryCode);
                    if (tenantCountry != null)
                        Input.CountryId = tenantCountry.Id;
                }

                // ✅ NEW: Build countryId → countryCode map for JS
                // e.g. { "b1c2d3...": "IN", "e4f5g6...": "TH" }
                CountryCodesJson = System.Text.Json.JsonSerializer.Serialize(
                    countries.ToDictionary(
                        c => c.Id.ToString(),
                        c => c.Code ?? ""
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load countries");
                CountryCodesJson = "{}";
            }

            try
            {
                var currencies = await _leadService.GetCurrenciesAsync();
                CurrencyOptions = currencies.Select(c => new SelectListItem
                {
                    Value = c.Code,
                    Text = c.Code,
                    // FIX 2: Pre-select tenant currency
                    Selected = string.Equals(c.Code, Input.CurrencyId ?? TenantCurrency,
                                             StringComparison.OrdinalIgnoreCase)
                }).ToList();
            }
            catch (Exception ex) { _logger.LogError(ex, "Failed to load currencies"); }

            try
            {
                var salesTeam = await _leadService.GetSalesTeamAsync(tenantId);
                SalesTeamOptions = salesTeam.Select(u => new SelectListItem
                {
                    Value = u.Id.ToString(),
                    Text = u.FullName,
                    Selected = u.Id.ToString() == Input.OwnerUserId
                }).ToList();
            }
            catch (Exception ex) { _logger.LogWarning(ex, "Failed to load sales team"); }
        }
    }
}
