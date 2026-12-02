using DemoMVC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DemoMVC.Authorization;

/// <summary>
/// Attribute/Filter phân quyền động tùy chọn trên Controller hoặc Action,
/// cho phép chỉ định mã quyền tường minh hoặc tự suy ra từ Controller.Action.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class PermissionAuthorizeAttribute : TypeFilterAttribute
{
    public PermissionAuthorizeAttribute(string? actionKey = null)
        : base(typeof(DynamicPermissionAuthorizationFilter))
    {
        Arguments = [actionKey ?? string.Empty];
    }
}

public sealed class DynamicPermissionAuthorizationFilter : IAsyncAuthorizationFilter
{
    private readonly string _explicitActionKey;
    private readonly RolePermissionService _rolePermissionService;

    public DynamicPermissionAuthorizationFilter(
        string explicitActionKey,
        RolePermissionService rolePermissionService)
    {
        _explicitActionKey = explicitActionKey;
        _rolePermissionService = rolePermissionService;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            return;
        }

        var actionKey = _explicitActionKey;
        if (string.IsNullOrWhiteSpace(actionKey) &&
            context.ActionDescriptor is ControllerActionDescriptor descriptor)
        {
            if (AppPermissions.IsPublicOrAuthEndpoint(descriptor.ControllerName, descriptor.ActionName))
            {
                return;
            }

            actionKey = AppPermissions.BuildActionKey(descriptor.ControllerName, descriptor.ActionName);
        }

        if (string.IsNullOrWhiteSpace(actionKey))
        {
            return;
        }

        var httpContext = context.HttpContext;
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            context.Result = DynamicAuthorizationMiddleware.IsAjaxOrJsonRequest(httpContext.Request)
                ? new JsonResult(new { message = "Vui lòng đăng nhập để tiếp tục." })
                {
                    StatusCode = StatusCodes.Status401Unauthorized
                }
                : new ChallengeResult();
            return;
        }

        if (!await _rolePermissionService.HasPermissionAsync(
                httpContext.User,
                actionKey,
                httpContext.RequestAborted))
        {
            context.Result = DynamicAuthorizationMiddleware.IsAjaxOrJsonRequest(httpContext.Request)
                ? new JsonResult(new
                {
                    message = $"Bạn không có quyền thực hiện thao tác này ({actionKey}).",
                    actionKey
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                }
                : new ForbidResult();
        }
    }
}
