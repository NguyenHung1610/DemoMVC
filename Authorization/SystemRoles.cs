namespace DemoMVC.Authorization;

/// <summary>
/// Định nghĩa tập trung các hằng số Role hệ thống và Role cơ bản trong ứng dụng.
/// </summary>
public static class SystemRoles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Lecturer = "Lecturer";
    public const string Student = "Student";
    public const string User = "User";

    /// <summary>
    /// Danh sách các Role mẫu/cơ bản của hệ thống.
    /// </summary>
    public static IReadOnlyList<string> StandardRoles { get; } =
    [
        Admin,
        Manager,
        Lecturer,
        Student,
        User
    ];

    private static readonly HashSet<string> ProtectedSystemRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        Admin
    };

    /// <summary>
    /// Kiểm tra Role có phải Role quản trị hệ thống mặc định (không cho phép đổi tên/xóa/hạ quyền) hay không.
    /// </summary>
    public static bool IsSystemRole(string? roleName) =>
        !string.IsNullOrWhiteSpace(roleName) && ProtectedSystemRoles.Contains(roleName.Trim());

    /// <summary>
    /// Mô tả tiếng Việt dễ hiểu cho các Role phổ biến.
    /// </summary>
    public static string GetDescription(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return string.Empty;
        }

        return roleName.Trim().ToUpperInvariant() switch
        {
            "ADMIN" => "Quản trị viên hệ thống (toàn quyền mặc định, tự động đồng bộ 100% quyền)",
            "MANAGER" => "Quản lý nghiệp vụ (phân quyền linh hoạt theo chức năng)",
            "LECTURER" => "Giảng viên / Cán bộ phụ trách",
            "STUDENT" => "Sinh viên tra cứu thông tin",
            "USER" => "Người dùng cơ bản (quyền xem mặc định)",
            _ => "Role tùy chỉnh cấu hình theo nhu cầu"
        };
    }
}
