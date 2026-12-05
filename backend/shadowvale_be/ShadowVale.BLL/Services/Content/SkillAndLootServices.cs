using System.Text.Json;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services.Content;

// Triển khai ISkillService. Đọc và ghi Skill qua IContentRepository do ContentRepository cung cấp.
public class SkillService(IContentRepository content, ContentEditor editor) : ISkillService
{
    // Doc danh sach ky nang.
    // Kiểm tra phiên bản rồi gọi ListAsync<Skill> theo versionId và chuyển mỗi bản ghi thành SkillDto.
    public async Task<IReadOnlyList<SkillDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        return (await content.ListAsync<Skill>(versionId, ct)).Select(ToDto).ToList();
    }

    // Tim ky nang theo ID.
    // Tìm Skill theo id trong versionId rồi trả cấp tối đa, đường cong XP và hiệu ứng trong SkillDto.
    public async Task<SkillDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct));

    // Kiem tra va tao ky nang.
    // Mở phiên bản để sửa và tra code kỹ năng cùng phiên bản bằng CodesAsync<Skill>. Thêm Skill từ request nếu code còn trống.
    public async Task<SkillDto> CreateAsync(Guid versionId, CreateSkillRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        ContentEditor.EnsureCodeFree((await content.CodesAsync<Skill>(versionId, ct)).Values, request.Code, "Skill");

        var skill = new Skill { ContentVersionId = versionId, Code = request.Code };
        Apply(skill, request);
        content.Add(skill);

        await editor.SaveAsync(ct);
        return ToDto(skill);
    }

    // Kiem tra va cap nhat ky nang.
    // Tìm Skill được EF theo dõi, áp dụng dữ liệu SaveSkillRequest lên bản ghi rồi lưu và trả DTO.
    public async Task<SkillDto> UpdateAsync(Guid versionId, Guid id, SaveSkillRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var skill = await FindAsync(versionId, id, ct);
        Apply(skill, request);

        await editor.SaveAsync(ct);
        return ToDto(skill);
    }

    // Kiem tra va xoa ky nang.
    // Gọi ReferencesToSkillAsync để phát hiện công thức dùng Skill làm yêu cầu. Khi không còn tham chiếu, đánh dấu xóa và lưu.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var skill = await FindAsync(versionId, id, ct);
        ContentEditor.EnsureUnreferenced(await content.ReferencesToSkillAsync(id, ct), "Skill", skill.Code);

        content.Remove(skill);
        await editor.SaveAsync(ct);
    }

    // Gan gia tri request vao ban ghi.
    // Kiểm tra XpCurve là mảng các số không âm. Chuẩn hóa tên, parse SkillType và lưu Effects dưới dạng JSON object.
    private static void Apply(Skill skill, SaveSkillRequest request)
    {
        var xpCurve = ContentJson.Array(request.XpCurve, nameof(request.XpCurve));
        if (JsonSerializer.Deserialize<JsonElement>(xpCurve).EnumerateArray().Any(x => x.ValueKind != JsonValueKind.Number || x.GetDecimal() < 0))
            throw new ValidationException(nameof(request.XpCurve), "XpCurve must be a list of non-negative numbers.");

        skill.Name = request.Name.Trim();
        skill.Type = EnumParsing.Parse<SkillType>(request.Type, nameof(request.Type));
        skill.MaxLevel = request.MaxLevel;
        skill.XpCurve = xpCurve;
        skill.Effects = ContentJson.Object(request.Effects, nameof(request.Effects));
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Dùng IContentRepository.FindAsync<Skill> để giới hạn truy vấn theo versionId và id, trả lỗi 404 khi thiếu.
    private async Task<Skill> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<Skill>(versionId, id, ct) ?? throw new NotFoundException("Skill", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Dựng SkillDto từ entity. Chuyển enum thành chuỗi và parse XpCurve cùng Effects thành JsonElement.
    private static SkillDto ToDto(Skill s) => new(
        s.Id, s.Code, s.Name, s.Type.ToString(), s.MaxLevel, ContentJson.ToElement(s.XpCurve), ContentJson.ToElement(s.Effects), s.UpdatedAt);
}

// Triển khai ILootTableService. IContentRepository truy xuất LootTable, LootTableEntry và mã Item cùng phiên bản.
public class LootTableService(IContentRepository content, ContentEditor editor) : ILootTableService
{
    // Doc danh sach bang loot.
    // Kiểm tra phiên bản, lấy bảng tra Item và gọi ListAsync<LootTable> để trả các bảng cùng danh sách mục rơi.
    public async Task<IReadOnlyList<LootTableDto>> GetAllAsync(Guid versionId, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        var codes = await content.CodesAsync<Item>(versionId, ct);
        return (await content.ListAsync<LootTable>(versionId, ct)).Select(l => ToDto(l, codes)).ToList();
    }

    // Tim bang loot theo ID.
    // Tìm bảng loot cùng các entry theo id và versionId. Tra code vật phẩm để dựng LootTableDto.
    public async Task<LootTableDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct), await content.CodesAsync<Item>(versionId, ct));

    // Kiem tra va tao bang loot.
    // Kiểm tra trạng thái phiên bản và code bảng loot. Thêm bản ghi cha rồi tạo các entry từ request bằng bảng tra Item cùng phiên bản.
    public async Task<LootTableDto> CreateAsync(Guid versionId, CreateLootTableRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        ContentEditor.EnsureCodeFree((await content.CodesAsync<LootTable>(versionId, ct)).Values, request.Code, "Loot table");

        var table = new LootTable { ContentVersionId = versionId, Code = request.Code };
        var items = await content.CodesAsync<Item>(versionId, ct);
        content.Add(table);
        Apply(table, request, items);

        await editor.SaveAsync(ct);
        return ToDto(table, items);
    }

    // Kiem tra va cap nhat bang loot.
    // Tìm LootTable được EF theo dõi cùng các entry hiện tại. Tải mã Item để tạo bộ entry thay thế từ request và lưu.
    public async Task<LootTableDto> UpdateAsync(Guid versionId, Guid id, SaveLootTableRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var table = await FindAsync(versionId, id, ct);
        var items = await content.CodesAsync<Item>(versionId, ct);
        Apply(table, request, items);

        await editor.SaveAsync(ct);
        return ToDto(table, items);
    }

    // Kiem tra va xoa bang loot.
    // Dùng ReferencesToLootTableAsync để kiểm tra EnemyType và MapLootTable trước khi đánh dấu xóa, rồi lưu qua ContentEditor.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var table = await FindAsync(versionId, id, ct);
        ContentEditor.EnsureUnreferenced(await content.ReferencesToLootTableAsync(id, ct), "Loot table", table.Code);

        content.Remove(table);
        await editor.SaveAsync(ct);
    }

    // Gan gia tri request vao ban ghi.
    // The entries are replaced as a whole: the client always sends the full list
    // Kiểm tra giới hạn lượt rơi, danh sách entry và khoảng số lượng. Đổi ItemCode mỗi mục thành khóa ngoại trong cùng phiên bản.
    // Đánh dấu xóa entry cũ và thêm lại toàn bộ LootTableEntry mới qua IContentRepository.
    private void Apply(LootTable table, SaveLootTableRequest request, Dictionary<Guid, string> items)
    {
        if (request.RollsMin > request.RollsMax)
            throw new ValidationException(nameof(request.RollsMin), "RollsMin cannot be greater than RollsMax.");
        if (request.Entries.Count == 0)
            throw new ValidationException(nameof(request.Entries), "A loot table needs at least one entry.");

        var rows = new List<LootTableEntry>();
        for (var i = 0; i < request.Entries.Count; i++)
        {
            var e = request.Entries[i];
            if (e.MinQuantity > e.MaxQuantity)
                throw new ValidationException($"Entries[{i}].MinQuantity", "MinQuantity cannot be greater than MaxQuantity.");
            rows.Add(new LootTableEntry
            {
                ItemId = ContentReferences.Require(items, e.ItemCode, $"Entries[{i}].ItemCode"),
                Tier = e.Tier,
                Weight = e.Weight,
                MinQuantity = e.MinQuantity,
                MaxQuantity = e.MaxQuantity
            });
        }

        table.Name = request.Name.Trim();
        table.RollsMin = request.RollsMin;
        table.RollsMax = request.RollsMax;
        // Children are added through the repository: a new row that already has an id would otherwise be treated as existing
        foreach (var old in table.Entries.ToList())
            content.Remove(old);
        foreach (var row in rows)
        {
            row.LootTableId = table.Id;
            content.Add(row);
        }
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Gọi IContentRepository.FindAsync<LootTable> theo id và versionId. Repo nạp cả Entries, thiếu bản ghi thì báo 404.
    private async Task<LootTable> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<LootTable>(versionId, id, ct) ?? throw new NotFoundException("Loot table", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Dựng DTO với ItemCode thay cho ItemId. Sắp entry theo Tier tăng dần rồi Weight giảm dần.
    private static LootTableDto ToDto(LootTable l, Dictionary<Guid, string> items) => new(
        l.Id, l.Code, l.Name, l.RollsMin, l.RollsMax,
        l.Entries.OrderBy(e => e.Tier).ThenByDescending(e => e.Weight)
            .Select(e => new LootEntryDto(ContentReferences.CodeOf(items, e.ItemId) ?? "", e.Tier, e.Weight, e.MinQuantity, e.MaxQuantity)).ToList(),
        l.UpdatedAt);
}
