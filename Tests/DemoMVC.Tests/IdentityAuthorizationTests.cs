using System.Security.Claims;
using DemoMVC.Data;
using DemoMVC.Models.Entities;
using DemoMVC.Models.Process;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DemoMVC.Tests;

public sealed class IdentityAuthorizationTests
{
    [Fact]
    public async Task ApplicationDbContext_UnifiedSchema_SeedsRolesAdminAndRoleClaims()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(opts => opts.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>(opts =>
            {
                opts.Password.RequireDigit = true;
                opts.Password.RequiredLength = 8;
                opts.Password.RequireNonAlphanumeric = false;
                opts.Password.RequireUppercase = true;
                opts.Password.RequireLowercase = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        await using var provider = services.BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.EnsureCreatedAsync();

            // Kiểm tra dữ liệu nghiệp vụ cũ (12 Khoa) vẫn nguyên vẹn trong cùng ApplicationDbContext
            Assert.Equal(12, await db.Departments.CountAsync());
        }

        await IdentitySeeder.SeedAsync(provider);

        using (var verifyScope = provider.CreateScope())
        {
            var userManager = verifyScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = verifyScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            var adminUser = await userManager.FindByEmailAsync(IdentitySeeder.DefaultAdminEmail);
            Assert.NotNull(adminUser);
            Assert.Equal("admin@gmail.com", adminUser!.Email);
            Assert.True(adminUser.EmailConfirmed);
            Assert.True(await userManager.CheckPasswordAsync(adminUser, "Admin@123"));
            Assert.Equal("Quản trị viên hệ thống", adminUser.FullName);
            Assert.Equal(IdentitySeeder.DefaultAdminPhone, adminUser.PhoneNumber);
            Assert.True(await userManager.IsInRoleAsync(adminUser, IdentitySeeder.AdminRole));

            var secondaryAdmin = await userManager.FindByEmailAsync(IdentitySeeder.SecondaryAdminEmail);
            Assert.NotNull(secondaryAdmin);
            Assert.True(secondaryAdmin!.EmailConfirmed);
            Assert.True(await userManager.CheckPasswordAsync(secondaryAdmin, "Admin@123"));

            var adminRole = await roleManager.FindByNameAsync(IdentitySeeder.AdminRole);
            Assert.NotNull(adminRole);
            var roleClaims = await roleManager.GetClaimsAsync(adminRole!);
            Assert.Equal(
                SystemPermissions.All.Count,
                roleClaims.Count(c => c.Type == SystemPermissions.ClaimType));
        }
    }

    [Fact]
    public async Task PolicyByPhoneNumberHandler_SucceedsOnlyWhenUserHasValidPhoneNumber()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(opts => opts.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        await using var provider = services.BuildServiceProvider();
        string validUserId;
        string noPhoneUserId;

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.EnsureCreatedAsync();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var validUser = new ApplicationUser
            {
                UserName = "phone@local",
                Email = "phone@local",
                FullName = "Valid Phone",
                PhoneNumber = "0987654321"
            };
            Assert.True((await userManager.CreateAsync(validUser, "Valid@1234")).Succeeded);
            validUserId = validUser.Id;

            var noPhoneUser = new ApplicationUser
            {
                UserName = "nophone@local",
                Email = "nophone@local",
                FullName = "No Phone"
            };
            Assert.True((await userManager.CreateAsync(noPhoneUser, "Valid@1234")).Succeeded);
            noPhoneUserId = noPhoneUser.Id;
        }

        var requirement = new PolicyByPhoneNumberRequirement();
        var handler = new PolicyByPhoneNumberHandler(provider);

        var validPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, validUserId)],
            "TestAuth"));
        var validContext = new AuthorizationHandlerContext([requirement], validPrincipal, null);
        await handler.HandleAsync(validContext);
        Assert.True(validContext.HasSucceeded);

        var invalidPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, noPhoneUserId)],
            "TestAuth"));
        var invalidContext = new AuthorizationHandlerContext([requirement], invalidPrincipal, null);
        await handler.HandleAsync(invalidContext);
        Assert.False(invalidContext.HasSucceeded);
    }

    [Fact]
    public async Task SendMailService_SavesFallbackEmlFileWhenSmtpIsNotConfigured()
    {
        var settings = Options.Create(new MailSettings
        {
            Mail = "your-email@gmail.com",
            DisplayName = "DemoMVC Test",
            Password = "your-16-char-app-password",
            Host = "smtp.gmail.com",
            Port = 587
        });

        var mailService = new SendMailService(settings, NullLogger<SendMailService>.Instance);
        var beforeFiles = Directory.Exists("mailsSave")
            ? Directory.GetFiles("mailsSave", "*.eml").ToHashSet()
            : new HashSet<string>();

        await mailService.SendEmailAsync(
            "student@example.com",
            "Test Confirm Email",
            "<p>Click here to confirm</p>");

        Assert.True(Directory.Exists("mailsSave"));
        var newFiles = Directory.GetFiles("mailsSave", "*.eml")
            .Where(f => !beforeFiles.Contains(f))
            .ToList();

        Assert.Single(newFiles);
        foreach (var file in newFiles)
        {
            File.Delete(file);
        }
    }
}
