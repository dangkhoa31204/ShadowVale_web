using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// The content of one version, one controller per kind of row. Admin and Designer can read; only Designer can change rows, and changes only work
// while the version is a Draft (or Rejected): any change clears the version's validation, so validate again before submitting.
// Ở cả bảy controller, Admin và Designer gọi được GET. POST, PUT và DELETE yêu cầu role Designer.
// ASP.NET Core bind versionId và id từ route. Service xử lý nghiệp vụ và đi qua IContentRepository do ContentRepository triển khai.
// Các lỗi nghiệp vụ được GlobalExceptionHandler chuyển thành HTTP 400, 404 hoặc 409 theo loại lỗi.
// Rows refer to each other by code ("ammoItemCode"), and a code cannot change once created.

// IItemService được DI cấp qua ItemService để đọc Item cùng thông số Weapon và Consumable theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/items")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class ItemsController(IItemService items) : ControllerBase
{
    // Lay danh sach vat pham theo version.
    // Weapons and consumables are items with weapon / consumable stats
    // Đọc versionId từ route và bộ lọc loại, độ hiếm, tìm kiếm từ query string. IItemService trả danh sách ItemDto với HTTP 200.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ItemDto>>> GetAll(Guid versionId, [FromQuery] ItemQuery query, CancellationToken ct) =>
        Ok(await items.GetAllAsync(versionId, query, ct));

    // Tra chi tiet vat pham theo ID.
    // Chuyển versionId và id từ route sang IItemService để đọc vật phẩm và các thông số đi kèm.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ItemDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await items.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao vat pham.
    // Đọc CreateItemRequest từ body và gọi IItemService. Trả HTTP 201 cùng URL chi tiết từ GetById.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<ItemDto>> Create(Guid versionId, CreateItemRequest request, CancellationToken ct)
    {
        var item = await items.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = item.Id }, item);
    }

    // Nhan yeu cau cap nhat vat pham.
    // The type of an item cannot change
    // Chuyển id và SaveItemRequest cho IItemService để lưu vật phẩm, rồi trả ItemDto đã cập nhật.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<ItemDto>> Update(Guid versionId, Guid id, SaveItemRequest request, CancellationToken ct) =>
        Ok(await items.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa vat pham.
    // 409 while a loot table, recipe, quest, weapon or enemy still uses it
    // IItemService kiểm tra nơi vật phẩm đang được dùng trong phiên bản. Xóa thành công trả HTTP 204.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await items.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// ISkillService được DI cấp qua SkillService để đọc Skill theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/skills")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class SkillsController(ISkillService skills) : ControllerBase
{
    // Lay danh sach ky nang theo version.
    // Lấy versionId từ route và gọi ISkillService để trả các SkillDto của phiên bản.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SkillDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await skills.GetAllAsync(versionId, ct));

    // Tra chi tiet ky nang theo ID.
    // Chuyển versionId và id cho ISkillService để đọc thông tin cấp, đường cong XP và hiệu ứng.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SkillDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await skills.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao ky nang.
    // Đọc CreateSkillRequest từ body và giao ISkillService lưu kỹ năng. Trả HTTP 201 cùng URL chi tiết.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<SkillDto>> Create(Guid versionId, CreateSkillRequest request, CancellationToken ct)
    {
        var skill = await skills.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = skill.Id }, skill);
    }

    // Nhan yeu cau cap nhat ky nang.
    // Chuyển id và SaveSkillRequest cho ISkillService rồi trả SkillDto đã cập nhật.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<SkillDto>> Update(Guid versionId, Guid id, SaveSkillRequest request, CancellationToken ct) =>
        Ok(await skills.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa ky nang.
    // 409 while a recipe requires it
    // Gọi ISkillService để kiểm tra công thức còn dùng kỹ năng. Trả HTTP 204 nếu xóa thành công.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await skills.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// ILootTableService được DI cấp qua LootTableService để đọc LootTable, các LootTableEntry và mã Item liên quan theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/loot-tables")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class LootTablesController(ILootTableService lootTables) : ControllerBase
{
    // Lay danh sach bang loot theo version.
    // ILootTableService dùng versionId từ route để trả danh sách bảng loot kèm các mục rơi.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LootTableDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await lootTables.GetAllAsync(versionId, ct));

    // Tra chi tiet bang loot theo ID.
    // Chuyển versionId và id cho ILootTableService để đọc bảng loot và mã vật phẩm trong từng mục.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<LootTableDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await lootTables.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao bang loot.
    // Gọi ILootTableService với CreateLootTableRequest từ body. Trả HTTP 201 cùng URL của bảng mới.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<LootTableDto>> Create(Guid versionId, CreateLootTableRequest request, CancellationToken ct)
    {
        var table = await lootTables.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = table.Id }, table);
    }

    // Nhan yeu cau cap nhat bang loot.
    // The entries are replaced by the list in the request
    // Đọc SaveLootTableRequest từ body và trả bản ghi do ILootTableService cập nhật theo id.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<LootTableDto>> Update(Guid versionId, Guid id, SaveLootTableRequest request, CancellationToken ct) =>
        Ok(await lootTables.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa bang loot.
    // 409 while an enemy type or a map uses it
    // ILootTableService kiểm tra các tham chiếu đang tồn tại rồi xóa. Xóa thành công trả HTTP 204.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await lootTables.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// IEnemyTypeService được DI cấp qua EnemyTypeService để đọc EnemyType và mã vật phẩm vũ khí, bảng loot liên quan theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/enemy-types")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class EnemyTypesController(IEnemyTypeService enemyTypes) : ControllerBase
{
    // Lay danh sach loai dich theo version.
    // IEnemyTypeService dùng versionId từ route để trả danh sách EnemyTypeDto.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EnemyTypeDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await enemyTypes.GetAllAsync(versionId, ct));

    // Tra chi tiet loai dich theo ID.
    // Chuyển id và versionId cho IEnemyTypeService để lấy thông số, mã vũ khí và bảng loot của loại địch.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EnemyTypeDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await enemyTypes.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao loai dich.
    // Gọi IEnemyTypeService với CreateEnemyTypeRequest từ body và trả HTTP 201 cùng URL chi tiết.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<EnemyTypeDto>> Create(Guid versionId, CreateEnemyTypeRequest request, CancellationToken ct)
    {
        var enemy = await enemyTypes.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = enemy.Id }, enemy);
    }

    // Nhan yeu cau cap nhat loai dich.
    // Đọc SaveEnemyTypeRequest rồi giao IEnemyTypeService kiểm tra, lưu và trả EnemyTypeDto.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<EnemyTypeDto>> Update(Guid versionId, Guid id, SaveEnemyTypeRequest request, CancellationToken ct) =>
        Ok(await enemyTypes.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa loai dich.
    // 409 while a map places it
    // IEnemyTypeService kiểm tra vị trí địch trên bản đồ trước khi xóa. Xóa thành công trả HTTP 204.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await enemyTypes.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// IMapService được DI cấp qua MapService để đọc Map cùng EnemyPlacement và MapLootTable theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/maps")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class MapsController(IMapService maps) : ControllerBase
{
    // Lay danh sach map theo version.
    // Summaries only; GET {id} has the nav graph, layout, enemy placements and containers
    // Chuyển versionId cho IMapService và trả MapSummaryDto có số vị trí địch và liên kết bảng loot.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MapSummaryDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await maps.GetAllAsync(versionId, ct));

    // Tra chi tiet map theo ID.
    // IMapService đọc bản đồ theo versionId và id từ route, rồi trả MapDto đầy đủ.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MapDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await maps.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao map.
    // Đọc CreateMapRequest từ body và giao IMapService kiểm tra, lưu bản đồ. Trả HTTP 201 cùng URL chi tiết.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<MapDto>> Create(Guid versionId, CreateMapRequest request, CancellationToken ct)
    {
        var map = await maps.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = map.Id }, map);
    }

    // Nhan yeu cau cap nhat map.
    // Enemy placements and container loot tables are replaced by the lists in the request
    // Chuyển id và SaveMapRequest cho IMapService rồi trả MapDto mới, gồm layout và các liên kết đã lưu.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<MapDto>> Update(Guid versionId, Guid id, SaveMapRequest request, CancellationToken ct) =>
        Ok(await maps.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa map.
    // Giao IMapService xóa bản đồ đúng phiên bản và trả HTTP 204 khi lưu thành công.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await maps.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// ICraftingRecipeService được DI cấp qua CraftingRecipeService để đọc CraftingRecipe, CraftingRecipeIngredient và mã Item, Skill liên quan theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/recipes")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class CraftingRecipesController(ICraftingRecipeService recipes) : ControllerBase
{
    // Lay danh sach cong thuc theo version.
    // ICraftingRecipeService dùng versionId từ route để lấy các công thức, nguyên liệu và mã kỹ năng liên quan.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CraftingRecipeDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await recipes.GetAllAsync(versionId, ct));

    // Tra chi tiet cong thuc theo ID.
    // Chuyển versionId và id cho ICraftingRecipeService để đọc sản phẩm, kỹ năng yêu cầu và nguyên liệu.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CraftingRecipeDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await recipes.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao cong thuc.
    // Gọi ICraftingRecipeService với CreateCraftingRecipeRequest từ body. Trả HTTP 201 cùng URL chi tiết.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<CraftingRecipeDto>> Create(Guid versionId, CreateCraftingRecipeRequest request, CancellationToken ct)
    {
        var recipe = await recipes.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = recipe.Id }, recipe);
    }

    // Nhan yeu cau cap nhat cong thuc.
    // The ingredients are replaced by the list in the request
    // Giao SaveCraftingRecipeRequest và id cho ICraftingRecipeService rồi trả CraftingRecipeDto đã lưu.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<CraftingRecipeDto>> Update(Guid versionId, Guid id, SaveCraftingRecipeRequest request, CancellationToken ct) =>
        Ok(await recipes.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa cong thuc.
    // Giao ICraftingRecipeService xóa công thức đúng phiên bản và trả HTTP 204 khi thành công.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await recipes.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}

// IQuestService được DI cấp qua QuestService để đọc Quest cùng QuestReward và mã Item phần thưởng theo phiên bản.
[ApiController]
[Route("api/content-versions/{versionId:guid}/quests")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Designer}")]
public class QuestsController(IQuestService quests) : ControllerBase
{
    // Lay danh sach nhiem vu theo version.
    // IQuestService dùng versionId từ route để trả các QuestDto theo thứ tự hiển thị.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<QuestDto>>> GetAll(Guid versionId, CancellationToken ct) =>
        Ok(await quests.GetAllAsync(versionId, ct));

    // Tra chi tiet nhiem vu theo ID.
    // Chuyển versionId và id cho IQuestService để đọc mục tiêu, điều kiện tiên quyết và phần thưởng.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<QuestDto>> GetById(Guid versionId, Guid id, CancellationToken ct) =>
        Ok(await quests.GetByIdAsync(versionId, id, ct));

    // Nhan yeu cau tao nhiem vu.
    // Gọi IQuestService với CreateQuestRequest từ body. Trả HTTP 201 cùng URL của nhiệm vụ mới.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<QuestDto>> Create(Guid versionId, CreateQuestRequest request, CancellationToken ct)
    {
        var quest = await quests.CreateAsync(versionId, request, ct);
        return CreatedAtAction(nameof(GetById), new { versionId, id = quest.Id }, quest);
    }

    // Nhan yeu cau cap nhat nhiem vu.
    // The rewards are replaced by the list in the request
    // Chuyển SaveQuestRequest và id cho IQuestService rồi trả QuestDto đã lưu.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<ActionResult<QuestDto>> Update(Guid versionId, Guid id, SaveQuestRequest request, CancellationToken ct) =>
        Ok(await quests.UpdateAsync(versionId, id, request, ct));

    // Nhan yeu cau xoa nhiem vu.
    // 409 while another quest lists it as a prerequisite
    // IQuestService kiểm tra các nhiệm vụ phụ thuộc trước khi xóa. Xóa thành công trả HTTP 204.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    public async Task<IActionResult> Delete(Guid versionId, Guid id, CancellationToken ct)
    {
        await quests.DeleteAsync(versionId, id, ct);
        return NoContent();
    }
}
