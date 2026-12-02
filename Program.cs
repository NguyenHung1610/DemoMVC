using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using DemoMVC.Data;
using DemoMVC.Models;
using DemoMVC.Services;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDbContext<IdentityContext>(options =>
    options.UseSqlite(
        connectionString,
        sqlite => sqlite.MigrationsHistoryTable("__IdentityMigrationsHistory")));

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
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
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

await EnsureLegacyDatabaseExistsAsync(app);
await InitializeIdentityAsync(app);

app.Run();

static async Task InitializeIdentityAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<IdentityContext>();
    await context.Database.MigrateAsync();

    var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
    var seeder = scope.ServiceProvider.GetRequiredService<RolePermissionSeeder>();
    await seeder.SeedAsync(configuration);
}

static async Task EnsureLegacyDatabaseExistsAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await context.Database.EnsureCreatedAsync();
}

static Task RedirectOrRespondAsync(
    HttpContext context,
    string redirectUri,
    int statusCode,
    string message)
{
    var isAjaxOrJson = string.Equals(
                           context.Request.Headers["X-Requested-With"],
                           "XMLHttpRequest",
                           StringComparison.OrdinalIgnoreCase) ||
                       context.Request.Headers.Accept.Any(value =>
                           value?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);

    if (isAjaxOrJson)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(new { message });
    }

    context.Response.Redirect(redirectUri);
    return Task.CompletedTask;
}