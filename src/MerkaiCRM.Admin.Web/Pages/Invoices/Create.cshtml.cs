using DocumentFormat.OpenXml.Wordprocessing;
using MerkaiCRM.Admin.Web.Services.Deals;
using MerkaiCRM.Admin.Web.Services.Invoices;
using MerkaiCRM.Admin.Web.Services.Products;
using MerkaiCRM.Admin.Web.Services.Quotes;
using MerkaiCRM.Application.DTOs;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace MerkaiCRM.Admin.Web.Pages.Invoices
{
    public class CreateModel : PageModel
    {
        private readonly IInvoiceService _invoiceService;
        private readonly IQuoteService _quoteService;
        private readonly IProductService _productService;
        private readonly IDealService _dealService;
        private readonly ICurrentUserService  _currentUserService;
        private readonly ICurrentTenantService  _tenantService;
        private readonly ILogger<CreateModel>    _logger;

        public CreateModel(
            IInvoiceService invoiceService,
            IQuoteService quoteService,
            IProductService productService,
            IDealService dealService,
            ICurrentUserService   currentUserService,
            ICurrentTenantService tenantService,
            ILogger<CreateModel>  logger)
        {
            _invoiceService = invoiceService;
            _quoteService = quoteService;
            _productService = productService;
            _dealService = dealService;
            _currentUserService = currentUserService;
            _tenantService      = tenantService;
            _logger             = logger;
        }

        [BindProperty(SupportsGet = true)]
        public Guid? QuoteId { get; set; }

        [BindProperty(SupportsGet = true)]
        public Guid? DealId { get; set; }

        public QuoteDto? Quote { get; set; }
        public DealDetailDto? Deal { get; set; }
        public List<ProductListItem> Products { get; set; } = new();

        [BindProperty]
        public DateTime IssueDate { get; set; } = DateTime.Today;

        [BindProperty]
        public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);

        [BindProperty(SupportsGet = true)]
        public int Page { get; set; } = 1;

        [BindProperty(SupportsGet = true)]
        public int PageSize { get; set; } = 25;

        [BindProperty(SupportsGet = true)]
        public string? CategoryFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public bool? IsActiveFilter { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SearchTerm { get; set; }

        [BindProperty]
        public string Currency { get; set; } = string.Empty;  // ✅ Set from tenant/quote

        [BindProperty]
        public string? Notes { get; set; }

        [TempData]
        public string? SuccessMessage { get; set; }

        [TempData]
        public string? ErrorMessage { get; set; }

        public string TenantCurrencySymbol { get; private set; } = string.Empty;
        public string TenantCurrencyCode   { get; private set; } = string.Empty;
        public string Mode => QuoteId.HasValue ? "FromQuote" : "Manual";

        public async Task<IActionResult> OnGetAsync()
        {
            try
            {
                TenantCurrencySymbol = _tenantService.GetCurrencySymbol();
                TenantCurrencyCode   = _tenantService.GetCurrencyCode();

                var tenantId = _currentUserService.GetCurrentTenantId();

                if (QuoteId.HasValue)
                {
                    Quote = await _quoteService.GetByIdAsync(tenantId, QuoteId.Value);

                    if (Quote == null)
                    {
                        ErrorMessage = "Quote not found";
                        return RedirectToPage("/Quotes/Index");
                    }

                    if (Quote.Status != "Accepted")
                    {
                        ErrorMessage = "Can only create invoice from accepted quotes";
                        return RedirectToPage("/Quotes/Detail", new { id = QuoteId.Value });
                    }

                    Currency = !string.IsNullOrEmpty(Quote.Currency) ? Quote.Currency : _tenantService.GetCurrencyCode();  // ✅
                    IssueDate = DateTime.Today;
                    DueDate = DateTime.Today.AddDays(30);
                }
                else if (DealId.HasValue)
                {
                    Deal = await _dealService.GetDetailAsync(tenantId, DealId.Value);

                    if (Deal == null)
                    {
                        ErrorMessage = "Deal not found";
                        return RedirectToPage("/Pipeline/Index");
                    }

                     //Products = await _productService.GetAllAsync(
                     //tenantId,
                     //Page,
                     //PageSize,
                     //CategoryFilter,
                     //IsActiveFilter,
                     //SearchTerm);

                    Currency = Deal.Currency ?? _tenantService.GetCurrencyCode();  // ✅ tenant-aware
                }
                else
                {
                    ErrorMessage = "Either QuoteId or DealId is required";
                    return RedirectToPage("/Pipeline/Index");
                }

                return Page();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading invoice creation page");
                ErrorMessage = $"Error: {ex.Message}";
                return Page();
            }
        }

        public async Task<IActionResult> OnPostCreateFromQuoteAsync(bool sendImmediately = false)
        {
            try
            {
                if (!QuoteId.HasValue)
                {
                    ErrorMessage = "Quote ID is required";
                    return RedirectToPage();
                }

                var tenantId = _currentUserService.GetCurrentTenantId();
                var currentUser = await _currentUserService.GetCurrentUserAsync();

                var dto = new CreateInvoiceFromQuoteDto
                {
                    TenantId = tenantId,
                    QuoteId = QuoteId.Value,
                    IssueDateUtc = IssueDate.ToUniversalTime(),
                    DueDateUtc = DueDate.ToUniversalTime(),
                    Notes = Notes,
                    CreatedBy = currentUser.FullName,
                    SendImmediately = sendImmediately
                };

                var invoice = await _invoiceService.CreateFromQuoteAsync(dto);

                SuccessMessage = sendImmediately
                    ? $"Invoice {invoice.Number} created and sent successfully!"
                    : $"Invoice {invoice.Number} created as draft!";

                return RedirectToPage("/Invoices/Detail", new { id = invoice.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating invoice from quote");
                ErrorMessage = ex.Message;
                return RedirectToPage();
            }
        }

        public async Task<IActionResult> OnPostCreateManualAsync(string itemsJson, bool sendImmediately = false)
        {
            try
            {
                if (!DealId.HasValue)
                {
                    ErrorMessage = "Deal ID is required";
                    return RedirectToPage();
                }

                var items = JsonSerializer.Deserialize<List<InvoiceItemData>>(itemsJson);

                if (items == null || items.Count == 0)
                {
                    ErrorMessage = "Please add at least one item to the invoice";
                    return RedirectToPage();
                }

                var tenantId = _currentUserService.GetCurrentTenantId();
                var currentUser = await _currentUserService.GetCurrentUserAsync();

                var dto = new CreateInvoiceDto
                {
                    TenantId = tenantId,
                    DealId = DealId.Value,
                    IssueDateUtc = IssueDate.ToUniversalTime(),
                    DueDateUtc = DueDate.ToUniversalTime(),
                    Currency = Currency,
                    Notes = Notes,
                    CreatedBy = currentUser.FullName,
                    SendImmediately = sendImmediately,
                    Lines = items.Select(i => new CreateInvoiceLineDto
                    {
                        ProductId = i.ProductId,
                        Name = i.Name,
                        Description = i.Description,
                        UnitPrice = i.UnitPrice,
                        Quantity = i.Quantity,
                        LineDiscount = i.LineDiscount,
                        TaxRate = i.TaxRate / 100m
                    }).ToList()
                };

                var invoice = await _invoiceService.CreateAsync(dto);

                SuccessMessage = sendImmediately
                    ? $"Invoice {invoice.Number} created and sent successfully!"
                    : $"Invoice {invoice.Number} created as draft!";

                return RedirectToPage("/Invoices/Detail", new { id = invoice.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating invoice manually");
                ErrorMessage = "Failed to create invoice. Please try again.";
                return RedirectToPage();
            }
        }

        public class InvoiceItemData
        {
            public Guid? ProductId { get; set; }
            public string Name { get; set; } = string.Empty;
            public string? Description { get; set; }
            public decimal UnitPrice { get; set; }
            public int Quantity { get; set; }
            public decimal LineDiscount { get; set; }
            public decimal TaxRate { get; set; }
        }
    }
}
