using System.Security.Claims;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DemoMVC.Tests;

public sealed class RolePermissionServiceTests
{
    [Fact]
    public async Task HasPermissionAsync_UsesCurrentRoleGrantsAndAdminMembership()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new IdentityContext(options);
        await context.Database.EnsureCreatedAsync();

        context.Roles.AddRange(
            new IdentityRole
            {
                Id = "editor-role",
                Name = "Editor",
                NormalizedName = "EDITOR",
                ConcurrencyStamp = "editor-stamp"
            },
            new IdentityRole
            {
                Id = "admin-role",
                Name = RolePermissionService.AdminRoleName,
                NormalizedName = "ADMIN",
                ConcurrencyStamp = "admin-stamp"
            });
        context.Users.AddRange(
            new ApplicationUser
            {
                Id = "editor-user",
                UserName = "editor",
                NormalizedUserName = "EDITOR",
                SecurityStamp = "editor-security",
                ConcurrencyStamp = "editor-user-stamp"
            },
            new ApplicationUser
            {
                Id = "admin-user",
                UserName = "admin",
                NormalizedUserName = "ADMIN",
                SecurityStamp = "admin-security",
                ConcurrencyStamp = "admin-user-stamp"
            });
        context.UserRoles.AddRange(
            new IdentityUserRole<string> { UserId = "editor-user", RoleId = "editor-role" },
            new IdentityUserRole<string> { UserId = "admin-user", RoleId = "admin-role" });
        await context.SaveChangesAsync();

        var service = new RolePermissionService(context);
        var editor = CreatePrincipal("editor-user");
        var admin = CreatePrincipal("admin-user");

        Assert.False(await service.HasPermissionAsync(editor, "Student.Index"));

        context.RoleActionPermissions.Add(new RoleActionPermission
        {
            RoleId = "editor-role",
            ActionKey = "Student.Index",
            ControllerName = "Student",
            ActionName = "Index"
        });
        await context.SaveChangesAsync();

        Assert.True(await service.HasPermissionAsync(editor, "Student.Index"));
        Assert.False(await service.HasPermissionAsync(editor, "Student.Delete"));
        Assert.True(await service.HasPermissionAsync(admin, "Student.Delete"));
    }

    private static ClaimsPrincipal CreatePrincipal(string userId)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId)],
            authenticationType: "test"));
    }
}
