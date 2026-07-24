using MerkaiCRM.Admin.Web.Services;
using MerkaiCRM.Admin.Web.Services.Activities;
using MerkaiCRM.Admin.Web.Services.Companies;
using MerkaiCRM.Admin.Web.Services.Contacts;
using MerkaiCRM.Admin.Web.Services.Core;
using MerkaiCRM.Admin.Web.Services.Countries;
using MerkaiCRM.Admin.Web.Services.Deals;
using MerkaiCRM.Admin.Web.Services.Invoices;
using MerkaiCRM.Admin.Web.Services.Leads;
using MerkaiCRM.Admin.Web.Services.Meta;
using MerkaiCRM.Admin.Web.Services.Products;
using MerkaiCRM.Admin.Web.Services.Quotes;
using MerkaiCRM.Admin.Web.Services.Reports;
using MerkaiCRM.Admin.Web.Services.Roles;
using MerkaiCRM.Admin.Web.Services.TaxRates;
using MerkaiCRM.Admin.Web.Services.Tenants;
using MerkaiCRM.Admin.Web.Services.UserManagement;
using MerkaiCRM.Admin.Web.Services.Users;
using MerkaiCRM.Admin.Web.Services.Verticals;
using MerkaiCRM.Application.Authorization;
using MerkaiCRM.Application.Commands.Plans;
using MerkaiCRM.Application.Commands.Quotes;
using MerkaiCRM.Application.Commands.Users;
using MerkaiCRM.Application.Configuration;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Storage;
using MerkaiCRM.Application.Services.Tenants;
using MerkaiCRM.Infrastructure.Persistence;
using MerkaiCRM.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Serilog;
using System.Data.Common;
using System.Globalization;
using MerkaiCRM.Admin.Web.Services.Core;

var builder = WebApplication.CreateBuilder(args);

// ---------------- Serilog ----------------
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateLogger();
builder.Host.UseSerilog();

var devCtx = builder.Configuration.GetSection("DevelopmentTenantContext");
builder.Services.AddAuthentication("Demo")
    .AddScheme<DemoAuthenticationOptions, DemoAuthenticationHandler>("Demo", options =>
    {
        // ✅ Read from the correct config section
        options.UserId = devCtx["UserId"] ?? string.Empty;
        options.TenantId = devCtx["TenantId"] ?? string.Empty;
        options.UserName = devCtx["UserName"] ?? "Demo User";
        options.Email = devCtx["Email"] ?? string.Empty;
        options.Roles = devCtx.GetSection("Roles").Get<string[]>() ?? Array.Empty<string>();
        options.IsSuperAdmin = devCtx.GetValue<bool>("IsSuperAdmin");
    });

// ---------------- Services ----------------
builder.Services.AddScoped<NavigationService>();
builder.Services.AddScoped<IClaimsTransformation, ClaimsTransformer>();

builder.Services.AddAuthorization(options =>
{
    // Any authenticated tenant user
    options.AddPolicy("TenantAccess", policy =>
        policy.RequireAuthenticatedUser());

    // MadeeVision SuperAdmin — add IsSuperAdmin claim to DemoAuth for staff
    // In production this comes from JWT. For demo, we check IsTenantAdmin on
    // the hardcoded admin users, or add a separate appsettings flag.
    options.AddPolicy("SuperAdmin", policy =>
    policy.RequireClaim("IsSuperAdmin", "true")); // ← tighten to RequireClaim("IsSuperAdmin","true") post-demo

    // Module-level permission policies (used by PermissionHandler)
    options.AddPolicy("Leads.Read", policy => policy.AddRequirements(new PermissionRequirement("Leads", "read")));
    options.AddPolicy("Leads.Create", policy => policy.AddRequirements(new PermissionRequirement("Leads", "create")));
    options.AddPolicy("Deals.Read", policy => policy.AddRequirements(new PermissionRequirement("Deals", "read")));
    options.AddPolicy("Deals.Create", policy => policy.AddRequirements(new PermissionRequirement("Deals", "create")));
});

builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();



// Simple Razor Pages registration (no localization)
builder.Services.AddRazorPages(options =>
{
    // Blocks non-SuperAdmin from accessing /Admin/* — returns 403
    options.Conventions.AuthorizeFolder("/Admin", "SuperAdmin");
});

// ---------------- Config / Tenancy ----------------
builder.Configuration.AddJsonFile("appsettings.tenants.json", optional: true, reloadOnChange: true);

builder.Services.AddScoped<ITenantUiService, TenantUiService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<TenantContextForwardingHandler>();
builder.Services.AddScoped<ITenantContext, TenantContext>();

// ---------------- EF Core + SQL session context ----------------


builder.Services.AddDbContext<FlowDbContext>((sp, o) =>
{
    var connStr = builder.Configuration.GetConnectionString("Default")
                 ?? throw new Exception("ConnectionStrings:Default missing.");
    o.UseSqlServer(connStr);
   
});

