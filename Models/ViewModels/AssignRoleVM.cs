namespace DemoMVC.Models.ViewModels
{
    public class RoleVM
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    public class AssignRoleVM
    {
        public string UserId { get; set; } = string.Empty;
        public string UserEmail { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public IList<string> SelectedRoles { get; set; } = [];
        public IList<RoleVM> AllRoles { get; set; } = [];
    }
}
