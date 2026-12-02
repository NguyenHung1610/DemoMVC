namespace DemoMVC.Models;

public sealed class RoleActionPermission
{
    public string RoleId { get; set; } = string.Empty;

    public string ActionKey { get; set; } = string.Empty;

    public string ControllerName { get; set; } = string.Empty;

    public string ActionName { get; set; } = string.Empty;
}
