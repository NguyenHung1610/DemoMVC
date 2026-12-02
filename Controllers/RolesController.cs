using DemoMVC.Models.Administration;
using DemoMVC.Models;
using DemoMVC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Controllers;

[Authorize(Roles = RolePermissionService.AdminRoleName)]
public sealed class RolesController : Controller
{
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public RolesController(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager)
    {
        _roleManager = roleManager;
        _userManager = userManager;
    }

    public async Task<IActionResult> Index()
    {
        var roles = await _roleManager.Roles
            .OrderBy(role => role.Name)
            .ToListAsync();
        var model = new List<RoleListItemViewModel>();

        foreach (var role in roles)
        {
            model.Add(new RoleListItemViewModel
            {
                Id = role.Id,
                Name = role.Name ?? string.Empty,
                UserCount = (await _userManager.GetUsersInRoleAsync(role.Name!)).Count,
                IsSystemRole = string.Equals(
                    role.Name,
                    RolePermissionService.AdminRoleName,
                    StringComparison.OrdinalIgnoreCase)
            });
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult Create() => View(new RoleEditViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoleEditViewModel input)
    {
        input.Name = input.Name?.Trim() ?? string.Empty;
        ValidateRoleName(input.Name);
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var result = await _roleManager.CreateAsync(new IdentityRole(input.Name));
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return View(input);
        }

        TempData["SuccessMessage"] = $"Đã tạo Role '{input.Name}'.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id)
    {
        var role = string.IsNullOrWhiteSpace(id) ? null : await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (IsAdminRole(role))
        {
            TempData["ErrorMessage"] = "Không thể đổi tên Role quản trị mặc định.";
            return RedirectToAction(nameof(Index));
        }

        return View(new RoleEditViewModel { Id = role.Id, Name = role.Name ?? string.Empty });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RoleEditViewModel input)
    {
        var role = string.IsNullOrWhiteSpace(input.Id)
            ? null
            : await _roleManager.FindByIdAsync(input.Id);
        if (role is null)
        {
            return NotFound();
        }

        if (IsAdminRole(role))
        {
            TempData["ErrorMessage"] = "Không thể đổi tên Role quản trị mặc định.";
            return RedirectToAction(nameof(Index));
        }

        input.Name = input.Name?.Trim() ?? string.Empty;
        ValidateRoleName(input.Name);
        if (!ModelState.IsValid)
        {
            return View(input);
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

        TempData["SuccessMessage"] = $"Đã cập nhật Role thành '{input.Name}'.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(string? id)
    {
        var role = string.IsNullOrWhiteSpace(id) ? null : await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (IsAdminRole(role))
        {
            TempData["ErrorMessage"] = "Không thể xóa Role quản trị mặc định.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["UserCount"] = (await _userManager.GetUsersInRoleAsync(role.Name!)).Count;
        return View(new RoleListItemViewModel { Id = role.Id, Name = role.Name ?? string.Empty });
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(string id)
    {
        var role = await _roleManager.FindByIdAsync(id);
        if (role is null)
        {
            return NotFound();
        }

        if (IsAdminRole(role))
        {
            TempData["ErrorMessage"] = "Không thể xóa Role quản trị mặc định.";
            return RedirectToAction(nameof(Index));
        }

        var users = await _userManager.GetUsersInRoleAsync(role.Name!);
        if (users.Count > 0)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role '{role.Name}' vì đang được gán cho {users.Count} tài khoản.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _roleManager.DeleteAsync(role);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] =
                $"Không thể xóa Role: {string.Join("; ", result.Errors.Select(error => error.Description))}";
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = $"Đã xóa Role '{role.Name}'.";
        return RedirectToAction(nameof(Index));
    }

    private void ValidateRoleName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            ModelState.AddModelError(nameof(RoleEditViewModel.Name), "Tên Role không được để trống.");
        }
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            var message = error.Code is "DuplicateRoleName"
                ? "Tên Role này đã tồn tại."
                : error.Description;
            ModelState.AddModelError(nameof(RoleEditViewModel.Name), message);
        }
    }

    private static bool IsAdminRole(IdentityRole role)
    {
        return string.Equals(
            role.Name,
            RolePermissionService.AdminRoleName,
            StringComparison.OrdinalIgnoreCase);
    }
}
