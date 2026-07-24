// =====================================================================
// FILE: MerkaiCRM.Application/Authorization/ClaimsTransformer.cs
// FIX: Preserves IsSuperAdmin claim from DemoAuthenticationHandler
//      Logs IsSuperAdmin value for debugging
//      Fixes IsTenantAdmin to use .ToLower() for consistent casing
// =====================================================================

using MerkaiCRM.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace MerkaiCRM.Application.Authorization
{
    public class ClaimsTransformer : IClaimsTransformation
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<ClaimsTransformer> _logger;

        public ClaimsTransformer(
            IServiceProvider serviceProvider,
            ILogger<ClaimsTransformer> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            _logger.LogInformation("🔍 ClaimsTransformer: Starting transformation");

            var clone = principal.Clone();
            var identity = (ClaimsIdentity?)clone.Identity;

            if (identity == null || !identity.IsAuthenticated)
            {
                _logger.LogWarning("⚠️ ClaimsTransformer: Identity is null or not authenticated");
                return principal;
            }

            // Avoid duplicate transformation
            if (identity.HasClaim(c => c.Type == "permissions_loaded"))
            {
                _logger.LogInformation("✅ ClaimsTransformer: Permissions already loaded, skipping");
                return clone;
            }

            // ✅ Log IsSuperAdmin from the cloned principal (set by DemoAuthenticationHandler)
            var isSuperAdminClaim = clone.FindFirst("IsSuperAdmin")?.Value;
            _logger.LogInformation("🔑 ClaimsTransformer: IsSuperAdmin claim from DemoAuth = {Value}",
                isSuperAdminClaim ?? "NOT FOUND");

            _logger.LogInformation("🔄 ClaimsTransformer: Creating scope to load user");

            using var scope = _serviceProvider.CreateScope();
            var currentUserService = scope.ServiceProvider.GetRequiredService<ICurrentUserService>();

            try
            {
                _logger.LogInformation("📡 ClaimsTransformer: Calling GetCurrentUserAsync");
                var user = await currentUserService.GetCurrentUserAsync();

                _logger.LogInformation("👤 ClaimsTransformer: User loaded - {FullName} ({UserId})",
                    user.FullName, user.UserId);
                _logger.LogInformation("🔑 ClaimsTransformer: IsTenantAdmin = {IsTenantAdmin}",
                    user.IsTenantAdmin);
                _logger.LogInformation("📦 ClaimsTransformer: Permissions modules count = {Count}",
                    user.Permissions.Keys.Count);

                // Add user info claims
                identity.AddClaim(new Claim("UserId",   user.UserId.ToString()));
                identity.AddClaim(new Claim("TenantId", user.TenantId.ToString()));
                identity.AddClaim(new Claim("FullName", user.FullName));
                identity.AddClaim(new Claim("Email",    user.Email));

                // ✅ FIX: Use .ToLower() for consistent casing — was using .ToString() (gives "True" not "true")
                identity.AddClaim(new Claim("IsTenantAdmin", user.IsTenantAdmin.ToString().ToLower()));

                // ✅ NOTE: IsSuperAdmin is already in the clone from DemoAuthenticationHandler
                // We do NOT override it here — just log it for verification
                _logger.LogInformation("🔑 ClaimsTransformer: IsSuperAdmin preserved = {Value}",
                    clone.FindFirst("IsSuperAdmin")?.Value ?? "NOT FOUND");

                _logger.LogInformation("✅ ClaimsTransformer: Added user info claims");

                // Add permission claims
                int permissionCount = 0;
                foreach (var module in user.Permissions.Keys)
                {
                    var actions = user.Permissions[module];
                    foreach (var action in actions)
                    {
                        identity.AddClaim(new Claim("permission", $"{module}.{action}"));
                        permissionCount++;
                    }
                }

                _logger.LogInformation("✅ ClaimsTransformer: Added {Count} permission claims", permissionCount);

                identity.AddClaim(new Claim("permissions_loaded", "true"));

                _logger.LogInformation("🎉 ClaimsTransformer: Transformation completed successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ ClaimsTransformer: Error loading user permissions - {Message}", ex.Message);
                return principal;
            }

            return clone;
        }
    }
}
