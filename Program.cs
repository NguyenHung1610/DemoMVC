using DemoMVC.Data;
using DemoMVC.Models.Entities;
using DemoMVC.Models.Process;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;

ExcelPackage.License.SetNonCommercialPersonal("DemoMVC");

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// Cấu hình gửi Email qua MailKit (Phần 3)
builder.Services.AddOptions();
var mailSettings = builder.Configuration.GetSection("MailSettings");
builder.Services.Configure<MailSettings>(mailSettings);
builder.Services.AddTransient<IEmailSender, SendMailService>();

// Đăng ký MVC Controllers + Identity Razor Pages (Phần 1 & 2)
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Cấu hình Lockout
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;

        // Cấu hình Password
        options.Password.RequireDigit = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = false;

        // Cấu hình SignIn (tắt bắt buộc xác nhận tài khoản/email để đăng nhập ngay sau khi đăng ký)
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
        options.SignIn.RequireConfirmedPhoneNumber = false;

        // Cấu hình User
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Cấu hình Cookie xác thực (hỗ trợ cả profile http://localhost:5012 và https://localhost:7050 khi chạy Development)
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(60);
    options.SlidingExpiration = true;
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Events.OnRedirectToLogin = context =>
    {
        if (string.Equals(context.Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return context.Response.WriteAsJsonAsync(new { message = "Vui lòng đăng nhập để thực hiện thao tác này." });
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (string.Equals(context.Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return context.Response.WriteAsJsonAsync(new { message = "Bạn không có quyền thực hiện thao tác này." });
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

// Cấu hình Data Protection lưu key ra ./keys
var keysDirectory = new DirectoryInfo(@"./keys");
if (!keysDirectory.Exists)
{
    keysDirectory.Create();
}

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(keysDirectory)
    .SetApplicationName("DemoMVC")
    .SetDefaultKeyLifetime(TimeSpan.FromDays(14));

// Cấu hình Phân quyền Policy: User Claim, Role Policy, Custom Requirement & SystemPermissions (Phần 4)
builder.Services.AddAuthorization(options =>
{
    // Cấp độ 3: Policy kiểm tra User Claim
    options.AddPolicy("CanUploadProduct", policy =>
        policy.RequireClaim("Feature", "ProductUpload"));

    // Cấp độ 4: Policy kiểm tra Role & Custom Requirement kiểm tra Số điện thoại hợp lệ
    options.AddPolicy("PolicyAdmin", policy =>
        policy.RequireRole("Admin"));
    options.AddPolicy("PolicyManagerOrAdmin", policy =>
        policy.RequireRole("Admin", "Manager"));
    options.AddPolicy("PolicyByPhoneNumber", policy =>
        policy.Requirements.Add(new PolicyByPhoneNumberRequirement()));

    // Cấp độ 5: Tự động đăng ký toàn bộ Policy tương ứng với SystemPermissions (Role Claims)
    foreach (var permission in SystemPermissions.All)
    {
        options.AddPolicy(permission.Value, policy =>
            policy.RequireClaim(SystemPermissions.ClaimType, permission.Value));
    }
});

builder.Services.AddSingleton<IAuthorizationHandler, PolicyByPhoneNumberHandler>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
    .WithStaticAssets();

if (!EF.IsDesignTime)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("Startup");
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        await IdentitySeeder.SeedAsync(app.Services);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Lỗi khi chạy Migrate/Seed dữ liệu Identity lúc khởi động.");
    }
}

app.Run();
