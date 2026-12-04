using System.Data;
using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai IContentVersionRepository và kế thừa GenericRepository<ContentVersion>.
// DbSet kế thừa trỏ đến bảng content_versions. Repository dùng ShadowValeDbContext để lấy nội dung con và lịch sử.
public class ContentVersionRepository(ShadowValeDbContext context)
    : GenericRepository<ContentVersion>(context), IContentVersionRepository
{
    // Tim va phan trang du lieu theo bo loc.
    // Lọc nhãn không phân biệt hoa thường. Mặc định bỏ Archived, hoặc lọc đúng trạng thái khi có Status.
    // Đếm số dòng sau lọc, lấy trang theo VersionNo giảm dần và chỉ truy vấn cột metadata.
    public async Task<(List<ContentVersion> Items, int Total)> SearchAsync(string? search, ContentStatus? status,
        int page, int pageSize, CancellationToken ct = default)
    {
        var query = DbSet.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(v => v.Label.ToLower().Contains(term));
        }
        if (status.HasValue) query = query.Where(v => v.Status == status.Value);
        else query = query.Where(v => v.Status != ContentStatus.Archived);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(v => v.VersionNo)
            .Skip((page - 1) * pageSize).Take(pageSize)
            // Bundle JSON can be large; the list only needs metadata.
            .Select(v => new ContentVersion
            {
                Id = v.Id, VersionNo = v.VersionNo, Label = v.Label, Changelog = v.Changelog,
                ParentVersionId = v.ParentVersionId, Status = v.Status, Revision = v.Revision,
                SchemaVersion = v.SchemaVersion, AuthoredById = v.AuthoredById,
                CreatedAt = v.CreatedAt, UpdatedAt = v.UpdatedAt, ValidatedAt = v.ValidatedAt,
                BundleChecksum = v.BundleChecksum, ValidationErrors = v.ValidationErrors,
                SubmittedAt = v.SubmittedAt, ReviewedById = v.ReviewedById, ReviewedAt = v.ReviewedAt,
                ReviewNote = v.ReviewNote, PublishedById = v.PublishedById, PublishedAt = v.PublishedAt
            }).ToListAsync(ct);
        return (items, total);
    }

    // Doc version cung cac bang con trong mot snapshot.
    // Nạp ContentVersion cùng item, weapon, consumable, skill, loot, enemy, map, công thức chế tạo và nhiệm vụ.
    // AsSplitQuery tách các truy vấn, giao dịch RepeatableRead giữ cùng ảnh chụp dữ liệu cho cả bản và các bảng con.
    public async Task<ContentVersion?> GetSnapshotAsync(Guid id, CancellationToken ct = default)
    {
        // Split queries must see one consistent revision across all content tables.
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var snapshot = await DbSet.AsNoTrackingWithIdentityResolution().AsSplitQuery()
            .Include(v => v.Items).ThenInclude(i => i.Weapon)
            .Include(v => v.Items).ThenInclude(i => i.Consumable)
            .Include(v => v.Skills)
            .Include(v => v.LootTables).ThenInclude(t => t.Entries)
            .Include(v => v.EnemyTypes)
            .Include(v => v.Maps).ThenInclude(m => m.EnemyPlacements)
            .Include(v => v.Maps).ThenInclude(m => m.LootTables)
            .Include(v => v.CraftingRecipes).ThenInclude(r => r.Ingredients)
            .Include(v => v.Quests).ThenInclude(q => q.Rewards)
            .SingleOrDefaultAsync(v => v.Id == id, ct);
        await transaction.CommitAsync(ct);
        return snapshot;
    }

    // Them cac hang noi dung da duoc sao chep.
    // Đưa các entity con đã sao chép vào change tracker của DbContext để ghi sau cùng phiên bản mới.
    public void AddContent(IEnumerable<BaseEntity> entities) => Context.AddRange(entities);

    // Chuyen ban da duyet thanh version live.
    // Dùng GoLiveAsync để áp dụng thay đổi và ghi hành động Publish trong lịch sử.
    public Task PublishAsync(ContentVersion version, Guid actorId, string reason, DateTime publishedAt,
        CancellationToken ct = default) => GoLiveAsync(version, PublishAction.Publish, actorId, reason, publishedAt, ct);

    // Chuyen ban cu ve Published.
    // Dùng GoLiveAsync với hành động Rollback để đưa phiên bản đã phát hành trước đó lên lại.
    public Task RollbackAsync(ContentVersion version, Guid actorId, string reason, DateTime publishedAt,
        CancellationToken ct = default) => GoLiveAsync(version, PublishAction.Rollback, actorId, reason, publishedAt, ct);

    // Cap nhat ban live va lich su trong cung giao dich.
    // Makes the version the single Published one; the version it replaces is archived in the same transaction
    // Dùng khóa theo giao dịch của PostgreSQL để các thao tác phát hành lần lượt chạy.
    // Lưu Archived cho bản Published hiện tại, đưa bản đích lên Published và thêm một dòng ContentPublicationHistory cùng giao dịch.
    private async Task GoLiveAsync(ContentVersion version, PublishAction action, Guid actorId, string reason,
        DateTime publishedAt, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        // Serialize publication operations, including the first publication with no existing row to lock.
        await Context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(734021986)", ct);
        var previous = await DbSet.SingleOrDefaultAsync(v => v.Status == ContentStatus.Published, ct);
        if (previous is not null)
        {
            if (previous.Revision == long.MaxValue)
                throw new DbUpdateConcurrencyException("The published version revision cannot be incremented.");
            previous.Status = ContentStatus.Archived;
            previous.ArchivedAt = publishedAt;
            previous.Revision = checked(previous.Revision + 1);
            // Release the partial unique index before promotion, within the same transaction.
            await Context.SaveChangesAsync(ct);
        }
        version.Status = ContentStatus.Published;
        version.PublishedById = actorId;
        version.PublishedAt = publishedAt;
        version.ArchivedAt = null;
        version.Revision = checked(version.Revision + 1);
        Context.ContentPublicationHistory.Add(new ContentPublicationHistory
        {
            ContentVersionId = version.Id, PreviousVersionId = previous?.Id,
            Action = action, ActorId = actorId, Reason = reason
        });
        await Context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // Doc lich su phat hanh co phan trang.
    // Truy vấn content_publication_history theo ContentVersionId nếu có, sắp mới nhất và lấy dữ liệu hiển thị từ ContentVersion và User.
    public async Task<(List<ContentPublicationHistory> Items, int Total)> SearchPublicationsAsync(
        Guid? versionId, int page, int pageSize, CancellationToken ct = default)
    {
        var query = Context.ContentPublicationHistory.AsNoTracking();
        if (versionId.HasValue) query = query.Where(h => h.ContentVersionId == versionId.Value);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            // Only the names needed to display a row; the versions' bundle JSON stays in the database.
            .Select(h => new ContentPublicationHistory
            {
                Id = h.Id, ContentVersionId = h.ContentVersionId, PreviousVersionId = h.PreviousVersionId,
                Action = h.Action, ActorId = h.ActorId, Reason = h.Reason, CreatedAt = h.CreatedAt,
                ContentVersion = new ContentVersion { VersionNo = h.ContentVersion.VersionNo, Label = h.ContentVersion.Label },
                PreviousVersion = h.PreviousVersion == null ? null
                    : new ContentVersion { VersionNo = h.PreviousVersion.VersionNo, Label = h.PreviousVersion.Label },
                Actor = h.Actor == null ? null : new User { Username = h.Actor.Username }
            }).ToListAsync(ct);
        return (items, total);
    }
}
