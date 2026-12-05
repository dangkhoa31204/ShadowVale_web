using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai ISolverConfigurationRepository, kế thừa GenericRepository<SolverConfiguration> cho bảng shadowvale.solver_configurations.
public class SolverConfigurationRepository(ShadowValeDbContext context)
    : GenericRepository<SolverConfiguration>(context), ISolverConfigurationRepository
{
    // Áp dụng các bộ lọc tùy chọn lên truy vấn chỉ đọc, sắp xếp theo Code rồi thêm số phiên và kết quả.
    public Task<List<SolverConfigurationUsage>> SearchAsync(
        SolverFamily? family, SolverAlgorithm? algorithm, bool? isActive, CancellationToken ct = default)
    {
        var query = DbSet.AsNoTracking();

        if (family is not null)
            query = query.Where(s => s.Family == family);
        if (algorithm is not null)
            query = query.Where(s => s.Algorithm == algorithm);
        if (isActive is not null)
            query = query.Where(s => s.IsActive == isActive);

        return WithUsage(query.OrderBy(s => s.Code)).ToListAsync(ct);
    }

    // Lọc cấu hình theo ID và lấy một kết quả kèm số lượt tham chiếu từ WithUsage.
    public Task<SolverConfigurationUsage?> GetUsageAsync(Guid id, CancellationToken ct = default) =>
        WithUsage(DbSet.Where(s => s.Id == id)).FirstOrDefaultAsync(ct);

    // Kiểm tra Code trong solver_configurations, dùng khi tạo hoặc sao chép cấu hình.
    public Task<bool> CodeExistsAsync(string code, CancellationToken ct = default) =>
        DbSet.AnyAsync(s => s.Code == code, ct);

    // Kiểm tra bảng solver_configurations có hàng nào để seeder quyết định có cần nạp dữ liệu ban đầu.
    public Task<bool> AnyAsync(CancellationToken ct = default) => DbSet.AnyAsync(ct);

    // Lấy cấu hình IsActive = true theo thứ tự Code để kiểm tra điều kiện A/B hoặc cấp cấu hình cho game.
    public Task<List<SolverConfiguration>> GetActiveAsync(CancellationToken ct = default) =>
        DbSet.Where(s => s.IsActive).OrderBy(s => s.Code).ToListAsync(ct);

    // Tìm bản ghi solver_configurations theo Code và trả null nếu chưa có.
    public Task<SolverConfiguration?> GetByCodeAsync(string code, CancellationToken ct = default) =>
        DbSet.FirstOrDefaultAsync(s => s.Code == code, ct);

    // Chiếu mỗi cấu hình thành SolverConfigurationUsage cùng hai bộ đếm SQL theo SolverConfigurationId.
    // Bộ đếm lấy từ shadowvale.game_sessions và shadowvale.coordination_results.
    private IQueryable<SolverConfigurationUsage> WithUsage(IQueryable<SolverConfiguration> query) =>
        query.Select(s => new SolverConfigurationUsage(
            s,
            Context.GameSessions.Count(g => g.SolverConfigurationId == s.Id),
            Context.CoordinationResults.Count(r => r.SolverConfigurationId == s.Id)));
}
