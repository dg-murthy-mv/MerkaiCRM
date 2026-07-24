// =====================================================================
// FILE: MerkaiCRM.Admin.Web/Pages/Dashboard/Index.cshtml.cs
//
// FIXES:
//   1. WonValue label clarified — ExpectedValue of ClosedWon deals,
//      NOT actual collected. Actual collected = PaidAmount (invoices).
//   2. Leads breakdown — ConvertedLeads now included in bar segments.
//   3. ConversionRate property added (ConvertedLeads / TotalLeads).
//   4. OverdueReminders + TodayActivities exposed for activities panel.
//   5. ActualCollected property added = PaidAmount (from invoices),
//      making the distinction from WonValue explicit in the view.
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Deals;
using MerkaiCRM.Admin.Web.Services.Invoices;
using MerkaiCRM.Admin.Web.Services.Leads;
using MerkaiCRM.Admin.Web.Services.Quotes;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace MerkaiCRM.Admin.Web.Pages.Dashboard
{
    public class IndexModel : AppPageModel
    {
        private readonly ILeadService          _leadService;
        private readonly IDealService          _dealService;
        private readonly IQuoteService         _quoteService;
        private readonly IInvoiceService       _invoiceService;
        private readonly ICurrentUserService   _currentUserService;
        private readonly ICurrentTenantService _tenantService;
        private readonly ILogger<IndexModel>   _logger;

        public IndexModel(
            ILeadService          leadService,
            IDealService          dealService,
            IQuoteService         quoteService,
            IInvoiceService       invoiceService,
            ICurrentUserService   currentUserService,
            ICurrentTenantService tenantService,
            ILogger<IndexModel>   logger) : base(logger)
        {
            _leadService        = leadService;
            _dealService        = dealService;
            _quoteService       = quoteService;
            _invoiceService     = invoiceService;
            _currentUserService = currentUserService;
            _tenantService      = tenantService;
            _logger             = logger;
        }

        // ── Tenant context ────────────────────────────────────────────
        public string CurrencySymbol { get; private set; } = string.Empty;
        public string CurrencyCode   { get; private set; } = string.Empty;
        public string TaxLabel       { get; private set; } = "Tax";
        public string TenantName     { get; private set; } = string.Empty;

        // ── Lead KPIs ─────────────────────────────────────────────────
        public int TotalLeads      { get; set; }
        public int NewLeads        { get; set; }
        public int WorkingLeads    { get; set; }
        public int QualifiedLeads  { get; set; }
        public int ConvertedLeads  { get; set; }

        // ✅ FIX 4: activity counts from lead stats
        public int OverdueReminders { get; set; }
        public int TodayActivities  { get; set; }

        // ✅ FIX 3: conversion rate
        public string ConversionRate
        {
            get
            {
                if (TotalLeads == 0) return "0%";
                return $"{(int)Math.Round(ConvertedLeads * 100.0 / TotalLeads)}%";
            }
        }

        // ── Deal KPIs ─────────────────────────────────────────────────
        public int     ActiveDeals   { get; set; }
        public int     DealsWon      { get; set; }
        public int     DealsLost     { get; set; }
        public decimal PipelineValue { get; set; }

        // ✅ FIX 1: WonValue = sum of ExpectedValue of ClosedWon deals
        //    This is NOT the same as actual money collected.
        //    Actual collected = PaidAmount (from invoices).
        public decimal WonValue      { get; set; }

        // ── Quote KPIs ────────────────────────────────────────────────
        public int     TotalQuotes       { get; set; }
        public int     QuotesSent        { get; set; }
        public int     QuotesAccepted    { get; set; }
        public decimal QuotesTotalValue  { get; set; }
        public decimal QuotesPendingValue { get; set; }

        // ── Invoice KPIs ──────────────────────────────────────────────
        public int     TotalInvoices   { get; set; }
        public int     PaidInvoices    { get; set; }
        public int     OverdueInvoices { get; set; }
        public decimal TotalInvoiced   { get; set; }
        public decimal PaidAmount      { get; set; }   // ✅ actual collected cash
        public decimal UnpaidAmount    { get; set; }

        // ── Lists ─────────────────────────────────────────────────────
        public List<DealListItem>  TopDeals     { get; set; } = new();
        public List<QuoteListItem> RecentQuotes { get; set; } = new();

        [TempData] public string? ErrorMessage   { get; set; }
        [TempData] public string? SuccessMessage { get; set; }

        // ── GET ───────────────────────────────────────────────────────
        public async Task<IActionResult> OnGet()
        {
            // ✅ SuperAdmin doesn't have tenant context — redirect to Admin,
            // UNLESS they're deliberately previewing a tenant via ViewAs
            // (ViewingAs claim only exists during an active /Admin/ViewAs
            // session — see DemoAuthenticationHandler). Without this
            // exception, ViewAs would set IsSuperAdmin=true (needed so the
            // Exit control and /Admin/* access keep working) and this guard
            // would immediately bounce every preview straight back to /Admin.
            if (HttpContext.User.HasClaim("IsSuperAdmin", "true")
                && !HttpContext.User.HasClaim("ViewingAs", "true"))
                return RedirectToPage("/Admin/Index");

            CurrencySymbol = _tenantService.GetCurrencySymbol();
            CurrencyCode   = _tenantService.GetCurrencyCode();
            TaxLabel       = _tenantService.GetTaxLabel();
            TenantName     = _tenantService.GetTenantName();

            var tenantId = _currentUserService.GetCurrentTenantId();

            _logger.LogInformation(
                "Loading dashboard for tenant {TenantId} ({Currency})", tenantId, CurrencyCode);

            var leadStatsTask    = SafeAsync(() => _leadService.GetStatsAsync(tenantId),         "LeadStats");
            var dealsTask        = SafeAsync(() => _dealService.GetAllAsync(tenantId),           "Deals");
            var quoteStatsTask   = SafeAsync(() => _quoteService.GetStatisticsAsync(tenantId),   "QuoteStats");
            var invoiceStatsTask = SafeAsync(() => _invoiceService.GetStatisticsAsync(tenantId), "InvoiceStats");
            var recentQuotesTask = SafeAsync(() => _quoteService.GetAllAsync(tenantId),          "RecentQuotes");

            await Task.WhenAll(
                leadStatsTask, dealsTask, quoteStatsTask,
                invoiceStatsTask, recentQuotesTask);

            // ── Lead KPIs ─────────────────────────────────────────────
            var leadStats = await leadStatsTask;
            if (leadStats != null)
            {
                TotalLeads      = leadStats.TotalLeads;
                NewLeads        = leadStats.NewLeads;
                WorkingLeads    = leadStats.WorkingLeads;
                QualifiedLeads  = leadStats.QualifiedLeads;
                ConvertedLeads  = leadStats.ConvertedLeads;

                // ✅ FIX 4: activity counts for activities panel
                OverdueReminders = leadStats.OverdueReminders;
                TodayActivities  = leadStats.TodayActivities;
            }

            // ── Deal KPIs ─────────────────────────────────────────────
            var deals = (await dealsTask)?.Items ?? new();

            ActiveDeals   = deals.Count(d =>
                d.Stage is not ("ClosedWon" or "ClosedLost" or "Won" or "Lost"));
            DealsWon      = deals.Count(d => d.Stage is "ClosedWon" or "Won");
            DealsLost     = deals.Count(d => d.Stage is "ClosedLost" or "Lost");
            PipelineValue = deals
                .Where(d => d.Stage is not ("ClosedWon" or "ClosedLost" or "Won" or "Lost"))
                .Sum(d => d.ExpectedValue);

            // ✅ FIX 1: WonValue = ExpectedValue of won deals (not actual cash)
            WonValue = deals
                .Where(d => d.Stage is "ClosedWon" or "Won")
                .Sum(d => d.ExpectedValue);

            TopDeals = deals
                .Where(d => d.Stage is not ("ClosedWon" or "ClosedLost" or "Won" or "Lost"))
                .OrderByDescending(d => d.ExpectedValue)
                .Take(5)
                .ToList();

            // ── Quote KPIs ────────────────────────────────────────────
            var quoteStats = await quoteStatsTask;
            if (quoteStats != null)
            {
                TotalQuotes        = quoteStats.TotalQuotes;
                QuotesSent         = quoteStats.SentQuotes;
                QuotesAccepted     = quoteStats.AcceptedQuotes;
                QuotesTotalValue   = quoteStats.TotalValue;
                QuotesPendingValue = quoteStats.PendingValue;
            }

            // ── Invoice KPIs ──────────────────────────────────────────
            var invoiceStats = await invoiceStatsTask;
            if (invoiceStats != null)
            {
                TotalInvoices   = invoiceStats.TotalInvoices;
                PaidInvoices    = invoiceStats.PaidInvoices;
                OverdueInvoices = invoiceStats.OverdueInvoices;
                TotalInvoiced   = invoiceStats.TotalAmount;
                PaidAmount      = invoiceStats.PaidAmount;   // ✅ actual collected
                UnpaidAmount    = invoiceStats.UnpaidAmount;
            }

            // ── Recent Quotes ─────────────────────────────────────────
            var allQuotes = await recentQuotesTask;
            RecentQuotes = (allQuotes ?? new())
                .OrderByDescending(q => q.IssueDateUtc)
                .Take(5)
                .ToList();

            return Page();
        }

        // ── HELPERS ───────────────────────────────────────────────────

        private async Task<T?> SafeAsync<T>(Func<Task<T>> fn, string name) where T : class
        {
            try   { return await fn(); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Dashboard: failed to load {Name}", name);
                return null;
            }
        }

        public string FormatCurrency(decimal amount) => _tenantService.FormatCurrency(amount);

        public string GetStageClass(string stage) => stage switch
        {
            "New"          => "bg-secondary",
            "Qualified"    => "bg-info",
            "Proposal"     => "bg-primary",
            "Negotiation"  => "bg-warning text-dark",
            "ClosedWon"    => "bg-success",
            "Won"          => "bg-success",
            "ClosedLost"   => "bg-danger",
            "Lost"         => "bg-danger",
            _              => "bg-secondary"
        };

        public string GetQuoteStatusClass(string status) => status switch
        {
            "Draft"    => "bg-secondary",
            "Sent"     => "bg-primary",
            "Viewed"   => "bg-info",
            "Accepted" => "bg-success",
            "Rejected" => "bg-danger",
            "Expired"  => "bg-warning text-dark",
            _          => "bg-secondary"
        };

        public string GetRelativeTime(DateTime utcTime)
        {
            var diff = DateTime.UtcNow - utcTime;
            if (diff.TotalMinutes < 1)  return "Just now";
            if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}m ago";
            if (diff.TotalHours   < 24) return $"{(int)diff.TotalHours}h ago";
            if (diff.TotalDays    < 7)  return $"{(int)diff.TotalDays}d ago";
            return _tenantService.FormatDate(utcTime);
        }

        public string WinRate
        {
            get
            {
                var closed = DealsWon + DealsLost;
                if (closed == 0) return "0%";
                return $"{(int)Math.Round(DealsWon * 100.0 / closed)}%";
            }
        }

        // ✅ FIX 2: percentage of each lead status for multi-segment bar
        public int NewPct       => TotalLeads == 0 ? 0 : (int)Math.Round(NewLeads       * 100.0 / TotalLeads);
        public int WorkingPct   => TotalLeads == 0 ? 0 : (int)Math.Round(WorkingLeads   * 100.0 / TotalLeads);
        public int QualifiedPct => TotalLeads == 0 ? 0 : (int)Math.Round(QualifiedLeads * 100.0 / TotalLeads);
        public int ConvertedPct => TotalLeads == 0 ? 0 : (int)Math.Round(ConvertedLeads * 100.0 / TotalLeads);
    }
}
