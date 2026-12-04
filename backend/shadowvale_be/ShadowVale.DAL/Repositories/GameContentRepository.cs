using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai IGameContentRepository, dùng ShadowValeDbContext để đọc dữ liệu trong content_versions.
// AnalyticsService lấy metadata phiên bản và sơ đồ bản đồ. GameCatalogService đọc gói đang phát hành để đối chiếu với Unity.
public class GameContentRepository(ShadowValeDbContext context) : IGameContentRepository
{
    // Lay metadata cua ban live tu co so du lieu.
    // Đọc metadata của hàng Published có bundle và published_at. SQL tính SHA-256 từ chính chuỗi JSON trả về của bundle.
    // GameCatalogService dùng ID trong manifest để đọc tiếp đúng phiên bản cần đối chiếu.
    public async Task<PublishedManifest?> GetPublishedManifestAsync(CancellationToken ct = default)
    {
        var rows = await context.Database.SqlQuery<PublishedManifest>($"""
            SELECT id, version_no, label, schema_version,
                   encode(sha256(convert_to(bundle::text, 'UTF8')), 'hex') AS checksum, published_at
            FROM shadowvale.content_versions
            WHERE status = 'Published' AND bundle IS NOT NULL AND published_at IS NOT NULL
            """).ToListAsync(ct);
        return rows.FirstOrDefault();
    }

    // Lay noi dung cua version dang phat hanh.
    public async Task<BundleContent?> GetPublishedBundleAsync(CancellationToken ct = default)
    {
        var rows = await context.Database.SqlQuery<BundleContent>($"""
            SELECT encode(sha256(convert_to(bundle::text, 'UTF8')), 'hex') AS checksum, bundle::text AS bundle
            FROM shadowvale.content_versions
            WHERE status = 'Published' AND bundle IS NOT NULL AND published_at IS NOT NULL
            """).ToListAsync(ct);
        return rows.FirstOrDefault();
    }

    // Lay bundle neu version tung phat hanh.
    // Truy vấn bundle theo versionId có published_at, kể cả sau khi phiên bản được lưu trữ.
    // Đọc theo ID giúp GameCatalogService dùng cùng một phiên bản khi bản live thay đổi sau khi đọc manifest.
    public async Task<BundleContent?> GetEverPublishedBundleAsync(Guid versionId, CancellationToken ct = default)
    {
        var rows = await context.Database.SqlQuery<BundleContent>($"""
            SELECT encode(sha256(convert_to(bundle::text, 'UTF8')), 'hex') AS checksum, bundle::text AS bundle
            FROM shadowvale.content_versions
            WHERE id = {versionId} AND bundle IS NOT NULL AND published_at IS NOT NULL
            """).ToListAsync(ct);
        return rows.FirstOrDefault();
    }

    // Kiem tra version co trong co so du lieu.
    // Kiểm tra ID trong DbSet ContentVersions ở mọi trạng thái cho luồng so sánh hai phiên bản của AnalyticsService.
    public Task<bool> VersionExistsAsync(Guid versionId, CancellationToken ct = default) =>
        context.ContentVersions.AnyAsync(v => v.Id == versionId, ct);

    // Lay danh sach cac ban tung phat hanh.
    // Đọc metadata từ DbSet ContentVersions mà EF không theo dõi thay đổi. Chỉ gồm các hàng có PublishedAt và Bundle,
    // mới nhất trước theo VersionNo. IsLive báo hàng Published cho bộ lọc analytics.
    public async Task<IReadOnlyList<PublishedVersionRow>> GetEverPublishedVersionsAsync(CancellationToken ct = default) =>
        await context.ContentVersions.AsNoTracking()
            .Where(v => v.PublishedAt != null && v.Bundle != null)
            .OrderByDescending(v => v.VersionNo)
            .Select(v => new PublishedVersionRow(v.Id, v.VersionNo, v.Label, v.PublishedAt!.Value, v.Status == ContentStatus.Published))
            .ToListAsync(ct);

    // Doc so do di chuyen cua map trong version.
    // Tách bundle.maps trong content_versions, khớp mapCode và trả nav_graph dạng JSON cho heatmap.
    // Dùng bản Published hiện tại nếu versionId là null hoặc đọc bản từng phát hành ứng với ID được truyền. Thiếu bản đồ trả null.
    public async Task<string?> GetMapNavGraphAsync(Guid? versionId, string mapCode, CancellationToken ct = default)
    {
        var rows = await context.Database.SqlQuery<string>($"""
            SELECT (m.value -> 'nav_graph')::text AS "Value"
            FROM shadowvale.content_versions v, jsonb_array_elements(v.bundle -> 'maps') AS m(value)
            WHERE v.bundle IS NOT NULL AND v.published_at IS NOT NULL
              AND (({versionId}::uuid IS NULL AND v.status = 'Published') OR v.id = {versionId}::uuid)
              AND m.value ->> 'code' = {mapCode}
            """).ToListAsync(ct);
        return rows.FirstOrDefault();
    }
}
