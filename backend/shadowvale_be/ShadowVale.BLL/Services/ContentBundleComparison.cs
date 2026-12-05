using System.Text.Json;
using System.Text.Json.Nodes;
using ShadowVale.BLL.DTOs.Content;

namespace ShadowVale.BLL.Services;

// Nhận hai bundle do ContentVersionService dựng từ hai snapshot để tạo dữ liệu xem khác biệt.
public static class ContentBundleComparison
{
    // Content identities survive cloning even though database row IDs change.
    private static readonly Dictionary<string, string[]> Identities = new()
    {
        ["weapons"] = ["item_code"], ["consumables"] = ["item_code"],
        ["loot_table_entries"] = ["loot_table_code", "item_code", "tier"],
        ["map_loot_tables"] = ["map_code", "loot_table_code", "container_tag"],
        ["crafting_recipe_ingredients"] = ["recipe_code", "item_code"],
        ["quest_rewards"] = ["quest_code", "item_code"]
    };

    // So sanh noi dung theo khoa on dinh.
    // Ghép bản ghi theo code hoặc khóa ghép để bản sao có GUID mới vẫn khớp với bản gốc.
    // Bỏ ID và số phiên bản ở cấp gốc rồi ghi nhận các thay đổi nội dung.
    public static IReadOnlyList<ContentDifferenceDto> Compare(JsonObject source, JsonObject target)
    {
        var changes = new List<ContentDifferenceDto>();
        foreach (var key in source.Select(p => p.Key).Union(target.Select(p => p.Key)).Order(StringComparer.Ordinal))
        {
            if (key is "content_version_id" or "version_no") continue;
            if (source[key] is JsonArray before && target[key] is JsonArray after)
            {
                if (key == "enemy_placements")
                {
                    // Placements have no stable code. Compare their content as a multiset,
                    // preserving duplicates but ignoring regenerated clone IDs.
                    Diff(NormalizePlacements(before), NormalizePlacements(after), "/enemy_placements", changes);
                    continue;
                }
                var fields = Identities.GetValueOrDefault(key) ?? ["code"];
                // Tao khoa dung de ghep ban ghi giua hai ban.
                // Dùng JSON biểu diễn các trường định danh để giữ ranh giới giá trị của từng phần trong khóa ghép.
                string Identity(JsonNode? row) => JsonSerializer.Serialize(fields.Select(f => row?[f]?.ToString()));
                var a = before.ToDictionary(Identity);
                var b = after.ToDictionary(Identity);
                foreach (var identity in a.Keys.Union(b.Keys).Order(StringComparer.Ordinal))
                    Diff(a.GetValueOrDefault(identity), b.GetValueOrDefault(identity),
                        $"/{Escape(key)}/{Escape(identity)}", changes);
            }
            else Diff(source[key], target[key], "/" + Escape(key), changes);
        }
        return changes;
    }

    // Chuan hoa diem xuat hien truoc khi so sanh.
    // Loại ID và trường thời điểm rồi sắp theo JSON chuẩn hóa. Giữ các bản ghi trùng để so sánh số lần xuất hiện.
    private static JsonArray NormalizePlacements(JsonArray rows)
    {
        var normalized = rows.Select(row =>
        {
            var copy = row!.DeepClone().AsObject();
            foreach (var key in new[] { "id", "content_version_id", "created_at", "updated_at" }) copy.Remove(key);
            return copy;
        }).OrderBy(ContentVersionService.CanonicalJson, StringComparer.Ordinal);
        return new JsonArray(normalized.Select(row => (JsonNode)row).ToArray());
    }

    // Duyet JSON va luu truong thay doi.
    // Duyệt đệ quy qua object và ghi đường dẫn, giá trị trước và sau khi dữ liệu khác nhau.
    private static void Diff(JsonNode? before, JsonNode? after, string path, List<ContentDifferenceDto> changes)
    {
        if (JsonNode.DeepEquals(before, after)) return;
        if (before is JsonObject a && after is JsonObject b)
        {
            foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)).Order(StringComparer.Ordinal))
            {
                if (key is "content_version_id" or "created_at" or "updated_at") continue;
                Diff(a[key], b[key], path + "/" + Escape(key), changes);
            }
        }
        else changes.Add(new(path, before == null ? null : JsonSerializer.SerializeToElement(before),
            after == null ? null : JsonSerializer.SerializeToElement(after)));
    }

    // Thoat ky tu trong duong dan JSON Pointer.
    // Mã hóa dấu ngã và dấu gạch chéo trong tên trường hoặc định danh để tạo đường dẫn JSON Pointer hợp lệ.
    private static string Escape(string value) => value.Replace("~", "~0").Replace("/", "~1");
}
