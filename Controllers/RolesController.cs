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
public sealed class RolesController : Controller
{
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IdentityContext _identityContext;
    private readonly MvcActionCatalogService _actionCatalog;
    private readonly RolePermissionService _rolePermissionService;

    public RolesController(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        IdentityContext identityContext,
        MvcActionCatalogService actionCatalog,
        RolePermissionService rolePermissionService)
    {
        _roleManager = roleManager;
        _userManager = userManager;
        _identityContext = identityContext;
        _actionCatalog = actionCatalog;
        _rolePermissionService = rolePermissionService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var roles = await _roleManager.Roles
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

        var totalCatalogActions = _actionCatalog.GetProtectedActions().Count;

        var model = roles
            .Select(role =>
            {
                var roleName = role.Name ?? string.Empty;
                var isSystem = SystemRoles.IsSystemRole(roleName);
                return new RoleListItemViewModel
                {
                    Id = role.Id,
                    Name = roleName,
                    NormalizedName = role.NormalizedName ?? roleName.ToUpperInvariant(),
                    Description = SystemRoles.GetDescription(roleName),
                    UserCount = userCountsByRoleId.GetValueOrDefault(role.Id, 0),
                    PermissionCount = isSystem
                        ? totalCatalogActions
                        : permissionCountsByRoleId.GetValueOrDefault(role.Id, 0),
                    TotalCatalogActions = totalCatalogActions,
                    IsSystemRole = isSystem
                };
            })
            .OrderByDescending(role => role.IsSystemRole)
            .ThenBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return View(model);
    }

    [HttpGet]
    public IActionResult Create() => View(new RoleEditViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoleEditViewModel? input)
    {
        input ??= new RoleEditViewModel();
        input.Name = input.Name?.Trim() ?? string.Empty;

        await ValidateRoleNameAsync(input.Name, currentRoleId: null);
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var role = new IdentityRole(input.Name);
        var result = await _roleManager.CreateAsync(role);
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return View(input);
        }

        _rolePermissionService.InvalidateCache();
        TempData["SuccessMessage"] = $"Đã tạo mới Role '{input.Name}' thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (SystemRoles.IsSystemRole(role.Name))
        {
            TempData["ErrorMessage"] =
                $"Không thể chỉnh sửa tên của Role quản trị hệ thống mặc định ({SystemRoles.Admin}).";
            return RedirectToAction(nameof(Index));
        }

        return View(new RoleEditViewModel
        {
            Id = role.Id,
            Name = role.Name ?? string.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RoleEditViewModel? input)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.Id))
        {
            return NotFound();
        }

        var role = await _roleManager.FindByIdAsync(input.Id);
        if (role is null)
        {
            return NotFound();
        }

        if (SystemRoles.IsSystemRole(role.Name))
        {
            TempData["ErrorMessage"] =
                $"Không thể chỉnh sửa tên của Role quản trị hệ thống mặc định ({SystemRoles.Admin}).";
            return RedirectToAction(nameof(Index));
        }

        var oldName = role.Name ?? string.Empty;
        input.Name = input.Name?.Trim() ?? string.Empty;

        await ValidateRoleNameAsync(input.Name, currentRoleId: role.Id);
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        if (string.Equals(oldName, input.Name, StringComparison.Ordinal))
        {
            TempData["SuccessMessage"] = $"Tên Role '{input.Name}' không thay đổi.";
            return RedirectToAction(nameof(Index));
        }

        var setNameResult = await _roleManager.SetRoleNameAsync(role, input.Name);
        if (setNameResult.Succeeded)
        {
            setNameResult = await _roleManager.UpdateAsync(role);
        }

        if (!setNameResult.Succeeded)
        {
            AddIdentityErrors(setNameResult);
            return View(input);
        }

        _rolePermissionService.InvalidateCache();
        TempData["SuccessMessage"] = $"Đã cập nhật tên Role từ '{oldName}' thành '{input.Name}'.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (SystemRoles.IsSystemRole(role.Name))
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role quản trị hệ thống mặc định ({SystemRoles.Admin}).";
            return RedirectToAction(nameof(Index));
        }

        var model = await BuildDeleteModelAsync(role);
        return View(model);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var role = await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (SystemRoles.IsSystemRole(role.Name))
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role quản trị hệ thống mặc định ({SystemRoles.Admin}).";
            return RedirectToAction(nameof(Index));
        }

        var usersInRole = await _userManager.GetUsersInRoleAsync(role.Name!);
        if (usersInRole.Count > 0)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role '{role.Name}' vì đang được gán cho {usersInRole.Count} người dùng. Vui lòng gỡ Role khỏi các tài khoản trước khi xóa.";
            return RedirectToAction(nameof(Delete), new { id = role.Id });
        }

        var permissionCount = await _identityContext.RoleActionPermissions
            .CountAsync(permission => permission.RoleId == role.Id);

        var roleName = role.Name ?? string.Empty;
        var result = await _roleManager.DeleteAsync(role);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role '{roleName}': {string.Join("; ", result.Errors.Select(error => error.Description))}";
            return RedirectToAction(nameof(Index));
        }

        _rolePermissionService.InvalidateCache();
        TempData["SuccessMessage"] = permissionCount > 0
            ? $"Đã xóa Role '{roleName}' cùng {permissionCount} quyền truy cập được gán cho Role này."
            : $"Đã xóa Role '{roleName}' thành công.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<RoleListItemViewModel> BuildDeleteModelAsync(IdentityRole role)
    {
        var roleName = role.Name ?? string.Empty;
        var users = await _userManager.GetUsersInRoleAsync(roleName);
        var permissionCount = await _identityContext.RoleActionPermissions
            .AsNoTracking()
            .CountAsync(permission => permission.RoleId == role.Id);

        return new RoleListItemViewModel
        {
            Id = role.Id,
            Name = roleName,
            NormalizedName = role.NormalizedName ?? roleName.ToUpperInvariant(),
            Description = SystemRoles.GetDescription(roleName),
            UserCount = users.Count,
            PermissionCount = permissionCount,
            TotalCatalogActions = _actionCatalog.GetProtectedActions().Count,
            IsSystemRole = SystemRoles.IsSystemRole(roleName),
            SampleUsers = users
                .Select(user => user.Email ?? user.UserName ?? user.Id)
                .OrderBy(email => email, StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToArray()
        };
    }

    private async Task ValidateRoleNameAsync(string name, string? currentRoleId)
    {
        ModelState.Remove(nameof(RoleEditViewModel.Name));

        if (string.IsNullOrWhiteSpace(name))
        {
            ModelState.AddModelError(nameof(RoleEditViewModel.Name), "Tên Role không được để trống.");
            return;
        }

        if (name.Length > 256)
        {
            ModelState.AddModelError(nameof(RoleEditViewModel.Name), "Tên Role không được vượt quá 256 ký tự.");
            return;
        }

        var existingRole = await _roleManager.FindByNameAsync(name);
        if (existingRole is not null && !string.Equals(existingRole.Id, currentRoleId, StringComparison.Ordinal))
        {
            ModelState.AddModelError(
                nameof(RoleEditViewModel.Name),
                $"Role '{existingRole.Name}' đã tồn tại trong hệ thống (không phân biệt hoa thường).");
        }
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            var message = error.Code switch
            {
                "DuplicateRoleName" => "Tên Role này đã tồn tại trong hệ thống.",
                "InvalidRoleName" => "Tên Role không hợp lệ.",
                _ => error.Description
            };
            ModelState.AddModelError(nameof(RoleEditViewModel.Name), message);
        }
    }
}
