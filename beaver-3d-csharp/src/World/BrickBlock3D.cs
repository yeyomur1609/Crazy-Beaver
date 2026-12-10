#nullable enable

using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.World;

/// <summary>
/// Bloque de ladrillo destructible cuando el jugador tiene un power-up capaz de romper bloques duros.
/// En estado normal amortigua el golpe hacia abajo sin impulsar al jugador hacia arriba.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class BrickBlock3D : StaticBody3D
{
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public CollisionShape3D? CollisionShape { get; set; }
    [Export(PropertyHint.Range, "0,10000,10")] public int BreakScore { get; set; } = 150;
    [Export(PropertyHint.Range, "0.05,0.5,0.01")] public float RepeatHitDelay { get; set; } = 0.18f;

    private bool _broken;
    private float _hitLock;

    public override void _Ready()
    {
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        CollisionShape ??= GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
    }

    public override void _Process(double delta)
    {
        _hitLock = Mathf.Max(0f, _hitLock - (float)delta);
    }

    public void TryHitFromBelow(Node3D player)
    {
        if (_broken || _hitLock > 0f || player is not PlayerController3D controller)
        {
            return;
        }

        _hitLock = RepeatHitDelay;
        if (controller.CanBreakBlocks)
        {
            BreakBlock();
            return;
        }

        controller.CancelUpwardVelocityOnCeilingBump();
        AnimateBump();
    }

    public bool StrikeFromPowerProjectile()
    {
        if (_broken)
        {
            return false;
        }

        PlayerController3D? player = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
        if (player != null && !player.CanBreakBlocks)
        {
            AnimateBump();
            return false;
        }

        BreakBlock();
        return true;
    }

    private void BreakBlock()
    {
        if (_broken)
        {
            return;
        }

        _broken = true;
        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.AddScore, BreakScore);
        }

        SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject3D.PropertyName.CollisionMask, 0u);
        if (IsInstanceValid(CollisionShape) && CollisionShape != null)
        {
            CollisionShape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            Tween tween = CreateTween();
            tween.TweenProperty(VisualNode, "scale", Vector3.Zero, 0.18f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.In);
            tween.TweenCallback(new Callable(this, MethodName.QueueFree));
        }
        else
        {
            QueueFree();
        }
    }

    private void AnimateBump()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        Tween tween = CreateTween();
        tween.TweenProperty(VisualNode, "position:y", 0.18f, 0.07f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(VisualNode, "position:y", 0f, 0.10f).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
    }
}
