// FILE: MerkaiCRM.Admin.Web/Authorization/PermissionHandler.cs

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace MerkaiCRM.Application.Authorization
{
    public class PermissionHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly ILogger<PermissionHandler> _logger;

        public PermissionHandler(ILogger<PermissionHandler> logger)
        {
            _logger = logger;
        }

        protected override Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PermissionRequirement requirement)
        {
            var user = context.User;
            var userEmail = user.FindFirst("Email")?.Value ?? "Unknown";
            var userId = user.FindFirst("UserId")?.Value ?? "Unknown";

            _logger.LogInformation("🔐 Checking permission: {Module}.{Action} for user {Email}",
                requirement.Module, requirement.Action, userEmail);

            // Check if user is SystemAdmin or TenantAdmin (bypass)
            if (user.HasClaim(c => c.Type == "IsTenantAdmin" &&
                            string.Equals(c.Value, "true", StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogInformation("✅ Access granted (TenantAdmin bypass) for {Email}", userEmail);
                context.Succeed(requirement);
                return Task.CompletedTask;
            }

            // Check specific permission claim
            var permissionClaim = $"{requirement.Module}.{requirement.Action}";
            if (user.HasClaim("permission", permissionClaim))
            {
                _logger.LogInformation("✅ Access granted (has permission: {Permission}) for {Email}",
                    permissionClaim, userEmail);
                context.Succeed(requirement);
            }
            else
            {
                _logger.LogWarning("❌ Access denied (missing permission: {Permission}) for user {Email} (ID: {UserId})",
                    permissionClaim, userEmail, userId);

                // Add failure reason to context
                context.Fail(new AuthorizationFailureReason(
                    this,
                    $"User '{userEmail}' does not have '{requirement.Action}' permission for '{requirement.Module}' module"));
            }

            return Task.CompletedTask;
        }
    }
}
