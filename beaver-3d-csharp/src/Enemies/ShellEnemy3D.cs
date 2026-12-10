#nullable enable

using System.Collections.Generic;
using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Enemies;

/// <summary>
/// Enemigo acorazado tipo Koopa: el pisotón lo aturde con pose aplastada,
/// al patearlo gira deslizando con rebote normal en paredes y puede congelarse con Escarcha.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class ShellEnemy3D : CharacterBody3D
{
    private const float WallBounceCooldownSeconds = 0.18f;
    private const float StunWarningSeconds = 0.65f;

    public enum ShellState
    {
        Patrolling = 0,
        Stunned = 1,
        Sliding = 2,
        Defeated = 3
    }

    [ExportGroup("Movement")]
    [Export(PropertyHint.Range, "0.5,15.0,0.25")] public float PatrolSpeed { get; set; } = 2.6f;
    [Export(PropertyHint.Range, "1.0,25.0,0.5")] public float PatrolDistance { get; set; } = 4.5f;
    [Export(PropertyHint.Range, "4.0,25.0,0.5")] public float SlideSpeed { get; set; } = 12.0f;
    [Export(PropertyHint.Range, "0.5,6.0,0.2")] public float StunDuration { get; set; } = 2.6f;
    [Export(PropertyHint.Range, "1.0,8.0,0.2")] public float SlideDuration { get; set; } = 3.5f;
    [Export(PropertyHint.Range, "5.0,60.0,1.0")] public float Gravity { get; set; } = 26.0f;

    [ExportGroup("Combat")]
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public AudioStreamPlayer3D? StompAudio { get; set; }
    [Export(PropertyHint.Range, "4.0,25.0,0.5")] public float StompBounceVelocity { get; set; } = 11.5f;
    [Export(PropertyHint.Range, "0.1,2.0,0.05")] public float StompHeightThreshold { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "-2.0,2.0,0.05")] public float StompMaxPlayerVelocityY { get; set; } = 0.25f;
    [Export(PropertyHint.Range, "0,5000,50")] public int DefeatScore { get; set; } = 300;
    [Export(PropertyHint.Range, "0.1,2.0,0.05")] public float PlayerHitCooldown { get; set; } = 0.6f;

    private readonly Dictionary<MeshInstance3D, Material?> _originalMaterials = new();
    private MeshInstance3D? _visorMesh;
    private ShellState _state = ShellState.Patrolling;
    private Vector3 _patrolStart;
    private Vector3 _patrolDirection = Vector3.Forward;
    private Vector3 _slideDirection = Vector3.Forward;
    private Vector3 _baseVisualScale = Vector3.One;
    private float _stateTimer;
    private float _freezeTimer;
    private float _playerKickGrace;
    private float _damageCooldownTimer;
    private float _wallBounceCooldown;
    private bool _isFrozenVisual;
    private bool _cleanupQueued;

    public override void _Ready()
    {
        StompArea ??= GetNodeOrNull<Area3D>("StompArea");
        DamageArea ??= GetNodeOrNull<Area3D>("DamageArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        StompAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("StompAudio");

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            _baseVisualScale = VisualNode.Scale;
            _visorMesh = VisualNode.GetNodeOrNull<MeshInstance3D>("Visor");
            CacheVisualMaterials(VisualNode);
        }

        _patrolStart = GlobalPosition;
        Vector3 forward = -GlobalTransform.Basis.Z;
        forward.Y = 0f;
        _patrolDirection = forward.LengthSquared() > 0.001f ? forward.Normalized() : Vector3.Forward;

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
            FinalizeCleanup();
            return;
        }

        float dt = (float)delta;
        _playerKickGrace = Mathf.Max(0f, _playerKickGrace - dt);
        _damageCooldownTimer = Mathf.Max(0f, _damageCooldownTimer - dt);
        _wallBounceCooldown = Mathf.Max(0f, _wallBounceCooldown - dt);

        if (_freezeTimer > 0f)
        {
            _freezeTimer = Mathf.Max(0f, _freezeTimer - dt);
            if (_freezeTimer <= 0f)
            {
                _isFrozenVisual = false;
                ApplyFreezeVisual(false);
            }

            Velocity = new Vector3(0f, IsOnFloor() ? 0f : Velocity.Y - Gravity * dt, 0f);
            MoveAndSlide();
            UpdateStateVisuals(dt);
            PollCombatOverlaps();
            return;
        }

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
                MoveOnPatrol(dt);
                break;

            case ShellState.Stunned:
                _stateTimer -= dt;
                Velocity = new Vector3(0f, Velocity.Y, 0f);
                if (_stateTimer <= 0f)
                {
                    _patrolStart = GlobalPosition;
                    EnterState(ShellState.Patrolling, 0f);
                }
                break;

            case ShellState.Sliding:
                _stateTimer -= dt;
                Velocity = new Vector3(_slideDirection.X * SlideSpeed, Velocity.Y, _slideDirection.Z * SlideSpeed);
                break;
        }

        MoveAndSlide();

        if (_state == ShellState.Patrolling && _wallBounceCooldown <= 0f && HitBlockingWorldWall(_patrolDirection))
        {
            _patrolDirection = -_patrolDirection;
            _wallBounceCooldown = WallBounceCooldownSeconds;
        }
        else if (_state == ShellState.Sliding)
        {
            ResolveShellCollisions();
            TryBounceSlideOnWall();

            if (_stateTimer <= 0f)
            {
                EnterState(ShellState.Stunned, StunDuration);
                Velocity = new Vector3(0f, Velocity.Y, 0f);
            }
        }

        UpdateStateVisuals(dt);
        PollCombatOverlaps();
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

        EnterState(ShellState.Stunned, StunDuration);
        Velocity = new Vector3(0f, Velocity.Y, 0f);
        return true;
    }

    public void FreezeTemporarily(float seconds)
    {
        if (_state == ShellState.Defeated || seconds <= 0f)
        {
            return;
        }

        _freezeTimer = Mathf.Max(_freezeTimer, seconds);
        if (!_isFrozenVisual)
        {
            _isFrozenVisual = true;
            ApplyFreezeVisual(true);
        }

        if (_state == ShellState.Sliding)
        {
            EnterState(ShellState.Stunned, StunDuration);
        }

        Velocity = Vector3.Zero;
    }

    private void EnterState(ShellState nextState, float timer)
    {
        _state = nextState;
        _stateTimer = timer;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Position = Vector3.Zero;
            if (nextState != ShellState.Sliding)
            {
                RotateVisualToward(_patrolDirection, 1f);
            }
        }
    }

    private void MoveOnPatrol(float dt)
    {
        Vector3 fromStart = GlobalPosition - _patrolStart;
        fromStart.Y = 0f;
        float halfDistance = Mathf.Max(0.5f, PatrolDistance * 0.5f);
        float projected = fromStart.Dot(_patrolDirection);

        if (projected >= halfDistance || (IsOnFloor() && !HasFloorAhead(_patrolDirection)))
        {
            _patrolDirection = -_patrolDirection;
        }

        Velocity = new Vector3(_patrolDirection.X * PatrolSpeed, Velocity.Y, _patrolDirection.Z * PatrolSpeed);
        RotateVisualToward(_patrolDirection, dt);
    }

    private void TryBounceSlideOnWall()
    {
        if (_wallBounceCooldown > 0f || !IsOnWall())
        {
            return;
        }

        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D? collision = GetSlideCollision(i);
            if (collision == null || (collision.GetCollider() is Node3D n && n.IsInGroup("player")))
            {
                continue;
            }

            Vector3 normal = collision.GetNormal();
            normal.Y = 0f;
            if (normal.LengthSquared() < 0.05f)
            {
                continue;
            }

            normal = normal.Normalized();
            if (normal.Dot(_slideDirection) < -0.25f)
            {
                Vector3 reflected = _slideDirection.Bounce(normal);
                reflected.Y = 0f;
                _slideDirection = reflected.LengthSquared() > 0.001f ? reflected.Normalized() : -_slideDirection;
                _wallBounceCooldown = WallBounceCooldownSeconds;
                return;
            }
        }
    }

    private bool HasFloorAhead(Vector3 dir)
    {
        PhysicsDirectSpaceState3D? space = GetWorld3D()?.DirectSpaceState;
        if (space == null)
        {
            return true;
        }

        Vector3 start = GlobalPosition + dir * 0.6f + Vector3.Up * 0.35f;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(start, start + Vector3.Down * 1.0f, 1u);
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        return space.IntersectRay(query).Count > 0;
    }

    private bool HitBlockingWorldWall(Vector3 dir)
    {
        if (!IsOnWall())
        {
            return false;
        }

        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D? collision = GetSlideCollision(i);
            if (collision == null || (collision.GetCollider() is Node3D n && n.IsInGroup("player")))
            {
                continue;
            }

            Vector3 normal = collision.GetNormal();
            if (Mathf.Abs(normal.Y) < 0.5f && normal.Dot(dir) < -0.35f)
            {
                return true;
            }
        }

        return false;
    }

    private void PollCombatOverlaps()
    {
        if (_state == ShellState.Defeated || IsLevelBlocked())
        {
            return;
        }

        if (IsInstanceValid(StompArea) && StompArea != null)
        {
            foreach (Node3D body in StompArea.GetOverlappingBodies())
            {
                if (body is PlayerController3D player && IsStompContact(player))
                {
                    ApplyPlayerStomp(player);
                    return;
                }
            }
        }

        if (IsInstanceValid(DamageArea) && DamageArea != null)
        {
            foreach (Node3D body in DamageArea.GetOverlappingBodies())
            {
                if (body is PlayerController3D player)
                {
                    ResolveDamageAreaPlayer(player);
                    if (_state == ShellState.Defeated)
                    {
                        return;
                    }
                }
            }
        }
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

        ApplyPlayerStomp(player);
    }

    private void ApplyPlayerStomp(PlayerController3D player)
    {
        if (_state == ShellState.Stunned)
        {
            KickShell(player);
        }
        else
        {
            EnterState(ShellState.Stunned, StunDuration);
            Velocity = new Vector3(0f, Velocity.Y, 0f);
        }

        player.ApplyBounce(StompBounceVelocity);
        if (IsInstanceValid(StompAudio) && StompAudio != null && StompAudio.Stream != null)
        {
            StompAudio.Play();
        }
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (_state == ShellState.Defeated || body is not PlayerController3D player || IsLevelBlocked())
        {
            return;
        }

        ResolveDamageAreaPlayer(player);
    }

    private void ResolveDamageAreaPlayer(PlayerController3D player)
    {
        if (IsStompContact(player))
        {
            ApplyPlayerStomp(player);
            return;
        }

        if (_freezeTimer > 0f)
        {
            if (player.CanBreakOnDash)
            {
                Defeat();
            }

            return;
        }

        if (_state == ShellState.Stunned)
        {
            KickShell(player);
            return;
        }

        if ((_state == ShellState.Sliding && _playerKickGrace > 0f)
            || _damageCooldownTimer > 0f
            || (player.PowerUpHandler != null && player.PowerUpHandler.IsInvulnerable))
        {
            return;
        }

        _damageCooldownTimer = PlayerHitCooldown;
        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
        }
    }

    private void KickShell(PlayerController3D player)
    {
        Vector3 kick = GlobalPosition - player.GlobalPosition;
        kick.Y = 0f;
        _slideDirection = kick.LengthSquared() > 0.001f
            ? kick.Normalized()
            : (player.FacingDirection.LengthSquared() > 0.001f ? player.FacingDirection.Normalized() : -GlobalTransform.Basis.Z);

        EnterState(ShellState.Sliding, SlideDuration);
        _playerKickGrace = 0.35f;
        _wallBounceCooldown = 0f;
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
        StompArea?.SetDeferred(Area3D.PropertyName.Monitorable, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitorable, false);

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.RegisterEnemyDefeat, DefeatScore);
        }

        if (IsInstanceValid(StompAudio) && StompAudio != null && StompAudio.Stream != null)
        {
            StompAudio.Play();
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            Tween t = CreateTween();
            t.TweenProperty(VisualNode, "scale", new Vector3(_baseVisualScale.X * 1.25f, _baseVisualScale.Y * 0.25f, _baseVisualScale.Z * 1.25f), 0.14);
            t.TweenCallback(new Callable(this, MethodName.FinalizeCleanup));
        }
        else
        {
            FinalizeCleanup();
        }
    }

    private void FinalizeCleanup()
    {
        if (!_cleanupQueued && IsInstanceValid(this))
        {
            _cleanupQueued = true;
            QueueFree();
        }
    }

    private void UpdateStateVisuals(float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        bool showVisor = _state == ShellState.Patrolling && _freezeTimer <= 0f;
        if (IsInstanceValid(_visorMesh) && _visorMesh != null && _visorMesh.Visible != showVisor)
        {
            _visorMesh.Visible = showVisor;
        }

        if (_freezeTimer > 0f)
        {
            VisualNode.Position = _freezeTimer <= StunWarningSeconds
                ? new Vector3(Mathf.Sin(_freezeTimer * 48f) * 0.06f, 0f, 0f)
                : Vector3.Zero;
            return;
        }

        switch (_state)
        {
            case ShellState.Patrolling:
                VisualNode.Scale = VisualNode.Scale.Lerp(_baseVisualScale, 1f - Mathf.Exp(-14f * dt));
                VisualNode.Position = Vector3.Zero;
                break;

            case ShellState.Stunned:
                VisualNode.Scale = VisualNode.Scale.Lerp(
                    new Vector3(_baseVisualScale.X * 1.08f, _baseVisualScale.Y * 0.56f, _baseVisualScale.Z * 1.08f),
                    1f - Mathf.Exp(-18f * dt));
                VisualNode.Position = _stateTimer <= StunWarningSeconds
                    ? new Vector3(Mathf.Sin(_stateTimer * 42f) * 0.07f, 0f, 0f)
                    : Vector3.Zero;
                break;

            case ShellState.Sliding:
                VisualNode.Scale = VisualNode.Scale.Lerp(
                    new Vector3(_baseVisualScale.X * 1.08f, _baseVisualScale.Y * 0.65f, _baseVisualScale.Z * 1.08f),
                    1f - Mathf.Exp(-18f * dt));
                VisualNode.RotateY(dt * 16.0f);
                VisualNode.Position = Vector3.Zero;
                break;
        }
    }

    private void CacheVisualMaterials(Node? node)
    {
        if (node is MeshInstance3D mesh && !_originalMaterials.ContainsKey(mesh))
        {
            _originalMaterials[mesh] = mesh.MaterialOverride;
        }

        if (node == null)
        {
            return;
        }

        foreach (Node child in node.GetChildren())
        {
            CacheVisualMaterials(child);
        }
    }

    private void ApplyFreezeVisual(bool frozen)
    {
        StandardMaterial3D? iceMat = frozen
            ? new StandardMaterial3D
            {
                AlbedoColor = new Color(0.45f, 0.86f, 1.0f, 1.0f),
                EmissionEnabled = true,
                Emission = new Color(0.18f, 0.52f, 0.85f, 1.0f),
                Roughness = 0.2f
            }
            : null;

        foreach (KeyValuePair<MeshInstance3D, Material?> entry in _originalMaterials)
        {
            if (IsInstanceValid(entry.Key))
            {
                entry.Key.MaterialOverride = frozen ? iceMat : entry.Value;
            }
        }
    }

    private bool IsStompContact(PlayerController3D player)
        => player.GlobalPosition.Y >= GlobalPosition.Y + StompHeightThreshold && player.Velocity.Y <= StompMaxPlayerVelocityY;

    private bool IsLevelBlocked()
        => GetTree().GetFirstNodeInGroup("level_controller") is LevelController level
           && (level.IsLevelComplete || level.IsPaused || level.IsGameOver);

    private void RotateVisualToward(Vector3 direction, float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null || direction.LengthSquared() < 0.001f)
        {
            return;
        }

        float yaw = Mathf.Atan2(-direction.X, -direction.Z) - GlobalRotation.Y;
        float w = dt >= 1f ? 1f : 1f - Mathf.Exp(-14f * dt);
        VisualNode.Rotation = new Vector3(VisualNode.Rotation.X, Mathf.LerpAngle(VisualNode.Rotation.Y, yaw, w), VisualNode.Rotation.Z);
    }
}
