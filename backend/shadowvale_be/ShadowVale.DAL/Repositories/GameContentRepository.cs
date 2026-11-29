using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

public class GameContentRepository(ShadowValeDbContext context) : IGameContentRepository
{
    // Lay metadata cua ban live tu co so du lieu.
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
    public Task<bool> VersionExistsAsync(Guid versionId, CancellationToken ct = default) =>
        context.ContentVersions.AnyAsync(v => v.Id == versionId, ct);

    // Lay danh sach cac ban tung phat hanh.
    public async Task<IReadOnlyList<PublishedVersionRow>> GetEverPublishedVersionsAsync(CancellationToken ct = default) =>
        await context.ContentVersions.AsNoTracking()
            .Where(v => v.PublishedAt != null && v.Bundle != null)
            .OrderByDescending(v => v.VersionNo)
            .Select(v => new PublishedVersionRow(v.Id, v.VersionNo, v.Label, v.PublishedAt!.Value, v.Status == ContentStatus.Published))
            .ToListAsync(ct);

    // Doc so do di chuyen cua map trong version.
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
