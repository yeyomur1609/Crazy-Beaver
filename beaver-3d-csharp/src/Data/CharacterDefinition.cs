#nullable enable

using Godot;

namespace Beaver3D.Data;

/// <summary>Definición de personaje jugable con dimensiones físicas y estadísticas propias.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class CharacterDefinition : Resource
{
    [Export] public string CharacterId { get; set; } = "beaver";
    [Export] public string DisplayName { get; set; } = "Castor";
    [Export] public string Description { get; set; } = string.Empty;
    [Export] public string BonusLabel { get; set; } = "Equilibrado";
    [Export] public Color AccentColor { get; set; } = new(0.75f, 0.45f, 0.22f);
    [Export] public PackedScene? VisualRigScene { get; set; }
    [Export] public string UnlockRewardId { get; set; } = string.Empty;

    [ExportGroup("Collider & Camera")]
    [Export(PropertyHint.Range, "0.2,1.0,0.05")] public float ColliderRadius { get; set; } = 0.4f;
    [Export(PropertyHint.Range, "0.6,2.5,0.05")] public float ColliderHeight { get; set; } = 1.2f;
    [Export] public Vector3 CameraTargetOffset { get; set; } = new(0f, 1.35f, 0f);

    [ExportGroup("Kinematics")]
    [Export(PropertyHint.Range, "3.0,20.0,0.2")] public float MoveSpeed { get; set; } = 7.5f;
    [Export(PropertyHint.Range, "5.0,25.0,0.2")] public float JumpVelocity { get; set; } = 11.5f;
    [Export(PropertyHint.Range, "8.0,35.0,0.5")] public float DashSpeed { get; set; } = 16.0f;
    [Export(PropertyHint.Range, "0.5,2.5,0.05")] public float FallGravityMultiplier { get; set; } = 1.35f;
    [Export(PropertyHint.Range, "5.0,60.0,1.0")] public float AirAcceleration { get; set; } = 22.0f;
}
