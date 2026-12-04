using ShadowVale.DAL.Entities;

namespace ShadowVale.DAL.Repositories.Interfaces;

// Kế thừa IGenericRepository<ContentVersion> để đọc theo ID, theo dõi entity mới và lưu các thay đổi.
// Các phương thức riêng đọc snapshot nhiều bảng, thêm nội dung bản sao và ghi giao dịch phát hành kèm lịch sử.
public interface IContentVersionRepository : IGenericRepository<ContentVersion>
{
    Task<(List<ContentVersion> Items, int Total)> SearchAsync(string? search, ContentStatus? status,
        int page, int pageSize, CancellationToken ct = default);
    Task<ContentVersion?> GetSnapshotAsync(Guid id, CancellationToken ct = default);
    void AddContent(IEnumerable<BaseEntity> entities);
    Task PublishAsync(ContentVersion version, Guid actorId, string reason, DateTime publishedAt, CancellationToken ct = default);
    // Puts a previously published version back live; recorded in the history as a Rollback
    Task RollbackAsync(ContentVersion version, Guid actorId, string reason, DateTime publishedAt, CancellationToken ct = default);
    Task<(List<ContentPublicationHistory> Items, int Total)> SearchPublicationsAsync(Guid? versionId,
        int page, int pageSize, CancellationToken ct = default);
}
