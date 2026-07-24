// =====================================================================
// ApiCurrentUserService.cs
// Location: MerkaiCRM.WebApi/Services/ApiCurrentUserService.cs
//
// FIXES:
//   1. Config keys: "DemoUserId"/"DemoTenantId" → 
//      "DevelopmentTenantContext:UserId" / "DevelopmentTenantContext:TenantId"
//      (matches what Web project uses and what's in appsettings.Development.json)
//   2. GetCurrentUserId() / GetCurrentTenantId() now consistent with Web project
// =====================================================================

using MerkaiCRM.Application.Services;
using MerkaiCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MerkaiCRM.WebApi.Services
{
    public class ApiCurrentUserService : ICurrentUserService
    {
        private readonly IConfiguration _configuration;
        private readonly FlowDbContext  _db;
        private CurrentUserContext?     _cachedUser;

        public ApiCurrentUserService(
            IConfiguration configuration,
            FlowDbContext  db)
        {
            _configuration = configuration;
            _db            = db;
        }

        // FIX 1: Match key path used in appsettings.Development.json
        public Guid GetCurrentUserId()
            => _configuration.GetValue<Guid>("DevelopmentTenantContext:UserId");

        public Guid GetCurrentTenantId()
            => _configuration.GetValue<Guid>("DevelopmentTenantContext:TenantId");

        public async Task<CurrentUserContext> GetCurrentUserAsync()
        {
            if (_cachedUser != null)
                return _cachedUser;

            var userId   = GetCurrentUserId();
            var tenantId = GetCurrentTenantId();

            var user = await _db.Users
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u =>
                    u.Id       == userId   &&
                    u.TenantId == tenantId &&
                    !u.IsDeleted);

            if (user == null)
                throw new UnauthorizedAccessException(
                    $"Dev user {userId} not found in tenant {tenantId}. " +
                    $"Check DevelopmentTenantContext in appsettings.Development.json " +
                    $"and run the tenant seed script.");

            var permissions = new Dictionary<string, List<string>>();
            foreach (var userRole in user.UserRoles)
            {
                if (userRole.Role == null || string.IsNullOrEmpty(userRole.Role.Permissions))
                    continue;

                try
                {
                    var rolePerms = System.Text.Json.JsonSerializer
                        .Deserialize<Dictionary<string, List<string>>>(userRole.Role.Permissions);

                    if (rolePerms == null) continue;

                    foreach (var kvp in rolePerms)
                    {
                        if (!permissions.ContainsKey(kvp.Key))
                            permissions[kvp.Key] = new List<string>();
                        permissions[kvp.Key].AddRange(kvp.Value.Except(permissions[kvp.Key]));
                    }
                }
                catch (System.Text.Json.JsonException) { /* skip bad JSON */ }
            }

            _cachedUser = new CurrentUserContext(
                user.Id,
                user.TenantId,
                user.FirstName,
                user.LastName,
                user.Email,
                user.IsTenantAdmin,
                permissions
            );

            return _cachedUser;
        }
    }
}


// =====================================================================
// ClaimsTransformer.cs  — ADD THIS EARLY-EXIT CHECK
// Location: MerkaiCRM.Application/Authorization/ClaimsTransformer.cs
//
// The transformer fires on EVERY request including unauthenticated ones
// (swagger redirect, static files etc). Without this check it tries to
// load the user from an empty/anonymous principal → Guid.Empty → crash.
//
// ADD these lines at the TOP of TransformAsync(), before any DB call:
// =====================================================================
/*
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        // ✅ ADD THIS BLOCK — bail out for unauthenticated/anonymous requests
        if (principal.Identity == null || !principal.Identity.IsAuthenticated)
        {
            _logger.LogDebug("ClaimsTransformer: skipping anonymous request");
            return principal;
        }

        // ... rest of your existing code unchanged
    }
*/

// =====================================================================
// appsettings.Development.json — VERIFY this structure exists
// Both Web project and API project need the SAME section:
// =====================================================================
/*
{
  "DevelopmentTenantContext": {
    "TenantId": "YOUR-REAL-TENANT-GUID-HERE",
    "UserId":   "YOUR-REAL-USER-GUID-HERE"
  }
}
*/
