using System.Text.Json;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services.Content;

// Triển khai IEnemyTypeService. Dùng IContentRepository để truy xuất EnemyType và mã vũ khí, bảng loot trong cùng ContentVersion.
public class EnemyTypeService(IContentRepository content, ContentEditor editor) : IEnemyTypeService
{
    // Doc danh sach loai dich.
    // Xác nhận phiên bản tồn tại, nạp bảng tra vũ khí và bảng loot, rồi chuyển danh sách EnemyType của phiên bản sang DTO.
    public async Task<IReadOnlyList<EnemyTypeDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        var (weapons, lootTables) = await LookupsAsync(versionId, ct);
        return (await content.ListAsync<EnemyType>(versionId, ct)).Select(e => ToDto(e, weapons, lootTables)).ToList();
    }

    // Tim loai dich theo ID.
    // Tìm EnemyType theo id và versionId. Bổ sung mã Item vũ khí và mã LootTable từ bảng tra của phiên bản khi dựng DTO.
    public async Task<EnemyTypeDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        var enemy = await FindAsync(versionId, id, ct);
        var (weapons, lootTables) = await LookupsAsync(versionId, ct);
        return ToDto(enemy, weapons, lootTables);
    }

    // Kiem tra va tao loai dich.
    // Mở phiên bản cho phép chỉnh sửa, kiểm tra code loại địch bằng CodesAsync<EnemyType> và lưu thông số cùng các tham chiếu từ request.
    public async Task<EnemyTypeDto> CreateAsync(Guid versionId, CreateEnemyTypeRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        ContentEditor.EnsureCodeFree((await content.CodesAsync<EnemyType>(versionId, ct)).Values, request.Code, "Enemy type");

        var (weapons, lootTables) = await LookupsAsync(versionId, ct);
        var enemy = new EnemyType { ContentVersionId = versionId, Code = request.Code };
        Apply(enemy, request, weapons, lootTables);
        content.Add(enemy);

        await editor.SaveAsync(ct);
        return ToDto(enemy, weapons, lootTables);
    }

    // Kiem tra va cap nhat loai dich.
    // Đọc EnemyType được EF theo dõi và các bảng tra hiện tại. Áp dụng thông số, vũ khí, bảng loot mới rồi lưu.
    public async Task<EnemyTypeDto> UpdateAsync(Guid versionId, Guid id, SaveEnemyTypeRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var enemy = await FindAsync(versionId, id, ct);
        var (weapons, lootTables) = await LookupsAsync(versionId, ct);
        Apply(enemy, request, weapons, lootTables);

        await editor.SaveAsync(ct);
        return ToDto(enemy, weapons, lootTables);
    }

    // Kiem tra va xoa loai dich.
    // Dùng ReferencesToEnemyTypeAsync để kiểm tra EnemyPlacement còn dùng loại địch. Chỉ đánh dấu xóa và lưu khi không có tham chiếu.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var enemy = await FindAsync(versionId, id, ct);
        ContentEditor.EnsureUnreferenced(await content.ReferencesToEnemyTypeAsync(id, ct), "Enemy type", enemy.Code);

        content.Remove(enemy);
        await editor.SaveAsync(ct);
    }

    // Nap tham chieu can thiet de doc noi dung.
    // weapon row id -> code of its item; loot table id -> code
    // Đọc Item cùng entity Weapon qua ListAsync<Item> để lập bảng tra Weapon.Id sang Item.Code. Lấy bảng tra LootTable qua CodesAsync<LootTable>.
    private async Task<(Dictionary<Guid, string> Weapons, Dictionary<Guid, string> LootTables)> LookupsAsync(Guid versionId, CancellationToken ct)
    {
        var items = await content.ListAsync<Item>(versionId, ct);
        var weapons = items.Where(i => i.Weapon is not null).ToDictionary(i => i.Weapon!.Id, i => i.Code);
        return (weapons, await content.CodesAsync<LootTable>(versionId, ct));
    }

    // Ap dung gia tri request vao ban ghi dang sua.
    // Gán các thông số địch từ request và lưu FsmParams dưới dạng JSON object. Mã vũ khí và bảng loot tùy chọn được đổi thành khóa ngoại cùng phiên bản.
    private static void Apply(EnemyType enemy, SaveEnemyTypeRequest request, Dictionary<Guid, string> weapons, Dictionary<Guid, string> lootTables)
    {
        enemy.Name = request.Name.Trim();
        enemy.Archetype = request.Archetype.Trim();
        enemy.IsBoss = request.IsBoss;
        enemy.MaxHp = request.MaxHp;
        enemy.MoveSpeed = request.MoveSpeed;
        enemy.VisionRange = request.VisionRange;
        enemy.VisionAngleDegrees = request.VisionAngleDegrees;
        enemy.HearingRange = request.HearingRange;
        enemy.Accuracy = request.Accuracy;
        enemy.WeaponId = string.IsNullOrWhiteSpace(request.WeaponItemCode)
            ? null
            : ContentReferences.Require(weapons, request.WeaponItemCode, nameof(request.WeaponItemCode));
        enemy.LootTableId = string.IsNullOrWhiteSpace(request.LootTableCode)
            ? null
            : ContentReferences.Require(lootTables, request.LootTableCode, nameof(request.LootTableCode));
        enemy.FsmParams = ContentJson.Object(request.FsmParams, nameof(request.FsmParams));
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Tìm bản ghi qua IContentRepository với cả id và versionId. Không tìm thấy thì ném NotFoundException.
    private async Task<EnemyType> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<EnemyType>(versionId, id, ct) ?? throw new NotFoundException("Enemy type", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Chuyển thông số entity sang DTO, đổi WeaponId và LootTableId thành code, rồi parse JSON FsmParams.
    private static EnemyTypeDto ToDto(EnemyType e, Dictionary<Guid, string> weapons, Dictionary<Guid, string> lootTables) => new(
        e.Id, e.Code, e.Name, e.Archetype, e.IsBoss, e.MaxHp, e.MoveSpeed, e.VisionRange, e.VisionAngleDegrees, e.HearingRange,
        e.Accuracy, ContentReferences.CodeOf(weapons, e.WeaponId), ContentReferences.CodeOf(lootTables, e.LootTableId),
        ContentJson.ToElement(e.FsmParams), e.UpdatedAt);
}

// Triển khai IMapService. IContentRepository đọc Map cùng EnemyPlacement và MapLootTable, đồng thời cung cấp mã EnemyType và LootTable.
public class MapService(IContentRepository content, ContentEditor editor) : IMapService
{
    // Doc danh sach map.
    // Kiểm tra phiên bản rồi đọc các Map theo versionId, sắp theo SortOrder và Code. MapSummaryDto chứa số vị trí địch và số liên kết bảng loot.
    public async Task<IReadOnlyList<MapSummaryDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        return (await content.ListAsync<Map>(versionId, ct))
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Code)
            .Select(m => new MapSummaryDto(m.Id, m.Code, m.Name, m.SceneKey, m.IsSafeCamp, m.SortOrder, m.EnemyPlacements.Count, m.LootTables.Count, m.UpdatedAt))
            .ToList();
    }

    // Tim map theo ID.
    // Tìm Map kèm vị trí địch và liên kết loot. Tra code của EnemyType và LootTable cùng phiên bản để dựng MapDto đầy đủ.
    public async Task<MapDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct), await content.CodesAsync<EnemyType>(versionId, ct), await content.CodesAsync<LootTable>(versionId, ct));

    // Kiem tra va tao map.
    // Đọc các Map cùng phiên bản qua ListAsync<Map> để kiểm tra code và Safe Camp. Tạo Map và các bản ghi vị trí địch, bảng loot từ request rồi lưu.
    public async Task<MapDto> CreateAsync(Guid versionId, CreateMapRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var maps = await content.ListAsync<Map>(versionId, ct);
        ContentEditor.EnsureCodeFree(maps.Select(m => m.Code), request.Code, "Map");
        EnsureSingleSafeCamp(maps, null, request.IsSafeCamp);

        var enemies = await content.CodesAsync<EnemyType>(versionId, ct);
        var lootTables = await content.CodesAsync<LootTable>(versionId, ct);
        var map = new Map { ContentVersionId = versionId, Code = request.Code };
        content.Add(map);
        Apply(map, request, enemies, lootTables);

        await editor.SaveAsync(ct);
        return ToDto(map, enemies, lootTables);
    }

    // Kiem tra va cap nhat map.
    // Đọc Map được EF theo dõi, kiểm tra Safe Camp và tải mã tham chiếu. Lưu các thuộc tính cùng bộ vị trí địch và liên kết loot mới.
    public async Task<MapDto> UpdateAsync(Guid versionId, Guid id, SaveMapRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var map = await FindAsync(versionId, id, ct);
        EnsureSingleSafeCamp(await content.ListAsync<Map>(versionId, ct), id, request.IsSafeCamp);

        var enemies = await content.CodesAsync<EnemyType>(versionId, ct);
        var lootTables = await content.CodesAsync<LootTable>(versionId, ct);
        Apply(map, request, enemies, lootTables);

        await editor.SaveAsync(ct);
        return ToDto(map, enemies, lootTables);
    }

    // Kiem tra va xoa map.
    // Đánh dấu xóa Map đúng phiên bản rồi lưu. Cấu hình EF xóa theo quan hệ cascade các EnemyPlacement và MapLootTable thuộc bản đồ.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        content.Remove(await FindAsync(versionId, id, ct));
        await editor.SaveAsync(ct);
    }

    // Gioi han mot map trai an toan trong version.
    // Exactly one Safe Camp hub per version (also enforced when validating, since a version can have none yet)
    // Chặn yêu cầu đặt Safe Camp nếu đã có Map khác trong danh sách mang cờ này. Khi sửa, bỏ qua chính bản đồ có id self.
    private static void EnsureSingleSafeCamp(List<Map> maps, Guid? self, bool isSafeCamp)
    {
        var other = maps.FirstOrDefault(m => m.IsSafeCamp && m.Id != self);
        if (isSafeCamp && other is not null)
            throw new ConflictException($"Map '{other.Code}' is already the Safe Camp of this content version. A version has exactly one.");
    }

    // Ap dung gia tri request vao ban ghi dang sua.
    // Đọc dữ liệu vị trí địch, thẻ container và cấu hình NavGraph, Layout từ request. Tra khóa ngoại cùng phiên bản và kiểm tra kiểu JSON.
    // Dùng IContentRepository để xóa các EnemyPlacement, MapLootTable cũ và thêm các dòng thay thế.
    private void Apply(Map map, SaveMapRequest request, Dictionary<Guid, string> enemies, Dictionary<Guid, string> lootTables)
    {
        var placements = (request.EnemyPlacements ?? []).Select((p, i) => new EnemyPlacement
        {
            MapId = map.Id,
            EnemyTypeId = ContentReferences.Require(enemies, p.EnemyTypeCode, $"EnemyPlacements[{i}].EnemyTypeCode"),
            SquadTag = p.SquadTag.Trim(),
            PosX = p.PosX,
            PosY = p.PosY,
            FacingDegrees = p.FacingDegrees,
            PatrolRoute = ContentJson.Array(p.PatrolRoute, $"EnemyPlacements[{i}].PatrolRoute"),
            SpawnCondition = p.SpawnCondition is { ValueKind: JsonValueKind.Object } sc ? sc.GetRawText()
                : p.SpawnCondition is null or { ValueKind: JsonValueKind.Null } ? null
                : throw new ValidationException($"EnemyPlacements[{i}].SpawnCondition", "SpawnCondition must be a JSON object.")
        }).ToList();

        var links = (request.LootTables ?? []).Select((l, i) => new MapLootTable
        {
            MapId = map.Id,
            LootTableId = ContentReferences.Require(lootTables, l.LootTableCode, $"LootTables[{i}].LootTableCode"),
            ContainerTag = l.ContainerTag.Trim()
        }).ToList();

        map.Name = request.Name.Trim();
        map.SceneKey = request.SceneKey.Trim();
        map.IsSafeCamp = request.IsSafeCamp;
        map.SortOrder = request.SortOrder;
        map.NavGraph = ContentJson.Object(request.NavGraph, nameof(request.NavGraph));
        map.Layout = ContentJson.Object(request.Layout, nameof(request.Layout));

        foreach (var old in map.EnemyPlacements.ToList())
            content.Remove(old);
        foreach (var old in map.LootTables.ToList())
            content.Remove(old);
        foreach (var row in placements)
            content.Add(row);
        foreach (var row in links)
            content.Add(row);
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Gọi IContentRepository.FindAsync<Map> theo versionId và id. Repo nạp cả dữ liệu con, thiếu bản ghi thì trả lỗi 404.
    private async Task<Map> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<Map>(versionId, id, ct) ?? throw new NotFoundException("Map", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Parse NavGraph, Layout và dữ liệu JSON ở từng vị trí địch. Đổi id tham chiếu thành code và sắp các dòng con theo thẻ.
    private static MapDto ToDto(Map m, Dictionary<Guid, string> enemies, Dictionary<Guid, string> lootTables) => new(
        m.Id, m.Code, m.Name, m.SceneKey, m.IsSafeCamp, m.SortOrder, ContentJson.ToElement(m.NavGraph), ContentJson.ToElement(m.Layout),
        m.EnemyPlacements.OrderBy(p => p.SquadTag).ThenBy(p => p.CreatedAt).Select(p => new EnemyPlacementDto(
            ContentReferences.CodeOf(enemies, p.EnemyTypeId) ?? "", p.SquadTag, p.PosX, p.PosY, p.FacingDegrees,
            ContentJson.ToElement(p.PatrolRoute), p.SpawnCondition is null ? null : ContentJson.ToElement(p.SpawnCondition))).ToList(),
        m.LootTables.OrderBy(l => l.ContainerTag).Select(l => new MapLootTableDto(ContentReferences.CodeOf(lootTables, l.LootTableId) ?? "", l.ContainerTag)).ToList(),
        m.UpdatedAt);
}

// Triển khai ICraftingRecipeService. IContentRepository cung cấp CraftingRecipe, CraftingRecipeIngredient và bảng tra Item, Skill của phiên bản.
public class CraftingRecipeService(IContentRepository content, ContentEditor editor) : ICraftingRecipeService
{
    // Doc danh sach cong thuc.
    // Xác nhận phiên bản tồn tại, lấy bảng tra Item và Skill rồi ánh xạ công thức cùng nguyên liệu từ ListAsync<CraftingRecipe>.
    public async Task<IReadOnlyList<CraftingRecipeDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        var items = await content.CodesAsync<Item>(versionId, ct);
        var skills = await content.CodesAsync<Skill>(versionId, ct);
        return (await content.ListAsync<CraftingRecipe>(versionId, ct)).Select(r => ToDto(r, items, skills)).ToList();
    }

    // Tim cong thuc theo ID.
    // Tìm công thức kèm nguyên liệu theo versionId và id. Tải các code Item và Skill để trả trong CraftingRecipeDto.
    public async Task<CraftingRecipeDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct), await content.CodesAsync<Item>(versionId, ct), await content.CodesAsync<Skill>(versionId, ct));

    // Kiem tra va tao cong thuc.
    // Kiểm tra code chưa có trong phiên bản và tra Item, Skill của request. Gán sản phẩm bằng Apply trước khi thêm công thức, rồi thêm nguyên liệu và lưu.
    public async Task<CraftingRecipeDto> CreateAsync(Guid versionId, CreateCraftingRecipeRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        ContentEditor.EnsureCodeFree((await content.CodesAsync<CraftingRecipe>(versionId, ct)).Values, request.Code, "Recipe");

        var items = await content.CodesAsync<Item>(versionId, ct);
        var skills = await content.CodesAsync<Skill>(versionId, ct);
        var recipe = new CraftingRecipe { ContentVersionId = versionId, Code = request.Code };
        // OutputItemId is required by the database: Apply sets it before the row is added
        Apply(recipe, request, items, skills);
        content.Add(recipe);
        AddIngredients(recipe, request, items);

        await editor.SaveAsync(ct);
        return ToDto(recipe, items, skills);
    }

    // Kiem tra va cap nhat cong thuc.
    // Tìm công thức được EF theo dõi cùng nguyên liệu. Áp dụng dữ liệu request rồi thay toàn bộ danh sách nguyên liệu qua repository.
    public async Task<CraftingRecipeDto> UpdateAsync(Guid versionId, Guid id, SaveCraftingRecipeRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var recipe = await FindAsync(versionId, id, ct);
        var items = await content.CodesAsync<Item>(versionId, ct);
        var skills = await content.CodesAsync<Skill>(versionId, ct);

        Apply(recipe, request, items, skills);
        foreach (var old in recipe.Ingredients.ToList())
            content.Remove(old);
        AddIngredients(recipe, request, items);

        await editor.SaveAsync(ct);
        return ToDto(recipe, items, skills);
    }

    // Kiem tra va xoa cong thuc.
    // Đánh dấu xóa CraftingRecipe của phiên bản rồi lưu. Các CraftingRecipeIngredient thuộc công thức được xóa theo quan hệ cascade.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        content.Remove(await FindAsync(versionId, id, ct));
        await editor.SaveAsync(ct);
    }

    // Ap dung gia tri request vao ban ghi dang sua.
    // Kiểm tra có nguyên liệu, mỗi mã xuất hiện một lần và mã sản phẩm không xuất hiện trong nguyên liệu.
    // Gán khóa ngoại sản phẩm, kỹ năng tùy chọn và thông số chế tạo. Cấp kỹ năng dương yêu cầu mã Skill.
    private static void Apply(CraftingRecipe recipe, SaveCraftingRecipeRequest request, Dictionary<Guid, string> items, Dictionary<Guid, string> skills)
    {
        if (request.Ingredients.Count == 0)
            throw new ValidationException(nameof(request.Ingredients), "A recipe needs at least one ingredient.");

        var output = ContentReferences.Require(items, request.OutputItemCode, nameof(request.OutputItemCode));
        if (request.Ingredients.Any(i => i.ItemCode == request.OutputItemCode))
            throw new ValidationException(nameof(request.Ingredients), "A recipe cannot use its own output as an ingredient.");
        if (request.Ingredients.GroupBy(i => i.ItemCode).Any(g => g.Count() > 1))
            throw new ValidationException(nameof(request.Ingredients), "List each ingredient once and set its Quantity.");

        var hasSkill = !string.IsNullOrWhiteSpace(request.RequiredSkillCode);
        if (!hasSkill && request.RequiredSkillLevel > 0)
            throw new ValidationException(nameof(request.RequiredSkillLevel), "RequiredSkillLevel needs a RequiredSkillCode.");

        recipe.Name = request.Name.Trim();
        recipe.OutputItemId = output;
        recipe.OutputQuantity = request.OutputQuantity;
        recipe.CraftTimeSeconds = request.CraftTimeSeconds;
        recipe.RequiredSkillId = hasSkill ? ContentReferences.Require(skills, request.RequiredSkillCode, nameof(request.RequiredSkillCode)) : null;
        recipe.RequiredSkillLevel = hasSkill ? request.RequiredSkillLevel : 0;
        recipe.Station = request.Station.Trim();
    }

    // Gan nguyen lieu cho cong thuc.
    // Đổi ItemCode từng nguyên liệu sang ItemId cùng phiên bản. Thêm CraftingRecipeIngredient với RecipeId và Quantity vào EF qua repository.
    private void AddIngredients(CraftingRecipe recipe, SaveCraftingRecipeRequest request, Dictionary<Guid, string> items)
    {
        for (var i = 0; i < request.Ingredients.Count; i++)
        {
            var ingredient = request.Ingredients[i];
            content.Add(new CraftingRecipeIngredient
            {
                RecipeId = recipe.Id,
                ItemId = ContentReferences.Require(items, ingredient.ItemCode, $"Ingredients[{i}].ItemCode"),
                Quantity = ingredient.Quantity
            });
        }
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // IContentRepository.FindAsync<CraftingRecipe> lọc cả id và versionId, nạp Ingredients và báo 404 nếu thiếu.
    private async Task<CraftingRecipe> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<CraftingRecipe>(versionId, id, ct) ?? throw new NotFoundException("Recipe", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Đổi id sản phẩm, nguyên liệu và kỹ năng thành code. Trả nguyên liệu sắp theo ItemCode cùng thông số chế tạo.
    private static CraftingRecipeDto ToDto(CraftingRecipe r, Dictionary<Guid, string> items, Dictionary<Guid, string> skills) => new(
        r.Id, r.Code, r.Name, ContentReferences.CodeOf(items, r.OutputItemId) ?? "", r.OutputQuantity, r.CraftTimeSeconds,
        ContentReferences.CodeOf(skills, r.RequiredSkillId), r.RequiredSkillLevel, r.Station,
        r.Ingredients.Select(i => new IngredientDto(ContentReferences.CodeOf(items, i.ItemId) ?? "", i.Quantity)).OrderBy(i => i.ItemCode).ToList(),
        r.UpdatedAt);
}

// Triển khai IQuestService. IContentRepository cung cấp Quest, QuestReward và bảng tra Item thuộc phiên bản.
public class QuestService(IContentRepository content, ContentEditor editor) : IQuestService
{
    // Doc danh sach nhiem vu.
    // Kiểm tra phiên bản, tra mã vật phẩm rồi chuyển các Quest sang DTO theo SortOrder và Code.
    public async Task<IReadOnlyList<QuestDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        var items = await content.CodesAsync<Item>(versionId, ct);
        return (await content.ListAsync<Quest>(versionId, ct)).OrderBy(q => q.SortOrder).ThenBy(q => q.Code).Select(q => ToDto(q, items)).ToList();
    }

    // Tim nhiem vu theo ID.
    // Đọc Quest kèm phần thưởng theo versionId và id rồi nạp mã Item tương ứng để dựng DTO.
    public async Task<QuestDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct), await content.CodesAsync<Item>(versionId, ct));

    // Kiem tra va tao nhiem vu.
    // Mở phiên bản để sửa, kiểm tra code nhiệm vụ và tải mã Item. Sau khi kiểm tra điều kiện tiên quyết, thêm Quest và các QuestReward rồi lưu.
    public async Task<QuestDto> CreateAsync(Guid versionId, CreateQuestRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var quests = await content.CodesAsync<Quest>(versionId, ct);
        ContentEditor.EnsureCodeFree(quests.Values, request.Code, "Quest");

        var items = await content.CodesAsync<Item>(versionId, ct);
        var quest = new Quest { ContentVersionId = versionId, Code = request.Code };
        Apply(quest, request, quests.Values.Append(request.Code).ToHashSet());
        content.Add(quest);
        AddRewards(quest, request, items);

        await editor.SaveAsync(ct);
        return ToDto(quest, items);
    }

    // Kiem tra va cap nhat nhiem vu.
    // Tìm Quest đang được EF theo dõi. Tra mã nhiệm vụ và vật phẩm cùng phiên bản để kiểm tra request, thay toàn bộ phần thưởng rồi lưu.
    public async Task<QuestDto> UpdateAsync(Guid versionId, Guid id, SaveQuestRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var quest = await FindAsync(versionId, id, ct);
        var quests = await content.CodesAsync<Quest>(versionId, ct);
        var items = await content.CodesAsync<Item>(versionId, ct);

        Apply(quest, request, quests.Values.ToHashSet());
        foreach (var old in quest.Rewards.ToList())
            content.Remove(old);
        AddRewards(quest, request, items);

        await editor.SaveAsync(ct);
        return ToDto(quest, items);
    }

    // Kiem tra va xoa nhiem vu.
    // Kiểm tra ReferencesToQuestAsync theo versionId và code để chặn xóa nhiệm vụ mà nhiệm vụ khác còn yêu cầu. Khi xóa, QuestReward được xóa theo cascade.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var quest = await FindAsync(versionId, id, ct);
        ContentEditor.EnsureUnreferenced(await content.ReferencesToQuestAsync(versionId, quest.Code, ct), "Quest", quest.Code);

        content.Remove(quest);
        await editor.SaveAsync(ct);
    }

    // Ap dung gia tri request vao ban ghi dang sua.
    // Yêu cầu ít nhất một mục tiêu và mỗi mục tiêu phải là JSON object có trường type.
    // Chuẩn hóa danh sách điều kiện tiên quyết, loại mục trống và trùng. Kiểm tra code tồn tại trong phiên bản và chặn điều kiện trỏ đến chính nhiệm vụ.
    private static void Apply(Quest quest, SaveQuestRequest request, HashSet<string> questCodes)
    {
        var objectives = ContentJson.Array(request.Objectives, nameof(request.Objectives));
        var list = JsonSerializer.Deserialize<JsonElement>(objectives).EnumerateArray().ToList();
        if (list.Count == 0)
            throw new ValidationException(nameof(request.Objectives), "A quest needs at least one objective.");
        if (list.Any(o => o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("type", out _)))
            throw new ValidationException(nameof(request.Objectives), "Every objective must be an object with a 'type'.");

        var prerequisites = (request.Prerequisites ?? []).Select(p => p.Trim()).Where(p => p.Length > 0).Distinct().ToList();
        if (prerequisites.Contains(quest.Code))
            throw new ValidationException(nameof(request.Prerequisites), "A quest cannot be its own prerequisite.");
        var unknown = prerequisites.FirstOrDefault(p => !questCodes.Contains(p));
        if (unknown is not null)
            throw new ValidationException(nameof(request.Prerequisites), $"Quest '{unknown}' does not exist in this content version.");

        quest.Title = request.Title.Trim();
        quest.Description = request.Description?.Trim();
        quest.IsMain = request.IsMain;
        quest.SortOrder = request.SortOrder;
        quest.Objectives = objectives;
        quest.Prerequisites = prerequisites;
        quest.RewardXp = request.RewardXp;
    }

    // Gan phan thuong cho nhiem vu.
    // Chuyển mã vật phẩm thưởng thành ItemId cùng phiên bản, rồi thêm từng QuestReward kèm QuestId và số lượng qua repository.
    private void AddRewards(Quest quest, SaveQuestRequest request, Dictionary<Guid, string> items)
    {
        var rewards = request.Rewards ?? [];
        for (var i = 0; i < rewards.Count; i++)
        {
            content.Add(new QuestReward
            {
                QuestId = quest.Id,
                ItemId = ContentReferences.Require(items, rewards[i].ItemCode, $"Rewards[{i}].ItemCode"),
                Quantity = rewards[i].Quantity
            });
        }
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Gọi IContentRepository.FindAsync<Quest> theo id và versionId. Repo nạp cả Rewards, không có bản ghi thì trả lỗi 404.
    private async Task<Quest> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<Quest>(versionId, id, ct) ?? throw new NotFoundException("Quest", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Parse Objectives thành JSON, giữ các mã điều kiện tiên quyết, đổi ItemId của phần thưởng thành code rồi sắp theo ItemCode.
    private static QuestDto ToDto(Quest q, Dictionary<Guid, string> items) => new(
        q.Id, q.Code, q.Title, q.Description, q.IsMain, q.SortOrder, ContentJson.ToElement(q.Objectives), q.Prerequisites, q.RewardXp,
        q.Rewards.Select(r => new QuestRewardDto(ContentReferences.CodeOf(items, r.ItemId) ?? "", r.Quantity)).OrderBy(r => r.ItemCode).ToList(),
        q.UpdatedAt);
}
