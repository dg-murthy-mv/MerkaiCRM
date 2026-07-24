using MerkaiCRM.Admin.Web.Services.UserManagement;
using MerkaiCRM.Application;
using MerkaiCRM.Application.Authorization;
using MerkaiCRM.Application.Commands.Users;
using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Pdf;
using MerkaiCRM.Application.Services.Storage;
using MerkaiCRM.Application.Services.Tenants;
using MerkaiCRM.Infrastructure.Payments;
using MerkaiCRM.Infrastructure.Persistence;
using MerkaiCRM.Infrastructure.Tax;
using MerkaiCRM.WebApi.Middleware;
using MerkaiCRM.WebApi.Services;
using MerkaiCRM.WebApi.SwaggerGen;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Text.Json.Serialization;
using QuestPDF.Infrastructure;
using OfficeOpenXml;
var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateLogger();
builder.Host.UseSerilog();

// Controllers & JSON options
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
// Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MerkaiCRM.WebApi", Version = "v1" });
    c.CustomSchemaIds(t => t.FullName!.Replace('+', '.'));
    c.OperationFilter<FileUploadOperationFilter>();
    c.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());
    c.MapType<DateOnly>(() => new OpenApiSchema { Type = "string", Format = "date" });
    c.MapType<TimeOnly>(() => new OpenApiSchema { Type = "string", Format = "time" });
});
builder.Services.AddScoped<GetSalesTeamHandler>();
// ========== AUTO-REGISTER ALL HANDLERS (Scrutor) ==========
builder.Services.Scan(scan => scan
    .FromAssemblyOf<ICommandHandler>()
    .AddClasses(classes => classes.AssignableTo<ICommandHandler>())
    .AsSelf()
    .WithScopedLifetime());

Console.WriteLine("✅ Auto-registered all command handlers via Scrutor");
// ✅ FIX 2: Read from correct config path DevelopmentTenantContext:UserId / TenantId
// Previous keys "DemoUserId" / "DemoTenantId" don't exist in appsettings →
// both were empty string → Demo auth produced anonymous identity →
// ClaimsTransformer fired on every request with unauthenticated principal
builder.Services.AddAuthentication("Demo")
    .AddScheme<DemoAuthenticationOptions, DemoAuthenticationHandler>("Demo", options =>
    {
        options.UserId = builder.Configuration["DevelopmentTenantContext:UserId"] ?? string.Empty;
        options.TenantId = builder.Configuration["DevelopmentTenantContext:TenantId"] ?? string.Empty;
    });

// ========== DATABASE ==========
var conn = builder.Configuration.GetConnectionString("Default");
builder.Services.AddDbContext<FlowDbContext>(opt => opt.UseSqlServer(conn));

builder.Services.AddScoped<IClaimsTransformation, ClaimsTransformer>();
builder.Services.AddAuthorization();

builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();


// ========== TAX CALCULATORS ==========
builder.Services.AddScoped<IndiaTaxCalculator>();
builder.Services.AddScoped<ThailandTaxCalculator>();
builder.Services.AddScoped<PhilippinesTaxCalculator>();
builder.Services.AddScoped<ITaxCalculatorFactory, TaxCalculatorFactory>();

// ========== PAYMENT PROVIDERS ==========
builder.Services.AddScoped<IPaymentProvider, RazorpayProvider>();
builder.Services.AddScoped<IPaymentProvider, XenditProvider>();
builder.Services.AddScoped<IPaymentProvider, PayMongoProvider>();
builder.Services.AddScoped<IPaymentProvider, PromptPayProvider>();
builder.Services.AddScoped<IPaymentProviderFactory, PaymentProviderFactory>();

// ========== APP SERVICES ==========
builder.Services.AddScoped<QuoteService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<PublicLinkService>();
builder.Services.AddSingleton<UiContext>();
// ✅ FIX 1: Bind DevelopmentTenantContext from appsettings so IOptions<DevelopmentTenantContext>
// is populated. Without this, _devCtx.Value.Enabled is always false (class default)
// and CurrentTenantService falls through to the JWT check → throws on every request.
builder.Services.Configure<MerkaiCRM.Application.Configuration.DevelopmentTenantContext>(
    builder.Configuration.GetSection(
        MerkaiCRM.Application.Configuration.DevelopmentTenantContext.SectionName));

builder.Services.AddScoped<ICurrentUserService, ApiCurrentUserService>();
builder.Services.AddScoped<ICurrentTenantService, CurrentTenantService>();
builder.Services.AddScoped<IFileStorageService, LocalFileStorageService>();
builder.Services.AddScoped<ILeadScoringService, LeadScoringService>();
builder.Services.AddScoped<IInvoicePdfService, InvoicePdfService>();
builder.Services.AddScoped<IQuotePdfService, QuotePdfService>();
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
ExcelPackage.License.SetNonCommercialPersonal("MerkaiCRM");
var app = builder.Build();

app.UseSerilogRequestLogging();
app.Use(async (ctx, next) =>
{
    var cid = ctx.Request.Headers.ContainsKey("X-Correlation-Id")
        ? ctx.Request.Headers["X-Correlation-Id"].ToString()
        : Guid.NewGuid().ToString("N");
    ctx.Items["CorrelationId"] = cid;
    ctx.Response.Headers["X-Correlation-Id"] = cid;
    using (Serilog.Context.LogContext.PushProperty("CorrelationId", cid))
        await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "MerkaiCRM.WebApi v1");
    c.RoutePrefix = "swagger";
});

// Global exception handler
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
        var ex = feature?.Error;
        Log.Error(ex, "Unhandled exception");

        var problem = new ProblemDetails
        {
            Title = "Unexpected error",
            Status = StatusCodes.Status500InternalServerError,
            Detail = app.Environment.IsDevelopment() ? ex?.ToString() : null,
            Instance = context.TraceIdentifier
        };
        context.Response.StatusCode = problem.Status.Value;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problem);
    });
});

app.UseAuthentication();  // ✅ First
app.UseAuthorization();   // ✅ Second
app.UsePermissionAuthorizationMessages();
app.MapControllers();

// Convenience endpoints
app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapGet("/health", () => Results.Ok(new { ok = true, now = DateTime.UtcNow }));

Console.WriteLine("✅ MerkaiCRM.WebApi started successfully");

app.Run();
