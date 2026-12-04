using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai trực tiếp IContentRepository. ShadowValeDbContext truy cập các bảng nội dung phiên bản trong schema shadowvale của PostgreSQL.
public class ContentRepository(ShadowValeDbContext context) : IContentRepository
{
    // Tim version theo ID.
    // Đọc shadowvale.content_versions theo id và giữ theo dõi EF để ContentEditor có thể đổi trạng thái, Revision và dữ liệu kiểm tra.
    public Task<ContentVersion?> GetVersionAsync(Guid id, CancellationToken ct = default) =>
        context.ContentVersions.FirstOrDefaultAsync(v => v.Id == id, ct);

    // Kiem tra version co trong co so du lieu.
    // Dùng AnyAsync trên ContentVersions để kiểm tra id, chỉ cần kết quả có hoặc không.
    public Task<bool> VersionExistsAsync(Guid id, CancellationToken ct = default) =>
        context.ContentVersions.AnyAsync(v => v.Id == id, ct);

    // Lay cac ban ghi thuoc version.
    // EF chọn bảng theo entity T, lọc ContentVersionId, nạp quan hệ cần thiết và sắp theo Code. Dùng AsNoTracking cho danh sách đọc.
    public Task<List<T>> ListAsync<T>(Guid versionId, CancellationToken ct = default) where T : ContentEntity =>
        WithChildren(context.Set<T>().AsNoTracking().Where(e => e.ContentVersionId == versionId))
            .OrderBy(e => e.Code)
            .ToListAsync(ct);

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Lọc đồng thời ContentVersionId và Id, nạp dữ liệu con và giữ EF tracking để service có thể sửa hoặc xóa.
    public Task<T?> FindAsync<T>(Guid versionId, Guid id, CancellationToken ct = default) where T : ContentEntity =>
        WithChildren(context.Set<T>().Where(e => e.ContentVersionId == versionId && e.Id == id))
            .FirstOrDefaultAsync(ct);

    // Doc danh sach ma cua ban ghi trong version.
    // Chỉ lấy Id và Code của T thuộc versionId bằng truy vấn không theo dõi, phục vụ ánh xạ giữa mã trong API và khóa ngoại.
    public async Task<Dictionary<Guid, string>> CodesAsync<T>(Guid versionId, CancellationToken ct = default) where T : ContentEntity =>
        await context.Set<T>().AsNoTracking()
            .Where(e => e.ContentVersionId == versionId)
            .ToDictionaryAsync(e => e.Id, e => e.Code, ct);

    // Dua ban ghi vao hang cho ghi.
    // Đưa bản ghi cha hoặc con vào ChangeTracker ở trạng thái Added. SaveChangesAsync mới ghi xuống PostgreSQL.
    public void Add<T>(T entity) where T : BaseEntity => context.Set<T>().Add(entity);

    // Danh dau ban ghi can xoa.
    // Đánh dấu bản ghi cha hoặc con cần xóa trong ChangeTracker để ghi cùng các thay đổi đang chờ.
    public void Remove<T>(T entity) where T : BaseEntity => context.Set<T>().Remove(entity);

    // Nap du lieu con cung ban ghi cha.
    // Map dùng AsSplitQuery vì cần nạp hai tập hợp con độc lập cùng lúc.
    // Nạp Weapon/Consumable, Entries, EnemyPlacements/LootTables, Ingredients hoặc Rewards theo loại entity.
    private static IQueryable<T> WithChildren<T>(IQueryable<T> query) where T : ContentEntity
    {
        object source = query;
        object result = source switch
        {
            IQueryable<Item> q => q.Include(i => i.Weapon).Include(i => i.Consumable),
            IQueryable<LootTable> q => q.Include(l => l.Entries),
            IQueryable<Map> q => q.Include(m => m.EnemyPlacements).Include(m => m.LootTables).AsSplitQuery(),
            IQueryable<CraftingRecipe> q => q.Include(r => r.Ingredients),
            IQueryable<Quest> q => q.Include(x => x.Rewards),
            _ => source
        };
        return (IQueryable<T>)result;
    }

