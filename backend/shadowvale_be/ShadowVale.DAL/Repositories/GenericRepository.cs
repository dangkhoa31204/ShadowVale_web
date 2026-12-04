using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai IGenericRepository<T>, cung cấp thao tác EF Core dùng chung cho các repository kế thừa.
// DbSet<T> lấy từ ShadowValeDbContext và tương ứng với bảng của entity T trong PostgreSQL.
public class GenericRepository<T>(ShadowValeDbContext context) : IGenericRepository<T> where T : BaseEntity
{
    protected readonly ShadowValeDbContext Context = context;
    protected readonly DbSet<T> DbSet = context.Set<T>();

    // Tìm bản ghi theo khóa Id và trả null nếu không có. EF theo dõi entity để caller có thể sửa rồi lưu.
    public Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        DbSet.FirstOrDefaultAsync(e => e.Id == id, ct);

    // Đọc toàn bộ DbSet ở chế độ AsNoTracking cho tác vụ chỉ đọc.
    public Task<List<T>> GetAllAsync(CancellationToken ct = default) =>
        DbSet.AsNoTracking().ToListAsync(ct);

    // Đưa entity mới vào bộ theo dõi của EF. Lệnh INSERT được thực hiện khi gọi SaveChangesAsync.
    public async Task AddAsync(T entity, CancellationToken ct = default) =>
        await DbSet.AddAsync(entity, ct);

    // Đánh dấu entity đã thay đổi để EF sinh lệnh UPDATE khi lưu.
    public void Update(T entity) => DbSet.Update(entity);

    // Đánh dấu entity cần xóa để EF xử lý khi lưu.
    public void Remove(T entity) => DbSet.Remove(entity);

    // Ghi toàn bộ thay đổi đang được theo dõi trong DbContext dùng chung và trả số mục trạng thái được ghi.
    public Task<int> SaveChangesAsync(CancellationToken ct = default) =>
        Context.SaveChangesAsync(ct);
}
