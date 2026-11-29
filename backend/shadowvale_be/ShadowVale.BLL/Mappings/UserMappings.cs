using ShadowVale.BLL.DTOs.Users;
using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Mappings;

public static class UserMappings
{
    // Chuyen ban ghi sang du lieu tra ve.
    public static UserDto ToDto(this User user) => new(
        user.Id,
        user.Username,
        user.Email,
        user.FullName,
        user.Role.ToString(),
        user.IsActive,
        user.LastLoginAt,
        user.CreatedAt);

    // Doc ten va kiem tra vai tro.
    public static UserRole ParseRole(string role, string field = "Role") => EnumParsing.Parse<UserRole>(role, field);

    // Chuan hoa ten dang nhap hoac email.
    public static string NormalizeIdentifier(string value) => value.Trim().ToLowerInvariant();
}
