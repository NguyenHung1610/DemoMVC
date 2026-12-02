using DemoMVC.Authorization;
using DemoMVC.Data;
using DemoMVC.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DemoMVC.Services;

/// <summary>
/// Tự động khởi tạo Role hệ thống (Admin + Role mẫu ban đầu), đồng bộ 100% danh mục quyền Controller.Action cho Admin,
/// tạo tài khoản quản trị mặc định và chống khóa quyền đối với các tài khoản test có sẵn trong DB.
/// </summary>
public sealed class RolePermissionSeeder
{
    public const string DefaultAdminEmail = "admin@student.local";
    public const string DefaultAdminFallbackPassword = "Admin@123456";

    private readonly IdentityContext _identityContext;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly MvcActionCatalogService _actionCatalog;
    private readonly RolePermissionService _rolePermissionService;
    private readonly ILogger<RolePermissionSeeder> _logger;

    public RolePermissionSeeder(
        IdentityContext identityContext,
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        MvcActionCatalogService actionCatalog,
        RolePermissionService rolePermissionService,
        ILogger<RolePermissionSeeder> logger)
    {
        _identityContext = identityContext;
        _roleManager = roleManager;
        _userManager = userManager;
        _actionCatalog = actionCatalog;
        _rolePermissionService = rolePermissionService;
        _logger = logger;
    }

    public async Task SeedAsync(IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        // 1. Đảm bảo Role Admin luôn tồn tại
        var adminRole = await EnsureRoleExistsAsync(SystemRoles.Admin);

        // Kiểm tra trước khi seed xem hệ thống đã từng có người dùng nào giữ Role Admin chưa
        var existingAdmins = await _userManager.GetUsersInRoleAsync(SystemRoles.Admin);
        var hadAnyAdminBefore = existingAdmins.Count > 0;

        // 2. Đồng bộ 100% quyền Controller.Action hiện có cho Role Admin
        var allProtectedActions = _actionCatalog.GetProtectedActions();
        if (allProtectedActions.Count > 0)
        {
            await SynchronizeAdminPermissionsAsync(adminRole.Id, allProtectedActions, cancellationToken);
        }
        else
        {
            _logger.LogWarning(
                "Không tìm thấy Action cần bảo vệ nào từ MvcActionCatalogService; bỏ qua bước đồng bộ quyền Admin.");
        }

        // 3. Nếu hệ thống chưa có bất kỳ Role nghiệp vụ nào ngoài Admin, khởi tạo sẵn Role 'User' với quyền Xem cơ bản để tiện kiểm thử
        var hasCustomRoles = await _roleManager.Roles
            .AnyAsync(role => role.Id != adminRole.Id, cancellationToken);
        if (!hasCustomRoles && allProtectedActions.Count > 0)
        {
            var userRole = await EnsureRoleExistsAsync(SystemRoles.User);
            await _rolePermissionService.UpdateRolePermissionsAsync(
                userRole,
                AppPermissions.DefaultBasicUserPermissions,
                allProtectedActions,
                cancellationToken);
            _logger.LogInformation(
                "Đã khởi tạo Role mẫu '{RoleName}' với các quyền xem cơ bản.",
                SystemRoles.User);
        }

        // 4. Tạo/đảm bảo tài khoản quản trị mặc định và chống khóa quyền tài khoản test hiện có
        await SeedAdministratorAccountsAsync(configuration, hadAnyAdminBefore, cancellationToken);

        _rolePermissionService.InvalidateCache();
    }

    private async Task<IdentityRole> EnsureRoleExistsAsync(string roleName)
    {
        var role = await _roleManager.FindByNameAsync(roleName);
        if (role is not null)
        {
            return role;
        }

        var createResult = await _roleManager.CreateAsync(new IdentityRole(roleName));
        EnsureSucceeded(createResult, $"Không thể tạo Role '{roleName}'");

        return await _roleManager.FindByNameAsync(roleName)
               ?? throw new InvalidOperationException($"Role '{roleName}' không thể nạp lại sau khi tạo.");
    }

