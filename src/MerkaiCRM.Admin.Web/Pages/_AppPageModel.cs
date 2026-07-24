// =====================================================================
// FILE: MerkaiCRM.Admin.Web/Pages/AppPageModel.cs
// CHANGES:
//   - Add lazy-resolved ICurrentTenantService + ICurrentUserService
//   - Add HasFeature(), CanUser(), plan display helpers
//   - Add quota helpers: LeadQuotaPercent, IsAtLeadLimit etc.
//   - All page models get these for free — no constructor changes needed
// =====================================================================

using MerkaiCRM.Application.Services;
using MerkaiCRM.Application.Services.Tenants;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

public abstract class AppPageModel : PageModel
{
    protected readonly ILogger Logger;

    protected AppPageModel(ILogger logger) => Logger = logger;

    // ── Lazy service resolution — no constructor injection needed ─────
    // HttpContext.RequestServices is safe to use from OnGet/OnPost handlers.
    // Never resolve in constructors — HttpContext is not set yet at that point.

    private ICurrentTenantService? _tenantService;
    protected ICurrentTenantService TenantCtx =>
        _tenantService ??= HttpContext.RequestServices
            .GetRequiredService<ICurrentTenantService>();

    private ICurrentUserService? _userService;
    protected ICurrentUserService UserCtx =>
        _userService ??= HttpContext.RequestServices
            .GetRequiredService<ICurrentUserService>();

    // ── ✅ PLAN & FEATURE HELPERS ─────────────────────────────────────

    /// <summary>
    /// Check if a feature is enabled for this tenant's plan.
    /// Use in cshtml: @if (HasFeature("lead_scoring"))
    /// </summary>
    public bool HasFeature(string featureKey)
        => TenantCtx.HasFeature(featureKey);

    /// <summary>
    /// Plan name for display: "Starter" / "Professional" / "Enterprise"
    /// </summary>
    public string PlanDisplayName
        => TenantCtx.GetPlanDisplayName();

    /// <summary>
    /// Raw plan name: "starter" / "professional" / "enterprise"
    /// </summary>
    public string PlanName
        => TenantCtx.GetPlanName();

    /// <summary>Badge CSS class for the current plan</summary>
    public string PlanBadgeClass => PlanName switch
    {
        "starter" => "bg-secondary",
        "professional" => "bg-primary",
        "enterprise" => "bg-warning text-dark",
        _ => "bg-secondary"
    };

    /// <summary>
    /// Plan upgrade prompt text — shown next to locked features
    /// </summary>
    public string UpgradePrompt => PlanName switch
    {
        "starter" => "Upgrade to Professional",
        "professional" => "Upgrade to Enterprise",
        _ => string.Empty
    };

    // ── ✅ QUOTA HELPERS ──────────────────────────────────────────────

    public int MaxLeads => TenantCtx.GetMaxLeads();
    public int MaxDeals => TenantCtx.GetMaxDeals();
    public int MaxUsers => TenantCtx.GetMaxUsers();
    public int MaxContacts => TenantCtx.GetMaxContacts();
    public int MaxCompanies => TenantCtx.GetMaxCompanies();

    /// <summary>
    /// Quota progress percent (0–100). Pass current count from page model.
    /// Use: @Model.QuotaPercent(Model.Stats.TotalLeads, Model.MaxLeads)
    /// </summary>
    public static int QuotaPercent(int current, int max)
        => max <= 0 ? 0 : Math.Min(100, (int)Math.Round((double)current / max * 100));

    /// <summary>Bootstrap color class based on quota usage</summary>
    public static string QuotaBarClass(int current, int max)
    {
        var pct = QuotaPercent(current, max);
        return pct >= 90 ? "bg-danger" : pct >= 70 ? "bg-warning" : "bg-success";
    }

    /// <summary>True when at or over the plan limit</summary>
    public static bool IsAtLimit(int current, int max)
        => current >= max;

    // ── ✅ PERMISSION HELPERS ─────────────────────────────────────────

    /// <summary>
    /// Check if the current user can perform an action on a module.
    /// TenantAdmin bypasses all checks.
    /// Use: @if (CanUser("Leads", "delete"))
    /// </summary>
    public bool CanUser(string module, string action)
    {
        // Check IsTenantAdmin claim directly (set by DemoAuthenticationHandler)
        var isTenantAdmin = HttpContext.User
            .FindFirst("IsTenantAdmin")?.Value
            .Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;

        if (isTenantAdmin) return true;

        // Check specific permission claim "module.action"
        var permClaim = $"{module}.{action}";
        return HttpContext.User.HasClaim("permission", permClaim);
    }

    public bool CanCreate(string module) => CanUser(module, "create");
    public bool CanRead(string module) => CanUser(module, "read");
    public bool CanUpdate(string module) => CanUser(module, "update");
    public bool CanDelete(string module) => CanUser(module, "delete");

    // ── TryLoad (unchanged) ───────────────────────────────────────────

    public bool IsOnTrial => TenantCtx.IsOnTrial();
    public bool IsTrialExpired => TenantCtx.IsTrialExpired();
    public int TrialDaysRemaining => TenantCtx.GetTrialDaysRemaining();
    public bool IsAccountActive => TenantCtx.IsAccountActive();

    // Trial banner — show on every page when trial is active
    public string? TrialBannerMessage
    {
        get
        {
            if (IsTrialExpired)
                return "Your trial has expired. Upgrade to continue using Merkai.";
            if (IsOnTrial)
            {
                var days = TrialDaysRemaining;
                return days <= 7
                    ? $"⚠️ Your trial expires in {days} day{(days == 1 ? "" : "s")}. Upgrade now to avoid losing access."
                    : $"You have {days} days remaining in your free trial.";
            }
            return null;
        }
    }

    protected async Task TryLoad(string context, Func<Task> action)
    {
        try { await action(); }
        catch (HttpRequestException ex)
        {
            Logger.LogWarning(ex, "{Context}: API call failed", context);
            TempData["Error"] = $"{context}: {ex.Message}";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "{Context}: unexpected error", context);
            TempData["Error"] = $"{context}: unexpected error";
        }
    }
}
