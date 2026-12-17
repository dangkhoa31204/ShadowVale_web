using System.Text.Json;
using System.Text.RegularExpressions;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services.Content;

// Items, with the weapon / consumable stats that belong to them. An item's type is fixed once created,
// because the stats rows (and enemies using the weapon) depend on it.
// Triển khai IItemService. IContentRepository được DI cấp qua ContentRepository để đọc Item, Weapon và Consumable từ ShadowValeDbContext.
public class ItemService(IContentRepository content, ContentEditor editor) : IItemService
{
    // Doc danh sach vat pham.
    // Kiểm tra ContentVersion rồi nạp Item theo versionId. Lọc loại, độ hiếm và tìm kiếm code hoặc tên trong bộ nhớ.
    // Dựng bảng tra mã từ toàn bộ vật phẩm của phiên bản để DTO vẫn có mã đạn khi vật phẩm đạn bị bộ lọc loại ra.
    public async Task<IReadOnlyList<ItemDto>> GetAllAsync(Guid versionId, ItemQuery query, CancellationToken ct = default)
    {
        await editor.EnsureVersionExistsAsync(versionId, ct);
        var type = EnumParsing.ParseOptional<ItemType>(query.Type, nameof(query.Type));
        var rarity = EnumParsing.ParseOptional<ItemRarity>(query.Rarity, nameof(query.Rarity));
        var search = query.Search?.Trim();

        var items = await content.ListAsync<Item>(versionId, ct);
        var codes = items.ToDictionary(i => i.Id, i => i.Code);
        return items
            .Where(i => (type is null || i.Type == type) && (rarity is null || i.Rarity == rarity))
            .Where(i => string.IsNullOrEmpty(search)
                || i.Code.Contains(search, StringComparison.OrdinalIgnoreCase)
                || i.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(i => ToDto(i, codes))
            .ToList();
    }

    // Tim vat pham theo ID.
    // Đọc một Item kèm thông số con qua FindAsync và dùng CodesAsync<Item> để đổi khóa ngoại đạn thành code.
    public async Task<ItemDto> GetByIdAsync(Guid versionId, Guid id, CancellationToken ct = default) =>
        ToDto(await FindAsync(versionId, id, ct), await content.CodesAsync<Item>(versionId, ct));

    // Kiem tra va tao vat pham.
    // Mở phiên bản để sửa, đọc các Item cùng phiên bản để kiểm tra code trùng và tra đạn. Thêm Item với thông số theo request rồi lưu.
    public async Task<ItemDto> CreateAsync(Guid versionId, CreateItemRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var existing = await content.ListAsync<Item>(versionId, ct);
        ContentEditor.EnsureCodeFree(existing.Select(i => i.Code), request.Code, "Item");

        var item = new Item { ContentVersionId = versionId, Code = request.Code };
        Apply(item, request, existing, isNew: true);
        content.Add(item);

        await editor.SaveAsync(ct);
        return ToDto(item, existing.ToDictionary(i => i.Id, i => i.Code).With(item.Id, item.Code));
    }

    // Kiem tra va cap nhat vat pham.
    // Đọc Item được EF theo dõi theo id và versionId. Dùng danh sách Item của phiên bản để kiểm tra đạn trước khi lưu DTO mới.
    public async Task<ItemDto> UpdateAsync(Guid versionId, Guid id, SaveItemRequest request, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var item = await FindAsync(versionId, id, ct);
        var all = await content.ListAsync<Item>(versionId, ct);

        Apply(item, request, all, isNew: false);

        await editor.SaveAsync(ct);
        return ToDto(item, all.ToDictionary(i => i.Id, i => i.Code));
    }

    // Kiem tra va xoa vat pham.
    // Dùng ReferencesToItemAsync để tìm vũ khí, bảng loot, công thức, nhiệm vụ hoặc loại địch đang dùng Item. Chỉ đánh dấu xóa khi danh sách rỗng.
    public async Task DeleteAsync(Guid versionId, Guid id, CancellationToken ct = default)
    {
        await editor.OpenForEditAsync(versionId, ct);
        var item = await FindAsync(versionId, id, ct);
        ContentEditor.EnsureUnreferenced(await content.ReferencesToItemAsync(id, ct), "Item", item.Code);

        content.Remove(item);
        await editor.SaveAsync(ct);
    }

    // Gan gia tri request vao ban ghi.
    // Chuẩn hóa Name, Rarity và Stats từ request. Loại Item giữ cố định khi cập nhật và quyết định nhóm thông số được nhận.
    // Vũ khí có MaxStack bằng 1. Nếu Stats của knife chứa melee_cooldown_s, kiểm tra giá trị từ 0,10 đến 5,00 giây với tối đa hai chữ số thập phân.
    private void Apply(Item item, SaveItemRequest request, List<Item> versionItems, bool isNew)
    {
        var type = EnumParsing.Parse<ItemType>(request.Type, nameof(request.Type));
        if (!isNew && type != item.Type)
            throw new ValidationException(nameof(request.Type), $"The type of an item cannot change (it is {item.Type}). Delete it and create a new one.");
        if (type == ItemType.Weapon && request.MaxStack != 1)
            throw new ValidationException(nameof(request.MaxStack), "A weapon is not stackable: MaxStack must be 1.");
        if (type != ItemType.Weapon && request.Weapon is not null)
            throw new ValidationException(nameof(request.Weapon), "Only an item of type Weapon has weapon stats.");
        if (type == ItemType.Weapon && request.Weapon is null)
            throw new ValidationException(nameof(request.Weapon), "An item of type Weapon needs weapon stats.");
        if (type != ItemType.Consumable && request.Consumable is not null)
            throw new ValidationException(nameof(request.Consumable), "Only an item of type Consumable has consumable stats.");
        if (item.Code == "knife" && request.Stats is { ValueKind: JsonValueKind.Object } stats &&
            stats.TryGetProperty("melee_cooldown_s", out var cooldown) &&
            (cooldown.ValueKind != JsonValueKind.Number || !cooldown.TryGetDecimal(out var seconds) ||
                seconds < .1m || seconds > 5m || decimal.Round(seconds, 2) != seconds))
            throw new ValidationException("Stats.MeleeCooldownS", "Knife attack interval must be between 0.10 and 5.00 seconds, with at most two decimal places.");
        if (type == ItemType.Consumable && request.Consumable is null)
            throw new ValidationException(nameof(request.Consumable), "An item of type Consumable needs consumable stats.");

        item.Name = request.Name.Trim();
        item.Description = request.Description?.Trim();
        item.Type = type;
        item.Rarity = string.IsNullOrWhiteSpace(request.Rarity) ? ItemRarity.Common : EnumParsing.Parse<ItemRarity>(request.Rarity, nameof(request.Rarity));
        item.MaxStack = request.MaxStack;
        item.Weight = request.Weight;
        item.BaseValue = request.BaseValue;
        item.Stats = ContentJson.Object(request.Stats, nameof(request.Stats));
        item.IconKey = request.IconKey?.Trim();

        if (request.Weapon is { } w)
            ApplyWeapon(item, w, versionItems);
        if (request.Consumable is { } c)
            ApplyConsumable(item, c);
    }

    // Cap nhat thong so vu khi gan voi item.
    // Đọc WeaponRequest. Vũ khí cận chiến không nhận đạn, băng đạn hoặc thời gian nạp. Vũ khí tầm xa cần băng đạn, thời gian nạp và Item loại Ammo cùng phiên bản.
    // Sau khi kiểm tra, ghi thông số vào entity Weapon của Item và gán AmmoItemId từ bảng vật phẩm đã nạp.
    private static void ApplyWeapon(Item item, WeaponRequest request, List<Item> versionItems)
    {
        var weaponClass = EnumParsing.Parse<WeaponClass>(request.Class, "Weapon.Class");
        Guid? ammoId = null;

        if (weaponClass == WeaponClass.Melee)
        {
            if (request.AmmoItemCode is not null || request.MagazineSize is not null || request.ReloadTimeSeconds is not null)
                throw new ValidationException("Weapon", "A melee weapon has no ammo, magazine or reload time.");
        }
        else
        {
            if (request.MagazineSize is null || request.ReloadTimeSeconds is null)
                throw new ValidationException("Weapon", "A ranged weapon needs MagazineSize and ReloadTimeSeconds.");
            var ammo = versionItems.FirstOrDefault(i => i.Code == request.AmmoItemCode);
            if (ammo is null || ammo.Type != ItemType.Ammo)
                throw new ValidationException("Weapon.AmmoItemCode", $"'{request.AmmoItemCode}' is not an item of type Ammo in this content version.");
            ammoId = ammo.Id;
        }

        var weapon = item.Weapon ??= new Weapon();
        weapon.Class = weaponClass;
        weapon.Damage = request.Damage;
        weapon.FireRate = request.FireRate;
        weapon.EffectiveRange = request.EffectiveRange;
        weapon.MagazineSize = request.MagazineSize;
        weapon.ReloadTimeSeconds = request.ReloadTimeSeconds;
        weapon.AmmoItemId = ammoId;
        weapon.MaxDurability = request.MaxDurability;
        weapon.DurabilityPerUse = request.DurabilityPerUse;
        weapon.NoiseRadius = request.NoiseRadius;
        weapon.IsSuppressed = request.IsSuppressed;
    }

    // Cap nhat tac dung vat pham tieu hao.
    // Tạo hoặc sửa entity Consumable từ request. Chuẩn hóa danh sách Cures và kiểm tra ExtraEffects là JSON object.
    private static void ApplyConsumable(Item item, ConsumableRequest request)
    {
        var consumable = item.Consumable ??= new Consumable();
        consumable.HealHp = request.HealHp;
        consumable.RestoreStamina = request.RestoreStamina;
        consumable.RestoreHunger = request.RestoreHunger;
        consumable.RestoreThirst = request.RestoreThirst;
        consumable.UseTimeSeconds = request.UseTimeSeconds;
        consumable.Cures = request.Cures?.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList() ?? [];
        consumable.ExtraEffects = ContentJson.Object(request.ExtraEffects, "Consumable.ExtraEffects");
        CheckExtraEffects(request.ExtraEffects);
    }

    // Kiem tra kieu cac khoa ExtraEffects ma game doc.
    // returns_item là mã vật phẩm, thirst_drain_multiplier là số dương, effect_seconds là số không âm.
    // Mã returns_item có tồn tại hay không được ContentBundleValidator kiểm tra khi validate, để thứ tự lưu các item không quan trọng.
    private static void CheckExtraEffects(JsonElement? effects)
    {
        if (effects is not { ValueKind: JsonValueKind.Object } value) return;
        if (value.TryGetProperty(ConsumableExtraEffects.ReturnsItem, out var returns) && returns.ValueKind != JsonValueKind.Null &&
            (returns.ValueKind != JsonValueKind.String || !Regex.IsMatch(returns.GetString()!, ContentCode.Pattern)))
            throw new ValidationException("Consumable.ExtraEffects.returns_item", "returns_item must be an item code.");
        if (value.TryGetProperty(ConsumableExtraEffects.ThirstDrainMultiplier, out var multiplier) && multiplier.ValueKind != JsonValueKind.Null &&
            (multiplier.ValueKind != JsonValueKind.Number || multiplier.GetDouble() is <= 0 or > 100))
            throw new ValidationException("Consumable.ExtraEffects.thirst_drain_multiplier", "thirst_drain_multiplier must be a number above 0 and at most 100.");
        if (value.TryGetProperty(ConsumableExtraEffects.EffectSeconds, out var seconds) && seconds.ValueKind != JsonValueKind.Null &&
            (seconds.ValueKind != JsonValueKind.Number || seconds.GetDouble() is < 0 or > 86_400))
            throw new ValidationException("Consumable.ExtraEffects.effect_seconds", "effect_seconds must be a number from 0 to 86400.");
    }

    // Tim ban ghi theo ID va pham vi yeu cau.
    // Gọi IContentRepository.FindAsync<Item> để tìm đúng id trong versionId. Không có bản ghi thì ném NotFoundException.
    private async Task<Item> FindAsync(Guid versionId, Guid id, CancellationToken ct) =>
        await content.FindAsync<Item>(versionId, id, ct) ?? throw new NotFoundException("Item", id);

    // Chuyen ban ghi sang du lieu tra ve.
    // Ánh xạ Item và các entity con sang DTO, parse Stats và ExtraEffects, chuyển AmmoItemId về code và giữ UpdatedAt.
    internal static ItemDto ToDto(Item i, Dictionary<Guid, string> itemCodes) => new(
        i.Id, i.Code, i.Name, i.Description, i.Type.ToString(), i.Rarity.ToString(), i.MaxStack, i.Weight, i.BaseValue,
        ContentJson.ToElement(i.Stats), i.IconKey,
        i.Weapon is null ? null : new WeaponDto(
            i.Weapon.Class.ToString(), i.Weapon.Damage, i.Weapon.FireRate, i.Weapon.EffectiveRange, i.Weapon.MagazineSize,
            i.Weapon.ReloadTimeSeconds, ContentReferences.CodeOf(itemCodes, i.Weapon.AmmoItemId), i.Weapon.MaxDurability,
            i.Weapon.DurabilityPerUse, i.Weapon.NoiseRadius, i.Weapon.IsSuppressed),
        i.Consumable is null ? null : new ConsumableDto(
            i.Consumable.HealHp, i.Consumable.RestoreStamina, i.Consumable.RestoreHunger, i.Consumable.RestoreThirst,
            i.Consumable.UseTimeSeconds, i.Consumable.Cures,
            ContentJson.ToElement(i.Consumable.ExtraEffects)),
        i.UpdatedAt);
}

internal static class DictionaryExtensions
{
    // Thêm hoặc thay giá trị theo key ngay trên dictionary, rồi trả lại dictionary để ánh xạ DTO cho Item vừa tạo.
    public static Dictionary<TKey, TValue> With<TKey, TValue>(this Dictionary<TKey, TValue> source, TKey key, TValue value) where TKey : notnull
    {
        source[key] = value;
        return source;
    }
}
