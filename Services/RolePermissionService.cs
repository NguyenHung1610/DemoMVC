using System.Security.Claims;
using DemoMVC.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Services;

public sealed class RolePermissionService
{
    public const string AdminRoleName = "Admin";

    private readonly IdentityContext _identityContext;

    public RolePermissionService(IdentityContext identityContext)
    {
        _identityContext = identityContext;
    }

    public async Task<bool> HasPermissionAsync(ClaimsPrincipal user, string actionKey)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var roleIds = _identityContext.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .Select(userRole => userRole.RoleId);

        var administratorRoleId = await _identityContext.Roles
            .Where(role => role.NormalizedName == AdminRoleName.ToUpperInvariant())
            .Select(role => role.Id)
            .FirstOrDefaultAsync();
        if (administratorRoleId is not null &&
            await roleIds.AnyAsync(roleId => roleId == administratorRoleId))
        {
            return true;
        }

        return await _identityContext.RoleActionPermissions
            .AnyAsync(permission =>
                permission.ActionKey == actionKey &&
                roleIds.Contains(permission.RoleId));
    }

    public async Task<HashSet<string>> GetRoleActionKeysAsync(string roleId)
    {
        var actionKeys = await _identityContext.RoleActionPermissions
            .Where(permission => permission.RoleId == roleId)
            .Select(permission => permission.ActionKey)
            .ToListAsync();
        return actionKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
