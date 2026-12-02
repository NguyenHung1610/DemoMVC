using System.Reflection;
using System.Security.Claims;
using DemoMVC.Authorization;
using DemoMVC.Controllers;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DemoMVC.Tests;

public sealed class AuthorizationSystemTests
{
    [Fact]
    public void MvcActionCatalogService_DiscoversAllProtectedActionsAndExcludesPublicOnes()
    {
        var catalog = new MvcActionCatalogService(
            actionDescriptorProvider: null,
            applicationAssembly: typeof(StudentController).Assembly);

        var actions = catalog.GetProtectedActions();
        var keys = actions.Select(item => item.ActionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Chứa đầy đủ các Controller nghiệp vụ & quản trị
        Assert.Contains(AppPermissions.Students.Index, keys);
        Assert.Contains(AppPermissions.Students.Create, keys);
        Assert.Contains(AppPermissions.Students.Edit, keys);
        Assert.Contains(AppPermissions.Students.Delete, keys);
        Assert.Contains(AppPermissions.Products.Index, keys);
        Assert.Contains(AppPermissions.Products.Create, keys);
        Assert.Contains(AppPermissions.ExcelImports.Import, keys);
        Assert.Contains(AppPermissions.Roles.Index, keys);
        Assert.Contains(AppPermissions.UserRoles.Edit, keys);
        Assert.Contains(AppPermissions.RolePermissions.Save, keys);

        // Loại bỏ hoàn toàn các trang xác thực & công khai ([AllowAnonymous])
        Assert.DoesNotContain("Account.Login", keys);
        Assert.DoesNotContain("Account.Register", keys);
        Assert.DoesNotContain("Account.AccessDenied", keys);
        Assert.DoesNotContain("Account.Logout", keys);
        Assert.DoesNotContain("Home.Index", keys);
        Assert.DoesNotContain("Home.Privacy", keys);
        Assert.DoesNotContain("Home.Error", keys);

        var groups = catalog.GetGroupedProtectedActions();
        Assert.True(groups.Count >= 6);
    }

    [Fact]
    public async Task RolePermissionService_UpdatesPermissionsAndInvalidatesMemoryCache()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new IdentityContext(options);
        await context.Database.EnsureCreatedAsync();

        var staffRole = new IdentityRole
        {
            Id = "staff-role",
            Name = "Staff",
            NormalizedName = "STAFF"
        };
        var staffUser = new ApplicationUser
        {
            Id = "staff-user",
            UserName = "staff@local",
            NormalizedUserName = "STAFF@LOCAL"
        };
        context.Roles.Add(staffRole);
        context.Users.Add(staffUser);
        context.UserRoles.Add(new IdentityUserRole<string>
        {
            RoleId = staffRole.Id,
            UserId = staffUser.Id
        });
        await context.SaveChangesAsync();

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var catalog = new MvcActionCatalogService(null, typeof(StudentController).Assembly);
        var catalogActions = catalog.GetProtectedActions();
        var service = new RolePermissionService(context, memoryCache);
        var principal = CreateAuthenticatedPrincipal(staffUser.Id, staffUser.UserName!);

        // Ban đầu chưa có quyền (kết quả false được lưu vào cache)
        Assert.False(await service.HasPermissionAsync(principal, AppPermissions.Products.Index));

        // Cấp quyền Product.Index và Product.Create -> cache được tự động làm mới
        var addSummary = await service.UpdateRolePermissionsAsync(
            staffRole,
            [AppPermissions.Products.Index, AppPermissions.Products.Create],
            catalogActions);
        Assert.Equal(2, addSummary.TotalGrantedCount);
        Assert.True(await service.HasPermissionAsync(principal, AppPermissions.Products.Index));
        Assert.True(await service.HasPermissionAsync(principal, AppPermissions.Products.Create));

        // Bỏ tick Product.Create -> lập tức bị từ chối ở lần kiểm tra tiếp theo
        var revokeSummary = await service.UpdateRolePermissionsAsync(
            staffRole,
            [AppPermissions.Products.Index],
            catalogActions);
        Assert.Equal(1, revokeSummary.RemovedCount);
        Assert.True(await service.HasPermissionAsync(principal, AppPermissions.Products.Index));
        Assert.False(await service.HasPermissionAsync(principal, AppPermissions.Products.Create));
    }

    [Fact]
    public async Task DynamicAuthorizationMiddleware_EnforcesLoginAndActionPermissions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new IdentityContext(options);
        await context.Database.EnsureCreatedAsync();

        context.Roles.Add(new IdentityRole { Id = "r1", Name = "Viewer", NormalizedName = "VIEWER" });
        context.Users.Add(new ApplicationUser { Id = "u1", UserName = "viewer", NormalizedUserName = "VIEWER" });
        context.UserRoles.Add(new IdentityUserRole<string> { RoleId = "r1", UserId = "u1" });
        context.RoleActionPermissions.Add(new RoleActionPermission
        {
            RoleId = "r1",
            ActionKey = AppPermissions.Products.Index,
            ControllerName = "Product",
            ActionName = "Index"
        });
        await context.SaveChangesAsync();

