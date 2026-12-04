using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Content;

namespace ShadowVale.BLL.Interfaces;

// Các controller biên tập dùng GetAllAsync/GetByIdAsync để đọc nội dung của một versionId và dùng CreateAsync/UpdateAsync/DeleteAsync để lưu thay đổi.
// IItemService được ItemService triển khai. ItemQuery có bộ lọc loại, độ hiếm và từ khóa.
public interface IItemService
{
    Task<IReadOnlyList<ItemDto>> GetAllAsync(Guid versionId, ItemQuery query, CancellationToken ct = default);
    Task<ItemDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<ItemDto> CreateAsync(Guid versionId, CreateItemRequest request, CancellationToken ct = default);
    Task<ItemDto> UpdateAsync(Guid versionId, Guid id, SaveItemRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// SkillService triển khai hợp đồng đọc và sửa kỹ năng, gồm cấp độ, đường cong XP và hiệu ứng.
public interface ISkillService
{
    Task<IReadOnlyList<SkillDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<SkillDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<SkillDto> CreateAsync(Guid versionId, CreateSkillRequest request, CancellationToken ct = default);
    Task<SkillDto> UpdateAsync(Guid versionId, Guid id, SaveSkillRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// LootTableService triển khai hợp đồng đọc và sửa bảng loot kèm danh sách vật phẩm rơi.
public interface ILootTableService
{
    Task<IReadOnlyList<LootTableDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<LootTableDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<LootTableDto> CreateAsync(Guid versionId, CreateLootTableRequest request, CancellationToken ct = default);
    Task<LootTableDto> UpdateAsync(Guid versionId, Guid id, SaveLootTableRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// EnemyTypeService triển khai hợp đồng đọc và sửa loại địch cùng mã vũ khí và bảng loot.
public interface IEnemyTypeService
{
    Task<IReadOnlyList<EnemyTypeDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<EnemyTypeDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<EnemyTypeDto> CreateAsync(Guid versionId, CreateEnemyTypeRequest request, CancellationToken ct = default);
    Task<EnemyTypeDto> UpdateAsync(Guid versionId, Guid id, SaveEnemyTypeRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// MapService trả bản tóm tắt ở GetAllAsync và bản đồ kèm sơ đồ, vị trí địch và liên kết loot ở GetByIdAsync.
public interface IMapService
{
    Task<IReadOnlyList<MapSummaryDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<MapDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<MapDto> CreateAsync(Guid versionId, CreateMapRequest request, CancellationToken ct = default);
    Task<MapDto> UpdateAsync(Guid versionId, Guid id, SaveMapRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// CraftingRecipeService triển khai hợp đồng đọc và sửa công thức có thể tham chiếu Item và Skill cùng phiên bản.
public interface ICraftingRecipeService
{
    Task<IReadOnlyList<CraftingRecipeDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<CraftingRecipeDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<CraftingRecipeDto> CreateAsync(Guid versionId, CreateCraftingRecipeRequest request, CancellationToken ct = default);
    Task<CraftingRecipeDto> UpdateAsync(Guid versionId, Guid id, SaveCraftingRecipeRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}

// QuestService triển khai hợp đồng đọc và sửa nhiệm vụ cùng điều kiện tiên quyết và phần thưởng.
public interface IQuestService
{
    Task<IReadOnlyList<QuestDto>> GetAllAsync(Guid versionId, CancellationToken ct = default);
    Task<QuestDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default);
    Task<QuestDto> CreateAsync(Guid versionId, CreateQuestRequest request, CancellationToken ct = default);
    Task<QuestDto> UpdateAsync(Guid versionId, Guid id, SaveQuestRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default);
}
