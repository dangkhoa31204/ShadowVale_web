using System.Text.Json.Nodes;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// A source snapshot is deliberately separate from authored versions: viewing it never publishes or overwrites a draft.
// GameCatalogController dùng service này cho Designer. Dữ liệu tham chiếu đến từ resource JSON, dữ liệu phát hành đến từ GameContentRepository qua IGameContentRepository.
public class GameCatalogService(IGameContentRepository content)
{
    private static readonly string Snapshot = ReadSnapshot();
    private static readonly Dictionary<string, HashSet<string>> LayoutPresets =
        (GetSnapshot()["layoutPresets"] as JsonObject ?? new JsonObject()).ToDictionary(entry => entry.Key,
            entry => entry.Value!.AsArray().Select(preset => preset!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal));
    private static readonly HashSet<string> EmptyPresets = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, HashSet<string>> LayoutGroups =
        (GetSnapshot()["layoutGroups"] as JsonObject ?? new JsonObject()).ToDictionary(entry => entry.Key,
            entry => entry.Value!.AsArray().Select(group => group!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal));

    // Lay cac nhom canh vat co the an cua map.
    // Đọc id nhóm từ layoutGroups (Unity MapLayoutGroups.json). ContentBundleValidator dùng để kiểm tra hidden_groups.
    internal static IReadOnlySet<string> LayoutGroupsFor(string mapCode) =>
        LayoutGroups.GetValueOrDefault(mapCode) ?? EmptyPresets;

    // Lay cac bo tri Unity cho map.
    // Đọc các id preset từ layoutPresets theo mã bản đồ trong snapshot. ContentBundleValidator dùng tập hợp này khi kiểm tra layout được chọn.
    internal static IReadOnlySet<string> LayoutPresetsFor(string mapCode) =>
        LayoutPresets.GetValueOrDefault(mapCode) ?? EmptyPresets;
    private static readonly Dictionary<string, string[]> Keys = new()
    {
        ["items"] = ["code"], ["weapons"] = ["item_code"], ["consumables"] = ["item_code"], ["loot_tables"] = ["code"],
        ["loot_table_entries"] = ["loot_table_code", "item_code", "tier"],
        ["crafting_recipes"] = ["code"], ["crafting_recipe_ingredients"] = ["recipe_code", "item_code"],
        ["maps"] = ["code"], ["map_loot_tables"] = ["map_code", "container_tag"]
    };

    // Tra snapshot catalog danh cho Designer.
    // Parse lại chuỗi JSON snapshot đã nạp để trả một JsonObject riêng cho mỗi lần gọi.
    public static JsonObject GetSnapshot() => JsonNode.Parse(Snapshot)!.AsObject();

    // Doi chieu catalog voi version live.
    // Đọc manifest Published và lấy bundle theo cùng id qua IGameContentRepository từ shadowvale.content_versions.
    // So sánh authoringProjection của Unity với bundle và trả trạng thái, thông tin phiên bản, checksum cùng các khác biệt nếu có.
    public async Task<JsonObject> ComparePublishedAsync(CancellationToken ct = default)
    {
        var manifest = await content.GetPublishedManifestAsync(ct);
        if (manifest is null) return new JsonObject { ["status"] = "nothing_published", ["differences"] = new JsonArray() };
        // Use the selected version ID to avoid mixing two versions if publication happens during this request.
        var published = await content.GetEverPublishedBundleAsync(manifest.Id, ct);
        if (published is null) return new JsonObject { ["status"] = "bundle_unavailable", ["differences"] = new JsonArray() };
        var projection = GetSnapshot()["authoringProjection"]!.AsObject();
        var differences = Compare(projection, JsonNode.Parse(published.Bundle)!.AsObject());
        return new JsonObject
        {
            ["status"] = differences.Count == 0 ? "covered_fields_match" : "different",
            ["versionId"] = manifest.Id.ToString(), ["versionNo"] = manifest.VersionNo, ["label"] = manifest.Label,
            ["checksum"] = published.Checksum, ["differences"] = differences,
            ["scope"] = "Unity defaults versus published database bundle for exported fields, including map game_rules (survival included) and consumable restore values once the catalog carries them. Matching does not verify a running player's configuration. Older Unity builds may ignore the new trade/field rules; mission state machines remain in Unity."
        };
    }

    // So sanh noi dung theo khoa on dinh.
    // Ghép từng bản ghi theo khóa ổn định của từng nhóm. Báo thiếu ở bản phát hành, khác giá trị hoặc chỉ có ở bản phát hành.
    public static JsonArray Compare(JsonObject projection, JsonObject published)
    {
        var differences = new JsonArray();
        foreach (var (collection, keys) in Keys)
        {
            // A catalog synced before a collection was projected (consumables: heal and hunger/thirst restore) says nothing about it
            if (projection[collection] is not JsonArray) continue;
            var localRows = (projection[collection] as JsonArray ?? []).OfType<JsonObject>().ToList();
            var remoteRows = (published[collection] as JsonArray ?? []).OfType<JsonObject>().ToList();
            // Tao khoa so sanh cho ban ghi catalog.
            // Nối các thành phần khóa đã mã hóa JSON theo thứ tự trong Keys để nhận diện bản ghi trong kết quả.
            string Key(JsonObject row) => string.Join("/", keys.Select(k => row[k]?.ToJsonString() ?? "null"));
            foreach (var local in localRows)
            {
                var remote = remoteRows.FirstOrDefault(r => keys.All(k => Equal(local[k], r[k])));
                if (remote is null) { Add("missing_in_published", Key(local), null, local, null); continue; }
                foreach (var (field, value) in local.Where(f => !keys.Contains(f.Key)))
                    if (!Equal(value, remote[field])) Add("changed", Key(local), field, value, remote[field]);
            }
            // Projection covers a subset of loot tables/items; extras may be valid authoring content.
            foreach (var remote in remoteRows.Where(r => !localRows.Any(l => keys.All(k => Equal(l[k], r[k])))))
                Add("published_only", Key(remote), null, null, remote);

            // Them mot dong thay doi vao ket qua so sanh.
            // Thêm một khác biệt vào mảng kết quả cho nhóm hiện tại. Clone node JSON để giữ nguyên dữ liệu nguồn.
            void Add(string kind, string key, string? field, JsonNode? local, JsonNode? remote) => differences.Add(new JsonObject
            {
                ["collection"] = collection, ["key"] = key, ["kind"] = kind, ["field"] = field,
                ["unity"] = local?.DeepClone(), ["published"] = remote?.DeepClone()
            });
        }
        return differences;
    }

    // Kiem tra hai gia tri catalog co khop.
    // Nếu cả hai giá trị số parse được dưới dạng decimal thì so bằng giá trị số, các kiểu dữ liệu khác dùng JsonNode.DeepEquals.
    private static bool Equal(JsonNode? a, JsonNode? b)
    {
        if (a is JsonValue av && b is JsonValue bv &&
            decimal.TryParse(av.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var an) &&
            decimal.TryParse(bv.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bn))
            return an == bn;
        return JsonNode.DeepEquals(a, b);
    }

    // Doc snapshot catalog duoc dong goi.
    // Đọc Catalog/unity-catalog.json dưới dạng embedded resource trong assembly ShadowVale.BLL. Thiếu resource thì báo lỗi khi khởi tạo.
    private static string ReadSnapshot()
    {
        using var stream = typeof(GameCatalogService).Assembly.GetManifestResourceStream("ShadowVale.BLL.Catalog.unity-catalog.json")
            ?? throw new InvalidOperationException("Unity catalog resource is missing. Run tools/sync-unity-catalog.mjs before building.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