        var service = new RolePermissionService(context);
        var middleware = new DynamicAuthorizationMiddleware(service, NullLogger<DynamicAuthorizationMiddleware>.Instance);

        // 1. AJAX chưa đăng nhập -> HTTP 401
        var unauthContext = CreateHttpContext("Product", "Index", user: null, isAjax: true);
        var nextCalled = false;
        await middleware.InvokeAsync(unauthContext, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status401Unauthorized, unauthContext.Response.StatusCode);

        // 2. Đã đăng nhập và có quyền Product.Index -> đi tiếp thành công
        var allowedContext = CreateHttpContext(
            "Product",
            "Index",
            CreateAuthenticatedPrincipal("u1", "viewer"),
            isAjax: true);
        nextCalled = false;
        await middleware.InvokeAsync(allowedContext, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        Assert.True(nextCalled);

        // 3. Đã đăng nhập nhưng KHÔNG có quyền Product.Delete -> HTTP 403
        var deniedContext = CreateHttpContext(
            "Product",
            "Delete",
            CreateAuthenticatedPrincipal("u1", "viewer"),
            isAjax: true);
        nextCalled = false;
        await middleware.InvokeAsync(deniedContext, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, deniedContext.Response.StatusCode);

        // 4. Endpoint công khai Account.Login -> luôn cho phép không cần đăng nhập (chống RedirectLoop)
        var loginContext = CreateHttpContext("Account", "Login", user: null, isAjax: false, allowAnonymous: true);
        nextCalled = false;
        await middleware.InvokeAsync(loginContext, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        Assert.True(nextCalled);
    }

    [Fact]
    public async Task RolePermissionSeeder_SeedsDefaultAdminSyncsAllPermissionsAndUnlocksExistingTestUser()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache();
        services.AddDbContext<IdentityContext>(opts => opts.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>(opts => opts.SignIn.RequireConfirmedAccount = true)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<IdentityContext>();
        services.AddSingleton(_ => new MvcActionCatalogService(null, typeof(StudentController).Assembly));
        services.AddScoped<RolePermissionService>();
        services.AddScoped<RolePermissionSeeder>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<IdentityContext>();
        await db.Database.EnsureCreatedAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        // Giả lập một tài khoản test tồn tại sẵn trong DB trước khi có Admin
        var existingTestUser = new ApplicationUser
        {
            UserName = "tester@example.com",
            Email = "tester@example.com",
            EmailConfirmed = false
        };
        await userManager.CreateAsync(existingTestUser, "Test@123456");

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StudentIdentity:DefaultAdmin:Email"] = "admin@student.local",
                ["StudentIdentity:DefaultAdmin:Password"] = ""
            })
            .Build();

        var seeder = scope.ServiceProvider.GetRequiredService<RolePermissionSeeder>();
        await seeder.SeedAsync(config);

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var adminRole = await roleManager.FindByNameAsync(SystemRoles.Admin);
        Assert.NotNull(adminRole);

        var defaultAdmin = await userManager.FindByEmailAsync("admin@student.local");
        Assert.NotNull(defaultAdmin);
        Assert.True(defaultAdmin!.EmailConfirmed);
        Assert.True(await userManager.IsInRoleAsync(defaultAdmin, SystemRoles.Admin));

        // Tài khoản test sẵn có được tự động xác thực và gán Admin để không bị khóa quyền
        var reloadedTester = await userManager.FindByEmailAsync("tester@example.com");
        Assert.NotNull(reloadedTester);
        Assert.True(reloadedTester!.EmailConfirmed);
        Assert.True(await userManager.IsInRoleAsync(reloadedTester, SystemRoles.Admin));

        // Role Admin được đồng bộ đủ 100% quyền của catalog
        var catalog = scope.ServiceProvider.GetRequiredService<MvcActionCatalogService>();
        var permissionService = scope.ServiceProvider.GetRequiredService<RolePermissionService>();
        var adminKeys = await permissionService.GetRoleActionKeysAsync(adminRole!.Id);
        Assert.Equal(catalog.GetProtectedActions().Count, adminKeys.Count);
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal(string userId, string userName)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, userName)
            ],
            authenticationType: "TestAuth"));
    }

    private static DefaultHttpContext CreateHttpContext(
        string controllerName,
        string actionName,
        ClaimsPrincipal? user,
        bool isAjax,
        bool allowAnonymous = false)
    {
        var context = new DefaultHttpContext
        {
            Response = { Body = new MemoryStream() }
        };

        if (user is not null)
        {
            context.User = user;
        }

        if (isAjax)
        {
            context.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
        }

        var descriptor = new ControllerActionDescriptor
        {
            ControllerName = controllerName,
            ActionName = actionName,
            MethodInfo = typeof(HomeController).GetMethod(nameof(HomeController.Index))!,
            ControllerTypeInfo = typeof(HomeController).GetTypeInfo()
        };

        var metadata = new List<object> { descriptor };
        if (allowAnonymous)
        {
            metadata.Add(new AllowAnonymousAttribute());
        }

        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(metadata),
            $"{controllerName}.{actionName}"));

        return context;
    }
}
