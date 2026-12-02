using DemoMVC.Authorization;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Models.Administration;
using DemoMVC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Controllers;

[Authorize]
public sealed class RolePermissionsController : Controller
{
    private readonly IdentityContext _identityContext;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly RolePermissionService _rolePermissionService;
    private readonly MvcActionCatalogService _actionCatalog;

    public RolePermissionsController(
        IdentityContext identityContext,
        RoleManager<IdentityRole> roleManager,
        RolePermissionService rolePermissionService,
        MvcActionCatalogService actionCatalog)
    {
        _identityContext = identityContext;
        _roleManager = roleManager;
        _rolePermissionService = rolePermissionService;
        _actionCatalog = actionCatalog;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? roleId)
    {
        var role = await ResolveSelectedRoleAsync(roleId);
        if (!string.IsNullOrWhiteSpace(roleId) && role is null)
        {
            return NotFound();
        }

        return role is null
            ? View(new RolePermissionsViewModel())
            : View(await BuildViewModelAsync(role));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(RolePermissionsViewModel? input)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.RoleId))
        {
            TempData["ErrorMessage"] = "Vui lòng chọn một Role hợp lệ để lưu phân quyền.";
            return RedirectToAction(nameof(Index));
        }

        var role = await _roleManager.FindByIdAsync(input.RoleId);
        if (role is null)
        {
            return NotFound();
        }

        if (SystemRoles.IsSystemRole(role.Name))
        {
            TempData["ErrorMessage"] =
                $"Quyền của Role '{SystemRoles.Admin}' luôn đạt 100% và được hệ thống đồng bộ tự động, không chỉnh sửa thủ công.";
            return RedirectToAction(nameof(Index), new { roleId = role.Id });
        }

        var catalogActions = _actionCatalog.GetProtectedActions();
        var validActionKeys = catalogActions
            .Select(action => action.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var selectedKeys = (input.SelectedActionKeys ?? [])
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var invalidKeys = selectedKeys
            .Where(key => !validActionKeys.Contains(key))
            .ToList();

        if (invalidKeys.Count > 0)
        {
            TempData["ErrorMessage"] =
                $"Danh sách gửi lên chứa Action không hợp lệ ({string.Join(", ", invalidKeys)}); không có thay đổi nào được lưu.";
            return RedirectToAction(nameof(Index), new { roleId = role.Id });
        }

        var summary = await _rolePermissionService.UpdateRolePermissionsAsync(
            role,
            selectedKeys,
            catalogActions,
            HttpContext.RequestAborted);

        TempData["SuccessMessage"] =
            $"Đã lưu phân quyền cho Role '{role.Name}': đang cấp {summary.TotalGrantedCount}/{catalogActions.Count} quyền " +
            $"(thêm mới {summary.AddedCount}, gỡ bỏ {summary.RemovedCount}).";
        return RedirectToAction(nameof(Index), new { roleId = role.Id });
    }

    private async Task<IdentityRole?> ResolveSelectedRoleAsync(string? roleId)
    {
        if (!string.IsNullOrWhiteSpace(roleId))
        {
            return await _roleManager.FindByIdAsync(roleId);
        }

        var allRoles = await _roleManager.Roles
            .OrderBy(role => role.Name)
            .ToListAsync();

        // Ưu tiên chọn Role nghiệp vụ đầu tiên (không phải Admin) để quản trị viên cấu hình ngay, nếu chưa có thì chọn Admin
        return allRoles.FirstOrDefault(role => !SystemRoles.IsSystemRole(role.Name))
               ?? allRoles.FirstOrDefault();
    }

    private async Task<RolePermissionsViewModel> BuildViewModelAsync(IdentityRole selectedRole)
    {
        var granted = await _rolePermissionService.GetRoleActionKeysAsync(
            selectedRole.Id,
            HttpContext.RequestAborted);
        var groupedCatalog = _actionCatalog.GetGroupedProtectedActions();
        var isSystemRole = SystemRoles.IsSystemRole(selectedRole.Name);

        var allRoles = await _roleManager.Roles
            .AsNoTracking()
            .ToListAsync();

        var userCountsByRoleId = await _identityContext.UserRoles
            .AsNoTracking()
            .GroupBy(userRole => userRole.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.RoleId, item => item.Count);

        var permissionCountsByRoleId = await _identityContext.RoleActionPermissions
            .AsNoTracking()
            .GroupBy(permission => permission.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.RoleId, item => item.Count);

        var totalActionsCount = groupedCatalog.Sum(group => group.Actions.Count);

        var controllerGroups = groupedCatalog
            .Select(group => new ControllerPermissionGroupViewModel
            {
                ControllerName = group.ControllerName,
                ControllerDisplayName = group.ControllerDisplayName,
                Actions = group.Actions.Select(action => new RoleActionPermissionViewModel
                {
                    ActionKey = action.ActionKey,
                    ControllerName = action.ControllerName,
                    ControllerDisplayName = action.ControllerDisplayName,
                    ActionName = action.ActionName,
                    DisplayName = action.DisplayName,
                    OperationType = action.OperationType,
                    OperationLabel = action.OperationLabel,
                    HttpMethods = action.HttpMethods,
                    IsGranted = isSystemRole || granted.Contains(action.ActionKey)
                }).ToList()
            })
            .ToList();

        var flatActions = controllerGroups
            .SelectMany(group => group.Actions)
            .ToList();

        return new RolePermissionsViewModel
        {
            RoleId = selectedRole.Id,
            RoleName = selectedRole.Name ?? string.Empty,
            RoleDescription = SystemRoles.GetDescription(selectedRole.Name),
            IsSystemRole = isSystemRole,
            AssignedUserCount = userCountsByRoleId.GetValueOrDefault(selectedRole.Id, 0),
            Roles = allRoles
                .Where(role => !string.IsNullOrWhiteSpace(role.Name))
                .Select(role =>
                {
                    var name = role.Name!;
                    var isAdmin = SystemRoles.IsSystemRole(name);
                    return new RoleOptionViewModel
                    {
                        Id = role.Id,
                        Name = name,
                        Description = SystemRoles.GetDescription(name),
                        IsSystemRole = isAdmin,
                        UserCount = userCountsByRoleId.GetValueOrDefault(role.Id, 0),
                        PermissionCount = isAdmin
                            ? totalActionsCount
                            : permissionCountsByRoleId.GetValueOrDefault(role.Id, 0),
                        IsSelected = string.Equals(role.Id, selectedRole.Id, StringComparison.Ordinal)
                    };
                })
                .OrderBy(role => role.IsSystemRole ? 1 : 0)
                .ThenBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            SelectedActionKeys = flatActions
                .Where(action => action.IsGranted)
                .Select(action => action.ActionKey)
                .ToList(),
            Actions = flatActions,
            ControllerGroups = controllerGroups
        };
    }
}
