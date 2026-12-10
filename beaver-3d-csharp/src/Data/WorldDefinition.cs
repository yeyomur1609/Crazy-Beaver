#nullable enable

using Godot;

namespace Beaver3D.Data;

/// <summary>Definición de un mundo y los niveles que contiene.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class WorldDefinition : Resource
{
    [Export] public string WorldId { get; set; } = string.Empty;
    [Export] public int WorldIndex { get; set; } = 1;
    [Export] public string Title { get; set; } = "Mundo";
    [Export] public string Subtitle { get; set; } = string.Empty;
    [Export] public Color ThemeColor { get; set; } = new(0.28f, 0.72f, 0.32f);
    [Export] public PowerUpDefinition? WorldPowerUp { get; set; }
    [Export] public Godot.Collections.Array<LevelDefinition> Levels { get; set; } = new();
    [Export] public string UnlockRequirementWorldId { get; set; } = string.Empty;
    [Export] public string BossRewardId { get; set; } = string.Empty;
}
