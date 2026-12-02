namespace DemoMVC.Authorization;

/// <summary>
/// Phân loại nhóm thao tác của một Action để hiển thị trực quan và lọc nhanh trên giao diện.
/// </summary>
public enum PermissionOperationType
{
    View,
    Create,
    Edit,
    Delete,
    ImportExport,
    Manage
}

/// <summary>
/// Danh mục hằng số quyền chuẩn hóa theo định dạng Controller.Action và metadata hiển thị tiếng Việt.
/// </summary>
public static class AppPermissions
{
    public const string ClaimType = "permission";

    public static class Students
    {
        public const string Controller = "Student";
        public const string Index = "Student.Index";
        public const string Table = "Student.Table";
        public const string Details = "Student.Details";
        public const string Create = "Student.Create";
        public const string Edit = "Student.Edit";
        public const string Delete = "Student.Delete";
    }

    public static class Products
    {
        public const string Controller = "Product";
        public const string Index = "Product.Index";
        public const string Details = "Product.Details";
        public const string Create = "Product.Create";
        public const string Edit = "Product.Edit";
        public const string Delete = "Product.Delete";
        public const string Upload = "Product.Upload";
    }

    public static class ExcelImports
    {
        public const string Controller = "ExcelImport";
        public const string Index = "ExcelImport.Index";
        public const string DownloadTemplate = "ExcelImport.DownloadTemplate";
        public const string Preview = "ExcelImport.Preview";
        public const string Import = "ExcelImport.Import";
    }

    public static class Roles
    {
        public const string Controller = "Roles";
        public const string Index = "Roles.Index";
        public const string Create = "Roles.Create";
        public const string Edit = "Roles.Edit";
        public const string Delete = "Roles.Delete";
    }

    public static class UserRoles
    {
        public const string Controller = "UserRoles";
        public const string Index = "UserRoles.Index";
        public const string Edit = "UserRoles.Edit";
        public const string ConfirmEmail = "UserRoles.ConfirmEmail";
    }

    public static class RolePermissions
    {
        public const string Controller = "RolePermissions";
        public const string Index = "RolePermissions.Index";
        public const string Save = "RolePermissions.Save";
    }

    /// <summary>
    /// Danh sách quyền xem cơ bản gợi ý cho Role người dùng thông thường (User).
    /// </summary>
    public static IReadOnlyList<string> DefaultBasicUserPermissions { get; } =
    [
        Students.Index,
        Students.Table,
        Students.Details,
        Products.Index,
        Products.Details
    ];

    /// <summary>
    /// Các endpoint xác thực, công khai hoặc trang lỗi luôn được bỏ qua khi quét/kiểm tra quyền động
    /// nhằm chống vòng lặp chuyển hướng (RedirectLoop).
    /// </summary>
    private static readonly HashSet<string> PublicOrAuthEndpoints = new(StringComparer.OrdinalIgnoreCase)
    {
        "Account.Login",
        "Account.Register",
        "Account.RegisterConfirmation",
        "Account.ConfirmEmail",
        "Account.ResendConfirmation",
        "Account.ForgotPassword",
        "Account.ForgotPasswordConfirmation",
        "Account.ResetPassword",
        "Account.ResetPasswordConfirmation",
        "Account.Logout",
        "Account.AccessDenied",
        "Home.Index",
        "Home.Privacy",
        "Home.Error"
    };

