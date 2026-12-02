using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Models.Administration;
using DemoMVC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Controllers;

[Authorize(Roles = RolePermissionService.AdminRoleName)]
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
        var role = await GetRoleAsync(roleId);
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
    public async Task<IActionResult> Save(RolePermissionsViewModel input)
    {
        var role = string.IsNullOrWhiteSpace(input.RoleId)
            ? null
            : await _roleManager.FindByIdAsync(input.RoleId);
        if (role is null)
        {
            return NotFound();
        }

        if (string.Equals(
                role.Name,
                RolePermissionService.AdminRoleName,
                StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] =
                "Quyền của Role Admin được đồng bộ tự động và không thể thay đổi thủ công.";
            return RedirectToAction(nameof(Index), new { roleId = role.Id });
        }

        var validActionKeys = _actionCatalog.GetProtectedActions()
            .Select(action => action.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selectedKeys = input.SelectedActionKeys
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (selectedKeys.Any(key => !validActionKeys.Contains(key)))
        {
            TempData["ErrorMessage"] = "Danh sách quyền chứa action không hợp lệ; không có thay đổi nào được lưu.";
            return RedirectToAction(nameof(Index), new { roleId = role.Id });
        }

        var existing = await _identityContext.RoleActionPermissions
            .Where(permission => permission.RoleId == role.Id)
            .ToListAsync();
        var existingKeys = existing
            .Select(permission => permission.ActionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _identityContext.RoleActionPermissions.RemoveRange(
            existing.Where(permission => !selectedKeys.Contains(permission.ActionKey)));

        var actionsByKey = _actionCatalog.GetProtectedActions()
            .ToDictionary(action => action.ActionKey, StringComparer.OrdinalIgnoreCase);
        foreach (var key in selectedKeys.Where(key => !existingKeys.Contains(key)))
        {
            var action = actionsByKey[key];
            _identityContext.RoleActionPermissions.Add(new RoleActionPermission
            {
                RoleId = role.Id,
                ActionKey = action.ActionKey,
                ControllerName = action.ControllerName,
                ActionName = action.ActionName
            });
        }

        await _identityContext.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Đã lưu quyền cho Role '{role.Name}'.";
        return RedirectToAction(nameof(Index), new { roleId = role.Id });
    }

    private async Task<IdentityRole?> GetRoleAsync(string? roleId)
    {
        if (!string.IsNullOrWhiteSpace(roleId))
        {
            return await _roleManager.FindByIdAsync(roleId);
        }

        return await _roleManager.Roles
            .OrderBy(role => role.Name)
            .FirstOrDefaultAsync();
    }

    private async Task<RolePermissionsViewModel> BuildViewModelAsync(IdentityRole role)
    {
        var granted = await _rolePermissionService.GetRoleActionKeysAsync(role.Id);
        var actions = _actionCatalog.GetProtectedActions();
        var isAdmin = string.Equals(
            role.Name,
            RolePermissionService.AdminRoleName,
            StringComparison.OrdinalIgnoreCase);

        return new RolePermissionsViewModel
        {
            RoleId = role.Id,
            RoleName = role.Name ?? string.Empty,
            IsSystemRole = isAdmin,
            Roles = await _roleManager.Roles
                .OrderBy(item => item.Name)
                .Select(item => new RoleOptionViewModel
                {
                    Id = item.Id,
                    Name = item.Name!,
                    IsSelected = item.Id == role.Id
                })
                .ToListAsync(),
            SelectedActionKeys = granted.ToList(),
            Actions = actions.Select(action => new RoleActionPermissionViewModel
            {
                ActionKey = action.ActionKey,
                ControllerName = action.ControllerName,
                ActionName = action.ActionName,
                IsGranted = isAdmin || granted.Contains(action.ActionKey)
            }).ToList()
        };
    }
}