    private async Task SeedAdministratorAccountsAsync(
        IConfiguration configuration,
        bool hadAnyAdminBefore,
        CancellationToken cancellationToken)
    {
        var configuredEmail = configuration["StudentIdentity:DefaultAdmin:Email"];
        var adminEmail = string.IsNullOrWhiteSpace(configuredEmail)
            ? DefaultAdminEmail
            : configuredEmail.Trim();

        var configuredPassword = configuration["StudentIdentity:DefaultAdmin:Password"];
        var usingFallbackPassword = string.IsNullOrWhiteSpace(configuredPassword);
        var adminPassword = usingFallbackPassword
            ? DefaultAdminFallbackPassword
            : configuredPassword!.Trim();

        var adminUser = await _userManager.FindByEmailAsync(adminEmail)
                        ?? await _userManager.FindByNameAsync(adminEmail);

        if (adminUser is null)
        {
            adminUser = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true
            };

            var createUserResult = await _userManager.CreateAsync(adminUser, adminPassword);
            EnsureSucceeded(createUserResult, $"Không thể tạo tài khoản quản trị mặc định '{adminEmail}'");

            _logger.LogInformation(
                "Đã khởi tạo tài khoản quản trị mặc định: Email = {Email} | Password = {Password}",
                adminEmail,
                usingFallbackPassword ? adminPassword : "(từ cấu hình)");
        }
        else
        {
            var needUpdate = false;
            if (!adminUser.EmailConfirmed)
            {
                adminUser.EmailConfirmed = true;
                needUpdate = true;
            }

            if (adminUser.LockoutEnd.HasValue && adminUser.LockoutEnd.Value > DateTimeOffset.UtcNow)
            {
                adminUser.LockoutEnd = null;
                adminUser.AccessFailedCount = 0;
                needUpdate = true;
            }

            if (needUpdate)
            {
                var updateResult = await _userManager.UpdateAsync(adminUser);
                EnsureSucceeded(updateResult, $"Không thể cập nhật trạng thái tài khoản '{adminEmail}'");
            }
        }

        if (!await _userManager.IsInRoleAsync(adminUser, SystemRoles.Admin))
        {
            var addRoleResult = await _userManager.AddToRoleAsync(adminUser, SystemRoles.Admin);
            EnsureSucceeded(addRoleResult, $"Không thể gán Role '{SystemRoles.Admin}' cho '{adminEmail}'");
        }

        // Đảm bảo mọi tài khoản đang giữ Role Admin đều đã được xác thực Email để không bị chặn đăng nhập
        var currentAdmins = await _userManager.GetUsersInRoleAsync(SystemRoles.Admin);
        foreach (var existingAdmin in currentAdmins.Where(u => !u.EmailConfirmed))
        {
            existingAdmin.EmailConfirmed = true;
            await _userManager.UpdateAsync(existingAdmin);
            _logger.LogInformation(
                "Đã tự động xác thực Email cho tài khoản quản trị sẵn có '{Email}'.",
                existingAdmin.Email ?? existingAdmin.UserName);
        }

        // Chống khóa quyền: nếu trước lần chạy này chưa từng có tài khoản nào giữ Role Admin
        // mà trong DB đã có sẵn các tài khoản test đăng ký trước đó -> xác thực email & gán Role Admin cho chúng.
        if (!hadAnyAdminBefore)
        {
            var existingUsers = await _userManager.Users
                .Where(user => user.Id != adminUser.Id)
                .ToListAsync(cancellationToken);

            foreach (var testUser in existingUsers)
            {
                if (!testUser.EmailConfirmed)
                {
                    testUser.EmailConfirmed = true;
                    await _userManager.UpdateAsync(testUser);
                }

                if (!await _userManager.IsInRoleAsync(testUser, SystemRoles.Admin))
                {
                    var promoteResult = await _userManager.AddToRoleAsync(testUser, SystemRoles.Admin);
                    if (promoteResult.Succeeded)
                    {
                        _logger.LogInformation(
                            "Chống khóa quyền: Đã xác thực & gán Role '{Role}' cho tài khoản sẵn có '{Email}'.",
                            SystemRoles.Admin,
                            testUser.Email ?? testUser.UserName);
                    }
                }
            }
        }

        _logger.LogInformation(
            "Tài khoản Admin mặc định sẵn sàng đăng nhập: Email = {Email} (Role: {Role}).",
            adminEmail,
            SystemRoles.Admin);
    }

    private async Task SynchronizeAdminPermissionsAsync(
        string adminRoleId,
        IReadOnlyList<MvcActionPermissionDescriptor> actions,
        CancellationToken cancellationToken)
    {
        var summary = await _rolePermissionService.UpdateRolePermissionsAsync(
            new IdentityRole { Id = adminRoleId, Name = SystemRoles.Admin },
            actions.Select(action => action.ActionKey),
            actions,
            cancellationToken);

        _logger.LogInformation(
            "Đã đồng bộ quyền cho Role '{Role}': tổng {Total} quyền (thêm mới {Added}, dọn dẹp {Removed}).",
            SystemRoles.Admin,
            summary.TotalGrantedCount,
            summary.AddedCount,
            summary.RemovedCount);
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{message}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
        }
    }
}
