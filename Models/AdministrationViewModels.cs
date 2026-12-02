using System.ComponentModel.DataAnnotations;
using DemoMVC.Authorization;

namespace DemoMVC.Models.Administration;

public sealed class RoleListItemViewModel
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public int UserCount { get; set; }

    public int PermissionCount { get; set; }

    public int TotalCatalogActions { get; set; }

    public bool IsSystemRole { get; set; }

    public IReadOnlyList<string> SampleUsers { get; set; } = [];
}

public sealed class RoleEditViewModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên Role.")]
    [StringLength(256, ErrorMessage = "Tên Role không được vượt quá 256 ký tự.")]
    [Display(Name = "Tên Role")]
    public string Name { get; set; } = string.Empty;
}

public sealed class UserRoleListItemViewModel
{
    public string UserId { get; set; } = string.Empty;

    public string? UserName { get; set; }

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    public bool IsLockedOut { get; set; }

    public bool IsCurrentUser { get; set; }

    public IReadOnlyList<string> Roles { get; set; } = [];
}

public sealed class UserRolesIndexViewModel
{
    public string SearchTerm { get; set; } = string.Empty;

    public string RoleFilter { get; set; } = string.Empty;

    public IReadOnlyList<string> AvailableRoles { get; set; } = [];

    public IReadOnlyList<UserRoleListItemViewModel> Users { get; set; } = [];
}

public sealed class RoleOptionViewModel
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool IsSystemRole { get; set; }

    public int UserCount { get; set; }

    public int PermissionCount { get; set; }

    public bool IsSelected { get; set; }
}

public sealed class UserRoleEditViewModel
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    public string? UserName { get; set; }

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    public IReadOnlyList<string> CurrentRoles { get; set; } = [];

    public List<string> SelectedRoles { get; set; } = [];

    public List<RoleOptionViewModel> AvailableRoles { get; set; } = [];
}

public sealed class RoleActionPermissionViewModel
{
    public string ActionKey { get; set; } = string.Empty;

    public string ControllerName { get; set; } = string.Empty;

    public string ControllerDisplayName { get; set; } = string.Empty;

    public string ActionName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public PermissionOperationType OperationType { get; set; }

    public string OperationLabel { get; set; } = string.Empty;

    public string HttpMethods { get; set; } = "GET";

    public bool IsGranted { get; set; }
}

public sealed class ControllerPermissionGroupViewModel
{
    public string ControllerName { get; set; } = string.Empty;

    public string ControllerDisplayName { get; set; } = string.Empty;

    public List<RoleActionPermissionViewModel> Actions { get; set; } = [];

    public int GrantedCount => Actions.Count(action => action.IsGranted);

    public int TotalCount => Actions.Count;
}

public sealed class RolePermissionsViewModel
{
    public string RoleId { get; set; } = string.Empty;

    public string RoleName { get; set; } = string.Empty;

    public string RoleDescription { get; set; } = string.Empty;

    public bool IsSystemRole { get; set; }

    public int AssignedUserCount { get; set; }

    public List<string> SelectedActionKeys { get; set; } = [];

    public List<RoleOptionViewModel> Roles { get; set; } = [];

    public List<RoleActionPermissionViewModel> Actions { get; set; } = [];

    public List<ControllerPermissionGroupViewModel> ControllerGroups { get; set; } = [];
}
