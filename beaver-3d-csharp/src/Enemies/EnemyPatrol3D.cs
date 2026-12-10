#nullable enable

using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Enemies;

/// <summary>
/// Enemigo 3D de patrulla. Incluye protección contra pisotones laterales,
/// bloqueo tras fin de nivel y soporte de congelamiento temporal por Cola Glacial.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class EnemyPatrol3D : CharacterBody3D
{
    private const float WallTurnCooldownSeconds = 0.25f;

    [Signal]
    public delegate void DefeatedEventHandler(Node3D stomper, int scoreAwarded);

    [Signal]
    public delegate void PlayerDamagedEventHandler(Node3D player);

    [ExportGroup("Patrol")]
    [Export(PropertyHint.Range, "0.5,20.0,0.1")] public float MoveSpeed { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "0.5,50.0,0.5")] public float PatrolDistance { get; set; } = 4.0f;
    [Export] public bool CenterPatrolOnSpawn { get; set; } = true;
    [Export] public Node3D? PatrolPointA { get; set; }
    [Export] public Node3D? PatrolPointB { get; set; }
    [Export(PropertyHint.Range, "0.0,5.0,0.05")] public float TurnPauseSeconds { get; set; }
    [Export(PropertyHint.Range, "1.0,25.0,0.5")] public float TurnSmoothSpeed { get; set; } = 10f;
    [Export] public bool TurnOnWall { get; set; } = true;
    [Export(PropertyHint.Range, "0.0,60.0,0.5")] public float GravityOverride { get; set; }

    [ExportGroup("Combat")]
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float StompBounceVelocity { get; set; } = 11.0f;
    [Export(PropertyHint.Range, "0.05,2.0,0.05")] public float StompHeightThreshold { get; set; } = 0.60f;
    [Export(PropertyHint.Range, "-5.0,2.0,0.05")] public float StompMaxPlayerVelocityY { get; set; } = 0.15f;
    [Export(PropertyHint.Range, "0,10000,10")] public int DefeatScore { get; set; } = 200;
    [Export(PropertyHint.Range, "0.1,3.0,0.05")] public float PlayerHitCooldown { get; set; } = 0.6f;
    [Export(PropertyHint.Range, "0.05,0.6,0.01")] public float SquashDuration { get; set; } = 0.16f;

    [ExportGroup("Visuals & Audio")]
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public AudioStreamPlayer3D? StompAudio { get; set; }

    private Vector3 _pointAWorld;
    private Vector3 _pointBWorld;
    private bool _movingToB = true;
    private float _gravity;
    private float _turnPauseTimer;
    private float _wallTurnCooldownTimer;
    private float _damageCooldownTimer;
    private float _freezeTimer;
    private bool _isDefeated;
    private bool _cleanupQueued;

    public override void _Ready()
    {
        _gravity = GravityOverride > 0f
            ? GravityOverride
            : ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

        ResetPatrolBounds();

        StompArea ??= GetNodeOrNull<Area3D>("StompArea");
        DamageArea ??= GetNodeOrNull<Area3D>("DamageArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        StompAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("StompAudio");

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

    public bool DefeatByPowerAttack(Node3D source)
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
        ApplyFreezeVisual(VisualNode, true);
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

        float dt = (float)delta;
        _damageCooldownTimer = Mathf.Max(0f, _damageCooldownTimer - dt);
        _wallTurnCooldownTimer = Mathf.Max(0f, _wallTurnCooldownTimer - dt);

        if (_freezeTimer > 0f)
        {
            _freezeTimer = Mathf.Max(0f, _freezeTimer - dt);
            if (_freezeTimer <= 0f)
            {
                ApplyFreezeVisual(VisualNode, false);
            }

            Velocity = new Vector3(0f, IsOnFloor() ? 0f : Velocity.Y - _gravity * dt, 0f);
            MoveAndSlide();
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
                velocity.X = moveDir.X * MoveSpeed;
                velocity.Z = moveDir.Z * MoveSpeed;
                RotateTowardWorldDirection(moveDir, dt);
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
        if (_isDefeated || !body.IsInGroup("player") || IsLevelBlocked())
        {
            return;
        }

        if (!IsStompContact(body))
        {
            return;
        }

        Defeat(body, applyBounce: true);
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (_isDefeated || !body.IsInGroup("player") || IsLevelBlocked())
        {
            return;
        }

        if (_freezeTimer > 0f || IsStompContact(body))
        {
            Defeat(body, applyBounce: true);
            return;
        }

        DamagePlayer(body);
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

    private void Defeat(Node3D source, bool applyBounce)
    {
        if (_isDefeated)
        {
            return;
        }

        _isDefeated = true;
        Velocity = Vector3.Zero;
        DisableCombatDeferred();

        if (applyBounce)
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

        EmitSignal(SignalName.Defeated, source, DefeatScore);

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

    private void DamagePlayer(Node3D player)
    {
        if (_isDefeated || _damageCooldownTimer > 0f)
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

    private static void ApplyFreezeVisual(Node? node, bool frozen)
    {
        if (node is MeshInstance3D mesh)
        {
            if (frozen)
            {
                StandardMaterial3D iceMat = new()
                {
                    AlbedoColor = new Color(0.55f, 0.88f, 1.0f, 1.0f),
                    EmissionEnabled = true,
                    Emission = new Color(0.2f, 0.55f, 0.8f, 1.0f),
                    Roughness = 0.2f
                };
                mesh.SetMeta("pre_freeze_override", mesh.MaterialOverride!);
                mesh.MaterialOverride = iceMat;
            }
            else if (mesh.HasMeta("pre_freeze_override"))
            {
                Variant prev = mesh.GetMeta("pre_freeze_override");
                mesh.MaterialOverride = prev.Obj as Material;
                mesh.RemoveMeta("pre_freeze_override");
            }
        }

        if (node == null)
        {
            return;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyFreezeVisual(child, frozen);
        }
    }
}
