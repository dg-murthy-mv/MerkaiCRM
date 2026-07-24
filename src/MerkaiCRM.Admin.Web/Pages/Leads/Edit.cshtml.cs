// =====================================================================
// EDIT LEAD - Backend
// Location: MerkaiCRM.Admin.Web/Pages/Leads/Edit.cshtml.cs
//
// FIXES APPLIED:
//   1. ICurrentTenantService injected
//   2. TenantCurrencySymbol exposed as property — no switch statement
//   3. Existing lead currency/country takes priority over tenant defaults
//   4. Bug fix: CompanyName was mapped from lead.Email (typo in original)
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Leads;
using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace MerkaiCRM.Admin.Web.Pages.Leads
{
    public class EditModel : PageModel
    {
        private readonly ILeadService _leadService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICurrentTenantService _tenantService;     // FIX 1
        private readonly ILogger<EditModel> _logger;
        private readonly IMetaService _metaService;
        public EditModel(
            ILeadService leadService,
            ICurrentUserService currentUserService,
            ICurrentTenantService tenantService,
             IMetaService metaService,
            ILogger<EditModel> logger)
        {
            _leadService = leadService;
            _currentUserService = currentUserService;
            _tenantService = tenantService;
            _metaService = metaService;
            _logger = logger;
        }

        [BindProperty]
        public Guid Id { get; set; }

        [BindProperty]
        public InputModel Input { get; set; } = new();
        public string CountryCodesJson { get; set; } = "{}";
        public List<SelectListItem> ChannelOptions { get; set; } = new();
        public List<SelectListItem> SourceOptions { get; set; } = new();
        public List<SelectListItem> SalesTeamOptions { get; set; } = new();
        public List<SelectListItem> CountryOptions { get; set; } = new();
        public List<SelectListItem> CurrencyOptions { get; set; } = new();
        public List<SelectListItem> VerticalOptions { get; set; } = new();

        // FIX 2: Property instead of switch method
        public string TenantCurrencySymbol { get; private set; } = "₹";
        public string TenantCurrency { get; private set; } = "INR";

        [TempData] public string? ErrorMessage { get; set; }

        public class InputModel
        {
            [Required]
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

            [Range(0, 100)]
            public int Score { get; set; }

            [Range(0, double.MaxValue)]
            public decimal? EstimatedValue { get; set; }

            public string? OwnerUserId { get; set; }
            public Guid? VerticalId { get; set; }
        }

        public async Task<IActionResult> OnGetAsync(Guid id)
        {
            try
            {
                Id = id;
                LoadTenantContext();

                var tenantId = _currentUserService.GetCurrentTenantId();
                var lead = await _leadService.GetByIdAsync(tenantId, id);

                Input = new InputModel
                {
                    FullName = lead.FullName,
                    Email = lead.Email,
                    Phone = lead.Phone,
                    CompanyName = lead.CompanyName, // BUG FIX: was lead.Email
                    Address = lead.Address,
                    CountryId = lead.CountryId,
                    // FIX 3: Lead's own currency takes priority; fall back to tenant
                    CurrencyId = !string.IsNullOrEmpty(lead.Currency)
                                       ? lead.Currency
                                       : TenantCurrency,
                    ChannelId = lead.ChannelId,
                    SourceId = lead.SourceId,
                    Score = lead.Score,
                    EstimatedValue = lead.ExpectedValue,
                    OwnerUserId = lead.OwnerUserId
                };

                await LoadDropdownsAsync();
                return Page();
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Lead not found.";
                return RedirectToPage("./Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading lead {Id}", id);
                TempData["ErrorMessage"] = "Failed to load lead. Please try again.";
                return RedirectToPage("./Index");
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

                var dto = new UpdateLeadDto(
                    TenantId: _currentUserService.GetCurrentTenantId(),
                    LeadId: Id,
                    FullName: Input.FullName,
                    Email: Input.Email,
                    Phone: Input.Phone,
                    CompanyName: Input.CompanyName,
                    Address: Input.Address,
                    CountryId: Input.CountryId,
                    Currency: Input.CurrencyId,
                    ChannelId: Input.ChannelId,
                    VerticalId: Input.VerticalId,
                    SourceId: Input.SourceId,
                    Score: Input.Score,
                    EstimatedValue: Input.EstimatedValue,
                    OwnerUserId: Input.OwnerUserId
                );

                await _leadService.UpdateAsync(dto);

                TempData["SuccessMessage"] = "Lead updated successfully!";
                return RedirectToPage("./Detail", new { id = Id });
            }
            catch (KeyNotFoundException)
            {
                TempData["ErrorMessage"] = "Lead not found.";
                return RedirectToPage("./Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating lead {Id}", Id);
                ErrorMessage = "Failed to update lead. Please try again.";
                LoadTenantContext();
                await LoadDropdownsAsync();
                return Page();
            }
        }

        private void LoadTenantContext()
        {
            TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
            TenantCurrency = _tenantService.GetCurrencyCode();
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
                var sources = await _leadService.GetSourcesAsync(tenantId);
                SourceOptions = sources.Select(s => new SelectListItem
                {
                    Value = s.Id.ToString(),
                    Text = s.Name,
                    Selected = s.Id == Input.SourceId
                }).ToList();
            }
            catch (Exception ex) { _logger.LogError(ex, "Failed to load sources"); }

            try
            {
                var countries = await _leadService.GetCountriesAsync();

                CountryOptions = countries.Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.Name,
                    Selected = c.Id == Input.CountryId ||
                               (!Input.CountryId.HasValue && c.Code == Input.CountryId.ToString())
                }).ToList();

                // Auto-set CountryId default from tenant if not already set
                if (!Input.CountryId.HasValue)
                {
                    var tenantCountry = countries.FirstOrDefault(c => c.Code == Input.CountryId.ToString());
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
                    Selected = string.Equals(c.Code, Input.CurrencyId, StringComparison.OrdinalIgnoreCase)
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
