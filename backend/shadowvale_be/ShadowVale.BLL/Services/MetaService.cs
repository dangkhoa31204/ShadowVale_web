using ShadowVale.BLL.DTOs.Meta;
using ShadowVale.BLL.Interfaces;
using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Services;

// Allowed values for dropdowns and filters, read from the enums so the frontend never hard-codes them
public class MetaService : IMetaService
{
    // Tra cac nhom gia tri de web tao lua chon.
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
