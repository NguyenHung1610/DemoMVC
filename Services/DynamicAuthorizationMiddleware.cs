using System.Text.Json;
using DemoMVC.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace DemoMVC.Services;

/// <summary>
/// Middleware kiểm tra phân quyền động theo Role cho từng Action của tất cả Controller.
/// Tự động bỏ qua tài nguyên tĩnh, endpoint [AllowAnonymous] và các trang xác thực/công khai/trang lỗi.
/// </summary>
public sealed class DynamicAuthorizationMiddleware : IMiddleware
{
    private readonly RolePermissionService _rolePermissionService;
    private readonly ILogger<DynamicAuthorizationMiddleware> _logger;

    public DynamicAuthorizationMiddleware(
        RolePermissionService rolePermissionService,
        ILogger<DynamicAuthorizationMiddleware>? logger = null)
    {
        _rolePermissionService = rolePermissionService;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<DynamicAuthorizationMiddleware>.Instance;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var endpoint = context.GetEndpoint();
        var action = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>();

        // 1. Bỏ qua static files, route không phải Controller Action, hoặc endpoint công khai / xác thực / lỗi
        if (action is null ||
            endpoint!.Metadata.GetMetadata<IAllowAnonymous>() is not null ||
            AppPermissions.IsPublicOrAuthEndpoint(action.ControllerName, action.ActionName))
        {
            await next(context);
            return;
        }

        // 2. Chưa đăng nhập -> chuyển hướng Login hoặc trả JSON 401 cho AJAX/Fetch
        if (context.User.Identity?.IsAuthenticated != true)
        {
            if (IsAjaxOrJsonRequest(context.Request))
            {
                await WriteJsonErrorAsync(
                    context,
                    StatusCodes.Status401Unauthorized,
                    "Vui lòng đăng nhập để tiếp tục.");
                return;
            }

            await context.ChallengeAsync();
            return;
        }

        // 3. Đã đăng nhập -> kiểm tra quyền theo Controller.Action của người dùng hiện tại
        var actionKey = AppPermissions.BuildActionKey(action.ControllerName, action.ActionName);
        var hasPermission = await _rolePermissionService.HasPermissionAsync(
            context.User,
            actionKey,
            context.RequestAborted);

        if (!hasPermission)
        {
            _logger.LogWarning(
                "Từ chối truy cập Action '{ActionKey}' đối với tài khoản '{UserName}'.",
                actionKey,
                context.User.Identity?.Name ?? "(unknown)");

            if (IsAjaxOrJsonRequest(context.Request))
            {
                await WriteJsonErrorAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    $"Bạn không có quyền thực hiện thao tác này ({actionKey}).",
                    actionKey);
                return;
            }

            await context.ForbidAsync();
            return;
        }

        await next(context);
    }

    public static bool IsAjaxOrJsonRequest(HttpRequest request)
    {
        return string.Equals(
                   request.Headers["X-Requested-With"],
                   "XMLHttpRequest",
                   StringComparison.OrdinalIgnoreCase) ||
               request.Headers.Accept.Any(value =>
                   value?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static async Task WriteJsonErrorAsync(
        HttpContext context,
        int statusCode,
        string message,
        string? actionKey = null)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(new { message, actionKey }));
    }
}
