#nullable enable

using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.PowerUps;

/// <summary>
/// Objeto coleccionable de Power-Up por mundo. Solo se consume si PowerUpHandler acepta la recogida.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpPickup3D : Area3D
{
    [Export] public PowerUpDefinition? PowerUp { get; set; }
    [Export(PropertyHint.Range, "0.05,2.0,0.05")] public float FloatHeight { get; set; } = 0.22f;
    [Export(PropertyHint.Range, "0.1,10.0,0.1")] public float FloatSpeed { get; set; } = 2.4f;

    private Node3D? _visual;
    private Vector3 _baseVisualPosition;
    private float _phase;
    private bool _collected;

    public override void _Ready()
    {
        _visual = GetNodeOrNull<Node3D>("Visual");
        if (_visual != null)
        {
            _baseVisualPosition = _visual.Position;
        }

        _phase = (float)GD.RandRange(0.0, Mathf.Tau);
        BodyEntered += OnBodyEntered;
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_visual) || _visual == null || _collected)
        {
            return;
        }

        _phase += (float)delta * FloatSpeed;
        _visual.Position = new Vector3(
            _baseVisualPosition.X,
            _baseVisualPosition.Y + Mathf.Sin(_phase) * FloatHeight,
            _baseVisualPosition.Z);
        _visual.RotateY((float)delta * 1.4f);
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_collected || body is not PlayerController3D player || PowerUp == null)
        {
            return;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level
            && (level.IsLevelComplete || level.IsPaused || level.IsGameOver))
        {
            return;
        }

        if (player.PowerUpHandler == null || !player.PowerUpHandler.CollectPowerUp(PowerUp))
        {
            return;
        }

        _collected = true;
        SetDeferred(Area3D.PropertyName.Monitoring, false);
        QueueFree();
    }
}
