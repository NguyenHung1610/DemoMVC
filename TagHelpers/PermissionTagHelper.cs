using DemoMVC.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DemoMVC.TagHelpers;

/// <summary>
/// TagHelper ẩn/hiện phần tử giao diện dựa trên quyền động của người dùng hiện tại.
/// Cách dùng:
///   - asp-permission="Roles.Index" (cần đúng quyền này)
///   - asp-any-permission="Roles.Index,UserRoles.Index,RolePermissions.Index" (cần ít nhất 1 quyền trong danh sách)
/// </summary>
[HtmlTargetElement(Attributes = PermissionAttributeName)]
[HtmlTargetElement(Attributes = AnyPermissionAttributeName)]
public sealed class PermissionTagHelper : TagHelper
{
    private const string PermissionAttributeName = "asp-permission";
    private const string AnyPermissionAttributeName = "asp-any-permission";

    private readonly RolePermissionService _rolePermissionService;

    public PermissionTagHelper(RolePermissionService rolePermissionService)
    {
        _rolePermissionService = rolePermissionService;
    }

    [HtmlAttributeName(PermissionAttributeName)]
    public string? Permission { get; set; }

    [HtmlAttributeName(AnyPermissionAttributeName)]
    public string? AnyPermissions { get; set; }

    [HtmlAttributeNotBound]
    [ViewContext]
    public ViewContext ViewContext { get; set; } = default!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var user = ViewContext.HttpContext.User;
        var cancellationToken = ViewContext.HttpContext.RequestAborted;

        if (!string.IsNullOrWhiteSpace(Permission))
        {
            var allowed = await _rolePermissionService.HasPermissionAsync(
                user,
                Permission.Trim(),
                cancellationToken);
            if (!allowed)
            {
                output.SuppressOutput();
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(AnyPermissions))
        {
            var keys = AnyPermissions
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (keys.Length > 0)
            {
                var hasAny = false;
                foreach (var key in keys)
                {
                    if (await _rolePermissionService.HasPermissionAsync(user, key, cancellationToken))
                    {
                        hasAny = true;
                        break;
                    }
                }

                if (!hasAny)
                {
                    output.SuppressOutput();
                }
            }
        }
    }
}
