using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace DemoMVC.Services;

public sealed class DynamicAuthorizationMiddleware : IMiddleware
{
    private readonly RolePermissionService _rolePermissionService;

    public DynamicAuthorizationMiddleware(RolePermissionService rolePermissionService)
    {
        _rolePermissionService = rolePermissionService;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var endpoint = context.GetEndpoint();
        var action = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>();

        if (action is null || endpoint!.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            if (IsAjaxOrJsonRequest(context.Request))
            {
                await WriteJsonErrorAsync(context, StatusCodes.Status401Unauthorized, "Vui lòng đăng nhập để tiếp tục.");
                return;
            }

            await context.ChallengeAsync();
            return;
        }

        var actionKey = $"{action.ControllerName}.{action.ActionName}";
        if (!await _rolePermissionService.HasPermissionAsync(context.User, actionKey))
        {
            if (IsAjaxOrJsonRequest(context.Request))
            {
                await WriteJsonErrorAsync(context, StatusCodes.Status403Forbidden, "Bạn không có quyền thực hiện thao tác này.");
                return;
            }

            await context.ForbidAsync();
            return;
        }

        await next(context);
    }

    private static bool IsAjaxOrJsonRequest(HttpRequest request)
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
        string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new { message }));
    }
}
