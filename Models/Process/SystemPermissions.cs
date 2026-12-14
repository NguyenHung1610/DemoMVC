namespace DemoMVC.Models.Process
{
    public sealed record PermissionDefinition(string Value, string Group, string Description);

    public static class SystemPermissions
    {
        public const string ClaimType = "Permission";

        // Quyền module Sinh viên (Student)
        public const string StudentView = "Student.View";
        public const string StudentCreate = "Student.Create";
        public const string StudentEdit = "Student.Edit";
        public const string StudentDelete = "Student.Delete";
        public const string StudentImport = "Student.Import";
        public const string StudentExport = "Student.Export";

        // Quyền module Sản phẩm (Product)
        public const string ProductView = "Product.View";
        public const string ProductCreate = "Product.Create";
        public const string ProductEdit = "Product.Edit";
        public const string ProductDelete = "Product.Delete";

        // Quyền module Quản trị Tài khoản (Account)
        public const string AccountView = "Account.View";
        public const string AssignRole = "Account.AssignRole";
        public const string AddClaim = "Account.AddClaim";

        // Quyền module Quản trị Vai trò (Role)
        public const string RoleView = "Role.View";
        public const string RoleCreate = "Role.Create";
        public const string RoleEdit = "Role.Edit";
        public const string RoleDelete = "Role.Delete";
        public const string AssignClaim = "Role.AssignClaim";

        public static IReadOnlyList<PermissionDefinition> All { get; } =
        [
            new(StudentView, "Sinh viên", "Xem danh sách & chi tiết sinh viên"),
            new(StudentCreate, "Sinh viên", "Thêm mới sinh viên"),
            new(StudentEdit, "Sinh viên", "Chỉnh sửa thông tin sinh viên"),
            new(StudentDelete, "Sinh viên", "Xóa sinh viên"),
            new(StudentImport, "Sinh viên", "Import sinh viên từ Excel"),
            new(StudentExport, "Sinh viên", "Export sinh viên ra Excel"),

            new(ProductView, "Sản phẩm", "Xem danh sách & chi tiết sản phẩm"),
            new(ProductCreate, "Sản phẩm", "Thêm mới sản phẩm"),
            new(ProductEdit, "Sản phẩm", "Chỉnh sửa sản phẩm"),
            new(ProductDelete, "Sản phẩm", "Xóa sản phẩm"),

            new(AccountView, "Tài khoản", "Xem danh sách tài khoản"),
            new(AssignRole, "Tài khoản", "Gán/gỡ Role cho tài khoản"),
            new(AddClaim, "Tài khoản", "Quản lý User Claim cho tài khoản"),

            new(RoleView, "Vai trò (Role)", "Xem danh sách Role"),
            new(RoleCreate, "Vai trò (Role)", "Tạo mới Role"),
            new(RoleEdit, "Vai trò (Role)", "Chỉnh sửa Role"),
            new(RoleDelete, "Vai trò (Role)", "Xóa Role"),
            new(AssignClaim, "Vai trò (Role)", "Phân quyền hệ thống (Role Claims)")
        ];
    }
}
