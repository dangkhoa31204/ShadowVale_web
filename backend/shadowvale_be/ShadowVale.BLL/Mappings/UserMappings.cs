using ShadowVale.BLL.DTOs.Users;
using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Mappings;

public static class UserMappings
{
    // Chuyển entity đọc từ users sang UserDto dùng cho API quản trị và xác thực. DTO loại bỏ PasswordHash.
    public static UserDto ToDto(this User user) => new(
        user.Id,
        user.Username,
        user.Email,
        user.FullName,
        user.Role.ToString(),
        user.IsActive,
        user.LastLoginAt,
        user.CreatedAt);

    // Chuyển tên vai trò từ form hoặc query thành UserRole. EnumParsing báo lỗi cho trường tương ứng nếu tên không hợp lệ.
    public static UserRole ParseRole(string role, string field = "Role") => EnumParsing.Parse<UserRole>(role, field);

    // Bỏ khoảng trắng đầu/cuối và chuyển về chữ thường theo quy tắc cố định để đăng nhập, tạo tài khoản và kiểm tra trùng nhất quán.
    public static string NormalizeIdentifier(string value) => value.Trim().ToLowerInvariant();
}
