using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.BLL.Options;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Triển khai IAdminSeeder, được Program gọi khi API khởi động. Cấu hình SeedAdmin cấp thông tin tài khoản quản trị đầu tiên.
// IUserRepository kiểm tra và ghi bảng users. Mật khẩu lấy từ cấu hình triển khai rồi được băm trước khi lưu.
public class AdminSeeder(
    IUserRepository users,
    IPasswordHasher<User> passwordHasher,
    IOptions<SeedAdminOptions> options,
    ILogger<AdminSeeder> logger) : IAdminSeeder
{
    // Bỏ qua nếu thiếu username/email/mật khẩu hoặc users đã có vai trò Admin.
    // Khi cần tạo, chuẩn hóa định danh, băm mật khẩu và lưu User với vai trò Admin qua IUserRepository.
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var seed = options.Value;
        if (string.IsNullOrWhiteSpace(seed.Username) || string.IsNullOrWhiteSpace(seed.Email) || string.IsNullOrWhiteSpace(seed.Password))
            return;

        if (await users.AnyAdminAsync(ct))
            return;

        var admin = new User
        {
            Username = UserMappings.NormalizeIdentifier(seed.Username),
            Email = UserMappings.NormalizeIdentifier(seed.Email),
            FullName = "Administrator",
            Role = UserRole.Admin
        };
        admin.PasswordHash = passwordHasher.HashPassword(admin, seed.Password);

        await users.AddAsync(admin, ct);
        await users.SaveChangesAsync(ct);
        logger.LogInformation("Seeded initial admin account '{Username}'", admin.Username);
    }
}
