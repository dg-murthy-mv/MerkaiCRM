// =====================================================================
// Pipeline/Index.cshtml.cs
// Location: MerkaiCRM.Admin.Web/Pages/Pipeline/Index.cshtml.cs
//
// CHANGES:
//   ✅ Removed duplicate ICurrentTenantService (_currentTenantService)
//      — was injected twice as both _tenantService and _currentTenantService
//      — kept _tenantService only, removed _currentTenantService everywhere
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Deals;
using MerkaiCRM.Admin.Web.Services.Quotes;
using MerkaiCRM.Admin.Web.Services.Users;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;

namespace MerkaiCRM.Admin.Web.Pages.Pipeline
{
    public class IndexModel : AppPageModel
    {
        private readonly IDealService _dealService;
        private readonly IUserService _userService;
        private readonly IQuoteService _quoteService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICurrentTenantService _tenantService;          // ✅ ONE service only
        private readonly ILogger<IndexModel> _logger;

        public IndexModel(
            IDealService dealService,
            IUserService userService,
            IQuoteService quoteService,
            ICurrentUserService currentUserService,
            ICurrentTenantService tenantService,                        // ✅ ONE param only
            ILogger<IndexModel> logger) : base(logger)
        {
            _dealService = dealService;
            _userService = userService;
            _quoteService = quoteService;
            _currentUserService = currentUserService;
            _tenantService = tenantService;
            _logger = logger;
        }

        // ── View Properties ────────────────────────────────────────────
        public List<DealListItem> Deals { get; set; } = new();
        public List<SalesTeamMemberDto> SalesTeam { get; set; } = new();
        public Dictionary<Guid, QuoteStatusInfo> DealQuoteStatus { get; set; } = new();

        // ── Tenant Currency ────────────────────────────────────────────
        public string TenantCurrencySymbol { get; set; } = string.Empty;
        public string TenantCurrencyCode { get; set; } = string.Empty;

        // ── Stats ──────────────────────────────────────────────────────
        public int TotalDeals => Deals.Count;
        public decimal TotalValue => Deals.Sum(d => d.ExpectedValue);
        public decimal WeightedValue => Deals
            .Where(d => d.Stage is not ("ClosedWon" or "ClosedLost"))
            .Sum(d => d.ExpectedValue * d.Probability / 100m);

        public int ClosedWonCount => Deals.Count(d => d.Stage == "ClosedWon");
        public int ClosedLostCount => Deals.Count(d => d.Stage == "ClosedLost");
        public int WinRate
        {
            get
            {
                var closed = ClosedWonCount + ClosedLostCount;
                return closed == 0 ? 0 : (int)Math.Round(ClosedWonCount * 100m / closed);
            }
        }
        public decimal AvgDealSize => TotalDeals > 0 ? TotalValue / TotalDeals : 0;

        // ── Filters ────────────────────────────────────────────────────
        [BindProperty(SupportsGet = true)] public string? OwnerFilter { get; set; }
        [BindProperty(SupportsGet = true)] public string? StageFilter { get; set; }
        [BindProperty(SupportsGet = true)] public string? SearchTerm { get; set; }

        [TempData] public string? ErrorMessage { get; set; }
        [TempData] public string? SuccessMessage { get; set; }

        // ── GET ────────────────────────────────────────────────────────
        public async Task OnGetAsync()
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();

                TenantCurrencyCode = _tenantService.GetCurrencyCode();
                TenantCurrencySymbol = _tenantService.GetCurrencySymbol();

                _logger.LogInformation(
                    "Loading pipeline for TenantId={TenantId} Currency={Currency}",
                    tenantId, TenantCurrencyCode);

                var dealsTask = _dealService.GetAllAsync(tenantId, stage: StageFilter,
                                        search: SearchTerm, ownerUserId: OwnerFilter);
                var salesTeamTask = _userService.GetSalesTeamAsync(tenantId);

                await Task.WhenAll(dealsTask, salesTeamTask);

                Deals = (await dealsTask).Items;
                SalesTeam = await salesTeamTask;

                await LoadQuoteStatusForDealsAsync(tenantId);

                _logger.LogInformation("Loaded {Count} deals", Deals.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load pipeline");
                ErrorMessage = "Failed to load pipeline. Please try again.";
                Deals = new();
                SalesTeam = new();
                DealQuoteStatus = new();
            }
        }

        // ── POST: Update Stage (Kanban drag & drop) ────────────────────
        public async Task<IActionResult> OnPostUpdateStageAsync(Guid dealId, string stage)
        {
            try
            {
                var tenantId = _currentUserService.GetCurrentTenantId();
                await _dealService.UpdateStageAsync(tenantId, dealId, stage);
                return new JsonResult(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update stage for deal {DealId}", dealId);
                return new JsonResult(new { success = false, error = ex.Message }) { StatusCode = 500 };
            }
        }

        // ── Kanban Helpers ─────────────────────────────────────────────
        public List<DealListItem> GetDealsByStage(string stage) => Deals.Where(d => d.Stage == stage).ToList();
        public int GetStageCount(string stage) => Deals.Count(d => d.Stage == stage);
        public decimal GetStageValue(string stage) => Deals.Where(d => d.Stage == stage).Sum(d => d.ExpectedValue);
        public QuoteStatusInfo? GetQuoteStatus(Guid dealId) => DealQuoteStatus.TryGetValue(dealId, out var s) ? s : null;

        // ── Load Quote Status for Kanban Cards ─────────────────────────
        private async Task LoadQuoteStatusForDealsAsync(Guid tenantId)
        {
            try
            {
                var allQuotes = await _quoteService.GetAllAsync(tenantId);

                if (allQuotes == null || !allQuotes.Any())
                {
                    DealQuoteStatus = new();
                    return;
                }

                DealQuoteStatus = allQuotes
                    .Where(q => q.DealId.HasValue && q.DealId.Value != Guid.Empty)
                    .GroupBy(q => q.DealId!.Value)
                    .ToDictionary(
                        g => g.Key,
                        g =>
                        {
                            var ordered = g.OrderByDescending(q => q.CreatedAtUtc).ToList();
                            var latest = ordered.First();
                            var accepted = g.FirstOrDefault(q =>
                                string.Equals(q.Status, "Accepted", StringComparison.OrdinalIgnoreCase));

                            return new QuoteStatusInfo
                            {
                                HasAcceptedQuote = accepted != null,
                                LatestQuoteNumber = latest.Number,
                                LatestQuoteStatus = latest.Status,
                                AcceptedQuoteId = accepted?.Id
                            };
                        });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load quote status for deals");
                DealQuoteStatus = new();
            }
        }
    }

    public class QuoteStatusInfo
    {
        public bool HasAcceptedQuote { get; set; }
        public string LatestQuoteNumber { get; set; } = string.Empty;
        public string LatestQuoteStatus { get; set; } = string.Empty;
        public Guid? AcceptedQuoteId { get; set; }
    }
}
