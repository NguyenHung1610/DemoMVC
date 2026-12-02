using System.Reflection;
using DemoMVC.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DemoMVC.Services;

public sealed record MvcActionPermissionDescriptor(
    string ControllerName,
    string ActionName,
    string ActionKey,
    string DisplayName,
    string ControllerDisplayName = "",
    PermissionOperationType OperationType = PermissionOperationType.Manage,
    string OperationLabel = "Thao tác",
    string HttpMethods = "GET");

public sealed record MvcControllerPermissionGroup(
    string ControllerName,
    string ControllerDisplayName,
    int SortOrder,
    IReadOnlyList<MvcActionPermissionDescriptor> Actions);

/// <summary>
/// Dịch vụ quét và chuẩn hóa danh mục quyền theo từng Controller và Action trong assembly của ứng dụng.
/// Hỗ trợ cả runtime qua IActionDescriptorCollectionProvider và reflection fallback cho unit test.
/// </summary>
public sealed class MvcActionCatalogService
{
    private readonly IActionDescriptorCollectionProvider? _actionDescriptorProvider;
    private readonly Assembly _applicationAssembly;

    [ActivatorUtilitiesConstructor]
    public MvcActionCatalogService(IActionDescriptorCollectionProvider actionDescriptorProvider)
        : this(actionDescriptorProvider, typeof(MvcActionCatalogService).Assembly)
    {
    }

    public MvcActionCatalogService(
        IActionDescriptorCollectionProvider? actionDescriptorProvider,
        Assembly applicationAssembly)
    {
        _actionDescriptorProvider = actionDescriptorProvider;
        _applicationAssembly = applicationAssembly;
    }

    public IReadOnlyList<MvcActionPermissionDescriptor> GetProtectedActions()
    {
        var rawDescriptors = _actionDescriptorProvider is not null
            ? DiscoverFromActionDescriptors(_actionDescriptorProvider)
            : DiscoverFromAssembly(_applicationAssembly);

        return rawDescriptors
            .GroupBy(item => item.ActionKey, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.First();
                var methods = string.Join(
                    "/",
                    group.SelectMany(item => item.Verbs)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(GetVerbOrder));
                var operation = AppPermissions.GetOperationType(first.ControllerName, first.ActionName);

                return new MvcActionPermissionDescriptor(
                    ControllerName: first.ControllerName,
                    ActionName: first.ActionName,
                    ActionKey: first.ActionKey,
                    DisplayName: AppPermissions.GetActionDisplayName(first.ControllerName, first.ActionName),
                    ControllerDisplayName: AppPermissions.GetControllerDisplayName(first.ControllerName),
                    OperationType: operation,
                    OperationLabel: AppPermissions.GetOperationLabel(operation),
                    HttpMethods: string.IsNullOrWhiteSpace(methods) ? "GET" : methods);
            })
            .OrderBy(action => AppPermissions.GetControllerSortOrder(action.ControllerName))
            .ThenBy(action => action.ControllerName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(action => GetOperationOrder(action.OperationType))
            .ThenBy(action => action.ActionName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<MvcControllerPermissionGroup> GetGroupedProtectedActions()
    {
        return GetProtectedActions()
            .GroupBy(action => action.ControllerName, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.First();
                return new MvcControllerPermissionGroup(
                    ControllerName: first.ControllerName,
                    ControllerDisplayName: first.ControllerDisplayName,
                    SortOrder: AppPermissions.GetControllerSortOrder(first.ControllerName),
                    Actions: group.ToArray());
            })
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.ControllerName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private IEnumerable<RawActionEntry> DiscoverFromActionDescriptors(
        IActionDescriptorCollectionProvider provider)
    {
        return provider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(action => action.ControllerTypeInfo.Assembly == _applicationAssembly)
            .Where(action => !AllowsAnonymous(action))
            .Where(action => !AppPermissions.IsPublicOrAuthEndpoint(action.ControllerName, action.ActionName))
            .Select(action => new RawActionEntry(
                action.ControllerName,
                action.ActionName,
                AppPermissions.BuildActionKey(action.ControllerName, action.ActionName),
                ExtractHttpMethods(action.MethodInfo)));
    }

    private static IEnumerable<RawActionEntry> DiscoverFromAssembly(Assembly assembly)
    {
        var controllerTypes = assembly.GetTypes()
            .Where(type =>
                type is { IsClass: true, IsAbstract: false, IsPublic: true } &&
                typeof(ControllerBase).IsAssignableFrom(type) &&
                !type.IsDefined(typeof(NonControllerAttribute), inherit: true));

        foreach (var controllerType in controllerTypes)
        {
            if (controllerType.IsDefined(typeof(AllowAnonymousAttribute), inherit: true))
            {
                continue;
            }

            var controllerName = controllerType.Name.EndsWith("Controller", StringComparison.Ordinal)
                ? controllerType.Name[..^"Controller".Length]
                : controllerType.Name;

            var methods = controllerType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method =>
                    !method.IsSpecialName &&
                    !method.IsDefined(typeof(NonActionAttribute), inherit: true) &&
                    !method.IsDefined(typeof(AllowAnonymousAttribute), inherit: true));

            foreach (var method in methods)
            {
                var actionNameAttribute = method.GetCustomAttribute<ActionNameAttribute>(inherit: true);
                var actionName = actionNameAttribute?.Name ?? method.Name;

                if (AppPermissions.IsPublicOrAuthEndpoint(controllerName, actionName))
                {
                    continue;
                }

                yield return new RawActionEntry(
                    controllerName,
                    actionName,
                    AppPermissions.BuildActionKey(controllerName, actionName),
                    ExtractHttpMethods(method));
            }
        }
    }

    private static bool AllowsAnonymous(ControllerActionDescriptor action)
    {
        return action.EndpointMetadata.OfType<IAllowAnonymous>().Any() ||
               action.MethodInfo.IsDefined(typeof(AllowAnonymousAttribute), inherit: true) ||
               action.ControllerTypeInfo.IsDefined(typeof(AllowAnonymousAttribute), inherit: true);
    }

    private static IReadOnlyList<string> ExtractHttpMethods(MethodInfo methodInfo)
    {
        var verbs = methodInfo
            .GetCustomAttributes<HttpMethodAttribute>(inherit: true)
            .SelectMany(attr => attr.HttpMethods)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return verbs.Length > 0 ? verbs : ["GET"];
    }

    private static int GetOperationOrder(PermissionOperationType operation) =>
        operation switch
        {
            PermissionOperationType.View => 1,
            PermissionOperationType.Create => 2,
            PermissionOperationType.Edit => 3,
            PermissionOperationType.Delete => 4,
            PermissionOperationType.ImportExport => 5,
            PermissionOperationType.Manage => 6,
            _ => 9
        };

    private static int GetVerbOrder(string verb) =>
        verb.ToUpperInvariant() switch
        {
            "GET" => 1,
            "POST" => 2,
            "PUT" => 3,
            "PATCH" => 4,
            "DELETE" => 5,
            _ => 9
        };

    private sealed record RawActionEntry(
        string ControllerName,
        string ActionName,
        string ActionKey,
        IReadOnlyList<string> Verbs);
}
