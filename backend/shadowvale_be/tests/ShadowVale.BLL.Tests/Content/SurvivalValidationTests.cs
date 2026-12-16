using System.Text.Json.Nodes;
using ShadowVale.BLL.Services;
using ShadowVale.DAL.Entities;
using Shouldly;

namespace ShadowVale.BLL.Tests.Content;

// Hunger/thirst: consumable restore values, extra effects and the maps[].layout.game_rules.survival block
public class SurvivalValidationTests
{
    private readonly ContentBundleValidator _validator = new();

    private static JsonObject Demo() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Content", "demo-bundle.json")))!.AsObject();

    private static int IndexOf(JsonObject bundle, string collection, string field, string code) =>
        bundle[collection]!.AsArray().ToList().FindIndex(row => row![field]!.ToString() == code);

    private static (JsonObject Survival, string Prefix) Survival(JsonObject bundle)
    {
        var index = IndexOf(bundle, "maps", "code", "map01");
        return (bundle["maps"]![index]!["layout"]!["game_rules"]!["survival"]!.AsObject(), $"/maps/{index}/layout/game_rules/survival");
    }

    [Fact]
    public void Demo_survival_items_recipe_and_supply_table_are_valid()
    {
        var bundle = Demo();
        _validator.Validate(bundle).ShouldBeEmpty();
        var salt = bundle["consumables"]![IndexOf(bundle, "consumables", "item_code", "water_flask_salt")]!;
        salt["restore_thirst"]!.GetValue<int>().ShouldBe(15);
        salt["extra_effects"]!["returns_item"]!.GetValue<string>().ShouldBe("water_flask");
        bundle["consumables"]![IndexOf(bundle, "consumables", "item_code", "ration_dry")]!["restore_thirst"]!.GetValue<int>().ShouldBe(-5);
        IndexOf(bundle, "loot_tables", "code", "lt_m2_phase_supply").ShouldBeGreaterThanOrEqualTo(0);
        var (survival, _) = Survival(bundle);
        survival["thirst_sprint_minutes"]!.GetValue<int>().ShouldBe(3);
        survival["hunger_idle_minutes"]!.GetValue<int>().ShouldBe(25);
    }

