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
    // Cấp độ 4: Áp dụng đồng thời Policy yêu cầu Role Admin và Custom Policy yêu cầu Số điện thoại hợp lệ
    [Authorize(Policy = "PolicyAdmin")]
    [Authorize(Policy = "PolicyByPhoneNumber")]
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            SignInManager<ApplicationUser> signInManager)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _signInManager = signInManager;
        }

        [Authorize(Policy = SystemPermissions.AccountView)]
        public async Task<IActionResult> Index()
        {
            var users = await _userManager.Users.OrderBy(u => u.Email).ToListAsync();
            var model = new List<UserWithRoleVM>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);
                var claims = await _userManager.GetClaimsAsync(user);
                model.Add(new UserWithRoleVM
                {
                    User = user,
                    Roles = roles,
                    Claims = claims.Select(c => $"{c.Type}: {c.Value}").ToList()
                });
            }

            return View(model);
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.AssignRole)]
        public async Task<IActionResult> AssignRole(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return NotFound();
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            var userRoles = await _userManager.GetRolesAsync(user);
            var allRoles = await _roleManager.Roles
                .OrderBy(r => r.Name)
                .Select(r => new RoleVM { Id = r.Id, Name = r.Name ?? string.Empty })
                .ToListAsync();

            var viewModel = new AssignRoleVM
            {
                UserId = user.Id,
                UserEmail = user.Email ?? user.UserName ?? string.Empty,
                FullName = user.FullName,
                SelectedRoles = userRoles,
                AllRoles = allRoles
            };

            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.AssignRole)]
        public async Task<IActionResult> AssignRole(AssignRoleVM model)
        {
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null)
            {
                return NotFound();
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            var selectedRoles = model.SelectedRoles ?? [];

            var rolesToAdd = selectedRoles.Except(currentRoles, StringComparer.OrdinalIgnoreCase).ToArray();
            var rolesToRemove = currentRoles.Except(selectedRoles, StringComparer.OrdinalIgnoreCase).ToArray();

            if (rolesToRemove.Length > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
            }

            if (rolesToAdd.Length > 0)
            {
                await _userManager.AddToRolesAsync(user, rolesToAdd);
            }

            if (_userManager.GetUserId(User) == user.Id)
            {
                await _signInManager.RefreshSignInAsync(user);
            }

            TempData["SuccessMessage"] = $"Đã cập nhật Role cho tài khoản '{user.Email}'.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Policy = SystemPermissions.AddClaim)]
        public async Task<IActionResult> AddClaim(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return NotFound();
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            var claims = await _userManager.GetClaimsAsync(user);
            var model = new UserClaimVM
            {
                UserId = user.Id,
                UserName = user.Email ?? user.UserName ?? string.Empty,
                ExistingClaims = claims.ToList()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.AddClaim)]
        public async Task<IActionResult> AddClaim(UserClaimVM model)
        {
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null)
            {
                return NotFound();
            }

            model.ClaimType = model.ClaimType?.Trim() ?? string.Empty;
            model.ClaimValue = model.ClaimValue?.Trim() ?? string.Empty;

            var existingClaims = await _userManager.GetClaimsAsync(user);
            if (!ModelState.IsValid)
            {
                model.UserName = user.Email ?? user.UserName ?? string.Empty;
                model.ExistingClaims = existingClaims.ToList();
                return View(model);
            }

            if (existingClaims.Any(c =>
                    string.Equals(c.Type, model.ClaimType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.Value, model.ClaimValue, StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(string.Empty, "User đã sở hữu Claim này.");
                model.UserName = user.Email ?? user.UserName ?? string.Empty;
                model.ExistingClaims = existingClaims.ToList();
                return View(model);
            }

            var result = await _userManager.AddClaimAsync(user, new Claim(model.ClaimType, model.ClaimValue));
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
                model.UserName = user.Email ?? user.UserName ?? string.Empty;
                model.ExistingClaims = existingClaims.ToList();
                return View(model);
            }

            if (_userManager.GetUserId(User) == user.Id)
            {
                await _signInManager.RefreshSignInAsync(user);
            }

            TempData["SuccessMessage"] = $"Đã thêm Claim '{model.ClaimType} = {model.ClaimValue}' cho '{user.Email}'.";
            return RedirectToAction(nameof(AddClaim), new { userId = user.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = SystemPermissions.AddClaim)]
        public async Task<IActionResult> DeleteClaim(string userId, string claimType, string claimValue)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            var result = await _userManager.RemoveClaimAsync(user, new Claim(claimType, claimValue));
            if (result.Succeeded)
            {
                if (_userManager.GetUserId(User) == user.Id)
                {
                    await _signInManager.RefreshSignInAsync(user);
                }
                TempData["SuccessMessage"] = $"Đã xóa Claim '{claimType} = {claimValue}'.";
            }

            return RedirectToAction(nameof(AddClaim), new { userId });
        }
    }
}
