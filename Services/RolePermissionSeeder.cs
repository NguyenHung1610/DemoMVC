using DemoMVC.Data;
using DemoMVC.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Services;

public sealed class RolePermissionSeeder
{
    private readonly IdentityContext _identityContext;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly MvcActionCatalogService _actionCatalog;
    private readonly ILogger<RolePermissionSeeder> _logger;

    public RolePermissionSeeder(
        IdentityContext identityContext,
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        MvcActionCatalogService actionCatalog,
        ILogger<RolePermissionSeeder> logger)
    {
        _identityContext = identityContext;
        _roleManager = roleManager;
        _userManager = userManager;
        _actionCatalog = actionCatalog;
        _logger = logger;
    }

    public async Task SeedAsync(IConfiguration configuration)
    {
        var adminRole = await _roleManager.FindByNameAsync(RolePermissionService.AdminRoleName);
        if (adminRole is null)
        {
            var createRoleResult = await _roleManager.CreateAsync(
                new IdentityRole(RolePermissionService.AdminRoleName));
            EnsureSucceeded(createRoleResult, "Could not create the Admin role");
            adminRole = await _roleManager.FindByNameAsync(RolePermissionService.AdminRoleName)
                ?? throw new InvalidOperationException("The Admin role could not be loaded after creation.");
        }

        await SeedAdministratorAccountAsync(configuration);
        await SynchronizeAdminPermissionsAsync(adminRole.Id);
    }

    private async Task SeedAdministratorAccountAsync(IConfiguration configuration)
    {
        var email = configuration["StudentIdentity:DefaultAdmin:Email"] ?? "admin@student.local";
        var password = configuration["StudentIdentity:DefaultAdmin:Password"];
        var admin = await _userManager.FindByEmailAsync(email);

        if (admin is null && !string.IsNullOrWhiteSpace(password))
        {
            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };

            var createUserResult = await _userManager.CreateAsync(admin, password);
            EnsureSucceeded(createUserResult, "Could not create the default administrator account");
            _logger.LogInformation("Created the default administrator account {Email}.", email);
        }
        else if (admin is null)
        {
            _logger.LogWarning(
                "The default administrator account was not seeded. Set StudentIdentity:DefaultAdmin:Password using User Secrets or an environment variable.");
            return;
        }

        if (!await _userManager.IsInRoleAsync(admin, RolePermissionService.AdminRoleName))
        {
            var addToRoleResult = await _userManager.AddToRoleAsync(
                admin,
                RolePermissionService.AdminRoleName);
            EnsureSucceeded(addToRoleResult, "Could not assign the default administrator to Admin");
        }
    }

    private async Task SynchronizeAdminPermissionsAsync(string adminRoleId)
    {
        var actions = _actionCatalog.GetProtectedActions();
        if (actions.Count == 0)
        {
            throw new InvalidOperationException(
                "No protected MVC actions were discovered; refusing to synchronize Admin permissions.");
        }

        var actionKeys = actions
            .Select(action => action.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stalePermissions = await _identityContext.RoleActionPermissions
            .Where(permission => permission.RoleId == adminRoleId)
            .ToListAsync();

        _identityContext.RoleActionPermissions.RemoveRange(
            stalePermissions.Where(permission => !actionKeys.Contains(permission.ActionKey)));

        var existingKeys = stalePermissions
            .Where(permission => actionKeys.Contains(permission.ActionKey))
            .Select(permission => permission.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var action in actions.Where(action => !existingKeys.Contains(action.ActionKey)))
        {
            _identityContext.RoleActionPermissions.Add(new RoleActionPermission
            {
                RoleId = adminRoleId,
                ActionKey = action.ActionKey,
                ControllerName = action.ControllerName,
                ActionName = action.ActionName
            });
        }

        await _identityContext.SaveChangesAsync();
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{message}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
        }
    }
}
