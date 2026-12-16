using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.BLL.Services;

// Triển khai IContentBundleValidator. Kiểm tra JSON trong bộ nhớ dựa trên schema nhúng và quy tắc gameplay.
public sealed class ContentBundleValidator : IContentBundleValidator
{
    private readonly JsonSchema _schema;
    private readonly JsonSchema _rulesSchema;
    private readonly JsonSchema _lootStatsSchema;

    // Nap schema de kiem tra bundle.
    // Đọc schema bundle, game rules và loot item stats từ resource nhúng trong assembly BLL.
    public ContentBundleValidator()
    {
        using var stream = typeof(ContentBundleValidator).Assembly.GetManifestResourceStream(
            "ShadowVale.BLL.Schemas.content-bundle-1.0.schema.json")!;
        using var document = JsonDocument.Parse(stream);
        // JsonSchema retains elements from its input beyond this document's lifetime.
        _schema = JsonSchema.Build(document.RootElement.Clone());
        using var rulesStream = typeof(ContentBundleValidator).Assembly.GetManifestResourceStream("ShadowVale.BLL.Schemas.game-rules.schema.json")!;
        using var rulesDocument = JsonDocument.Parse(rulesStream);
        _rulesSchema = JsonSchema.Build(rulesDocument.RootElement.Clone());
        using var statsStream = typeof(ContentBundleValidator).Assembly.GetManifestResourceStream("ShadowVale.BLL.Schemas.loot-item-stats.schema.json")!;
        using var statsDocument = JsonDocument.Parse(statsStream);
        _lootStatsSchema = JsonSchema.Build(statsDocument.RootElement.Clone());
    }

    private static readonly Dictionary<string, string[]> Identities = new()
    {
        ["items"] = ["code"], ["skills"] = ["code"], ["loot_tables"] = ["code"],
        ["maps"] = ["code"], ["enemy_types"] = ["code"], ["crafting_recipes"] = ["code"],
        ["quests"] = ["code"], ["weapons"] = ["item_code"], ["consumables"] = ["item_code"],
        ["loot_table_entries"] = ["loot_table_code", "item_code", "tier"],
        ["map_loot_tables"] = ["map_code", "loot_table_code", "container_tag"],
        ["crafting_recipe_ingredients"] = ["recipe_code", "item_code"],
        ["quest_rewards"] = ["quest_code", "item_code"], ["enemy_placements"] = ["id"]
    };

    private static readonly (string Collection, string Field, string Target, string TargetField, string? ItemType)[] References =
    [
        ("weapons", "item_code", "items", "code", "weapon"),
        ("weapons", "ammo_item_code", "items", "code", "ammo"),
        ("consumables", "item_code", "items", "code", "consumable"),
        ("loot_table_entries", "loot_table_code", "loot_tables", "code", null),
        ("loot_table_entries", "item_code", "items", "code", null),
        ("map_loot_tables", "map_code", "maps", "code", null),
        ("map_loot_tables", "loot_table_code", "loot_tables", "code", null),
        ("enemy_types", "weapon_item_code", "weapons", "item_code", null),
        ("enemy_types", "loot_table_code", "loot_tables", "code", null),
        ("enemy_placements", "map_code", "maps", "code", null),
        ("enemy_placements", "enemy_type_code", "enemy_types", "code", null),
        ("crafting_recipes", "output_item_code", "items", "code", null),
        ("crafting_recipes", "required_skill_code", "skills", "code", null),
        ("crafting_recipe_ingredients", "recipe_code", "crafting_recipes", "code", null),
        ("crafting_recipe_ingredients", "item_code", "items", "code", null),
        ("quest_rewards", "quest_code", "quests", "code", null),
        ("quest_rewards", "item_code", "items", "code", null),
        ("quests", "prerequisites", "quests", "code", null)
    ];

