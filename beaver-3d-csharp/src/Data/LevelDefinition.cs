#nullable enable

using Godot;

namespace Beaver3D.Data;

/// <summary>Definición configurable de un nivel o arena de jefe dentro de un mundo.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class LevelDefinition : Resource
{
    [Export] public string LevelId { get; set; } = string.Empty;
    [Export] public int WorldIndex { get; set; } = 1;
    [Export] public int LevelIndex { get; set; } = 1;
    [Export] public string Title { get; set; } = "Nivel";
    [Export] public string Subtitle { get; set; } = string.Empty;
    [Export(PropertyHint.File, "*.tscn")] public string ScenePath { get; set; } = string.Empty;
    [Export] public bool IsBossStage { get; set; }
    [Export(PropertyHint.Range, "-500.0,0.0,0.5")] public float FallRespawnY { get; set; } = -12.0f;
    [Export(PropertyHint.Range, "0,999,10")] public int TimeLimitSeconds { get; set; } = 300;
    [Export(PropertyHint.Range, "1,5,1")] public int StarMedalCount { get; set; } = 3;
    [Export] public string UnlockRequirementLevelId { get; set; } = string.Empty;
    [Export] public string NextLevelId { get; set; } = string.Empty;
    [Export] public string HintText { get; set; } = "Salta sobre enemigos y busca las 3 Estrellas Castor.";

    public string ShortCode => IsBossStage ? $"M{WorldIndex}-JEFE" : $"M{WorldIndex}-{LevelIndex}";
}
