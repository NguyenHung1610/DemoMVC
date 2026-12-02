using DemoMVC.Authorization;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDbContext<IdentityContext>(options =>
    options.UseSqlite(
        connectionString,
        sqlite => sqlite.MigrationsHistoryTable("__IdentityMigrationsHistory")));

builder.Services.AddMemoryCache();
builder.Services.AddControllersWithViews();
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<IdentityContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Events.OnRedirectToLogin = context =>
            RedirectOrRespondAsync(
                context.HttpContext,
                context.RedirectUri,
                StatusCodes.Status401Unauthorized,
                "Vui lòng đăng nhập để tiếp tục.");
        options.Events.OnRedirectToAccessDenied = context =>
            RedirectOrRespondAsync(
                context.HttpContext,
                context.RedirectUri,
                StatusCodes.Status403Forbidden,
                "Bạn không có quyền thực hiện thao tác này.");
    });

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddTransient<IStudentEmailSender, SmtpStudentEmailSender>();
builder.Services.AddScoped<ExcelImportService>();
builder.Services.AddSingleton<MvcActionCatalogService>();
builder.Services.AddScoped<RolePermissionService>();
builder.Services.AddScoped<RolePermissionSeeder>();
builder.Services.AddScoped<DynamicAuthorizationMiddleware>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<DynamicAuthorizationMiddleware>();

app.MapStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

if (!EF.IsDesignTime)
{
    await InitializeDatabasesAndSeedAsync(app);
}

app.Run();

static async Task InitializeDatabasesAndSeedAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var logger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("DatabaseInitializer");

    try
    {
        var applicationContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await EnsureApplicationTablesExistAsync(applicationContext);

        var identityContext = scope.ServiceProvider.GetRequiredService<IdentityContext>();
        await identityContext.Database.MigrateAsync();

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var seeder = scope.ServiceProvider.GetRequiredService<RolePermissionSeeder>();
        await seeder.SeedAsync(configuration);
    }
    catch (Exception exception)
    {
        logger.LogError(
            exception,
            "Đã xảy ra lỗi khi khởi tạo/migrate cơ sở dữ liệu hoặc seed dữ liệu phân quyền lúc khởi động.");
    }
}

static async Task EnsureApplicationTablesExistAsync(ApplicationDbContext context)
{
    var created = await context.Database.EnsureCreatedAsync();
    if (created)
    {
        return;
    }

    // Phòng trường hợp IdentityContext đã tạo bảng AspNet* trước trên cùng file App.db khiến EnsureCreatedAsync bỏ qua bảng Student/Products
    var connection = context.Database.GetDbConnection();
    var shouldClose = connection.State != System.Data.ConnectionState.Open;
    if (shouldClose)
    {
        await context.Database.OpenConnectionAsync();
    }

    try
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Student';";
        var count = Convert.ToInt32(await command.ExecuteScalarAsync());
        if (count == 0)
        {
            var creator = context.GetService<IRelationalDatabaseCreator>();
            await creator.CreateTablesAsync();
        }
    }
    finally
    {
        if (shouldClose)
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}

static Task RedirectOrRespondAsync(
    HttpContext context,
    string redirectUri,
    int statusCode,
    string message)
{
    if (DynamicAuthorizationMiddleware.IsAjaxOrJsonRequest(context.Request))
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(new { message });
    }

    context.Response.Redirect(redirectUri);
    return Task.CompletedTask;
}
