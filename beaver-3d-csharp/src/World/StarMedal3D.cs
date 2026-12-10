#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.World;

/// <summary>
/// Estrella / Medalla Castor coleccionable (3 por nivel estilo Super Mario Bros).
/// Se consolida en el guardado únicamente al completar el nivel y hace un pop visual al recogerse.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class StarMedal3D : Area3D
{
    [Signal]
    public delegate void MedalCollectedEventHandler(int medalIndex);

    [Export(PropertyHint.Range, "0,4,1")] public int MedalIndex { get; set; }
    [Export] public Node3D? VisualNode { get; set; }
    [Export(PropertyHint.Range, "10.0,360.0,5.0")] public float RotationSpeedDegrees { get; set; } = 90f;

    private bool _collected;
    private float _bobTime;
    private Vector3 _baseVisualPos;

    public override void _Ready()
    {
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        if (VisualNode != null)
        {
            _baseVisualPos = VisualNode.Position;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level
            && level.ActiveLevel != null
            && GameApp.Instance != null)
        {
            bool[] saved = GameApp.Instance.Session.GetLevelMedals(level.ActiveLevel.LevelId);
            if (MedalIndex >= 0 && MedalIndex < saved.Length && saved[MedalIndex])
            {
                ApplyAlreadyCollectedTint(VisualNode);
            }
        }

        BodyEntered += OnBodyEntered;
    }

    public override void _Process(double delta)
    {
        if (_collected || !IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float dt = (float)delta;
        _bobTime += dt * 2.4f;
        VisualNode.RotateY(Mathf.DegToRad(RotationSpeedDegrees) * dt);
        VisualNode.Position = _baseVisualPos + new Vector3(0f, Mathf.Sin(_bobTime) * 0.16f, 0f);
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_collected || !body.IsInGroup("player"))
        {
            return;
        }

        LevelController? level = GetTree().GetFirstNodeInGroup("level_controller") as LevelController;
        if (level != null && (level.IsLevelComplete || level.IsPaused || level.IsGameOver))
        {
            return;
        }

        _collected = true;
        SetDeferred(Area3D.PropertyName.Monitoring, false);
        level?.CallDeferred(LevelController.MethodName.CollectStarMedal, MedalIndex);
        EmitSignal(SignalName.MedalCollected, MedalIndex);

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            Tween pop = CreateTween();
            pop.TweenProperty(VisualNode, "position", _baseVisualPos + new Vector3(0f, 0.85f, 0f), 0.18f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            pop.Parallel().TweenProperty(VisualNode, "scale", Vector3.Zero, 0.22f);
            pop.TweenCallback(Callable.From(QueueFree));
        }
        else
        {
            QueueFree();
        }
    }

    private static void ApplyAlreadyCollectedTint(Node? node)
    {
        if (node is MeshInstance3D mesh && mesh.MaterialOverride is StandardMaterial3D mat)
        {
            StandardMaterial3D ghost = (StandardMaterial3D)mat.Duplicate();
            ghost.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            ghost.AlbedoColor = new Color(0.75f, 0.85f, 1.0f, 0.45f);
            mesh.MaterialOverride = ghost;
        }

        if (node == null)
        {
            return;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyAlreadyCollectedTint(child);
        }
    }
}
