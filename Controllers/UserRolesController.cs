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
public sealed class UserRolesController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IdentityContext _identityContext;
    private readonly MvcActionCatalogService _actionCatalog;
    private readonly RolePermissionService _rolePermissionService;

    public UserRolesController(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        SignInManager<ApplicationUser> signInManager,
        IdentityContext identityContext,
        MvcActionCatalogService actionCatalog,
        RolePermissionService rolePermissionService)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _signInManager = signInManager;
        _identityContext = identityContext;
        _actionCatalog = actionCatalog;
        _rolePermissionService = rolePermissionService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, string? roleFilter)
    {
        search = search?.Trim() ?? string.Empty;
        roleFilter = roleFilter?.Trim() ?? string.Empty;

        var usersQuery = _userManager.Users.AsNoTracking().AsQueryable();
        if (search.Length > 0)
        {
            usersQuery = usersQuery.Where(user =>
                (user.Email != null && user.Email.Contains(search)) ||
                (user.UserName != null && user.UserName.Contains(search)));
        }

        var users = await usersQuery
            .OrderBy(user => user.Email ?? user.UserName)
            .ToListAsync();

        var allRoles = await _roleManager.Roles
            .AsNoTracking()
            .OrderBy(role => role.Name)
            .ToListAsync();

        var roleNameById = allRoles
            .Where(role => !string.IsNullOrWhiteSpace(role.Name))
            .ToDictionary(role => role.Id, role => role.Name!);

        var userRolePairs = await _identityContext.UserRoles
            .AsNoTracking()
            .ToListAsync();

        var rolesByUserId = userRolePairs
            .Where(pair => roleNameById.ContainsKey(pair.RoleId))
            .GroupBy(pair => pair.UserId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(pair => roleNameById[pair.RoleId])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(SystemRoles.IsSystemRole)
                    .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray());

        var currentUserId = _userManager.GetUserId(User);
        var now = DateTimeOffset.UtcNow;

        var userItems = users
            .Select(user => new UserRoleListItemViewModel
            {
                UserId = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                EmailConfirmed = user.EmailConfirmed,
                IsLockedOut = user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd.Value > now,
                IsCurrentUser = string.Equals(user.Id, currentUserId, StringComparison.Ordinal),
                Roles = rolesByUserId.GetValueOrDefault(user.Id, [])
            })
            .Where(item => string.IsNullOrWhiteSpace(roleFilter) ||
                           (string.Equals(roleFilter, "__NONE__", StringComparison.OrdinalIgnoreCase)
                               ? item.Roles.Count == 0
                               : item.Roles.Contains(roleFilter, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        var viewModel = new UserRolesIndexViewModel
        {
            SearchTerm = search,
            RoleFilter = roleFilter,
            AvailableRoles = allRoles
                .Where(role => !string.IsNullOrWhiteSpace(role.Name))
                .Select(role => role.Name!)
                .OrderByDescending(SystemRoles.IsSystemRole)
                .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            Users = userItems
        };

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        var model = await BuildEditModelAsync(user, currentRoles, currentRoles);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UserRoleEditViewModel? input)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.UserId))
        {
            TempData["ErrorMessage"] = "Thông tin người dùng cần cập nhật không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _userManager.FindByIdAsync(input.UserId);
        if (user is null)
        {
            return NotFound();
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        var availableRoles = await _roleManager.Roles
            .AsNoTracking()
            .Where(role => role.Name != null)
            .Select(role => role.Name!)
            .ToListAsync();

        var canonicalRoleNames = availableRoles
            .ToDictionary(name => name, name => name, StringComparer.OrdinalIgnoreCase);

        var rawSelected = (input.SelectedRoles ?? [])
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var invalidRoles = rawSelected
            .Where(role => !canonicalRoleNames.ContainsKey(role))
            .ToList();

        if (invalidRoles.Count > 0)
        {
            ModelState.AddModelError(
                nameof(input.SelectedRoles),
                $"Phát hiện Role không tồn tại trong hệ thống: {string.Join(", ", invalidRoles)}.");
        }

        var selectedRoles = rawSelected
            .Where(canonicalRoleNames.ContainsKey)
            .Select(role => canonicalRoleNames[role])
            .ToList();

        // Bảo vệ không cho phép gỡ Role Admin khỏi quản trị viên cuối cùng
        if (currentRoles.Contains(SystemRoles.Admin, StringComparer.OrdinalIgnoreCase) &&
            !selectedRoles.Contains(SystemRoles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            var admins = await _userManager.GetUsersInRoleAsync(SystemRoles.Admin);
            if (admins.Count <= 1)
            {
                ModelState.AddModelError(
                    nameof(input.SelectedRoles),
                    $"Không thể gỡ Role '{SystemRoles.Admin}' khỏi tài khoản quản trị viên duy nhất còn lại trong hệ thống.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(await BuildEditModelAsync(user, currentRoles, selectedRoles));
        }

        var rolesToAdd = selectedRoles
            .Except(currentRoles, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var rolesToRemove = currentRoles
            .Except(selectedRoles, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (rolesToAdd.Length == 0 && rolesToRemove.Length == 0)
        {
            TempData["SuccessMessage"] =
                $"Danh sách Role của tài khoản '{user.Email ?? user.UserName}' không có thay đổi.";
            return RedirectToAction(nameof(Index));
        }

        if (rolesToAdd.Length > 0)
        {
            var addResult = await _userManager.AddToRolesAsync(user, rolesToAdd);
            if (!addResult.Succeeded)
            {
                AddIdentityErrors(addResult);
                return View(await BuildEditModelAsync(user, await _userManager.GetRolesAsync(user), selectedRoles));
            }
        }

        if (rolesToRemove.Length > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
            if (!removeResult.Succeeded)
            {
                AddIdentityErrors(removeResult);
                TempData["ErrorMessage"] =
                    $"Không thể gỡ một số Role: {string.Join("; ", removeResult.Errors.Select(error => error.Description))}";
                return View(await BuildEditModelAsync(user, await _userManager.GetRolesAsync(user), selectedRoles));
            }
        }

        _rolePermissionService.InvalidateCache();

        // Nếu đang cập nhật chính tài khoản đang đăng nhập, làm mới Cookie xác thực để cập nhật Claim Role ngay lập tức
        var currentUserId = _userManager.GetUserId(User);
        if (string.Equals(currentUserId, user.Id, StringComparison.Ordinal))
        {
            await _signInManager.RefreshSignInAsync(user);
        }

        var updatedRolesDisplay = selectedRoles.Count > 0
            ? string.Join(", ", selectedRoles)
            : "Chưa gán Role nào";
        TempData["SuccessMessage"] =
            $"Đã cập nhật Role cho tài khoản '{user.Email ?? user.UserName}' thành công ({updatedRolesDisplay}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmEmail(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return NotFound();
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return NotFound();
        }

        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                TempData["ErrorMessage"] =
                    $"Không thể xác thực email: {string.Join("; ", result.Errors.Select(error => error.Description))}";
                return RedirectToAction(nameof(Index));
            }
        }

        TempData["SuccessMessage"] =
            $"Đã xác thực email cho tài khoản '{user.Email ?? user.UserName}'. Tài khoản có thể đăng nhập ngay.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<UserRoleEditViewModel> BuildEditModelAsync(
        ApplicationUser user,
        IList<string> currentRoles,
        IEnumerable<string> selectedRoles)
    {
        var selectedSet = (selectedRoles ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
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

        return new UserRoleEditViewModel
        {
            UserId = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            EmailConfirmed = user.EmailConfirmed,
            CurrentRoles = currentRoles
                .OrderByDescending(SystemRoles.IsSystemRole)
                .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            SelectedRoles = selectedSet.ToList(),
            AvailableRoles = roles
                .Where(role => !string.IsNullOrWhiteSpace(role.Name))
                .Select(role =>
                {
                    var roleName = role.Name!;
                    var isSystem = SystemRoles.IsSystemRole(roleName);
                    return new RoleOptionViewModel
                    {
                        Id = role.Id,
                        Name = roleName,
                        Description = SystemRoles.GetDescription(roleName),
                        IsSystemRole = isSystem,
                        UserCount = userCountsByRoleId.GetValueOrDefault(role.Id, 0),
                        PermissionCount = isSystem
                            ? totalCatalogActions
                            : permissionCountsByRoleId.GetValueOrDefault(role.Id, 0),
                        IsSelected = selectedSet.Contains(roleName)
                    };
                })
                .OrderByDescending(role => role.IsSystemRole)
                .ThenBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }
}
