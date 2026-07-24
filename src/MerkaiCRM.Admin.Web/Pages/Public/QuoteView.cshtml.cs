// =====================================================================
// FILE: MerkaiCRM.Admin.Web/Pages/Public/QuoteView.cshtml.cs
// =====================================================================

using MerkaiCRM.Admin.Web.Services.Quotes;
using MerkaiCRM.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MerkaiCRM.Admin.Web.Pages.Public
{
    [AllowAnonymous]
    public class QuoteViewModel : PageModel
    {
        private readonly IQuoteService          _quoteService;
        private readonly ILogger<QuoteViewModel> _logger;

        public QuoteViewModel(
            IQuoteService           quoteService,
            ILogger<QuoteViewModel> logger)
        {
            _quoteService = quoteService;
            _logger       = logger;
        }

        [BindProperty(SupportsGet = true)]
        public string Token { get; set; } = string.Empty;

        public QuoteDto? Quote      { get; set; }
        public bool      IsExpired  { get; set; }
        public bool      IsAccepted { get; set; }
        public bool      IsRejected { get; set; }

        public string CurrencySymbol => Quote?.Currency switch
        {
            "THB" => "฿",
            "INR" => "₹",
            "PHP" => "₱",
            "AED" => "د.إ",
            "USD" => "$",
            "EUR" => "€",
            "GBP" => "£",
            _     => Quote?.Currency ?? ""
        };

        // ── GET ───────────────────────────────────────────────────────
        public async Task<IActionResult> OnGetAsync(CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(Token))
                return NotFound();

            Quote = await _quoteService.GetByTokenAsync(Token);

            if (Quote == null)
                return NotFound();

            IsExpired  = Quote.ExpiresAtUtc < DateTime.UtcNow
                         && Quote.Status is "Draft" or "Sent" or "Viewed";
            IsAccepted = Quote.Status == "Accepted";
            IsRejected = Quote.Status == "Rejected";

            return Page();
        }

        // ── POST: Customer Accepts ────────────────────────────────────
        public async Task<IActionResult> OnPostAcceptAsync(CancellationToken ct)
        {
            try
            {
                var result = await _quoteService.UpdateStatusByTokenAsync(Token, "Accepted");
                if (!result) return NotFound();

                // ✅ Explicit page path clears ?handler=Accept from URL
                return RedirectToPage("/Public/QuoteView", new { Token });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to accept quote via token {Token}", Token);
                return RedirectToPage("/Public/QuoteView", new { Token });
            }
        }


        // ── POST: Customer Declines ───────────────────────────────────
        public async Task<IActionResult> OnPostDeclineAsync(CancellationToken ct)
        {
            try
            {
                var result = await _quoteService.UpdateStatusByTokenAsync(Token, "Rejected");
                if (!result) return NotFound();

                // ✅ Same fix
                return RedirectToPage("/Public/QuoteView", new { Token });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to decline quote via token {Token}", Token);
                return RedirectToPage("/Public/QuoteView", new { Token });
            }
        }
    }
}
