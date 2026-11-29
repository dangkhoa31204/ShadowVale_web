using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

public class GenericRepository<T>(ShadowValeDbContext context) : IGenericRepository<T> where T : BaseEntity
{
    protected readonly ShadowValeDbContext Context = context;
    protected readonly DbSet<T> DbSet = context.Set<T>();

    // Tim ban ghi theo ID.
    public Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        DbSet.FirstOrDefaultAsync(e => e.Id == id, ct);

    // Doc danh sach ban ghi.
    public Task<List<T>> GetAllAsync(CancellationToken ct = default) =>
        DbSet.AsNoTracking().ToListAsync(ct);

    // Them ban ghi moi vao hang cho ghi.
    public async Task AddAsync(T entity, CancellationToken ct = default) =>
        await DbSet.AddAsync(entity, ct);

    // Danh dau ban ghi da doi de EF ghi lai.
    public void Update(T entity) => DbSet.Update(entity);

    // Danh dau ban ghi can xoa.
    public void Remove(T entity) => DbSet.Remove(entity);

    // Ghi cac thay doi dang cho vao co so du lieu.
    public Task<int> SaveChangesAsync(CancellationToken ct = default) =>
        Context.SaveChangesAsync(ct);
}
