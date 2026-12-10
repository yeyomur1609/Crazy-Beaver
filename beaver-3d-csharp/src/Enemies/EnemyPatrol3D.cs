#nullable enable

using System.Collections.Generic;
using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Enemies;

/// <summary>
/// Enemigo patrullero 3D con detección de paredes y bordes, aplastamiento con polling justo,
/// y estado congelado utilizable como bloque/escalón sólido sin corromper materiales originales.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class EnemyPatrol3D : CharacterBody3D
{
    private const float WallTurnCooldownSeconds = 0.25f;
    private const float FreezeThawWarningSeconds = 0.6f;

    [Signal]
    public delegate void DefeatedEventHandler(Node3D? stomper, int scoreAwarded);

    [Signal]
    public delegate void PlayerDamagedEventHandler(Node3D? player);

    [ExportGroup("Patrol")]
    [Export] public Node3D? PatrolPointA { get; set; }
    [Export] public Node3D? PatrolPointB { get; set; }
    [Export(PropertyHint.Range, "0.5,40.0,0.5")] public float PatrolDistance { get; set; } = 4.0f;
    [Export] public bool CenterPatrolOnSpawn { get; set; } = true;
    [Export(PropertyHint.Range, "0.5,20.0,0.25")] public float MoveSpeed { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "0.0,3.0,0.05")] public float TurnPauseSeconds { get; set; } = 0.16f;
    [Export(PropertyHint.Range, "1.0,30.0,0.5")] public float TurnSmoothSpeed { get; set; } = 10.0f;
    [Export] public bool TurnOnWall { get; set; } = true;

    [ExportGroup("Combat")]
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float StompBounceVelocity { get; set; } = 11.0f;
    [Export(PropertyHint.Range, "-0.5,3.0,0.05")] public float StompHeightThreshold { get; set; } = 0.6f;
    [Export(PropertyHint.Range, "-5.0,5.0,0.1")] public float StompMaxPlayerVelocityY { get; set; } = 0.2f;
    [Export(PropertyHint.Range, "0,10000,50")] public int DefeatScore { get; set; } = 200;
    [Export(PropertyHint.Range, "0.1,3.0,0.05")] public float PlayerHitCooldown { get; set; } = 0.6f;

    [ExportGroup("Feedback")]
    [Export(PropertyHint.Range, "0.0,1.0,0.02")] public float SquashDuration { get; set; } = 0.16f;
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public AudioStreamPlayer3D? StompAudio { get; set; }

    private readonly Dictionary<MeshInstance3D, Material?> _originalMaterials = new();
    private Vector3 _pointAWorld;
    private Vector3 _pointBWorld;
    private bool _movingToB = true;
    private float _turnPauseTimer;
    private float _damageCooldownTimer;
    private float _wallTurnCooldownTimer;
    private float _freezeTimer;
    private bool _isFrozenVisual;
    private uint _initialLayer = 4u;
    private float _gravity = 24.5f;
    private bool _isDefeated;
    private bool _cleanupQueued;

    public override void _Ready()
    {
        float projectGravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
        _gravity = projectGravity > 0.1f ? projectGravity : 24.5f;
        _initialLayer = CollisionLayer;

        StompArea ??= GetNodeOrNull<Area3D>("StompArea");
        DamageArea ??= GetNodeOrNull<Area3D>("DamageArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        StompAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("StompAudio");

        CacheVisualMaterials(VisualNode);

        if (StompArea != null)
        {
            StompArea.BodyEntered += OnStompAreaBodyEntered;
        }

        if (DamageArea != null)
        {
            DamageArea.BodyEntered += OnDamageAreaBodyEntered;
        }

        ResetPatrolBounds();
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

    public bool DefeatByPowerAttack(Node3D? source)
    {
        if (_isDefeated || IsLevelBlocked())
        {
            return false;
        }

        Defeat(source, applyBounce: false);
        return true;
    }

    public void FreezeTemporarily(float seconds)
    {
        if (_isDefeated || seconds <= 0f)
        {
            return;
        }

        _freezeTimer = Mathf.Max(_freezeTimer, seconds);
        if (!_isFrozenVisual)
        {
            _isFrozenVisual = true;
            CollisionLayer = 1u; // Acts as solid stepping terrain for players
            ApplyFreezeVisual(true);
        }
    }

    public void ResetPatrolBounds()
    {
        if (IsInstanceValid(PatrolPointA) && PatrolPointA != null && IsInstanceValid(PatrolPointB) && PatrolPointB != null)
        {
            _pointAWorld = PatrolPointA.GlobalPosition;
            _pointBWorld = PatrolPointB.GlobalPosition;
            return;
        }

        Vector3 forward = -GlobalTransform.Basis.Z;
        forward.Y = 0f;
        forward = forward.LengthSquared() > 0.0001f ? forward.Normalized() : Vector3.Right;

        if (CenterPatrolOnSpawn)
        {
            float halfSpan = PatrolDistance * 0.5f;
            _pointAWorld = GlobalPosition - forward * halfSpan;
            _pointBWorld = GlobalPosition + forward * halfSpan;
        }
        else
        {
            _pointAWorld = GlobalPosition;
            _pointBWorld = GlobalPosition + forward * PatrolDistance;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_isDefeated)
        {
            return;
        }

        if (GlobalPosition.Y < -35f)
        {
            FinalizeCleanup();
            return;
        }

        float dt = (float)delta;
        _damageCooldownTimer = Mathf.Max(0f, _damageCooldownTimer - dt);
        _wallTurnCooldownTimer = Mathf.Max(0f, _wallTurnCooldownTimer - dt);

        if (_freezeTimer > 0f)
        {
            _freezeTimer = Mathf.Max(0f, _freezeTimer - dt);
            UpdateThawPulse();
            if (_freezeTimer <= 0f)
            {
                _isFrozenVisual = false;
                CollisionLayer = _initialLayer;
                ApplyFreezeVisual(false);
                if (IsInstanceValid(VisualNode) && VisualNode != null)
                {
                    VisualNode.Position = Vector3.Zero;
                }
            }

            Velocity = new Vector3(0f, IsOnFloor() ? 0f : Velocity.Y - _gravity * dt, 0f);
            MoveAndSlide();
            PollCombatOverlaps();
            return;
        }

        Vector3 velocity = Velocity;
        if (!IsOnFloor())
        {
            velocity.Y -= _gravity * dt;
        }
        else if (velocity.Y < 0f)
        {
            velocity.Y = 0f;
        }

        Vector3 moveDir = Vector3.Zero;
        Vector3 patrolSpan = _pointBWorld - _pointAWorld;
        patrolSpan.Y = 0f;

        if (_turnPauseTimer > 0f || patrolSpan.LengthSquared() < 0.01f)
        {
            _turnPauseTimer = Mathf.Max(0f, _turnPauseTimer - dt);
            velocity.X = 0f;
            velocity.Z = 0f;
        }
        else
        {
            Vector3 targetPoint = _movingToB ? _pointBWorld : _pointAWorld;
            Vector3 horizontalToTarget = targetPoint - GlobalPosition;
            horizontalToTarget.Y = 0f;

            float reachThreshold = Mathf.Max(0.15f, MoveSpeed * dt * 1.25f);
            if (horizontalToTarget.LengthSquared() <= reachThreshold * reachThreshold)
            {
                ReversePatrolDirection();
                velocity.X = 0f;
                velocity.Z = 0f;
            }
            else
            {
                moveDir = horizontalToTarget.Normalized();
                if (_wallTurnCooldownTimer <= 0f && IsOnFloor() && !HasFloorAhead(moveDir))
                {
                    ReversePatrolDirection();
                    _wallTurnCooldownTimer = WallTurnCooldownSeconds;
                    velocity.X = 0f;
                    velocity.Z = 0f;
                }
                else
                {
                    velocity.X = moveDir.X * MoveSpeed;
                    velocity.Z = moveDir.Z * MoveSpeed;
                    RotateTowardWorldDirection(moveDir, dt);
                }
            }
        }

        Velocity = velocity;
        MoveAndSlide();

        if (!_isDefeated && TurnOnWall && _turnPauseTimer <= 0f && _wallTurnCooldownTimer <= 0f
            && moveDir.LengthSquared() > 0.01f && HitBlockingWorldWall(moveDir))
        {
            ReversePatrolDirection();
            _wallTurnCooldownTimer = WallTurnCooldownSeconds;
        }

        PollCombatOverlaps();
    }

    private void PollCombatOverlaps()
    {
        if (_isDefeated || IsLevelBlocked())
        {
            return;
        }

        if (IsInstanceValid(StompArea) && StompArea != null)
        {
            foreach (Node3D body in StompArea.GetOverlappingBodies())
            {
                if (body is PlayerController3D && IsStompContact(body))
                {
                    if (_freezeTimer > 0f)
                    {
                        if (body is PlayerController3D frozenRider)
                        {
                            frozenRider.ApplyBounce(StompBounceVelocity);
                            return;
                        }
                    }

                    Defeat(body, applyBounce: true);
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
                    if (_isDefeated)
                    {
                        return;
                    }
                }
            }
        }
    }

    private bool HasFloorAhead(Vector3 moveDir)
    {
        PhysicsDirectSpaceState3D? space = GetWorld3D()?.DirectSpaceState;
        if (space == null)
        {
            return true;
        }

        Vector3 start = GlobalPosition + moveDir * 0.6f + Vector3.Up * 0.35f;
        Vector3 end = start + Vector3.Down * 1.0f;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(start, end, 1u);
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        return space.IntersectRay(query).Count > 0;
    }

    private void ReversePatrolDirection()
    {
        _movingToB = !_movingToB;
        _turnPauseTimer = TurnPauseSeconds;
    }

    private void RotateTowardWorldDirection(Vector3 horizontalWorldDirection, float dt)
    {
        float targetYaw = Mathf.Atan2(-horizontalWorldDirection.X, -horizontalWorldDirection.Z);
        float weight = 1f - Mathf.Exp(-TurnSmoothSpeed * dt);
        float newYaw = Mathf.LerpAngle(GlobalRotation.Y, targetYaw, weight);
        GlobalRotation = new Vector3(GlobalRotation.X, newYaw, GlobalRotation.Z);
    }

    private void OnStompAreaBodyEntered(Node3D body)
    {
        if (_isDefeated || body is not PlayerController3D player || IsLevelBlocked())
        {
            return;
        }

        if (!IsStompContact(body))
        {
            return;
        }

        if (_freezeTimer > 0f)
        {
            player.ApplyBounce(StompBounceVelocity);
            return;
        }

        Defeat(body, applyBounce: true);
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (_isDefeated || body is not PlayerController3D player || IsLevelBlocked())
        {
            return;
        }

        ResolveDamageAreaPlayer(player);
    }

    private void ResolveDamageAreaPlayer(PlayerController3D player)
    {
        if (_freezeTimer > 0f)
        {
            if (IsStompContact(player))
            {
                player.ApplyBounce(StompBounceVelocity);
            }
            else if (player.CanBreakOnDash)
            {
                Defeat(player, applyBounce: false);
            }

            return;
        }

        if (IsStompContact(player))
        {
            Defeat(player, applyBounce: true);
            return;
        }

        DamagePlayer(player);
    }

    private bool HitBlockingWorldWall(Vector3 moveDir)
    {
        if (!IsOnWall())
        {
            return false;
        }

        int collisionCount = GetSlideCollisionCount();
        for (int i = 0; i < collisionCount; i++)
        {
            KinematicCollision3D? collision = GetSlideCollision(i);
            if (collision == null || (collision.GetCollider() is Node3D collider && collider.IsInGroup("player")))
            {
                continue;
            }

            Vector3 normal = collision.GetNormal();
            if (Mathf.Abs(normal.Y) < 0.5f && normal.Dot(moveDir) < -0.35f)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsStompContact(Node3D player)
    {
        if (player.GlobalPosition.Y < GlobalPosition.Y + StompHeightThreshold)
        {
            return false;
        }

        return player is not CharacterBody3D body || body.Velocity.Y <= StompMaxPlayerVelocityY;
    }

    private bool IsLevelBlocked()
    {
        return GetTree().GetFirstNodeInGroup("level_controller") is LevelController level
            && (level.IsLevelComplete || level.IsPaused || level.IsGameOver);
    }

    private void Defeat(Node3D? source, bool applyBounce)
    {
        if (_isDefeated)
        {
            return;
        }

        _isDefeated = true;
        Velocity = Vector3.Zero;
        DisableCombatDeferred();

        if (applyBounce && source != null)
        {
            if (source is PlayerController3D p)
            {
                p.ApplyBounce(StompBounceVelocity);
            }
            else if (source is CharacterBody3D body)
            {
                body.Velocity = new Vector3(body.Velocity.X, StompBounceVelocity, body.Velocity.Z);
            }
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.RegisterEnemyDefeat, DefeatScore);
        }

        EmitSignal(SignalName.Defeated, source!, DefeatScore);

        if (IsInstanceValid(StompAudio) && StompAudio != null && StompAudio.Stream != null)
        {
            StompAudio.Play();
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null && SquashDuration > 0f)
        {
            Tween squashTween = CreateTween();
            Vector3 squashedScale = new(VisualNode.Scale.X * 1.25f, VisualNode.Scale.Y * 0.25f, VisualNode.Scale.Z * 1.25f);
            squashTween.TweenProperty(VisualNode, "scale", squashedScale, SquashDuration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            squashTween.TweenCallback(new Callable(this, MethodName.FinalizeCleanup));
        }
        else
        {
            FinalizeCleanup();
        }
    }

    private void DamagePlayer(PlayerController3D player)
    {
        if (_isDefeated || _damageCooldownTimer > 0f || (player.PowerUpHandler != null && player.PowerUpHandler.IsInvulnerable))
        {
            return;
        }

        _damageCooldownTimer = PlayerHitCooldown;
        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
        }

        EmitSignal(SignalName.PlayerDamaged, player);
    }

    private void DisableCombatDeferred()
    {
        SetPhysicsProcess(false);
        SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject3D.PropertyName.CollisionMask, 0u);
        StompArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        StompArea?.SetDeferred(Area3D.PropertyName.Monitorable, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitorable, false);
    }

    private void FinalizeCleanup()
    {
        if (!_cleanupQueued && IsInstanceValid(this))
        {
            _cleanupQueued = true;
            QueueFree();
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
                AlbedoColor = new Color(0.52f, 0.88f, 1.0f, 1.0f),
                EmissionEnabled = true,
                Emission = new Color(0.20f, 0.55f, 0.82f, 1.0f),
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

    private void UpdateThawPulse()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        if (_freezeTimer <= FreezeThawWarningSeconds)
        {
            float jitter = Mathf.Sin(_freezeTimer * 48f) * 0.06f;
            VisualNode.Position = new Vector3(jitter, 0f, 0f);
        }
    }
}