// ========== BASE API SERVICE ==========
var apiBaseUrl = builder.Configuration["WebApi:BaseUrl"] ?? "https://localhost:61091/";
builder.Services.AddHttpClient<IApiService, ApiService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromMinutes(30);
})
.AddHttpMessageHandler<TenantContextForwardingHandler>();
builder.Services.Configure<MerkaiCRM.Application.Configuration.DevelopmentTenantContext>(
    builder.Configuration.GetSection(
        MerkaiCRM.Application.Configuration.DevelopmentTenantContext.SectionName));

builder.Services.AddScoped<ICurrentTenantService, CurrentTenantService>();
builder.Services.AddScoped<IFileStorageService, LocalFileStorageService>();
builder.Services.AddHttpContextAccessor();
// ========== MODULAR SERVICES ==========
builder.Services.AddScoped<ILeadService, LeadService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<IDealService, DealService>();
builder.Services.AddScoped<ITenantService, TenantService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IPermissionValidator, PermissionValidator>();
builder.Services.AddScoped<GetSalesTeamHandler>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IQuoteService, QuoteService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<IContactService, ContactService>();
builder.Services.AddScoped<ICompanyService, CompanyService>();
builder.Services.AddScoped<IActivityService, ActivityService>();
builder.Services.AddScoped<IMetaService, MetaService>();
builder.Services.AddScoped<IReportService, ReportService>();



//-----Admin Module---

builder.Services.AddScoped<ICountryService, CountryService>();
builder.Services.AddScoped<ICompanyVerticalService, CompanyVerticalService>();
builder.Services.AddScoped<ITaxRateService, TaxRateService>();
builder.Services.AddScoped<GetPlanByNameHandler>();
builder.Services.AddScoped<GetPlansHandler>();
builder.Services.AddScoped<GetPlanDetailHandler>();
builder.Services.AddScoped<GetPublicPlansHandler>();
builder.Services.AddScoped<GetPlanSummaryHandler>();
builder.Services.AddScoped<CreatePlanHandler>();
builder.Services.AddScoped<UpdatePlanHandler>();
builder.Services.AddScoped<ChangeTenantPlanHandler>();
builder.Services.AddScoped<DeactivatePlanHandler>();
builder.Services.AddScoped<GetPlanTenantsHandler>();
builder.Services.AddScoped<GetQuoteByTokenHandler>();

Console.WriteLine("✅ Registered modular services (Lead, User, Role, Tenant, Product, Quote)");

// ---------------- API Client ----------------
builder.Services.AddTransient<HttpLoggingHandler>();
builder.Services.AddHttpClient<ApiClient>((sp, http) =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var baseUrl = cfg["WebApi:BaseUrl"] ?? cfg["ApiBaseUrl"]
                  ?? throw new Exception("Set WebApi:BaseUrl (or ApiBaseUrl).");
    http.BaseAddress = new Uri(baseUrl);
    http.Timeout = TimeSpan.FromMinutes(5);
    // Headers
    http.DefaultRequestHeaders.Add("Accept", "application/json");
    http.DefaultRequestHeaders.Add("User-Agent", "MerkaiCRM-Admin-Web");
})
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        MaxConnectionsPerServer = 20,
        UseProxy = false,
        AllowAutoRedirect = false
    })
    .SetHandlerLifetime(TimeSpan.FromMinutes(5))
    .AddHttpMessageHandler<TenantContextForwardingHandler>()
    .AddHttpMessageHandler<HttpLoggingHandler>();


// ----------------------------------------------------
var app = builder.Build();
// ── Static files (no auth needed) ────────────────────────────────
app.UseStaticFiles();                        // wwwroot
app.UseStaticFiles(new StaticFileOptions    // Uploads folder
{
    FileProvider = new PhysicalFileProvider(
        Path.Combine(builder.Environment.ContentRootPath, "Uploads")),
    RequestPath = "/Uploads"
});

// ── Exception handling ────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

// ── Routing FIRST ────────────────────────────────────────────────
app.UseRouting();

// ── Auth AFTER routing ───────────────────────────────────────────
app.UseAuthentication();
app.UseAuthorization();    // ✅ NOW between UseRouting and MapRazorPages

// ── Logging ──────────────────────────────────────────────────────
app.UseSerilogRequestLogging();

// ── Endpoints ────────────────────────────────────────────────────
app.MapRazorPages();

app.MapGet("/", context =>
{
    var isSuperAdmin = context.User.HasClaim("IsSuperAdmin", "true");
    context.Response.Redirect(isSuperAdmin ? "/Admin" : "/Dashboard");
    return Task.CompletedTask;
});

app.Run();


//app.MapGet("/", context =>
//{
//    context.Response.Redirect("/Dashboard");
//    return Task.CompletedTask;
//});

app.Run();


// ================== Helpers ==================

