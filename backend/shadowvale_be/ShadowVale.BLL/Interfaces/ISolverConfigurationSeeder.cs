namespace ShadowVale.BLL.Interfaces;

// Program dùng hợp đồng này để nạp cấu hình solver mặc định nếu cơ sở dữ liệu chưa có cấu hình.
public interface ISolverConfigurationSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}
