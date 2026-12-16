namespace ShadowVale.DAL.Entities;

// Effect of an Item of type Consumable: bandage, medkit, food...
public class Consumable : BaseEntity
{
    public Guid ItemId { get; set; }
    public Item Item { get; set; } = null!;

    public int HealHp { get; set; }
    public int RestoreStamina { get; set; }
    // Hunger and thirst bar points restored on use; negative takes points away (dry rations make you thirsty)
    public int RestoreHunger { get; set; }
    public int RestoreThirst { get; set; }
    public decimal UseTimeSeconds { get; set; }

    // Status effects removed, e.g. ["bleeding"]
    public List<string> Cures { get; set; } = [];

    // Temporary effects (jsonb), see ConsumableExtraEffects: returns_item, thirst_drain_multiplier, effect_seconds
    public string ExtraEffects { get; set; } = "{}";
}