    private static readonly Dictionary<string, (string Title, int Order)> ControllerMetadata =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Student"] = ("Quản lý Sinh viên", 10),
            ["ExcelImport"] = ("Nhập sinh viên từ Excel", 20),
            ["Product"] = ("Quản lý Sản phẩm", 30),
            ["Roles"] = ("Quản trị Role", 40),
            ["UserRoles"] = ("Gán Role cho Người dùng", 50),
            ["RolePermissions"] = ("Phân quyền theo Role", 60),
            ["Home"] = ("Trang chung", 70),
            ["Account"] = ("Tài khoản", 80)
        };

    private static readonly Dictionary<string, (string DisplayName, PermissionOperationType Operation)> ActionMetadata =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [Students.Index] = ("Xem trang danh sách sinh viên", PermissionOperationType.View),
            [Students.Table] = ("Tải bảng & tìm kiếm sinh viên (AJAX)", PermissionOperationType.View),
            [Students.Details] = ("Xem chi tiết hồ sơ sinh viên", PermissionOperationType.View),
            [Students.Create] = ("Thêm mới sinh viên", PermissionOperationType.Create),
            [Students.Edit] = ("Chỉnh sửa thông tin sinh viên", PermissionOperationType.Edit),
            [Students.Delete] = ("Xóa sinh viên", PermissionOperationType.Delete),

            [ExcelImports.Index] = ("Điều hướng trang nhập Excel", PermissionOperationType.View),
            [ExcelImports.DownloadTemplate] = ("Tải file Excel mẫu nhập sinh viên", PermissionOperationType.ImportExport),
            [ExcelImports.Preview] = ("Xem trước & kiểm tra dữ liệu Excel", PermissionOperationType.ImportExport),
            [ExcelImports.Import] = ("Thực hiện Import sinh viên từ Excel", PermissionOperationType.ImportExport),

            [Products.Index] = ("Xem danh sách sản phẩm", PermissionOperationType.View),
            [Products.Details] = ("Xem chi tiết sản phẩm", PermissionOperationType.View),
            [Products.Create] = ("Thêm mới sản phẩm", PermissionOperationType.Create),
            [Products.Edit] = ("Chỉnh sửa sản phẩm", PermissionOperationType.Edit),
            [Products.Delete] = ("Xóa sản phẩm", PermissionOperationType.Delete),
            [Products.Upload] = ("Tải file Excel sản phẩm lên máy chủ", PermissionOperationType.ImportExport),

            [Roles.Index] = ("Xem danh sách Role", PermissionOperationType.View),
            [Roles.Create] = ("Tạo mới Role", PermissionOperationType.Create),
            [Roles.Edit] = ("Chỉnh sửa tên Role", PermissionOperationType.Edit),
            [Roles.Delete] = ("Xóa Role", PermissionOperationType.Delete),

            [UserRoles.Index] = ("Xem danh sách người dùng & Role", PermissionOperationType.View),
            [UserRoles.Edit] = ("Cập nhật Role cho người dùng", PermissionOperationType.Manage),
            [UserRoles.ConfirmEmail] = ("Xác thực nhanh email tài khoản", PermissionOperationType.Manage),

            [RolePermissions.Index] = ("Xem ma trận phân quyền theo Role", PermissionOperationType.View),
            [RolePermissions.Save] = ("Lưu cấu hình phân quyền cho Role", PermissionOperationType.Manage)
        };

    public static string BuildActionKey(string controllerName, string actionName) =>
        $"{controllerName.Trim()}.{actionName.Trim()}";

    public static bool IsPublicOrAuthEndpoint(string? controllerName, string? actionName)
    {
        if (string.IsNullOrWhiteSpace(controllerName) || string.IsNullOrWhiteSpace(actionName))
        {
            return false;
        }

        return PublicOrAuthEndpoints.Contains(BuildActionKey(controllerName, actionName));
    }

    public static string GetControllerDisplayName(string controllerName) =>
        ControllerMetadata.TryGetValue(controllerName, out var meta)
            ? meta.Title
            : $"Quản lý {controllerName}";

    public static int GetControllerSortOrder(string controllerName) =>
        ControllerMetadata.TryGetValue(controllerName, out var meta)
            ? meta.Order
            : 100;

    public static string GetActionDisplayName(string controllerName, string actionName)
    {
        var key = BuildActionKey(controllerName, actionName);
        if (ActionMetadata.TryGetValue(key, out var meta))
        {
            return meta.DisplayName;
        }

        return InferOperationType(actionName) switch
        {
            PermissionOperationType.View when actionName.Equals("Index", StringComparison.OrdinalIgnoreCase)
                => $"Xem danh sách {controllerName}",
            PermissionOperationType.View when actionName.Equals("Details", StringComparison.OrdinalIgnoreCase)
                => $"Xem chi tiết {controllerName}",
            PermissionOperationType.Create => $"Tạo mới {controllerName} ({actionName})",
            PermissionOperationType.Edit => $"Cập nhật {controllerName} ({actionName})",
            PermissionOperationType.Delete => $"Xóa {controllerName} ({actionName})",
            PermissionOperationType.ImportExport => $"Xuất/Nhập dữ liệu ({actionName})",
            _ => $"{GetControllerDisplayName(controllerName)} - {actionName}"
        };
    }

    public static PermissionOperationType GetOperationType(string controllerName, string actionName)
    {
        var key = BuildActionKey(controllerName, actionName);
        return ActionMetadata.TryGetValue(key, out var meta)
            ? meta.Operation
            : InferOperationType(actionName);
    }

    public static string GetOperationLabel(PermissionOperationType operation) =>
        operation switch
        {
            PermissionOperationType.View => "Xem",
            PermissionOperationType.Create => "Tạo mới",
            PermissionOperationType.Edit => "Cập nhật",
            PermissionOperationType.Delete => "Xóa",
            PermissionOperationType.ImportExport => "Import/Export",
            PermissionOperationType.Manage => "Quản trị",
            _ => "Thao tác"
        };

    private static PermissionOperationType InferOperationType(string actionName)
    {
        if (actionName.StartsWith("Index", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Details", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("List", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Table", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Get", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("View", StringComparison.OrdinalIgnoreCase))
        {
            return PermissionOperationType.View;
        }

        if (actionName.StartsWith("Create", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Add", StringComparison.OrdinalIgnoreCase))
        {
            return PermissionOperationType.Create;
        }

        if (actionName.StartsWith("Edit", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Update", StringComparison.OrdinalIgnoreCase))
        {
            return PermissionOperationType.Edit;
        }

        if (actionName.StartsWith("Delete", StringComparison.OrdinalIgnoreCase) ||
            actionName.StartsWith("Remove", StringComparison.OrdinalIgnoreCase))
        {
            return PermissionOperationType.Delete;
        }

        if (actionName.Contains("Import", StringComparison.OrdinalIgnoreCase) ||
            actionName.Contains("Export", StringComparison.OrdinalIgnoreCase) ||
            actionName.Contains("Download", StringComparison.OrdinalIgnoreCase) ||
            actionName.Contains("Upload", StringComparison.OrdinalIgnoreCase) ||
            actionName.Contains("Preview", StringComparison.OrdinalIgnoreCase))
        {
            return PermissionOperationType.ImportExport;
        }

        return PermissionOperationType.Manage;
    }
}
