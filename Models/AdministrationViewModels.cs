using System.ComponentModel.DataAnnotations;

namespace DemoMVC.Models.Administration;

public sealed class RoleListItemViewModel
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int UserCount { get; set; }

    public bool IsSystemRole { get; set; }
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

    public IReadOnlyList<string> Roles { get; set; } = [];
}

public sealed class RoleOptionViewModel
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsSelected { get; set; }
}

public sealed class UserRoleEditViewModel
{
    public string UserId { get; set; } = string.Empty;

    public string? UserName { get; set; }

    public string? Email { get; set; }

    public List<string> SelectedRoles { get; set; } = [];

    public List<RoleOptionViewModel> AvailableRoles { get; set; } = [];
}

public sealed class RoleActionPermissionViewModel
{
    public string ActionKey { get; set; } = string.Empty;

    public string ControllerName { get; set; } = string.Empty;

    public string ActionName { get; set; } = string.Empty;

    public bool IsGranted { get; set; }
}

public sealed class RolePermissionsViewModel
{
    public string RoleId { get; set; } = string.Empty;

    public string RoleName { get; set; } = string.Empty;

    public bool IsSystemRole { get; set; }

    public List<string> SelectedActionKeys { get; set; } = [];

    public List<RoleOptionViewModel> Roles { get; set; } = [];

    public List<RoleActionPermissionViewModel> Actions { get; set; } = [];
}
