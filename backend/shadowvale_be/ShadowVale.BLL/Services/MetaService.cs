using ShadowVale.BLL.DTOs.Meta;
using ShadowVale.BLL.Interfaces;
using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Services;

// Triển khai IMetaService. Nguồn dữ liệu là các kiểu enum đã khai báo trong Entities, được đọc trong bộ nhớ.
public class MetaService : IMetaService
{
    // Gom tên enum về solver, phiên chơi và nội dung thành EnumsDto. SessionSource được trả ở dạng chữ thường.
    public EnumsDto GetEnums() => new(
        Enum.GetNames<SolverAlgorithm>(),
        Enum.GetNames<SolverFamily>(),
        Enum.GetNames<SessionOutcome>(),
        Enum.GetNames<EncounterOutcome>(),
        Enum.GetNames<SessionSource>().Select(s => s.ToLowerInvariant()).ToArray(),
        Enum.GetNames<ItemType>(),
        Enum.GetNames<ItemRarity>(),
        Enum.GetNames<WeaponClass>(),
        Enum.GetNames<SkillType>(),
        Enum.GetNames<ContentStatus>());
}
