using MerkaiCRM.Admin.Web.Services;
using MerkaiCRM.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MerkaiCRM.Application.DTOs;

namespace MerkaiCRM.Admin.Web.Pages
{
    public class InboxIndexModel : AppPageModel
    {
        private readonly ApiClient _api;
        private readonly IConfiguration _cfg;
        public InboxIndexModel(ApiClient api, IConfiguration cfg, ILogger<InboxIndexModel> logger) : base(logger)
        { _api = api; _cfg = cfg; }

        public Guid TenantId => Guid.Parse(_cfg["DemoTenantId"] ?? throw new Exception("Set DemoTenantId in appsettings.json"));

        public List<ContactLiteDto> Contacts { get; private set; } = new();
        public List<InboxMessageDto> Messages { get; private set; } = new();

        public async Task OnGet()
        {
            Console.WriteLine($"Calling API with TenantId: {TenantId}");
            try
            {
                Contacts = (await _api.GetContactsLiteAsync(TenantId)).ToList();
                Messages = (await _api.GetInboxAsync(TenantId)).ToList();
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"API call failed: {ex.Message}");
                // Optionally surface a friendly message in the UI via TempData / ViewData
                TempData["Error"] = "Failed to load Inbox. Please check API logs.";
            }
        }

        public async Task<IActionResult> OnPost(Guid ContactId, string Text)
        {
            await _api.SendInboxAsync(TenantId, ContactId, Text);
            return RedirectToPage(); // reload lists
        }
    }
}