    [Fact]
    public void Consumable_item_without_consumable_row_is_rejected()
    {
        var bundle = Demo();
        var row = IndexOf(bundle, "consumables", "item_code", "wild_greens");
        bundle["consumables"]!.AsArray().RemoveAt(row);
        var item = IndexOf(bundle, "items", "code", "wild_greens");
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"/items/{item}" && e.Message.Contains("consumables"));
    }

    [Theory]
    [InlineData("missing_flask")]
    [InlineData("water_flask_salt")]
    public void Returned_item_must_exist_and_differ_from_the_consumable(string code)
    {
        var bundle = Demo();
        var row = IndexOf(bundle, "consumables", "item_code", "water_flask_salt");
        bundle["consumables"]![row]!["extra_effects"]!["returns_item"] = code;
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"/consumables/{row}/extra_effects/returns_item");
    }

    [Fact]
    public void Thirst_multiplier_needs_a_duration_and_a_positive_value()
    {
        var bundle = Demo();
        var row = IndexOf(bundle, "consumables", "item_code", "water_flask_salt");
        var effects = bundle["consumables"]![row]!["extra_effects"]!.AsObject();
        effects.Remove("effect_seconds");
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"/consumables/{row}/extra_effects/effect_seconds");
        effects["effect_seconds"] = 120;
        effects["thirst_drain_multiplier"] = 0;
        _validator.Validate(bundle).ShouldContain(e => e.Path.StartsWith($"/consumables/{row}/extra_effects"));
    }

    [Fact]
    public void Negative_restore_values_are_allowed()
    {
        var bundle = Demo();
        var row = IndexOf(bundle, "consumables", "item_code", "ration_dry");
        bundle["consumables"]![row]!["restore_hunger"] = -10;
        _validator.Validate(bundle).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("hunger", 25)]
    [InlineData("thirst", 16)]
    public void Sprinting_must_empty_a_bar_faster_than_standing(string bar, int sprintMinutes)
    {
        var bundle = Demo();
        var (survival, prefix) = Survival(bundle);
        survival[bar + "_sprint_minutes"] = sprintMinutes;
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"{prefix}/{bar}_sprint_minutes");
    }

    [Fact]
    public void Missing_survival_fields_compare_against_game_defaults()
    {
        var bundle = Demo();
        var (survival, prefix) = Survival(bundle);
        survival.Remove("thirst_idle_minutes");
        survival["thirst_sprint_minutes"] = 14;
        _validator.Validate(bundle).ShouldBeEmpty();
        survival["thirst_sprint_minutes"] = 15;
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"{prefix}/thirst_sprint_minutes");
    }

    [Fact]
    public void Damage_per_second_must_not_be_negative()
    {
        var bundle = Demo();
        var (survival, prefix) = Survival(bundle);
        survival["thirst_damage_per_second"] = -1;
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"{prefix}/thirst_damage_per_second");
        survival["thirst_damage_per_second"] = 0;
        _validator.Validate(bundle).ShouldBeEmpty();
    }

    [Fact]
    public void Blur_period_minimum_must_not_exceed_maximum()
    {
        var bundle = Demo();
        var (survival, prefix) = Survival(bundle);
        survival["blur_period_min"] = 6;
        _validator.Validate(bundle).ShouldContain(e => e.Path == $"{prefix}/blur_period_min");
        survival["blur_period_max"] = 6;
        _validator.Validate(bundle).ShouldBeEmpty();
    }

    [Fact]
    public void Unknown_survival_fields_and_zero_minutes_fail_the_schema()
    {
        var bundle = Demo();
        var (survival, prefix) = Survival(bundle);
        survival["hunger_rate"] = 1;
        var rules = prefix[..prefix.LastIndexOf('/')];
        _validator.Validate(bundle).ShouldContain(e => e.Path.StartsWith(rules));
        survival.Remove("hunger_rate");
        survival["hunger_idle_minutes"] = 0;
        _validator.Validate(bundle).ShouldContain(e => e.Path.StartsWith(prefix + "/hunger_idle_minutes"));
    }

    [Fact]
    public void Builder_sends_restore_hunger_and_thirst_to_the_game()
    {
        var version = new ContentVersion { VersionNo = 1, Label = "Test" };
        var item = new Item { Code = "ration_dry", Name = "Ration", Type = ItemType.Consumable, ContentVersionId = version.Id };
        item.Consumable = new Consumable
        {
            ItemId = item.Id, RestoreHunger = 35, RestoreThirst = -5,
            ExtraEffects = """{"returns_item":"ration_dry","effect_seconds":0}"""
        };
        version.Items.Add(item);
        var row = ContentBundleBuilder.Build(version)["consumables"]![0]!;
        row["restore_hunger"]!.GetValue<int>().ShouldBe(35);
        row["restore_thirst"]!.GetValue<int>().ShouldBe(-5);
        row["extra_effects"]!["returns_item"]!.GetValue<string>().ShouldBe("ration_dry");
    }

    [Fact]
    public void Comparison_reports_a_changed_restore_value()
    {
        var before = Demo();
        var after = Demo();
        after["consumables"]![IndexOf(after, "consumables", "item_code", "wild_greens")]!["restore_thirst"] = 12;
        ContentBundleComparison.Compare(before, after)
            .ShouldContain(d => d.Path == "/consumables/[\"wild_greens\"]/restore_thirst");
    }

    [Fact]
    public void Catalog_compares_consumables_only_once_the_projection_has_them()
    {
        var published = JsonNode.Parse("""{"consumables":[{"item_code":"ration_dry","restore_hunger":35}]}""")!.AsObject();
        GameCatalogService.Compare(new JsonObject(), published).Count.ShouldBe(0);
        var projection = JsonNode.Parse("""{"consumables":[{"item_code":"ration_dry","restore_hunger":30}]}""")!.AsObject();
        var diff = GameCatalogService.Compare(projection, published);
        diff.Count.ShouldBe(1);
        diff[0]!["field"]!.GetValue<string>().ShouldBe("restore_hunger");
    }
}
