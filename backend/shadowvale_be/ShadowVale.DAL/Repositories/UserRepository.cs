using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai IUserRepository và kế thừa GenericRepository<User>. DbSet làm việc với bảng shadowvale.users.
public class UserRepository(ShadowValeDbContext context) : GenericRepository<User>(context), IUserRepository
{
    // Mở giao dịch trên DbContext dùng chung, chạy thao tác do service truyền vào và commit khi thành công.
    // Dùng để lưu thay đổi tài khoản cùng thao tác thu hồi phiên.
    public async Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken ct = default)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await operation();
        await transaction.CommitAsync(ct);
    }
    // Tra users bằng username hoặc email đã chuẩn hóa từ AuthService. Trả User để xác minh mật khẩu và trạng thái.
    public Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail, CancellationToken ct = default) =>
        DbSet.FirstOrDefaultAsync(u => u.Username == usernameOrEmail || u.Email == usernameOrEmail, ct);

    // Kiểm tra users có username đã chuẩn hóa mà Admin muốn cấp hay chưa.
    public Task<bool> UsernameExistsAsync(string username, CancellationToken ct = default) =>
        DbSet.AnyAsync(u => u.Username == username, ct);

    // Kiểm tra email trùng trong users. Khi sửa tài khoản, bỏ qua ID bản ghi đang cập nhật.
    public Task<bool> EmailExistsAsync(string email, Guid? excludeUserId = null, CancellationToken ct = default) =>
        DbSet.AnyAsync(u => u.Email == email && u.Id != excludeUserId, ct);

    // Trả true nếu users có tài khoản mang vai trò Admin, kể cả tài khoản đã bị vô hiệu hóa. Seeder dùng kết quả này để quyết định có tạo thêm hay không.
    public Task<bool> AnyAdminAsync(CancellationToken ct = default) =>
        DbSet.AnyAsync(u => u.Role == UserRole.Admin, ct);

    // Lọc users theo username/email/họ tên, vai trò và trạng thái bằng truy vấn chỉ đọc.
    // Đếm bản ghi khớp bộ lọc trước, sau đó sắp xếp theo username và lấy đúng trang.
    public async Task<(List<User> Items, int TotalCount)> SearchAsync(
        string? search, UserRole? role, bool? isActive, int page, int pageSize, CancellationToken ct = default)
    {
        if (page is < 1 or > 1000000 || pageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(page), "Invalid pagination.");
        var query = DbSet.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.Username.Contains(term) ||
                u.Email.Contains(term) ||
                (u.FullName != null && u.FullName.ToLower().Contains(term)));
        }

        if (role is not null)
            query = query.Where(u => u.Role == role);

        if (isActive is not null)
            query = query.Where(u => u.IsActive == isActive);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(u => u.Username)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }
}