    // Tim noi dung dang tham chieu vat pham.
    // Truy vấn Weapons, LootTableEntries, CraftingRecipes, CraftingRecipeIngredients, QuestRewards và EnemyTypes theo khóa ngoại để mô tả nơi dùng Item.
    public async Task<List<string>> ReferencesToItemAsync(Guid itemId, CancellationToken ct = default)
    {
        var references = new List<string>();
        references.AddRange((await context.Weapons.Where(w => w.AmmoItemId == itemId).Select(w => w.Item.Code).ToListAsync(ct))
            .Select(c => $"weapon '{c}' (as ammo)"));
        references.AddRange((await context.LootTableEntries.Where(e => e.ItemId == itemId).Select(e => e.LootTable.Code).Distinct().ToListAsync(ct))
            .Select(c => $"loot table '{c}'"));
        references.AddRange((await context.CraftingRecipes.Where(r => r.OutputItemId == itemId).Select(r => r.Code).ToListAsync(ct))
            .Select(c => $"recipe '{c}' (as output)"));
        references.AddRange((await context.CraftingRecipeIngredients.Where(i => i.ItemId == itemId).Select(i => i.Recipe.Code).Distinct().ToListAsync(ct))
            .Select(c => $"recipe '{c}' (as ingredient)"));
        references.AddRange((await context.QuestRewards.Where(r => r.ItemId == itemId).Select(r => r.Quest.Code).Distinct().ToListAsync(ct))
            .Select(c => $"quest '{c}' (as reward)"));
        references.AddRange((await context.EnemyTypes.Where(e => e.Weapon != null && e.Weapon.ItemId == itemId).Select(e => e.Code).ToListAsync(ct))
            .Select(c => $"enemy type '{c}' (as weapon)"));
        return references;
    }

    // Tim noi dung dang tham chieu bang loot.
    // Tìm code của EnemyTypes và Maps qua MapLootTables có cùng LootTableId để quyết định có thể xóa bảng loot hay không.
    public async Task<List<string>> ReferencesToLootTableAsync(Guid lootTableId, CancellationToken ct = default)
    {
        var references = new List<string>();
        references.AddRange((await context.EnemyTypes.Where(e => e.LootTableId == lootTableId).Select(e => e.Code).ToListAsync(ct))
            .Select(c => $"enemy type '{c}'"));
        references.AddRange((await context.MapLootTables.Where(m => m.LootTableId == lootTableId).Select(m => m.Map.Code).Distinct().ToListAsync(ct))
            .Select(c => $"map '{c}'"));
        return references;
    }

    // Tim noi dung dang tham chieu ky nang.
    // Đọc code công thức trong CraftingRecipes có RequiredSkillId bằng skillId.
    public async Task<List<string>> ReferencesToSkillAsync(Guid skillId, CancellationToken ct = default) =>
        (await context.CraftingRecipes.Where(r => r.RequiredSkillId == skillId).Select(r => r.Code).ToListAsync(ct))
            .Select(c => $"recipe '{c}'").ToList();

    // Tim noi dung dang tham chieu loai dich.
    // Đọc các Map.Code khác nhau từ EnemyPlacements có cùng EnemyTypeId.
    public async Task<List<string>> ReferencesToEnemyTypeAsync(Guid enemyTypeId, CancellationToken ct = default) =>
        (await context.EnemyPlacements.Where(p => p.EnemyTypeId == enemyTypeId).Select(p => p.Map.Code).Distinct().ToListAsync(ct))
            .Select(c => $"map '{c}'").ToList();

    // Tim nhiem vu dang phu thuoc vao ban ghi.
    // Lọc Quests cùng phiên bản có questCode trong danh sách Prerequisites và trả code của từng nhiệm vụ phụ thuộc.
    public async Task<List<string>> ReferencesToQuestAsync(Guid versionId, string questCode, CancellationToken ct = default) =>
        (await context.Quests.Where(q => q.ContentVersionId == versionId && q.Prerequisites.Contains(questCode)).Select(q => q.Code).ToListAsync(ct))
            .Select(c => $"quest '{c}' (as prerequisite)").ToList();

    // Thuc hien thao tac trong giao dich.
    // Mở transaction của ShadowValeDbContext, chạy callback rồi commit khi callback hoàn tất. Giao dịch được dispose khi thoát.
    public async Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await work();
        await transaction.CommitAsync(ct);
    }

    // Ghi cac thay doi dang cho vao co so du lieu.
    // Gọi ShadowValeDbContext.SaveChangesAsync để ghi tất cả entity được theo dõi và trả số mục EF đã ghi.
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
