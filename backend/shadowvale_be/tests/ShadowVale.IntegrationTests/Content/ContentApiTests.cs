using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Services;
using ShadowVale.DAL.Entities;
using ShadowVale.IntegrationTests.Infrastructure;
using Shouldly;

namespace ShadowVale.IntegrationTests.Content;

// Content rows are authored through the per-version CRUD endpoints; the version itself and its
// validate / review / publish workflow go through /api/content-versions, which needs the current revision on every write
public class ContentApiTests(ApiFixture api) : IntegrationTest(api)
{
    private const string Versions = "/api/content-versions";

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static async Task<T> Read<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
    }

    private static async Task<ContentVersionDto> CreateVersion(HttpClient client, string label = "v1", Guid? parentVersionId = null) =>
        await Read<ContentVersionDto>(await client.PostAsJsonAsync(Versions,
            new CreateContentVersionRequest { Label = label, ParentVersionId = parentVersionId }), HttpStatusCode.Created);

    private static async Task<ContentVersionDto> GetVersion(HttpClient client, Guid id) =>
        (await Read<ContentVersionDetailsDto>(await client.GetAsync($"{Versions}/{id}"))).Version;

    // Every workflow call sends the revision the caller last saw
    private static async Task<HttpResponseMessage> Act(HttpClient client, Guid id, string action, object? extra = null)
    {
        var body = new Dictionary<string, object?> { ["revision"] = (await GetVersion(client, id)).Revision };
        foreach (var property in extra?.GetType().GetProperties() ?? [])
            body[property.Name] = property.GetValue(extra);
        return await client.PostAsJsonAsync($"{Versions}/{id}/{action}", body);
    }

    private static async Task<ContentVersionDto> ValidateAndSubmit(HttpClient client, Guid id)
    {
        var report = await Read<ContentValidationResultDto>(await Act(client, id, "validate"));
        report.IsValid.ShouldBeTrue(string.Join("; ", report.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return await Read<ContentVersionDto>(await Act(client, id, "submit"));
    }

    private static async Task<ContentVersionDto> ApproveAndPublish(HttpClient admin, Guid id)
    {
        await Read<ContentVersionDto>(await Act(admin, id, "approve", new { reviewNote = "Looks good" }));
        return await Read<ContentVersionDto>(await Act(admin, id, "publish", new { reason = "Release" }));
    }

    // Fills a version with a small but complete set of content that passes validation
    private static async Task FillAsync(HttpClient client, Guid versionId)
    {
        var url = $"{Versions}/{versionId}";
        await Read<ItemDto>(await client.PostAsJsonAsync($"{url}/items", new CreateItemRequest
        {
            Code = "ammo_rifle", Name = "Rifle rounds", Type = "Ammo", MaxStack = 90, Weight = 0.02m
        }), HttpStatusCode.Created);
        await Read<ItemDto>(await client.PostAsJsonAsync($"{url}/items", new CreateItemRequest
        {
            Code = "scrap", Name = "Scrap", Type = "Material", MaxStack = 20
        }), HttpStatusCode.Created);
        await Read<ItemDto>(await client.PostAsJsonAsync($"{url}/items", new CreateItemRequest
        {
            Code = "rifle", Name = "Rifle", Type = "Weapon", Rarity = "Rare", MaxStack = 1,
            Weapon = new WeaponRequest
            {
                Class = "Rifle", Damage = 24, FireRate = 6.5m, EffectiveRange = 40, MagazineSize = 30, ReloadTimeSeconds = 2.4m,
                AmmoItemCode = "ammo_rifle", MaxDurability = 100, DurabilityPerUse = 0.12m, NoiseRadius = 18
            }
        }), HttpStatusCode.Created);
        await Read<SkillDto>(await client.PostAsJsonAsync($"{url}/skills", new CreateSkillRequest
        {
            Code = "engineering", Name = "Engineering", Type = "Engineering", MaxLevel = 3, XpCurve = Json("[100, 250]")
        }), HttpStatusCode.Created);
        await Read<LootTableDto>(await client.PostAsJsonAsync($"{url}/loot-tables", new CreateLootTableRequest
        {
            Code = "loot_1", Name = "Tier 1", RollsMin = 1, RollsMax = 2,
            Entries = [new LootEntryRequest { ItemCode = "scrap", Weight = 10, MinQuantity = 1, MaxQuantity = 3 }]
        }), HttpStatusCode.Created);
        await Read<EnemyTypeDto>(await client.PostAsJsonAsync($"{url}/enemy-types", new CreateEnemyTypeRequest
        {
            Code = "grunt", Name = "Grunt", Archetype = "rifleman", MaxHp = 80, WeaponItemCode = "rifle", LootTableCode = "loot_1",
            FsmParams = Json("""{ "alert_decay_seconds": 8 }""")
        }), HttpStatusCode.Created);
        await Read<CraftingRecipeDto>(await client.PostAsJsonAsync($"{url}/recipes", new CreateCraftingRecipeRequest
        {
            Code = "craft_ammo", Name = "Craft ammo", OutputItemCode = "ammo_rifle", OutputQuantity = 10, CraftTimeSeconds = 3,
            RequiredSkillCode = "engineering", RequiredSkillLevel = 1,
            Ingredients = [new IngredientRequest { ItemCode = "scrap", Quantity = 2 }]
        }), HttpStatusCode.Created);
        await Read<QuestDto>(await client.PostAsJsonAsync($"{url}/quests", new CreateQuestRequest
        {
            Code = "q_docks", Title = "Docks", Objectives = Json("""[{ "type": "reach_node", "target_id": "1" }]"""), RewardXp = 50,
            Rewards = [new QuestRewardRequest { ItemCode = "ammo_rifle", Quantity = 30 }]
        }), HttpStatusCode.Created);
        await Read<MapDto>(await client.PostAsJsonAsync($"{url}/maps", new CreateMapRequest
        {
            Code = "camp", Name = "Safe Camp", SceneKey = "SafeCamp", IsSafeCamp = true
        }), HttpStatusCode.Created);
        await Read<MapDto>(await client.PostAsJsonAsync($"{url}/maps", new CreateMapRequest
        {
            Code = "docks", Name = "Docks", SceneKey = "Docks", SortOrder = 1,
            NavGraph = Json("""{ "nodes": [ { "id": 0, "neighbors": [1] }, { "id": 1, "neighbors": [0] } ] }"""),
            EnemyPlacements = [new EnemyPlacementRequest { EnemyTypeCode = "grunt", SquadTag = "squad_a", PosX = 5, PosY = 6 }],
            LootTables = [new MapLootTableRequest { LootTableCode = "loot_1", ContainerTag = "crate" }]
        }), HttpStatusCode.Created);
    }

    [DbFact]
    public async Task InvalidUnitySkillCannotBeSubmittedForPublication()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer, "Invalid skill QA");
        await FillAsync(designer, version.Id);
        await Read<SkillDto>(await designer.PostAsJsonAsync($"{Versions}/{version.Id}/skills", new CreateSkillRequest
        {
            Code = "engineering_qa", Name = "Engineering QA", Type = "Engineering", MaxLevel = 5,
            XpCurve = Json("[0,2,7,17,37]"),
            Effects = Json("{\"repair_bonus_fractions\":[0,0.2,0.35,0.5,0.6],\"field_repair_caps\":[0.8,0.85,0.9,0.95,1.001]}")
        }), HttpStatusCode.Created);
        var validation = await Read<ContentValidationResultDto>(await Act(designer, version.Id, "validate"));
        validation.IsValid.ShouldBeFalse();
        validation.Errors.ShouldContain(error => error.Path.EndsWith("/effects/field_repair_caps"));
        (await Act(designer, version.Id, "submit")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetVersion(designer, version.Id)).Status.ShouldBe("Draft");
    }

    [DbFact]
    public async Task MapDifficultyIsIndependentPerMapAndChangesOnlyAfterPublication()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var game = Api.CreateGameClient();
        var first = await CreateVersion(designer, "Map difficulty baseline");
        await FillAsync(designer, first.Id);

        // The first version uses the legacy layout_preset_id; the second hides one Unity layout group per map.
        static string FirstGroup(string code) => GameCatalogService.GetSnapshot()["layoutGroups"]![code]![0]!["id"]!.GetValue<string>();
        static JsonElement Layout(string active, string preset, string? group = null)
        {
            object Level(int damage, int vision, string legacy, string[] hidden) => group is null
                ? new { guard_damage_percent = damage, guard_vision_percent = vision, layout_preset_id = legacy }
                : new { guard_damage_percent = damage, guard_vision_percent = vision, hidden_groups = hidden };
            string[] chosen = group is null ? [] : [group];
            return JsonSerializer.SerializeToElement(new
            {
                game_rules = new
                {
                    difficulty = new
                    {
                        active_level = active,
                        levels = new
                        {
                            easy = Level(80, 85, preset, chosen),
                            normal = Level(100, 100, "original", []),
                            hard = Level(120, 110, preset, chosen)
                        }
                    }
                },
                authored_metadata = "kept"
            });
        }

        foreach (var (code, scene, preset) in new[] { ("map01", "Map 1", "forest_north"), ("map02", "Map 2", "canal_south") })
            await Read<MapDto>(await designer.PostAsJsonAsync($"{Versions}/{first.Id}/maps",
                new CreateMapRequest { Code = code, Name = scene, SceneKey = scene, Layout = Layout("normal", preset) }), HttpStatusCode.Created);
        await ValidateAndSubmit(designer, first.Id);
        await ApproveAndPublish(admin, first.Id);

        var second = await CreateVersion(designer, "Map difficulty changes", first.Id);
        var route = $"{Versions}/{second.Id}/maps";
        var summaries = await Read<List<MapSummaryDto>>(await designer.GetAsync(route));
        foreach (var (code, level, preset) in new[] { ("map01", "hard", "forest_north"), ("map02", "easy", "canal_south") })
        {
            var map = summaries.Single(m => m.Code == code);
            var request = new SaveMapRequest { Name = map.Name, SceneKey = map.SceneKey, Layout = Layout(level, preset, FirstGroup(code)) };
            (await admin.PutAsJsonAsync($"{route}/{map.Id}", request)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            await Read<MapDto>(await designer.PutAsJsonAsync($"{route}/{map.Id}", request));
        }

        await AssertPublished("normal", "normal", false);
        await ValidateAndSubmit(designer, second.Id);
        await ApproveAndPublish(admin, second.Id);
        await AssertPublished("hard", "easy", true);

        async Task AssertPublished(string mapOneLevel, string mapTwoLevel, bool groups)
        {
            var bundle = await game.GetFromJsonAsync<JsonElement>("/api/game/content/bundle");
            foreach (var (code, level) in new[] { ("map01", mapOneLevel), ("map02", mapTwoLevel) })
            {
                var map = bundle.GetProperty("maps").EnumerateArray().Single(m => m.GetProperty("code").GetString() == code);
                var layout = map.GetProperty("layout");
                layout.GetProperty("authored_metadata").GetString().ShouldBe("kept");
                var rules = layout.GetProperty("game_rules").GetProperty("difficulty");
                rules.GetProperty("active_level").GetString().ShouldBe(level);
                var profile = rules.GetProperty("levels").GetProperty(level);
                profile.GetProperty("guard_damage_percent").GetInt32().ShouldBe(level == "hard" ? 120 : level == "easy" ? 80 : 100);
                if (groups)
                {
                    profile.TryGetProperty("layout_preset_id", out _).ShouldBeFalse();
                    profile.GetProperty("hidden_groups").EnumerateArray().Select(id => id.GetString()).ShouldBe([FirstGroup(code)]);
                    continue;
                }
                var preset = level == "normal" ? "original" : code == "map01" ? "forest_north" : "canal_south";
                profile.GetProperty("layout_preset_id").GetString().ShouldBe(preset);
            }
        }
    }

    [DbFact]
    public async Task Designer_AuthorsReviewedAndAdminPublishes_GameServesTheBundle()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);

        var version = await CreateVersion(designer);
        version.Status.ShouldBe("Draft");
        await FillAsync(designer, version.Id);

        (await ValidateAndSubmit(designer, version.Id)).Status.ShouldBe("InReview");

        // The designer cannot approve, and the content is frozen while under review
        (await Act(designer, version.Id, "approve")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await designer.PostAsJsonAsync($"{Versions}/{version.Id}/items", new CreateItemRequest { Code = "late", Name = "Late", Type = "Material" }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var published = await ApproveAndPublish(admin, version.Id);
        published.Status.ShouldBe("Published");
        published.PublishedById.ShouldNotBeNull();

        // The game now receives this version
        var game = Api.CreateGameClient();
        var manifest = await game.GetFromJsonAsync<JsonElement>("/api/game/content/manifest");
        manifest.GetProperty("versionId").GetGuid().ShouldBe(version.Id);
        var bundleResponse = await game.GetAsync("/api/game/content/bundle");
        bundleResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var bundle = JsonDocument.Parse(await bundleResponse.Content.ReadAsStringAsync()).RootElement;
        bundle.GetProperty("weapons")[0].GetProperty("ammo_item_code").GetString().ShouldBe("ammo_rifle");
        bundle.GetProperty("maps").GetArrayLength().ShouldBe(2);

        var history = await Read<PagedResult<ContentPublicationDto>>(await admin.GetAsync("/api/content-publications"));
        history.Items.Single().ContentVersionId.ShouldBe(version.Id);
    }

    [DbFact]
    public async Task NewVersionFromParent_CopiesContent_PublishingArchivesTheOldOne_AndRollbackRestoresIt()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);

        var v1 = await CreateVersion(designer, "v1");
        await FillAsync(designer, v1.Id);
        await ValidateAndSubmit(designer, v1.Id);
        await ApproveAndPublish(admin, v1.Id);

        // v2 starts as a copy; change a weapon stat and add an item
        var v2 = await CreateVersion(designer, "v2", parentVersionId: v1.Id);
        v2.ParentVersionId.ShouldBe(v1.Id);
        var originalItems = await Read<List<ItemDto>>(await designer.GetAsync($"{Versions}/{v1.Id}/items"));
        var copiedItems = await Read<List<ItemDto>>(await designer.GetAsync($"{Versions}/{v2.Id}/items"));
        copiedItems.Select(i => i.Code).Order().ShouldBe(["ammo_rifle", "rifle", "scrap"]);
        copiedItems.Select(i => i.Id).ShouldNotContain(id => originalItems.Any(o => o.Id == id));
        var rifle = copiedItems.Single(i => i.Code == "rifle");
        rifle.Weapon!.AmmoItemCode.ShouldBe("ammo_rifle");

        var update = await designer.PutAsJsonAsync($"{Versions}/{v2.Id}/items/{rifle.Id}", new SaveItemRequest
        {
            Name = "Rifle", Type = "Weapon", Rarity = "Rare", MaxStack = 1,
            Weapon = new WeaponRequest
            {
                Class = "Rifle", Damage = 30, FireRate = 6.5m, EffectiveRange = 40, MagazineSize = 30, ReloadTimeSeconds = 2.4m,
                AmmoItemCode = "ammo_rifle", MaxDurability = 100, DurabilityPerUse = 0.12m, NoiseRadius = 18
            }
        });
        (await Read<ItemDto>(update)).Weapon!.Damage.ShouldBe(30);
        await Read<ItemDto>(await designer.PostAsJsonAsync($"{Versions}/{v2.Id}/items",
            new CreateItemRequest { Code = "cloth", Name = "Cloth", Type = "Material", MaxStack = 20 }), HttpStatusCode.Created);

        // v1 is untouched
        originalItems.Single(i => i.Code == "rifle").Weapon!.Damage.ShouldBe(24);

        var diff = await Read<ContentComparisonDto>(await designer.GetAsync($"{Versions}/{v1.Id}/compare?targetId={v2.Id}"));
        diff.Differences.ShouldNotBeEmpty();

        await ValidateAndSubmit(designer, v2.Id);
        await ApproveAndPublish(admin, v2.Id);

        (await GetVersion(admin, v1.Id)).Status.ShouldBe("Archived");
        (await GetVersion(admin, v2.Id)).Status.ShouldBe("Published");
        var game = Api.CreateGameClient();
        (await game.GetFromJsonAsync<JsonElement>("/api/game/content/manifest")).GetProperty("versionId").GetGuid().ShouldBe(v2.Id);

        // Rolling back needs a reason, then v1 is live again and v2 is archived
        (await Act(admin, v1.Id, "rollback")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Act(designer, v1.Id, "rollback", new { reason = "Damage too high" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Read<ContentVersionDto>(await Act(admin, v1.Id, "rollback", new { reason = "Damage too high" }))).Status.ShouldBe("Published");
        (await GetVersion(admin, v2.Id)).Status.ShouldBe("Archived");
        (await game.GetFromJsonAsync<JsonElement>("/api/game/content/manifest")).GetProperty("versionId").GetGuid().ShouldBe(v1.Id);

        var history = await Read<PagedResult<ContentPublicationDto>>(await admin.GetAsync("/api/content-publications"));
        history.Items.Select(h => h.Action).ShouldBe(["Rollback", "Publish", "Publish"]);
        var rollback = history.Items[0];
        rollback.VersionLabel.ShouldBe("v1");
        rollback.PreviousVersionNo.ShouldBe(v2.VersionNo);
        rollback.ActorUsername!.ShouldStartWith("admin");
        rollback.Reason.ShouldBe("Damage too high");
    }

    [DbFact]
    public async Task Submit_WithBrokenContent_IsRefused_AndValidationListsTheProblems()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer);
        await Read<ItemDto>(await designer.PostAsJsonAsync($"{Versions}/{version.Id}/items",
            new CreateItemRequest { Code = "scrap", Name = "Scrap", Type = "Material" }), HttpStatusCode.Created);

        // No Safe Camp yet
        var report = await Read<ContentValidationResultDto>(await Act(designer, version.Id, "validate"));
        report.IsValid.ShouldBeFalse();
        report.Errors.ShouldNotBeEmpty();

        (await Act(designer, version.Id, "submit")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetVersion(designer, version.Id)).Status.ShouldBe("Draft");
    }

    [DbFact]
    public async Task Rejected_VersionCanBeEditedAndSubmittedAgain()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);
        await ValidateAndSubmit(designer, version.Id);

        (await Act(admin, version.Id, "reject")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var rejected = await Read<ContentVersionDto>(await Act(admin, version.Id, "reject", new { reviewNote = "Rebalance the boss" }));
        rejected.Status.ShouldBe("Rejected");
        rejected.ReviewNote.ShouldBe("Rebalance the boss");

        // The first edit reopens it as a Draft
        await Read<ItemDto>(await designer.PostAsJsonAsync($"{Versions}/{version.Id}/items",
            new CreateItemRequest { Code = "cloth", Name = "Cloth", Type = "Material" }), HttpStatusCode.Created);
        (await GetVersion(designer, version.Id)).Status.ShouldBe("Draft");

        (await ValidateAndSubmit(designer, version.Id)).Status.ShouldBe("InReview");
    }

    [DbFact]
    public async Task Approved_VersionCanBeReturnedToReview_ByAdminOnly()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);
        await ValidateAndSubmit(designer, version.Id);

        // Only an approved version can be sent back
        (await Act(admin, version.Id, "return-to-review")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await Read<ContentVersionDto>(await Act(admin, version.Id, "approve"));
        (await Act(designer, version.Id, "return-to-review")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var back = await Read<ContentVersionDto>(await Act(admin, version.Id, "return-to-review", new { reviewNote = "Approved by mistake" }));
        back.Status.ShouldBe("InReview");
        back.ReviewNote.ShouldBe("Approved by mistake");

        // It cannot be published until it is approved again
        (await Act(admin, version.Id, "publish")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Read<ContentVersionDto>(await Act(admin, version.Id, "approve"))).Status.ShouldBe("Approved");
    }

    [DbFact]
    public async Task EditingContent_MovesTheRevisionOn_AndClearsTheValidation()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);

        (await Read<ContentValidationResultDto>(await Act(designer, version.Id, "validate"))).IsValid.ShouldBeTrue();
        var validated = await GetVersion(designer, version.Id);
        validated.ValidatedAt.ShouldNotBeNull();
        validated.BundleChecksum.ShouldNotBeNull();

        // The validated bundle can be downloaded as the game would get it
        var download = await designer.GetAsync($"{Versions}/{version.Id}/bundle");
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        JsonDocument.Parse(await download.Content.ReadAsStringAsync()).RootElement.GetProperty("items").GetArrayLength().ShouldBe(3);

        await Read<ItemDto>(await designer.PostAsJsonAsync($"{Versions}/{version.Id}/items",
            new CreateItemRequest { Code = "cloth", Name = "Cloth", Type = "Material" }), HttpStatusCode.Created);

        var edited = await GetVersion(designer, version.Id);
        edited.Revision.ShouldBeGreaterThan(validated.Revision);
        edited.ValidatedAt.ShouldBeNull();
        edited.BundleChecksum.ShouldBeNull();
        (await designer.GetAsync($"{Versions}/{version.Id}/bundle")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // A write that still carries the old revision is refused
        (await designer.PostAsJsonAsync($"{Versions}/{version.Id}/submit", new { revision = validated.Revision }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [DbFact]
    public async Task Item_RulesAreEnforced()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer);
        var url = $"{Versions}/{version.Id}/items";
        await FillAsync(designer, version.Id);

        // Duplicate code
        (await designer.PostAsJsonAsync(url, new CreateItemRequest { Code = "scrap", Name = "Scrap 2", Type = "Material" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        // A weapon needs weapon stats; other types must not have them
        (await designer.PostAsJsonAsync(url, new CreateItemRequest { Code = "gun", Name = "Gun", Type = "Weapon" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Ammo must be an item of type Ammo
        var badAmmo = await designer.PostAsJsonAsync(url, new CreateItemRequest
        {
            Code = "gun", Name = "Gun", Type = "Weapon",
            Weapon = new WeaponRequest { Class = "Rifle", Damage = 5, FireRate = 1, MagazineSize = 5, ReloadTimeSeconds = 1, AmmoItemCode = "scrap" }
        });
        badAmmo.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Bad code format
        (await designer.PostAsJsonAsync(url, new CreateItemRequest { Code = "Bad Code", Name = "x", Type = "Material" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // An item that is still used cannot be deleted, and the message says by what
        var items = await Read<List<ItemDto>>(await designer.GetAsync(url));
        var scrap = items.Single(i => i.Code == "scrap");
        var delete = await designer.DeleteAsync($"{url}/{scrap.Id}");
        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await delete.Content.ReadAsStringAsync()).ShouldContain("loot table 'loot_1'");

        // The type cannot change
        (await designer.PutAsJsonAsync($"{url}/{scrap.Id}", new SaveItemRequest { Name = "Scrap", Type = "Tool" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [DbFact]
    public async Task OnlyOneSafeCamp_AndChildListsAreReplaced()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);
        var url = $"{Versions}/{version.Id}";

        (await designer.PostAsJsonAsync($"{url}/maps", new CreateMapRequest { Code = "camp2", Name = "Camp 2", SceneKey = "Camp2", IsSafeCamp = true }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var maps = await Read<List<MapSummaryDto>>(await designer.GetAsync($"{url}/maps"));
        var docks = await Read<MapDto>(await designer.GetAsync($"{url}/maps/{maps.Single(m => m.Code == "docks").Id}"));
        docks.EnemyPlacements.Count.ShouldBe(1);

        var updated = await Read<MapDto>(await designer.PutAsJsonAsync($"{url}/maps/{docks.Id}", new SaveMapRequest
        {
            Name = "Docks", SceneKey = "Docks", NavGraph = docks.NavGraph,
            EnemyPlacements =
            [
                new EnemyPlacementRequest { EnemyTypeCode = "grunt", SquadTag = "squad_a", PosX = 1, PosY = 1 },
                new EnemyPlacementRequest { EnemyTypeCode = "grunt", SquadTag = "squad_a", PosX = 2, PosY = 2 }
            ]
        }));
        updated.EnemyPlacements.Count.ShouldBe(2);
        updated.LootTables.ShouldBeEmpty();

        // The enemy type is placed on a map, so it cannot be deleted
        var enemies = await Read<List<EnemyTypeDto>>(await designer.GetAsync($"{url}/enemy-types"));
        (await designer.DeleteAsync($"{url}/enemy-types/{enemies.Single().Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [DbFact]
    public async Task Admin_CanReadContent_ButCannotAuthorOrSubmit_EvenThroughDirectApiCalls()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);
        var before = await GetVersion(admin, version.Id);
        var url = $"{Versions}/{version.Id}";

        (await admin.GetAsync(Versions)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync(Versions, new CreateContentVersionRequest { Label = "Forbidden clone", ParentVersionId = version.Id }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.PutAsJsonAsync(url, new { label = "Forbidden edit", revision = before.Revision })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        foreach (var action in new[] { "validate", "submit" })
            (await admin.PostAsJsonAsync($"{url}/{action}", new { revision = before.Revision })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Delete(admin, version.Id)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        foreach (var resource in new[] { "items", "skills", "loot-tables", "enemy-types", "maps", "recipes", "quests" })
        {
            var rows = await Read<JsonElement>(await admin.GetAsync($"{url}/{resource}"));
            var id = rows.EnumerateArray().First().GetProperty("id").GetGuid();
            var rowUrl = $"{url}/{resource}/{id}";
            (await admin.GetAsync(rowUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync($"{url}/{resource}", new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await admin.PutAsJsonAsync(rowUrl, new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await admin.DeleteAsync(rowUrl)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        var after = await GetVersion(admin, version.Id);
        after.Revision.ShouldBe(before.Revision);
        after.Label.ShouldBe(before.Label);
        after.Status.ShouldBe("Draft");
        await ValidateAndSubmit(designer, version.Id);
        (await ApproveAndPublish(admin, version.Id)).Status.ShouldBe("Published");
    }

    [DbFact]
    public async Task Roles_AnalystCannotReachContent_AndAnonymousIsRejected()
    {
        var analyst = await Api.CreateUserClientAsync(UserRole.Analyst);
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var version = await CreateVersion(designer);

        (await analyst.GetAsync(Versions)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await analyst.GetAsync($"{Versions}/{version.Id}/items")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await analyst.PostAsJsonAsync(Versions, new CreateContentVersionRequest { Label = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await designer.GetAsync("/api/content-publications")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Api.CreateClient().GetAsync(Versions)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [DbFact]
    public async Task Publish_OnlyApprovedVersions_And_Delete_OnlyDrafts()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var version = await CreateVersion(designer);
        await FillAsync(designer, version.Id);

        (await Act(admin, version.Id, "publish", new { reason = "Too early" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await ValidateAndSubmit(designer, version.Id);
        await ApproveAndPublish(admin, version.Id);

        (await Delete(designer, version.Id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Deleting a validated draft archives it; its content is kept
        var draft = await CreateVersion(designer, "scratch");
        await FillAsync(designer, draft.Id);
        (await Read<ContentValidationResultDto>(await Act(designer, draft.Id, "validate"))).IsValid.ShouldBeTrue();
        (await Delete(designer, draft.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetVersion(admin, draft.Id)).Status.ShouldBe("Archived");

        // A deleted draft was never live, so there is nothing to roll back to
        (await Act(admin, draft.Id, "rollback", new { reason = "Mistake" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [DbFact]
    public async Task Delete_unvalidated_draft_archives_without_requiring_a_bundle()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);
        var admin = await Api.CreateUserClientAsync(UserRole.Admin);
        var draft = await CreateVersion(designer, "unvalidated scratch");
        draft.Revision.ShouldBe(0);
        (await Delete(designer, draft.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var archived = await GetVersion(admin, draft.Id);
        archived.Status.ShouldBe("Archived");
        archived.Revision.ShouldBe(1);
        archived.BundleChecksum.ShouldBeNull();
        (await Act(admin, draft.Id, "rollback", new { reason = "Mistake" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    private static async Task<HttpResponseMessage> Delete(HttpClient client, Guid id) =>
        await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"{Versions}/{id}")
        {
            Content = JsonContent.Create(new { revision = (await GetVersion(client, id)).Revision })
        });

    [DbFact]
    public async Task Meta_ListsContentEnums()
    {
        var designer = await Api.CreateUserClientAsync(UserRole.Designer);

        var meta = await designer.GetFromJsonAsync<JsonElement>("/api/meta/enums");

        meta.GetProperty("itemTypes").EnumerateArray().Select(e => e.GetString()).ShouldContain("Weapon");
        meta.GetProperty("contentStatuses").EnumerateArray().Select(e => e.GetString()).ShouldContain("InReview");
    }
}