    // Kiem tra du lieu theo cac quy tac.
    // Kiểm tra schema gói trước. Khi cấu trúc hợp lệ, kiểm tra định danh, tham chiếu cùng phiên bản và quy tắc gameplay.
    // Trả danh sách lỗi duy nhất theo đường dẫn để service lưu hoặc gửi cho controller.
    public IReadOnlyList<ContentValidationIssue> Validate(JsonObject bundle)
    {
        var errors = new List<ContentValidationIssue>();
        var evaluation = _schema.Evaluate(JsonSerializer.SerializeToElement(bundle),
            new EvaluationOptions { OutputFormat = OutputFormat.List });
        CollectErrors(evaluation, errors);
        if (!evaluation.IsValid) return errors.Distinct().ToArray();

        foreach (var (collection, fields) in Identities)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var rows = bundle[collection]!.AsArray();
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i]!;
                // Placement IDs are optional in the editor contract.
                if (fields.All(f => row[f] != null))
                {
                    var identity = JsonSerializer.Serialize(fields.Select(f => row[f]!.ToJsonString()));
                    if (!seen.Add(identity)) errors.Add(new($"/{collection}/{i}", "Duplicate content identity."));
                }
                if (row["content_version_id"] != null &&
                    row["content_version_id"]!.ToString() != bundle["content_version_id"]?.ToString())
                    errors.Add(new($"/{collection}/{i}/content_version_id", "Record belongs to another content version."));
            }
        }

        foreach (var reference in References)
        {
            var targets = bundle[reference.Target]!.AsArray().Select(r => r!.AsObject()).ToList();
            var rows = bundle[reference.Collection]!.AsArray();
            for (var i = 0; i < rows.Count; i++)
            {
                var value = rows[i]![reference.Field];
                if (value == null) continue;
                var values = value is JsonArray array ? array : new JsonArray(value.DeepClone());
                foreach (var code in values)
                {
                    var target = targets.FirstOrDefault(t => t[reference.TargetField]!.ToString() == code!.ToString());
                    if (target == null)
                        errors.Add(new($"/{reference.Collection}/{i}/{reference.Field}", $"Unknown reference: {code}."));
                    else if (reference.ItemType != null && target["item_type"]!.ToString() != reference.ItemType)
                        errors.Add(new($"/{reference.Collection}/{i}/{reference.Field}", $"Must reference an item of type {reference.ItemType}."));
                }
            }
        }

        if (bundle["maps"]!.AsArray().Count(m => m!["is_safe_camp"]!.GetValue<bool>()) != 1)
            errors.Add(new("/maps", "Exactly one map must be the Safe Camp."));
        CheckRange(bundle, "loot_tables", "rolls_min", "rolls_max", errors);
        CheckRange(bundle, "loot_table_entries", "min_qty", "max_qty", errors);

        var items = bundle["items"]!.AsArray();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i]!;
            var type = item["item_type"]!.ToString();
            if (type == "weapon" && item["max_stack"]!.GetValue<int>() != 1)
                errors.Add(new($"/items/{i}/max_stack", "Weapons cannot be stacked."));
            var child = type == "weapon" ? "weapons" : type == "consumable" ? "consumables" : null;
            if (child != null && bundle[child]!.AsArray().Count(c => c!["item_code"]!.ToString() == item["code"]!.ToString()) != 1)
                errors.Add(new($"/items/{i}", $"Item must have exactly one {child} record."));
        }
        var weapons = bundle["weapons"]!.AsArray();
        for (var i = 0; i < weapons.Count; i++)
            if (weapons[i]!["weapon_class"]!.ToString() == "melee" &&
                (weapons[i]!["ammo_item_code"] != null || weapons[i]!["magazine_size"] != null))
                errors.Add(new($"/weapons/{i}", "Melee weapons cannot have ammo or a magazine."));

        var recipes = bundle["crafting_recipes"]!.AsArray();
        for (var i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i]!;
            var skill = bundle["skills"]!.AsArray().FirstOrDefault(s => s!["code"]!.ToString() == recipe["required_skill_code"]?.ToString());
            var level = recipe["required_skill_level"]!.GetValue<int>();
            if ((skill == null && recipe["required_skill_code"] == null && level > 0) ||
                (skill != null && level > skill["max_level"]!.GetValue<int>()))
                errors.Add(new($"/crafting_recipes/{i}/required_skill_level", "Required level must fit the selected skill."));
        }
        CheckQuestCycles(bundle, errors);
        CheckConsumables(bundle, errors);
        CheckSkills(bundle, errors);
        CheckGameRules(bundle, errors);
        return errors.Distinct().ToArray();
    }

    // Kiem tra cac cot ky nang ma Unity su dung, tranh publish xong client bo ca bang.
    // Khi có hiệu ứng gameplay, kiểm tra ngưỡng XP tăng dần và mảng hiệu ứng khớp số cấp cùng giới hạn của Unity.
    private static void CheckSkills(JsonObject bundle, List<ContentValidationIssue> errors)
    {
        var rows = bundle["skills"]!.AsArray();
        for (var index = 0; index < rows.Count; index++)
        {
            var skill = rows[index]!;
            var type = skill["skill_type"]!.ToString();
            string[] keys = type switch
            {
                "shooting" => ["recoil_multipliers", "reload_multipliers"],
                "engineering" => ["repair_bonus_fractions", "field_repair_caps"],
                "stealth" => ["takedown_multipliers"],
                _ => []
            };
            var effects = skill["effects"]!.AsObject();
            // Bundle cu chi co metadata va effects rong van duoc doc bang gia tri local.
            if (!keys.Any(key => effects.ContainsKey(key))) continue;
            var prefix = $"/skills/{index}";
            var curve = skill["xp_curve"]!.AsArray();
            var thresholds = ReadNumbers(curve);
            if (thresholds is null || thresholds.Length is < 2 or > 5 || thresholds[0] != 0 ||
                thresholds.Where((value, i) => value < 0 || value > int.MaxValue || value != Math.Truncate(value) ||
                    i > 0 && value <= thresholds[i - 1]).Any())
                errors.Add(new(prefix + "/xp_curve", "XP thresholds need 2-5 integer levels starting at zero and strictly increasing."));

            foreach (var key in keys.Where(effects.ContainsKey))
            {
                var values = effects[key] is JsonArray array ? ReadNumbers(array) : null;
                var fraction = key is "repair_bonus_fractions" or "field_repair_caps";
                double? first = key == "field_repair_caps" ? null : key == "repair_bonus_fractions" ? 0 : 1;
                if (values is null || values.Length != curve.Count || values.Length == 0 ||
                    first is { } expected && values[0] != expected ||
                    values.Where((value, i) => (key == "repair_bonus_fractions" ? value < 0 : value <= 0) ||
                        fraction && value > 1 || i > 0 && (type == "shooting" ? value > values[i - 1] : value < values[i - 1])).Any())
                    errors.Add(new(prefix + "/effects/" + key, "Skill effects must match the XP levels, starting value, direction and numeric limits used by Unity."));
            }
        }
    }

    // Khong ep chuoi hoac object thanh so khi kiem tra cac cot gameplay.
    // Trả mảng các số JSON hữu hạn, hoặc null nếu có phần tử không hợp lệ.
    private static double[]? ReadNumbers(JsonArray values)
    {
        var numbers = new List<double>();
        foreach (var value in values)
        {
            if (value is null || value.GetValueKind() != JsonValueKind.Number ||
                !double.TryParse(value.ToJsonString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) return null;
            numbers.Add(number);
        }
        return numbers.ToArray();
    }

    // Kiem tra cau hinh gameplay trong bundle.
    // Đọc stats của item và game_rules trong layout của map, kiểm tra schema rồi đối chiếu các tham chiếu trong bundle.
    // Các preset bản đồ hợp lệ đến từ GameCatalogService.LayoutPresetsFor.
    private void CheckGameRules(JsonObject bundle, List<ContentValidationIssue> errors)
    {
        var itemRows = bundle["items"]!.AsArray();
        var weapons = bundle["weapons"]!.AsArray().Select(w => w!["item_code"]!.ToString()).ToHashSet();
        var ammo = itemRows.Where(i => i!["item_type"]!.ToString() == "ammo").Select(i => i!["code"]!.ToString()).ToHashSet();
        var items = itemRows.Select(i => i!["code"]!.ToString()).ToHashSet();
        for (var i = 0; i < itemRows.Count; i++)
        {
            var stats = itemRows[i]!["stats"]!;
            var prefix = $"/items/{i}/stats";
            var check = _lootStatsSchema.Evaluate(JsonSerializer.SerializeToElement(stats), new EvaluationOptions { OutputFormat = OutputFormat.List });
            var issues = new List<ContentValidationIssue>(); CollectErrors(check, issues);
            errors.AddRange(issues.Select(e => new ContentValidationIssue(prefix + e.Path, e.Message)));
            if (!check.IsValid) continue;
            if (stats["found_min"] is { } min && stats["found_max"] is { } max && Number(min) > Number(max))
                errors.Add(new(prefix, "Found condition minimum must not exceed maximum."));
            if (stats["salvage_good_item"] is { } good && !items.Contains(good.ToString()))
                errors.Add(new(prefix + "/salvage_good_item", "Unknown salvage bonus item."));
            foreach (var yield in stats["salvage"] as JsonArray ?? [])
                if (!items.Contains(yield!["item"]!.ToString()) || Number(yield["min"]!) > Number(yield["max"]!))
                    errors.Add(new(prefix + "/salvage", "Salvage needs existing items and an ordered quantity range."));
        }
        var recipes = bundle["crafting_recipes"]!.AsArray().Select(r => r!["code"]!.ToString()).ToHashSet();
        var objectiveIds = bundle["quests"]!.AsArray().SelectMany(q => (q!["objectives"] as JsonArray ?? []).OfType<JsonObject>()).Select(o => o["id"]?.ToString()).ToHashSet();
        var maps = bundle["maps"]!.AsArray();
        for (var index = 0; index < maps.Count; index++)
        {
            var rules = maps[index]?["layout"]?["game_rules"];
            if (rules is null) continue;
            var prefix = $"/maps/{index}/layout/game_rules";
            var evaluation = _rulesSchema.Evaluate(JsonSerializer.SerializeToElement(rules), new EvaluationOptions { OutputFormat = OutputFormat.List });
            var issues = new List<ContentValidationIssue>();
            CollectErrors(evaluation, issues);
            errors.AddRange(issues.Select(e => new ContentValidationIssue(prefix + e.Path, e.Message)));
            if (!evaluation.IsValid) continue;
            if (rules["difficulty"]?["levels"] is JsonObject levels)
            {
                var mapCode = maps[index]?["code"]?.GetValue<string>() ?? "";
                var presets = GameCatalogService.LayoutPresetsFor(mapCode);
                var groups = GameCatalogService.LayoutGroupsFor(mapCode);
                foreach (var (level, profile) in levels)
                {
                    // layout_preset_id is the legacy field: still checked when an older version carries it.
                    if (profile!["layout_preset_id"] is { } preset && !presets.Contains(preset.GetValue<string>()))
                        errors.Add(new(prefix + "/difficulty/levels/" + level + "/layout_preset_id",
                            "Choose a layout preset available for this map."));
                    var hidden = profile["hidden_groups"] as JsonArray ?? [];
                    for (var i = 0; i < hidden.Count; i++)
                        if (!groups.Contains(hidden[i]!.GetValue<string>()))
                            errors.Add(new(prefix + "/difficulty/levels/" + level + "/hidden_groups/" + i,
                                "Unknown decoration group for this map."));
                }
            }
            var seen = new HashSet<string>();
            foreach (var offer in rules["trade_offers"] as JsonArray ?? [])
            {
                if (!weapons.Contains(offer!["gun"]!.ToString()) || !ammo.Contains(offer["ammo"]!.ToString()))
                    errors.Add(new(prefix + "/trade_offers", "Trade stock must reference a weapon and ammunition in the same version."));
                if (!seen.Add(offer["gun"]!.ToString())) errors.Add(new(prefix + "/trade_offers", "Each weapon may appear once in stock."));
            }
            if (rules["tier_odds"] is JsonArray odds && odds.Sum(o => Number(o!)) <= 0)
                errors.Add(new(prefix + "/tier_odds", "Tier odds must have a positive sum."));
            if (rules["logistics"] is JsonObject logistics)
            {
                if (logistics["turnInFloor"] is { } floor && logistics["turnInCeiling"] is { } ceiling && Number(floor) > Number(ceiling))
                    errors.Add(new(prefix + "/logistics", "Turn-in floor must not exceed ceiling."));
                foreach (var field in new[] { "materialTrade", "mapTwoRewards" })
                {
                    var ids = new HashSet<string>();
                    foreach (var entry in logistics[field] as JsonArray ?? [])
                    {
                        var code = entry!["id"]!.ToString();
                        if (!ids.Add(code) || (field == "materialTrade" ? !items.Contains(code) : !objectiveIds.Contains(code)))
                            errors.Add(new(prefix + "/logistics/" + field, "Credit entries need unique, existing item/objective IDs."));
                    }
                }
            }
            foreach (var recipe in rules["field_crafting"] as JsonObject ?? [])
                if (!recipes.Contains(recipe.Key)) errors.Add(new(prefix + "/field_crafting", "Unknown recipe: " + recipe.Key));
            if (rules["survival"] is JsonObject survival) CheckSurvival(survival, prefix + "/survival", errors);
        }
    }

    // Mac dinh cua khoi survival, trung voi SurvivalSettings cua Unity. Truong thieu thi game dung gia tri nay.
    internal static readonly IReadOnlyDictionary<string, double> SurvivalDefaults = new Dictionary<string, double>
    {
        ["hunger_max"] = 100, ["thirst_max"] = 100,
        ["hunger_idle_minutes"] = 25, ["thirst_idle_minutes"] = 15,
        ["hunger_sprint_minutes"] = 5, ["thirst_sprint_minutes"] = 3,
        ["hunger_damage_per_second"] = 2, ["thirst_damage_per_second"] = 4,
        ["warning_threshold"] = 20, ["blur_period_min"] = 3, ["blur_period_max"] = 5,
        ["salt_effect_seconds"] = 120, ["salt_thirst_multiplier"] = 2
    };

    // Kiem tra quy tac doi khat cua map.
    // Schema đã xác nhận kiểu số. Trường thiếu lấy mặc định của game để so sánh: chạy phải cạn nhanh hơn đứng,
    // sát thương mỗi giây không âm, chu kỳ mờ min không lớn hơn max, ngưỡng cảnh báo không vượt thanh đầy.
    private static void CheckSurvival(JsonObject survival, string prefix, List<ContentValidationIssue> errors)
    {
        double Value(string key) => survival[key] is { } node ? Number(node) : SurvivalDefaults[key];
        foreach (var bar in new[] { "hunger", "thirst" })
            if (Value(bar + "_sprint_minutes") >= Value(bar + "_idle_minutes"))
                errors.Add(new(prefix + "/" + bar + "_sprint_minutes", $"Sprinting must empty the {bar} bar faster: sprint minutes must be less than idle minutes."));
        foreach (var key in new[] { "hunger_damage_per_second", "thirst_damage_per_second" })
            if (Value(key) < 0) errors.Add(new(prefix + "/" + key, "Damage per second must be zero or more."));
        if (Value("blur_period_min") > Value("blur_period_max"))
            errors.Add(new(prefix + "/blur_period_min", "Blur period minimum must not exceed maximum."));
        if (Value("warning_threshold") > Math.Min(Value("hunger_max"), Value("thirst_max")))
            errors.Add(new(prefix + "/warning_threshold", "Warning threshold must not exceed the smaller bar maximum."));
    }

    // Kiem tra tac dung them cua vat pham tieu hao.
    // returns_item phải là mã vật phẩm trong cùng phiên bản và khác chính vật phẩm đó.
    // Hệ số khát chỉ có tác dụng khi có thời gian hiệu lực, nên hai trường phải đi cùng nhau.
    private static void CheckConsumables(JsonObject bundle, List<ContentValidationIssue> errors)
    {
        var items = bundle["items"]!.AsArray().Select(i => i!["code"]!.ToString()).ToHashSet(StringComparer.Ordinal);
        var rows = bundle["consumables"]!.AsArray();
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i]!["extra_effects"] is not JsonObject effects) continue;
            var prefix = $"/consumables/{i}/extra_effects";
            if (effects["returns_item"] is { } returns && returns.GetValueKind() == JsonValueKind.String &&
                (!items.Contains(returns.ToString()) || returns.ToString() == rows[i]!["item_code"]!.ToString()))
                errors.Add(new(prefix + "/returns_item", $"Unknown returned item: {returns}."));
            var multiplier = effects["thirst_drain_multiplier"] is { } m && m.GetValueKind() == JsonValueKind.Number ? Number(m) : (double?)null;
            var seconds = effects["effect_seconds"] is { } e && e.GetValueKind() == JsonValueKind.Number ? Number(e) : (double?)null;
            if (multiplier is not null && multiplier != 1 && (seconds ?? 0) <= 0)
                errors.Add(new(prefix + "/effect_seconds", "A thirst drain multiplier needs an effect duration above zero."));
        }
    }

    // Doc gia tri so tu JSON.
    // Đọc số theo InvariantCulture sau khi schema đã xác nhận kiểu dữ liệu.
    private static double Number(JsonNode node) => double.Parse(node.ToString(), System.Globalization.CultureInfo.InvariantCulture);

    // Gom loi chi tiet tu ket qua kiem tra.
    // Duyệt cả kết quả schema lồng nhau, lưu thông báo cùng đường dẫn JSON của giá trị sai.
    private static void CollectErrors(EvaluationResults result, List<ContentValidationIssue> errors)
    {
        if (result.Errors != null)
            foreach (var error in result.Errors.Values)
                errors.Add(new(result.InstanceLocation.ToString() is { Length: > 0 } path ? path : "/", error));
        if (result.Details != null)
            foreach (var detail in result.Details) CollectErrors(detail, errors);
    }

    // Kiem tra gia tri nam trong khoang cho phep.
    // So sánh hai trường số nguyên trong từng dòng loot. Thêm lỗi nếu min lớn hơn max.
    private static void CheckRange(JsonObject bundle, string collection, string min, string max,
        List<ContentValidationIssue> errors)
    {
        var rows = bundle[collection]!.AsArray();
        for (var i = 0; i < rows.Count; i++)
            if (rows[i]![min]!.GetValue<int>() > rows[i]![max]!.GetValue<int>())
                errors.Add(new($"/{collection}/{i}", $"{min} must be less than or equal to {max}."));
    }

    // Phat hien vong lap phu thuoc nhiem vu.
    // Duyệt các nhiệm vụ theo thứ tự có thể hoàn thành. Phần còn lại báo có vòng lặp hoặc prerequisite chưa giải quyết.
    private static void CheckQuestCycles(JsonObject bundle, List<ContentValidationIssue> errors)
    {
        var dependencies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var quest in bundle["quests"]!.AsArray())
            dependencies.TryAdd(quest!["code"]!.ToString(), quest["prerequisites"]!.AsArray()
                .Select(p => p!.ToString()).ToHashSet(StringComparer.Ordinal));
        var queue = new Queue<string>(dependencies.Where(p => p.Value.Count == 0).Select(p => p.Key));
        var count = 0;
        while (queue.TryDequeue(out var code))
        {
            count++;
            foreach (var entry in dependencies)
                if (entry.Value.Remove(code) && entry.Value.Count == 0) queue.Enqueue(entry.Key);
        }
        if (count != dependencies.Count)
            errors.Add(new("/quests", "Quest prerequisites contain a cycle or an unresolved dependency."));
    }
}
