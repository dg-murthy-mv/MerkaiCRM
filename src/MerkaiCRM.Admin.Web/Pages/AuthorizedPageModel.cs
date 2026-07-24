// FILE: MerkaiCRM.Admin.Web/Pages/AuthorizedPageModel.cs
// REPLACE YOUR EXISTING AuthorizedPageModel.cs

using MerkaiCRM.Application.Authorization;
using MerkaiCRM.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MerkaiCRM.Admin.Web.Pages
{
    public abstract class AuthorizedPageModel : PageModel
    {
        protected readonly IAuthorizationService AuthorizationService;
        protected readonly ICurrentUserService CurrentUserService;
        protected readonly ILogger Logger;

        protected AuthorizedPageModel(
            IAuthorizationService authorizationService,
            ICurrentUserService currentUserService,
            ILogger logger)
        {
            AuthorizationService = authorizationService;
            CurrentUserService = currentUserService;
            Logger = logger;
        }

        // Module name - override in derived classes
        protected abstract string ModuleName { get; }

        // Permission check methods using policies
        protected async Task<bool> CanCreateAsync()
        {
            var policy = GetPolicy(Actions.Create);
            var result = await AuthorizationService.AuthorizeAsync(User, policy);
            return result.Succeeded;
        }

        protected async Task<bool> CanReadAsync()
        {
            var policy = GetPolicy(Actions.Read);
            var result = await AuthorizationService.AuthorizeAsync(User, policy);
            return result.Succeeded;
        }

        protected async Task<bool> CanUpdateAsync()
        {
            var policy = GetPolicy(Actions.Update);
            var result = await AuthorizationService.AuthorizeAsync(User, policy);
            return result.Succeeded;
        }

        protected async Task<bool> CanDeleteAsync()
        {
            var policy = GetPolicy(Actions.Delete);
            var result = await AuthorizationService.AuthorizeAsync(User, policy);
            return result.Succeeded;
        }

        // Validate permission (redirects to access denied if no access)
        protected async Task<IActionResult?> ValidatePermissionAsync(string action)
        {
            // TenantAdmin has full access to everything — bypass individual permission checks
            var isTenantAdmin = User.FindFirst("IsTenantAdmin")?.Value;
            if (isTenantAdmin == "true" || isTenantAdmin == "True")
                return null;

            var result = await AuthorizationService.AuthorizeAsync(User, null, $"{ModuleName}.{action}");
            if (!result.Succeeded)
            {
                Logger.LogWarning("❌ Access denied (missing permission: {Module}.{Action}) for user {Email} (ID: {UserId})",
                    ModuleName, action,
                    User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value,
                    User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value);
                return RedirectToPage("/AccessDenied");
            }
            return null;
        }

        // Get policy name based on module and action
        private string GetPolicy(string action)
        {
            return $"{ModuleName}.{action}";
        }

        // Properties for UI (exposed to Razor pages)
        public bool CanCreate { get; set; }
        public bool CanRead { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }

        // Initialize permissions in OnGet
        protected async Task InitializePermissionsAsync()
        {
            CanCreate = await CanCreateAsync();
            CanRead = await CanReadAsync();
            CanUpdate = await CanUpdateAsync();
            CanDelete = await CanDeleteAsync();
        }
    }
}
