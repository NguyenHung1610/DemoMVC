using System.Security.Claims;
using DemoMVC.Models.Entities;
using DemoMVC.Models.Process;
using DemoMVC.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Controllers
{
    [Authorize(Roles = "Admin")]
    public class RoleController : Controller
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public RoleController(
            RoleManager<IdentityRole> roleManager,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager)
        {
            _roleManager = roleManager;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        [Authorize(Policy = SystemPermissions.RoleView)]
        public async Task<IActionResult> Index()
        {
            var roles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            return View(roles);
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.RoleCreate)]
        public IActionResult Create() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.RoleCreate)]
        public async Task<IActionResult> Create(string roleName)
        {
            roleName = roleName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(roleName))
            {
                ModelState.AddModelError(string.Empty, "Tên Role không được để trống.");
                return View();
            }

            if (await _roleManager.RoleExistsAsync(roleName))
            {
                ModelState.AddModelError(string.Empty, $"Role '{roleName}' đã tồn tại.");
                return View();
            }

            var result = await _roleManager.CreateAsync(new IdentityRole(roleName));
            if (result.Succeeded)
            {
                TempData["SuccessMessage"] = $"Đã tạo Role '{roleName}' thành công.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View();
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.RoleEdit)]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound();
            }

            return View(role);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.RoleEdit)]
        public async Task<IActionResult> Edit(string id, string newName)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound();
            }

            if (string.Equals(role.Name, IdentitySeeder.AdminRole, StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "Không thể đổi tên Role quản trị mặc định (Admin).";
                return RedirectToAction(nameof(Index));
            }

            newName = newName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(newName))
            {
                ModelState.AddModelError(string.Empty, "Tên Role mới không được để trống.");
                return View(role);
            }

            var existing = await _roleManager.FindByNameAsync(newName);
            if (existing != null && existing.Id != role.Id)
            {
                ModelState.AddModelError(string.Empty, $"Role '{newName}' đã tồn tại.");
                return View(role);
            }

            role.Name = newName;
            var result = await _roleManager.UpdateAsync(role);
            if (result.Succeeded)
            {
                TempData["SuccessMessage"] = $"Đã cập nhật tên Role thành '{newName}'.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(role);
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.RoleDelete)]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound();
            }

            return View(role);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.RoleDelete)]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound();
            }

            if (string.Equals(role.Name, IdentitySeeder.AdminRole, StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "Không thể xóa Role quản trị mặc định (Admin).";
                return RedirectToAction(nameof(Index));
            }

            var result = await _roleManager.DeleteAsync(role);
            if (result.Succeeded)
            {
                TempData["SuccessMessage"] = $"Đã xóa Role '{role.Name}'.";
                return RedirectToAction(nameof(Index));
            }

            TempData["ErrorMessage"] = string.Join("; ", result.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.AssignClaim)]
        public async Task<IActionResult> AssignClaim(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound();
            }

            var existingClaims = await _roleManager.GetClaimsAsync(role);
            var grantedValues = existingClaims
                .Where(c => c.Type == SystemPermissions.ClaimType)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var model = new RoleClaimVM
            {
                RoleId = role.Id,
                RoleName = role.Name ?? string.Empty,
                Claims = SystemPermissions.All.Select(p => new RoleClaim
                {
                    Type = SystemPermissions.ClaimType,
                    Value = p.Value,
                    Group = p.Group,
                    Description = p.Description,
                    Selected = grantedValues.Contains(p.Value)
                }).ToList()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.AssignClaim)]
        public async Task<IActionResult> AssignClaim(RoleClaimVM model)
        {
            var role = await _roleManager.FindByIdAsync(model.RoleId);
            if (role == null)
            {
                return NotFound();
            }

            var existingClaims = await _roleManager.GetClaimsAsync(role);
            foreach (var claim in existingClaims.Where(c => c.Type == SystemPermissions.ClaimType).ToList())
            {
                await _roleManager.RemoveClaimAsync(role, claim);
            }

            foreach (var selected in (model.Claims ?? []).Where(c => c.Selected))
            {
                await _roleManager.AddClaimAsync(
                    role,
                    new Claim(SystemPermissions.ClaimType, selected.Value));
            }

            // Làm mới cookie nếu tài khoản hiện tại đang thuộc Role vừa thay đổi Claim
            var currentUser = await _userManager.GetUserAsync(User);
            if (currentUser != null &&
                !string.IsNullOrWhiteSpace(role.Name) &&
                await _userManager.IsInRoleAsync(currentUser, role.Name))
            {
                await _signInManager.RefreshSignInAsync(currentUser);
            }

            TempData["SuccessMessage"] = $"Đã lưu phân quyền hệ thống (Role Claims) cho Role '{role.Name}'.";
            return RedirectToAction(nameof(Index));
        }
    }
}
