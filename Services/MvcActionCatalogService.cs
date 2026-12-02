using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace DemoMVC.Services;

public sealed record MvcActionPermissionDescriptor(
    string ControllerName,
    string ActionName,
    string ActionKey,
    string DisplayName);

public sealed class MvcActionCatalogService
{
    private readonly IActionDescriptorCollectionProvider _actionDescriptorProvider;

    public MvcActionCatalogService(IActionDescriptorCollectionProvider actionDescriptorProvider)
    {
        _actionDescriptorProvider = actionDescriptorProvider;
    }

    public IReadOnlyList<MvcActionPermissionDescriptor> GetProtectedActions()
    {
        return _actionDescriptorProvider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(action => !AllowsAnonymous(action))
            .Select(action => new MvcActionPermissionDescriptor(
                action.ControllerName,
                action.ActionName,
                $"{action.ControllerName}.{action.ActionName}",
                $"{action.ControllerName} / {action.ActionName}"))
            .DistinctBy(action => action.ActionKey, StringComparer.OrdinalIgnoreCase)
            .OrderBy(action => action.ControllerName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(action => action.ActionName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool AllowsAnonymous(ControllerActionDescriptor action)
    {
        return action.EndpointMetadata.OfType<IAllowAnonymous>().Any();
    }
}
