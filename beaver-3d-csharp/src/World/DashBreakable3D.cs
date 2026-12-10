#nullable enable

using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.World;

/// <summary>Tronco frágil destructible con Dash o poder capaz de romper al embestir.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class DashBreakable3D : StaticBody3D
{
    [Signal]
    public delegate void BrokenEventHandler(Node3D breaker, int coinsAwarded, int scoreAwarded);

    [ExportGroup("References")]
    [Export] public Area3D? DashArea { get; set; }
    [Export] public CollisionShape3D? BodyCollision { get; set; }
    [Export] public Node3D? VisualNode { get; set; }

    [ExportGroup("Reward & Feedback")]
    [Export(PropertyHint.Range, "0,20,1")] public int CoinReward { get; set; } = 3;
    [Export(PropertyHint.Range, "0,10000,50")] public int ScoreReward { get; set; } = 300;
    [Export(PropertyHint.Range, "0.05,1.0,0.05")] public float CollapseDuration { get; set; } = 0.18f;

    private bool _isBroken;

    public override void _Ready()
    {
        DashArea ??= GetNodeOrNull<Area3D>("DashArea");
        BodyCollision ??= GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");

        if (DashArea != null)
        {
            DashArea.BodyEntered += OnDashAreaBodyEntered;
        }
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(DashArea) && DashArea != null)
        {
            DashArea.BodyEntered -= OnDashAreaBodyEntered;
        }
    }

    private void OnDashAreaBodyEntered(Node3D body)
    {
        if (_isBroken || body is not PlayerController3D player || !player.CanBreakOnDash)
        {
            return;
        }

        _isBroken = true;
        DashArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        DashArea?.SetDeferred(Area3D.PropertyName.Monitorable, false);
        BodyCollision?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            if (CoinReward > 0)
            {
                level.CallDeferred(LevelController.MethodName.AddCoin, CoinReward);
            }

            if (ScoreReward > 0)
            {
                level.CallDeferred(LevelController.MethodName.AddScore, ScoreReward);
            }
        }

        EmitSignal(SignalName.Broken, player, CoinReward, ScoreReward);

        if (IsInstanceValid(VisualNode) && VisualNode != null && CollapseDuration > 0f)
        {
            Tween collapse = CreateTween();
            collapse.TweenProperty(VisualNode, "scale", Vector3.Zero, CollapseDuration)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.In);
            collapse.TweenCallback(new Callable(this, MethodName.QueueFree));
        }
        else
        {
            QueueFree();
        }
    }
}
