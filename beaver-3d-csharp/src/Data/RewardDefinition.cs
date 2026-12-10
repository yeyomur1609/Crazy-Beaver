#nullable enable

using Godot;

namespace Beaver3D.Data;

/// <summary>Definición de una recompensa desbloqueable (por hito/jefe o compra con monedas).</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class RewardDefinition : Resource
{
    [Export] public string RewardId { get; set; } = string.Empty;
    [Export] public string Title { get; set; } = "Recompensa";
    [Export] public string Description { get; set; } = string.Empty;
    [Export] public RewardCategory Category { get; set; } = RewardCategory.Trophy;
    [Export] public Color IconColor { get; set; } = Colors.Gold;

    [ExportGroup("Unlock Conditions")]
    [Export(PropertyHint.Range, "0,999,1")] public int RequiredStars { get; set; }
    [Export] public string RequiredBossLevelId { get; set; } = string.Empty;
    [Export(PropertyHint.Range, "0,9999,5")] public int CoinCost { get; set; }

    [ExportGroup("Grants")]
    [Export] public string GrantsCharacterId { get; set; } = string.Empty;
    [Export(PropertyHint.Range, "0,20,1")] public int GrantsExtraLives { get; set; }
}
