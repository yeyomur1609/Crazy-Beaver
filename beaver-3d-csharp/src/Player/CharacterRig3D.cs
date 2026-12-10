#nullable enable

using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Contrato explícito de cada rig visual de personaje (BeaverRig, OtterRig, SquirrelRig).
/// Evita búsquedas recursivas en tiempo de ejecución y expone sockets reales para proyectiles y aura.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class CharacterRig3D : Node3D
{
    [Export] public AnimationPlayer? AnimationPlayerNode { get; set; }
    [Export] public Marker3D? MuzzleSocket { get; set; }
    [Export] public MeshInstance3D? AuraMesh { get; set; }
    [Export] public Node3D? BodyPivot { get; set; }

    public override void _Ready()
    {
        AnimationPlayerNode ??= GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        MuzzleSocket ??= GetNodeOrNull<Marker3D>("MuzzleSocket");
        AuraMesh ??= GetNodeOrNull<MeshInstance3D>("SpiritAura");
        BodyPivot ??= GetNodeOrNull<Node3D>("BodyPivot") ?? this;
    }
}
