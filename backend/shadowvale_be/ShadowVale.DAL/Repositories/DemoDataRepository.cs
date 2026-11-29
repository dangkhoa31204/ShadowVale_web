using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

public class DemoDataRepository(ShadowValeDbContext context) : IDemoDataRepository
{
    // Kiem tra co phien ngoai tap demo khong.
    public Task<bool> HasSessionsOtherThanAsync(string clientVersionMarker, CancellationToken ct = default) =>
        context.GameSessions.AnyAsync(s => s.ClientVersion == null || s.ClientVersion != clientVersionMarker, ct);

    // Xoa cac phien duoc chon de seed lai.
    // Events and results go with their session (cascade)
    public Task<int> DeleteSessionsAsync(string clientVersionMarker, CancellationToken ct = default) =>
        context.GameSessions.Where(s => s.ClientVersion == clientVersionMarker).ExecuteDeleteAsync(ct);

    // Lay ID tai khoan dung cho du lieu demo.
    public Task<Guid?> GetAnyUserIdAsync(CancellationToken ct = default) =>
        context.Users.OrderBy(u => u.CreatedAt).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);

    // Kiem tra da tung co ban phat hanh.
    public Task<bool> AnyVersionEverPublishedAsync(CancellationToken ct = default) =>
        context.ContentVersions.AnyAsync(v => v.PublishedAt != null, ct);

    // Lay ID ban dang phat hanh.
    public Task<Guid?> GetPublishedVersionIdAsync(CancellationToken ct = default) =>
        context.ContentVersions.Where(v => v.Status == ContentStatus.Published).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);

    // Tim player theo ID cai dat.
    public Task<Dictionary<Guid, Guid>> GetPlayerIdsByInstallAsync(IReadOnlyCollection<Guid> installIds, CancellationToken ct = default) =>
        context.Players.Where(p => installIds.Contains(p.InstallId)).ToDictionaryAsync(p => p.InstallId, p => p.Id, ct);

    // Dua ban ghi vao hang cho ghi.
    public void Add(object entity) => context.Add(entity);

    // Dua nhieu ban ghi vao hang cho ghi.
    public void AddRange(IEnumerable<object> entities) => context.AddRange(entities);

    // Ghi cac thay doi dang cho vao co so du lieu.
    public Task SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
