#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.World;

/// <summary>Moneda coleccionable 3D (Area3D) con animación visual segura.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class Coin3D : Area3D
{
    [Signal]
    public delegate void CollectedEventHandler(Node3D collector, int coinValue, int scoreValue);

    [ExportGroup("Reward")]
    [Export(PropertyHint.Range, "1,99,1")] public int CoinValue { get; set; } = 1;
    [Export(PropertyHint.Range, "0,10000,10")] public int ScoreValue { get; set; } = 100;

    [ExportGroup("Visuals & Audio")]
    [Export] public Node3D? VisualNode { get; set; }
    [Export(PropertyHint.Range, "-720.0,720.0,5.0")] public float RotationSpeedDegrees { get; set; } = 120f;
    [Export(PropertyHint.Range, "0.0,1.0,0.01")] public float BobAmplitude { get; set; } = 0.12f;
    [Export(PropertyHint.Range, "0.0,10.0,0.1")] public float BobSpeed { get; set; } = 2.5f;
    [Export] public AudioStreamPlayer3D? PickupAudio { get; set; }

    private bool _isCollected;
    private float _elapsedTime;
    private float _rotationAngle;
    private Vector3 _initialVisualLocalPos;

    public override void _Ready()
    {
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        PickupAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("PickupAudio");

        if (VisualNode != null)
        {
            _initialVisualLocalPos = VisualNode.Position;
            _rotationAngle = VisualNode.Rotation.Y;
        }

        BodyEntered += OnBodyEntered;
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
    }

    public override void _Process(double delta)
    {
        if (_isCollected || !IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float dt = (float)delta;
        _rotationAngle = Mathf.Wrap(_rotationAngle + Mathf.DegToRad(RotationSpeedDegrees) * dt, -Mathf.Pi, Mathf.Pi);
        VisualNode.Rotation = new Vector3(VisualNode.Rotation.X, _rotationAngle, VisualNode.Rotation.Z);

        if (BobAmplitude > 0f && BobSpeed > 0f)
        {
            _elapsedTime += dt;
            float bobOffset = Mathf.Sin(_elapsedTime * BobSpeed) * BobAmplitude;
            VisualNode.Position = _initialVisualLocalPos + new Vector3(0f, bobOffset, 0f);
        }
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_isCollected || !body.IsInGroup("player"))
        {
            return;
        }

        LevelController? level = GetTree().GetFirstNodeInGroup("level_controller") as LevelController;
        if (level != null && (level.IsLevelComplete || level.IsPaused || level.IsGameOver))
        {
            return;
        }

        _isCollected = true;
        SetProcess(false);
        SetDeferred(Area3D.PropertyName.Monitoring, false);
        SetDeferred(Area3D.PropertyName.Monitorable, false);

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Visible = false;
        }

        if (level != null)
        {
            level.CallDeferred(LevelController.MethodName.AddCoin, CoinValue);
            if (ScoreValue > 0)
            {
                level.CallDeferred(LevelController.MethodName.AddScore, ScoreValue);
            }
        }

        EmitSignal(SignalName.Collected, body, CoinValue, ScoreValue);

        if (IsInstanceValid(PickupAudio) && PickupAudio != null && PickupAudio.Stream != null)
        {
            PickupAudio.Connect(AudioStreamPlayer3D.SignalName.Finished, new Callable(this, MethodName.QueueFree), (uint)ConnectFlags.OneShot);
            PickupAudio.Play();
        }
        else
        {
            QueueFree();
        }
    }
}
