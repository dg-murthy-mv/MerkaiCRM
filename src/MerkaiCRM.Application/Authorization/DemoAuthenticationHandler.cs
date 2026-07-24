// =====================================================================
// FILE: MerkaiCRM.Application/Authorization/DemoAuthenticationHandler.cs
//
// NEW: checks for a "ViewAs" cookie pair (set by the SuperAdmin picker at
// /Admin/ViewAs) before falling back to the appsettings-configured
// DevelopmentTenantContext. This means switching tenant/user no longer
// requires editing appsettings.json or restarting the app — pick from a
// dropdown, the cookie takes over for that browser session, click "Exit"
// to go back to the appsettings default.
//
// IMPORTANT: appsettings.json's DevelopmentTenantContext is still the
// fallback/bootstrap identity (used when no ViewAs cookie is present —
// e.g. the very first request, or after clicking Exit). Nothing about
// that config was removed; this only adds an override layer in front of it.
// =====================================================================

using MerkaiCRM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MerkaiCRM.Application.Authorization
{
    /// <summary>Cookie names used by the /Admin/ViewAs picker (browser-facing,
    /// used when the browser talks directly to Admin.Web). Shared constant
    /// so the picker page and this handler can never drift out of sync.</summary>
    public static class ViewAsCookies
    {
        public const string TenantId = "ViewAs_TenantId";
        public const string UserId   = "ViewAs_UserId";

        public static readonly CookieOptions Options = new()
        {
            HttpOnly = true,        // never needs to be read by JS
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            // No Expires set → session cookie, cleared when the browser closes.
            // That's intentional: a "view as" override shouldn't silently
            // persist across days if someone forgets to click Exit.
        };
    }

    /// <summary>Header names used to forward the effective tenant/user identity
    /// from Admin.Web's server-side HttpClient calls to WebApi. Cookies don't
    /// travel on server-to-server HTTP calls, so ViewAs needs a second
    /// propagation path for anything that goes through IApiService/ApiClient
    /// to reach WebApi — this is that path. See TenantContextForwardingHandler
    /// in Admin.Web, which sets these on every outgoing request.</summary>
    public static class TenantContextHeaders
    {
        public const string TenantId = "X-Tenant-Id";
        public const string UserId   = "X-User-Id";
    }

    public class DemoAuthenticationHandler : AuthenticationHandler<DemoAuthenticationOptions>
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public DemoAuthenticationHandler(
            IOptionsMonitor<DemoAuthenticationOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder,
            IServiceScopeFactory scopeFactory)
            : base(options, logger, encoder)
        {
            _scopeFactory = scopeFactory;
        }

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            // ── ViewAs override, in priority order ──────────────────────────
            // 1. Cookie — set by /Admin/ViewAs, present when the BROWSER talks
            //    directly to this host (i.e. this is Admin.Web itself).
            // 2. Header — set by TenantContextForwardingHandler, present when
            //    ANOTHER SERVER (Admin.Web's HttpClient) is calling this host
            //    (i.e. this is WebApi receiving a call from Admin.Web). Cookies
            //    never reach this path — server-to-server calls don't carry
            //    the original browser's cookies unless explicitly forwarded,
            //    which is exactly what the header does instead.
            // 3. Neither present → appsettings.json DevelopmentTenantContext,
            //    exactly as before.
            var cookieTenantId = Context.Request.Cookies[ViewAsCookies.TenantId];
            var cookieUserId   = Context.Request.Cookies[ViewAsCookies.UserId];
            var headerTenantId = Context.Request.Headers[TenantContextHeaders.TenantId].FirstOrDefault();
            var headerUserId   = Context.Request.Headers[TenantContextHeaders.UserId].FirstOrDefault();

            var isViewingAs = false;
            string? rawUserId = null;
            string? rawTenantId = null;

            if (!string.IsNullOrWhiteSpace(cookieTenantId) && !string.IsNullOrWhiteSpace(cookieUserId))
            {
                isViewingAs = true;
                rawTenantId = cookieTenantId;
                rawUserId   = cookieUserId;
            }
            else if (!string.IsNullOrWhiteSpace(headerTenantId) && !string.IsNullOrWhiteSpace(headerUserId))
            {
                isViewingAs = true;
                rawTenantId = headerTenantId;
                rawUserId   = headerUserId;
            }

            rawUserId   ??= Options.UserId;
            rawTenantId ??= Options.TenantId;

            if (!Guid.TryParse(rawUserId, out var userId))
                return AuthenticateResult.Fail("Invalid UserId (ViewAs override or DemoAuthenticationOptions)");

            if (!Guid.TryParse(rawTenantId, out var tenantId))
                return AuthenticateResult.Fail("Invalid TenantId (ViewAs override or DemoAuthenticationOptions)");

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, rawUserId),
                new Claim("UserId",   rawUserId),
                new Claim("TenantId", rawTenantId),
            };

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<FlowDbContext>();

                // 1. Load user — get IsTenantAdmin flag (+ display fields if present)
                var user = await db.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == userId
                                           && u.TenantId == tenantId
                                           && !u.IsDeleted);

                var isTenantAdmin = user?.IsTenantAdmin ?? false;
                claims.Add(new Claim("IsTenantAdmin", isTenantAdmin.ToString().ToLower()));

                // During ViewAs, use the real user's name/email from the DB
                // (this is the fix — previously fell through to a hardcoded
                // "Demo User" fallback because isViewingAs deliberately
                // skipped Options.UserName but nothing filled in the real
                // value in its place).
                var displayName = isViewingAs
                    ? (user != null ? user.FullName : null)
                    : Options.UserName;
                var displayEmail = isViewingAs
                    ? user?.Email
                    : Options.Email;

                claims.Add(new Claim(ClaimTypes.Name, displayName ?? "Demo User"));
                claims.Add(new Claim(ClaimTypes.Email, displayEmail ?? string.Empty));

                // 2. Load roles for this user
                var roleIds = await db.UserRoles.AsNoTracking()
                    .Where(ur => ur.UserId == userId)
                    .Select(ur => ur.RoleId)
                    .ToListAsync();

                if (roleIds.Any())
                {
                    var roles = await db.Roles.AsNoTracking()
                        .Where(r => roleIds.Contains(r.Id) && !r.IsDeleted)
                        .ToListAsync();

                    foreach (var role in roles)
                    {
                        claims.Add(new Claim(ClaimTypes.Role, role.Name));

                        if (string.IsNullOrWhiteSpace(role.Permissions)) continue;

                        try
                        {
                            var perms = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(
                                role.Permissions,
                                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                            if (perms == null) continue;

                            foreach (var (module, actions) in perms)
                                foreach (var action in actions)
                                    claims.Add(new Claim("permission", $"{module}.{action}"));
                        }
                        catch (JsonException ex)
                        {
                            Logger.LogWarning(ex, "Could not parse Permissions JSON for role {Role}", role.Name);
                        }
                    }
                }

                // 3. Load Plan from Tenants.Plan
                var tenant = await db.Tenants.AsNoTracking()
                    .Where(t => t.Id == tenantId && !t.IsDeleted)
                    .Select(t => new { t.Plan })
                    .FirstOrDefaultAsync();

                if (tenant != null)
                    claims.Add(new Claim("Plan", tenant.Plan ?? "starter"));

                // ── IsSuperAdmin: while viewing-as, the *person driving the
                // browser* is still the SuperAdmin who launched the preview —
                // that's what gates access back to /Admin/* and the Exit
                // control. It does NOT affect what the previewed user can see
                // inside the tenant CRM (that's governed entirely by
                // IsTenantAdmin + permission claims above, which correctly
                // reflect the impersonated user, not the SuperAdmin). ─────────
                var effectiveIsSuperAdmin = isViewingAs ? true : Options.IsSuperAdmin;
                claims.Add(new Claim("IsSuperAdmin", effectiveIsSuperAdmin.ToString().ToLower()));

                if (isViewingAs)
                {
                    claims.Add(new Claim("ViewingAs", "true"));
                    claims.Add(new Claim("ViewAsTenantId", rawTenantId));
                    claims.Add(new Claim("ViewAsUserId", rawUserId));
                }

                Logger.LogInformation(
                    "✅ DemoAuth: user {UserId} loaded (ViewingAs={ViewingAs}) — IsTenantAdmin={Admin} IsSuperAdmin={SuperAdmin} Roles={Roles} Plan={Plan}",
                    rawUserId, isViewingAs, isTenantAdmin, effectiveIsSuperAdmin,
                    roleIds.Any() ? "loaded" : "none",
                    tenant?.Plan ?? "starter");
            }
            catch (Exception ex)
            {
                Logger.LogError(ex,
                    "DemoAuth: could not load user/role data from DB for user {UserId}. " +
                    "App will run with no permissions.", rawUserId);
            }

            var identity  = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            var ticket    = new AuthenticationTicket(principal, Scheme.Name);

            return AuthenticateResult.Success(ticket);
        }
    }
}
