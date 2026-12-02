using DemoMVC.Models.Administration;
using DemoMVC.Models;
using DemoMVC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Controllers;

[Authorize(Roles = RolePermissionService.AdminRoleName)]
public sealed class UserRolesController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public UserRolesController(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public async Task<IActionResult> Index()
    {
        var users = await _userManager.Users
            .OrderBy(user => user.Email)
            .ToListAsync();
        var model = new List<UserRoleListItemViewModel>();

        foreach (var user in users)
        {
            model.Add(new UserRoleListItemViewModel
            {
                UserId = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                Roles = (await _userManager.GetRolesAsync(user)).ToArray()
            });
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id)
    {
        var user = string.IsNullOrWhiteSpace(id) ? null : await _userManager.FindByIdAsync(id);
        return user is null
            ? NotFound()
            : View(await BuildEditModelAsync(user, await _userManager.GetRolesAsync(user)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UserRoleEditViewModel input)
    {
        var user = await _userManager.FindByIdAsync(input.UserId);
        if (user is null)
        {
            return NotFound();
        }

        var availableRoleNames = await _roleManager.Roles
            .Select(role => role.Name!)
            .ToListAsync();
        var selectedRoles = input.SelectedRoles
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var invalidRoles = selectedRoles
            .Except(availableRoleNames, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (invalidRoles.Count > 0)
        {
            ModelState.AddModelError(
                nameof(input.SelectedRoles),
                $"Role không hợp lệ: {string.Join(", ", invalidRoles)}.");
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Contains(RolePermissionService.AdminRoleName, StringComparer.OrdinalIgnoreCase) &&
            !selectedRoles.Contains(RolePermissionService.AdminRoleName, StringComparer.OrdinalIgnoreCase))
        {
            var administrators = await _userManager.GetUsersInRoleAsync(RolePermissionService.AdminRoleName);
            if (administrators.Count <= 1)
            {
                ModelState.AddModelError(
                    nameof(input.SelectedRoles),
                    "Không thể gỡ Role Admin khỏi tài khoản quản trị viên cuối cùng.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(await BuildEditModelAsync(user, selectedRoles));
        }

        var rolesToAdd = selectedRoles
            .Except(currentRoles, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var rolesToRemove = currentRoles
            .Except(selectedRoles, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (rolesToAdd.Length > 0)
        {
            var addResult = await _userManager.AddToRolesAsync(user, rolesToAdd);
            if (!addResult.Succeeded)
            {
                AddIdentityErrors(addResult);
                return View(await BuildEditModelAsync(user, selectedRoles));
            }
        }

        if (rolesToRemove.Length > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
            if (!removeResult.Succeeded)
            {
                TempData["ErrorMessage"] =
                    $"Đã thêm Role mới nhưng không thể gỡ một số Role: {string.Join("; ", removeResult.Errors.Select(error => error.Description))}";
                return RedirectToAction(nameof(Edit), new { id = user.Id });
            }
        }

        TempData["SuccessMessage"] = "Đã cập nhật Role cho tài khoản.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<UserRoleEditViewModel> BuildEditModelAsync(
        ApplicationUser user,
        IEnumerable<string> selectedRoles)
    {
        var selected = selectedRoles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var roles = await _roleManager.Roles
            .OrderBy(role => role.Name)
            .Select(role => new { role.Id, role.Name })
            .ToListAsync();

        return new UserRoleEditViewModel
        {
            UserId = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            SelectedRoles = selected.ToList(),
            AvailableRoles = roles.Select(role => new RoleOptionViewModel
            {
                Id = role.Id,
                Name = role.Name!,
                IsSelected = selected.Contains(role.Name!)
            }).ToList()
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
