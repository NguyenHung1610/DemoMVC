using System.Security.Claims;
using DemoMVC.Authorization;
using DemoMVC.Data;
using DemoMVC.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DemoMVC.Services;

public sealed record RolePermissionUpdateSummary(
    int AddedCount,
    int RemovedCount,
    int TotalGrantedCount);

/// <summary>
/// Dịch vụ kiểm tra và quản lý phân quyền động theo Role -> Controller.Action,
/// tích hợp IMemoryCache và cơ chế làm mới cache tức thì khi thay đổi Role/Quyền.
/// </summary>
public sealed class RolePermissionService
{
    public const string AdminRoleName = SystemRoles.Admin;
    private const string CacheVersionKey = "RolePermissionService:Version";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);

    private readonly IdentityContext _identityContext;
    private readonly IMemoryCache? _memoryCache;

    public RolePermissionService(
        IdentityContext identityContext,
        IMemoryCache? memoryCache = null)
    {
        _identityContext = identityContext;
        _memoryCache = memoryCache;
    }

    public Task<bool> HasPermissionAsync(
        ClaimsPrincipal user,
        string controllerName,
        string actionName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(controllerName) || string.IsNullOrWhiteSpace(actionName))
        {
            return Task.FromResult(false);
        }

        return HasPermissionAsync(
            user,
            AppPermissions.BuildActionKey(controllerName, actionName),
            cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(
        ClaimsPrincipal user,
        string actionKey,
        CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(actionKey))
        {
            return false;
        }

        var normalizedActionKey = actionKey.Trim();

        // Hỗ trợ kiểm tra Claim quyền trực tiếp nếu có gắn trên ClaimsPrincipal
        if (user.HasClaim(claim =>
                string.Equals(claim.Type, AppPermissions.ClaimType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(claim.Value, normalizedActionKey, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var snapshot = await GetUserPermissionSnapshotAsync(userId, cancellationToken);
        return snapshot.IsAdmin || snapshot.ActionKeys.Contains(normalizedActionKey);
    }

    public async Task<IReadOnlyList<string>> GetUserRoleNamesAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return [];
        }

        var snapshot = await GetUserPermissionSnapshotAsync(userId, cancellationToken);
        return snapshot.RoleNames;
    }

    public async Task<HashSet<string>> GetRoleActionKeysAsync(
        string roleId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleId))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        if (_memoryCache is null)
        {
            return await LoadRoleActionKeysAsync(roleId, cancellationToken);
        }

        var version = GetOrCreateCacheVersion();
        var cacheKey = $"RolePermissionService:{version}:Role:{roleId}";
        var cached = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.SlidingExpiration = CacheDuration;
            return await LoadRoleActionKeysAsync(roleId, cancellationToken);
        });

        return cached is not null
            ? new HashSet<string>(cached, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<RolePermissionUpdateSummary> UpdateRolePermissionsAsync(
        IdentityRole role,
        IEnumerable<string> selectedActionKeys,
        IReadOnlyList<MvcActionPermissionDescriptor> catalogActions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(catalogActions);

        var actionsByKey = catalogActions
            .ToDictionary(action => action.ActionKey, StringComparer.OrdinalIgnoreCase);

        var normalizedSelected = (selectedActionKeys ?? [])
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key.Trim())
            .Where(actionsByKey.ContainsKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existingPermissions = await _identityContext.RoleActionPermissions
            .Where(permission => permission.RoleId == role.Id)
            .ToListAsync(cancellationToken);

        var toRemove = existingPermissions
            .Where(permission => !normalizedSelected.Contains(permission.ActionKey))
            .ToList();

        if (toRemove.Count > 0)
        {
            _identityContext.RoleActionPermissions.RemoveRange(toRemove);
        }

        var existingValidKeys = existingPermissions
            .Where(permission => normalizedSelected.Contains(permission.ActionKey))
            .Select(permission => permission.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedCount = 0;
        foreach (var key in normalizedSelected.Where(key => !existingValidKeys.Contains(key)))
        {
            var descriptor = actionsByKey[key];
            _identityContext.RoleActionPermissions.Add(new RoleActionPermission
            {
                RoleId = role.Id,
                ActionKey = descriptor.ActionKey,
                ControllerName = descriptor.ControllerName,
                ActionName = descriptor.ActionName
            });
            addedCount++;
        }

        await _identityContext.SaveChangesAsync(cancellationToken);
        InvalidateCache();

        return new RolePermissionUpdateSummary(
            AddedCount: addedCount,
            RemovedCount: toRemove.Count,
            TotalGrantedCount: normalizedSelected.Count);
    }

    /// <summary>
    /// Làm mới toàn bộ cache quyền ngay lập tức sau khi chỉnh sửa Role, gán Role cho User hoặc lưu Phân quyền.
    /// </summary>
    public void InvalidateCache()
    {
        _memoryCache?.Set(CacheVersionKey, Guid.NewGuid().ToString("N"));
    }

    private string GetOrCreateCacheVersion()
    {
        return _memoryCache!.GetOrCreate(CacheVersionKey, _ => Guid.NewGuid().ToString("N"))!;
    }

    private async Task<UserPermissionSnapshot> GetUserPermissionSnapshotAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        if (_memoryCache is null)
        {
            return await LoadUserPermissionSnapshotAsync(userId, cancellationToken);
        }

        var version = GetOrCreateCacheVersion();
        var cacheKey = $"RolePermissionService:{version}:User:{userId}";
        return (await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.SlidingExpiration = CacheDuration;
            return await LoadUserPermissionSnapshotAsync(userId, cancellationToken);
        }))!;
    }

    private async Task<UserPermissionSnapshot> LoadUserPermissionSnapshotAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var assignedRoles = await (
            from userRole in _identityContext.UserRoles.AsNoTracking()
            join role in _identityContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where userRole.UserId == userId
            select new { role.Id, role.Name, role.NormalizedName }
        ).ToListAsync(cancellationToken);

        if (assignedRoles.Count == 0)
        {
            return UserPermissionSnapshot.Empty;
        }

        var roleNames = assignedRoles
            .Where(role => !string.IsNullOrWhiteSpace(role.Name))
            .Select(role => role.Name!)
            .OrderBy(name => SystemRoles.IsSystemRole(name) ? 0 : 1)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var isAdmin = assignedRoles.Any(role =>
            string.Equals(role.NormalizedName, SystemRoles.Admin.ToUpperInvariant(), StringComparison.OrdinalIgnoreCase) ||
            SystemRoles.IsSystemRole(role.Name));

        if (isAdmin)
        {
            return new UserPermissionSnapshot(
                IsAdmin: true,
                RoleNames: roleNames,
                ActionKeys: new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        var roleIds = assignedRoles.Select(role => role.Id).ToArray();
        var actionKeys = await _identityContext.RoleActionPermissions
            .AsNoTracking()
            .Where(permission => roleIds.Contains(permission.RoleId))
            .Select(permission => permission.ActionKey)
            .ToListAsync(cancellationToken);

        return new UserPermissionSnapshot(
            IsAdmin: false,
            RoleNames: roleNames,
            ActionKeys: actionKeys.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private async Task<HashSet<string>> LoadRoleActionKeysAsync(
        string roleId,
        CancellationToken cancellationToken)
    {
        var actionKeys = await _identityContext.RoleActionPermissions
            .AsNoTracking()
            .Where(permission => permission.RoleId == roleId)
            .Select(permission => permission.ActionKey)
            .ToListAsync(cancellationToken);

        return actionKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record UserPermissionSnapshot(
        bool IsAdmin,
        IReadOnlyList<string> RoleNames,
        HashSet<string> ActionKeys)
    {
        public static UserPermissionSnapshot Empty { get; } = new(
            IsAdmin: false,
            RoleNames: [],
            ActionKeys: new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }
}
