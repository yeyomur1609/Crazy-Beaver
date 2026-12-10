#nullable enable

using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Enemies;

/// <summary>
/// Enemigo acorazado estilo Koopa Troopa.
/// Al recibir un pisotón queda aturdido en caparazón; patearlo lo lanza con dirección relativa,
/// rebota contra muros y derrota otros enemigos. Rebasea _patrolStart al recuperar patrulla.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class ShellEnemy3D : CharacterBody3D
{
    private enum ShellState
    {
        Patrolling,
        Stunned,
        Sliding,
        Defeated
    }

    [Export(PropertyHint.Range, "0.5,12.0,0.1")] public float PatrolSpeed { get; set; } = 1.8f;
    [Export(PropertyHint.Range, "0.5,30.0,0.5")] public float PatrolDistance { get; set; } = 4f;
    [Export(PropertyHint.Range, "3.0,25.0,0.5")] public float SlideSpeed { get; set; } = 12f;
    [Export(PropertyHint.Range, "0.2,5.0,0.1")] public float StunDuration { get; set; } = 2.4f;
    [Export(PropertyHint.Range, "0.2,8.0,0.1")] public float SlideDuration { get; set; } = 3.5f;
    [Export(PropertyHint.Range, "1.0,80.0,1.0")] public float Gravity { get; set; } = 28f;
    [Export(PropertyHint.Range, "0.1,2.0,0.05")] public float StompHeightThreshold { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "-2.0,2.0,0.05")] public float StompMaxPlayerVelocityY { get; set; } = 0.15f;
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float StompBounceVelocity { get; set; } = 10.5f;
    [Export(PropertyHint.Range, "0,10000,10")] public int DefeatScore { get; set; } = 250;
    [Export(PropertyHint.Range, "0.1,3.0,0.05")] public float PlayerHitCooldown { get; set; } = 0.6f;
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export] public Node3D? VisualNode { get; set; }

    private ShellState _state;
    private Vector3 _patrolStart;
    private Vector3 _patrolDirection = Vector3.Right;
    private Vector3 _slideDirection = Vector3.Right;
    private float _stateTimer;
    private float _playerKickGrace;
    private float _damageCooldownTimer;

    public override void _Ready()
    {
        StompArea ??= GetNodeOrNull<Area3D>("StompArea");
        DamageArea ??= GetNodeOrNull<Area3D>("DamageArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        _patrolStart = GlobalPosition;

        Vector3 forward = -GlobalTransform.Basis.Z;
        forward.Y = 0f;
        _patrolDirection = forward.LengthSquared() > 0.001f ? forward.Normalized() : Vector3.Right;

        if (StompArea != null)
        {
            StompArea.BodyEntered += OnStompAreaBodyEntered;
        }

        if (DamageArea != null)
        {
            DamageArea.BodyEntered += OnDamageAreaBodyEntered;
        }
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(StompArea) && StompArea != null)
        {
            StompArea.BodyEntered -= OnStompAreaBodyEntered;
        }

        if (IsInstanceValid(DamageArea) && DamageArea != null)
        {
            DamageArea.BodyEntered -= OnDamageAreaBodyEntered;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_state == ShellState.Defeated)
        {
            return;
        }

        if (GlobalPosition.Y < -35f)
        {
            QueueFree();
            return;
        }

        float dt = (float)delta;
        _playerKickGrace = Mathf.Max(0f, _playerKickGrace - dt);
        _damageCooldownTimer = Mathf.Max(0f, _damageCooldownTimer - dt);

        if (!IsOnFloor())
        {
            Velocity = new Vector3(Velocity.X, Velocity.Y - Gravity * dt, Velocity.Z);
        }
        else if (Velocity.Y < 0f)
        {
            Velocity = new Vector3(Velocity.X, 0f, Velocity.Z);
        }

        switch (_state)
        {
            case ShellState.Patrolling:
                MoveOnPatrol();
                break;

            case ShellState.Stunned:
                _stateTimer -= dt;
                Velocity = new Vector3(0f, Velocity.Y, 0f);
                if (_stateTimer <= 0f)
                {
                    _patrolStart = GlobalPosition;
                    _state = ShellState.Patrolling;
                }
                break;

            case ShellState.Sliding:
                _stateTimer -= dt;
                Velocity = new Vector3(_slideDirection.X * SlideSpeed, Velocity.Y, _slideDirection.Z * SlideSpeed);
                break;
        }

        MoveAndSlide();

        if (_state == ShellState.Sliding)
        {
            ResolveShellCollisions();
            if (IsOnWall())
            {
                _slideDirection = -_slideDirection;
                RotateVisualToward(_slideDirection);
            }

            if (_stateTimer <= 0f)
            {
                _state = ShellState.Stunned;
                _stateTimer = StunDuration;
                Velocity = new Vector3(0f, Velocity.Y, 0f);
            }
        }
    }

    public bool StrikeByPowerAttack(Node3D source)
    {
        if (_state == ShellState.Defeated || IsLevelBlocked())
        {
            return false;
        }

        if (_state == ShellState.Stunned)
        {
            Defeat();
            return true;
        }

        _state = ShellState.Stunned;
        _stateTimer = StunDuration;
        Velocity = new Vector3(0f, Velocity.Y, 0f);
        return true;
    }

    private void MoveOnPatrol()
    {
        Vector3 fromStart = GlobalPosition - _patrolStart;
        fromStart.Y = 0f;
        float halfDistance = Mathf.Max(0.5f, PatrolDistance * 0.5f);
        float projected = fromStart.Dot(_patrolDirection);

        if (projected >= halfDistance)
        {
            _patrolDirection = -_patrolDirection;
        }

        Velocity = new Vector3(_patrolDirection.X * PatrolSpeed, Velocity.Y, _patrolDirection.Z * PatrolSpeed);
        RotateVisualToward(_patrolDirection);
    }

    private void OnStompAreaBodyEntered(Node3D body)
    {
        if (_state == ShellState.Defeated || body is not PlayerController3D player || IsLevelBlocked())
        {
            return;
        }

        if (!IsStompContact(player))
        {
            return;
        }

        _state = ShellState.Stunned;
        _stateTimer = StunDuration;
        Velocity = new Vector3(0f, Velocity.Y, 0f);
        player.ApplyBounce(StompBounceVelocity);
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (_state == ShellState.Defeated || body is not PlayerController3D player || IsLevelBlocked())
        {
            return;
        }

        if (IsStompContact(player))
        {
            OnStompAreaBodyEntered(body);
            return;
        }

        if (_state == ShellState.Stunned)
        {
            Vector3 kick = GlobalPosition - player.GlobalPosition;
            kick.Y = 0f;
            _slideDirection = kick.LengthSquared() > 0.001f
                ? kick.Normalized()
                : (player.FacingDirection.LengthSquared() > 0.001f ? player.FacingDirection.Normalized() : -GlobalTransform.Basis.Z);

            _state = ShellState.Sliding;
            _stateTimer = SlideDuration;
            _playerKickGrace = 0.35f;
            RotateVisualToward(_slideDirection);
            return;
        }

        if ((_state == ShellState.Sliding && _playerKickGrace > 0f) || _damageCooldownTimer > 0f)
        {
            return;
        }

        _damageCooldownTimer = PlayerHitCooldown;
        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
        }
    }

    private void ResolveShellCollisions()
    {
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D? collision = GetSlideCollision(i);
            if (collision?.GetCollider() is EnemyPatrol3D enemy)
            {
                enemy.DefeatByPowerAttack(this);
            }
            else if (collision?.GetCollider() is ShellEnemy3D otherShell && otherShell != this)
            {
                otherShell.Defeat();
            }
        }
    }

    private void Defeat()
    {
        if (_state == ShellState.Defeated)
        {
            return;
        }

        _state = ShellState.Defeated;
        SetPhysicsProcess(false);
        SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject3D.PropertyName.CollisionMask, 0u);
        StompArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.RegisterEnemyDefeat, DefeatScore);
        }

        QueueFree();
    }

    private bool IsStompContact(PlayerController3D player)
        => player.GlobalPosition.Y >= GlobalPosition.Y + StompHeightThreshold && player.Velocity.Y <= StompMaxPlayerVelocityY;

    private bool IsLevelBlocked()
        => GetTree().GetFirstNodeInGroup("level_controller") is LevelController level
           && (level.IsLevelComplete || level.IsPaused || level.IsGameOver);

    private void RotateVisualToward(Vector3 direction)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null || direction.LengthSquared() < 0.001f)
        {
            return;
        }

        float yaw = Mathf.Atan2(-direction.X, -direction.Z);
        VisualNode.Rotation = new Vector3(VisualNode.Rotation.X, yaw - GlobalRotation.Y, VisualNode.Rotation.Z);
    }
}
