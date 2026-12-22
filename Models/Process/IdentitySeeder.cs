using System.Security.Claims;
using DemoMVC.Models.Entities;
using Microsoft.AspNetCore.Identity;

namespace DemoMVC.Models.Process
{
    public static class IdentitySeeder
    {
        public const string AdminRole = "Admin";
        public const string ManagerRole = "Manager";
        public const string EmployeeRole = "Employee";

        public const string DefaultAdminEmail = "admin@gmail.com";
        public const string DefaultAdminPassword = "Admin@123";
        public const string DefaultAdminPhone = "0912345678";

        public const string SecondaryAdminEmail = "nguyenhung161003@gmail.com";

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var logger = scope.ServiceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("IdentitySeeder");

            // 1. Khởi tạo các Role chuẩn
            foreach (var roleName in new[] { AdminRole, ManagerRole, EmployeeRole })
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    await roleManager.CreateAsync(new IdentityRole(roleName));
                }
            }

            // 2. Đồng bộ đầy đủ SystemPermissions vào bảng RoleClaims cho Role Admin (và dọn quyền cũ không còn trong danh mục)
            var adminRole = await roleManager.FindByNameAsync(AdminRole);
            if (adminRole != null)
            {
                var validPermissionValues = SystemPermissions.All
                    .Select(p => p.Value)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var existingRoleClaims = await roleManager.GetClaimsAsync(adminRole);
                foreach (var staleClaim in existingRoleClaims
                             .Where(c => c.Type == SystemPermissions.ClaimType && !validPermissionValues.Contains(c.Value))
                             .ToList())
                {
                    await roleManager.RemoveClaimAsync(adminRole, staleClaim);
                }

                var existingValues = existingRoleClaims
                    .Where(c => c.Type == SystemPermissions.ClaimType && validPermissionValues.Contains(c.Value))
                    .Select(c => c.Value)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var permission in SystemPermissions.All)
                {
                    if (!existingValues.Contains(permission.Value))
                    {
                        await roleManager.AddClaimAsync(
                            adminRole,
                            new Claim(SystemPermissions.ClaimType, permission.Value));
                    }
                }
            }

            // 3. Khởi tạo/Đảm bảo tài khoản Admin mặc định: admin@gmail.com / Admin@123
            await EnsureAdminUserAsync(
                userManager,
                logger,
                email: DefaultAdminEmail,
                fullName: "Quản trị viên hệ thống",
                password: DefaultAdminPassword,
                resetPasswordIfExisting: true);

            // 4. Khôi phục sẵn tài khoản test nguyenhung161003@gmail.com / Admin@123 (nếu chưa tồn tại trong bảng Users mới)
            await EnsureAdminUserAsync(
                userManager,
                logger,
                email: SecondaryAdminEmail,
                fullName: "Nguyễn Hùng",
                password: DefaultAdminPassword,
                resetPasswordIfExisting: false);
        }

        private static async Task EnsureAdminUserAsync(
            UserManager<ApplicationUser> userManager,
            ILogger logger,
            string email,
            string fullName,
            string password,
            bool resetPasswordIfExisting)
        {
            var user = await userManager.FindByEmailAsync(email)
                       ?? await userManager.FindByNameAsync(email);

            if (user == null)
            {
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    FullName = fullName,
                    PhoneNumber = DefaultAdminPhone,
                    EmailConfirmed = true,
                    PhoneNumberConfirmed = true
                };

                var createResult = await userManager.CreateAsync(user, password);
                if (!createResult.Succeeded)
                {
                    logger.LogError(
                        "Không thể tạo tài khoản {Email}: {Errors}",
                        email,
                        string.Join("; ", createResult.Errors.Select(e => e.Description)));
                    return;
                }

                logger.LogInformation(
                    "Đã tạo tài khoản Admin: Email = {Email} | Password = {Password}",
                    email,
                    password);
            }
            else
            {
                var updated = false;
                if (!user.EmailConfirmed)
                {
                    user.EmailConfirmed = true;
                    updated = true;
                }

                if (string.IsNullOrWhiteSpace(user.PhoneNumber))
                {
                    user.PhoneNumber = DefaultAdminPhone;
                    user.PhoneNumberConfirmed = true;
                    updated = true;
                }

                if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
                {
                    user.LockoutEnd = null;
                    user.AccessFailedCount = 0;
                    updated = true;
                }

                if (updated)
                {
                    await userManager.UpdateAsync(user);
                }

                if (resetPasswordIfExisting && !await userManager.CheckPasswordAsync(user, password))
                {
                    await userManager.RemovePasswordAsync(user);
                    await userManager.AddPasswordAsync(user, password);
                }
            }

            if (!await userManager.IsInRoleAsync(user, AdminRole))
            {
                await userManager.AddToRoleAsync(user, AdminRole);
            }

            // Dọn UserClaim ProductUpload cũ nếu còn lưu từ phiên bản trước
            var userClaims = await userManager.GetClaimsAsync(user);
            foreach (var oldProductClaim in userClaims.Where(c => c.Type == "Feature" && c.Value == "ProductUpload").ToList())
            {
                await userManager.RemoveClaimAsync(user, oldProductClaim);
            }
        }
    }
}
