namespace ShadowVale.BLL.Interfaces;

// Program dùng hợp đồng này để yêu cầu tạo tài khoản Admin đầu tiên khi khởi động.
public interface IAdminSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}
