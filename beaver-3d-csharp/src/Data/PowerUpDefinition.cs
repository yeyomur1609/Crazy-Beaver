#nullable enable

using Godot;

namespace Beaver3D.Data;

/// <summary>Definición de un Power-Up asociado a un mundo.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpDefinition : Resource
{
    [Export] public string PowerUpId { get; set; } = string.Empty;
    [Export] public PowerUpType PowerType { get; set; } = PowerUpType.None;
    [Export] public string DisplayName { get; set; } = "Power-Up";
    [Export] public string ShortLabel { get; set; } = "PODER";
    [Export] public string Description { get; set; } = string.Empty;
    [Export] public Color AccentColor { get; set; } = Colors.Gold;

    [ExportGroup("Kinematics")]
    [Export(PropertyHint.Range, "0.5,2.0,0.05")] public float SpeedMultiplier { get; set; } = 1.0f;
    [Export(PropertyHint.Range, "0.5,2.0,0.05")] public float JumpMultiplier { get; set; } = 1.0f;
    [Export(PropertyHint.Range, "0.4,1.5,0.05")] public float FallGravityMultiplier { get; set; } = 1.0f;
    [Export(PropertyHint.Range, "0.8,1.8,0.05")] public float ImpulseBounceMultiplier { get; set; } = 1.0f;

    [ExportGroup("Capabilities")]
    [Export] public bool CanBreakHardBlocks { get; set; }
    [Export] public bool CanBreakOnDash { get; set; }
    [Export] public bool HasRangedAttack { get; set; }
    [Export(PropertyHint.Range, "0,200,5")] public int EnergyMax { get; set; }
    [Export(PropertyHint.Range, "0.0,60.0,1.0")] public float EnergyRegenPerSecond { get; set; } = 14.0f;
    [Export(PropertyHint.Range, "0,100,5")] public int AttackCost { get; set; } = 20;
    [Export(PropertyHint.Range, "0.05,2.0,0.05")] public float AttackCooldown { get; set; } = 0.32f;
    [Export(PropertyHint.File, "*.tscn")] public string ProjectileScenePath { get; set; } = string.Empty;
}
