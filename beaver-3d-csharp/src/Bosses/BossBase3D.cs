#nullable enable

using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Clase base para Boss Fights por fases.
/// Gestiona HP, vulnerabilidad, daño por pisotón/proyectil, derrota sin muerte simultánea y reinicio limpio.
/// </summary>
public abstract partial class BossBase3D : CharacterBody3D
{
    [Signal]
    public delegate void HealthChangedEventHandler(int currentHp, int maxHp, string bossName);

    [Signal]
    public delegate void BossDefeatedEventHandler();

    [ExportGroup("Boss Identity & Health")]
    [Export] public string BossName { get; set; } = "Jefe del Mundo";
    [Export(PropertyHint.Range, "1,20,1")] public int MaxHp { get; set; } = 3;
    [Export(PropertyHint.Range, "1,10,1")] public int Phase2HpThreshold { get; set; } = 2;
    [Export(PropertyHint.Range, "0,20000,100")] public int DefeatScore { get; set; } = 2500;
    [Export] public bool AllowProjectileDamage { get; set; } = true;

    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float StompBounceVelocity { get; set; } = 13.0f;
    [Export(PropertyHint.Range, "0.2,4.0,0.05")] public float StompHeightThreshold { get; set; } = 1.15f;
    [Export(PropertyHint.Range, "0.2,3.0,0.05")] public float HurtInvulnSeconds { get; set; } = 0.8f;
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export] public Node3D? VisualNode { get; set; }

    public int CurrentHp { get; protected set; }
    public bool IsActive { get; protected set; }
    public bool IsVulnerable { get; protected set; }
    public bool IsDefeated { get; protected set; }
    public bool IsEnraged => CurrentHp <= Phase2HpThreshold;

    protected Vector3 SpawnPosition { get; private set; }
    protected PlayerController3D? TargetPlayer { get; private set; }
    protected float HurtTimer { get; private set; }
    protected float Gravity { get; private set; } = 28f;

    private uint _initialLayer;
    private uint _initialMask;

    public override void _Ready()
    {
        SpawnPosition = GlobalPosition;
        _initialLayer = CollisionLayer;
        _initialMask = CollisionMask;
        CurrentHp = Mathf.Max(1, MaxHp);
        Gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
        if (Gravity < 15f)
        {
            Gravity = 26f;
        }

        StompArea ??= GetNodeOrNull<Area3D>("StompArea");
        DamageArea ??= GetNodeOrNull<Area3D>("DamageArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");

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

    public virtual void StartEncounter(PlayerController3D player)
    {
        TargetPlayer = player;
        IsActive = true;
        IsDefeated = false;
        EmitSignal(SignalName.HealthChanged, CurrentHp, MaxHp, BossName);
    }

    public virtual void ResetBoss()
    {
        GlobalPosition = SpawnPosition;
        Velocity = Vector3.Zero;
        CurrentHp = Mathf.Max(1, MaxHp);
        IsActive = false;
        IsVulnerable = false;
        IsDefeated = false;
        HurtTimer = 0f;
        Visible = true;
        CollisionLayer = _initialLayer;
        CollisionMask = _initialMask;

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Scale = Vector3.One;
            SetVulnerableTint(false);
        }

        StompArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
        EmitSignal(SignalName.HealthChanged, CurrentHp, MaxHp, BossName);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsActive || IsDefeated)
        {
            return;
        }

        float dt = (float)delta;
        if (HurtTimer > 0f)
        {
            HurtTimer = Mathf.Max(0f, HurtTimer - dt);
        }

        if (!IsInstanceValid(TargetPlayer))
        {
            TargetPlayer = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
        }

        UpdateBossAI(dt);
    }

    protected abstract void UpdateBossAI(float dt);

    public virtual void ReceiveProjectileHit(Node3D projectile, PowerUpType elementType)
    {
        if (!IsActive || IsDefeated || HurtTimer > 0f || !AllowProjectileDamage)
        {
            return;
        }

        if (!IsVulnerable && elementType == PowerUpType.None)
        {
            return;
        }

        ApplyDamage(1);
    }

    protected void SetVulnerable(bool vulnerable)
    {
        IsVulnerable = vulnerable;
        SetVulnerableTint(vulnerable);
    }

    protected void ApplyDamage(int amount)
    {
        if (IsDefeated || HurtTimer > 0f)
        {
            return;
        }

        CurrentHp = Mathf.Max(0, CurrentHp - amount);
        HurtTimer = HurtInvulnSeconds;
        SetVulnerable(false);
        EmitSignal(SignalName.HealthChanged, CurrentHp, MaxHp, BossName);

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            Tween flash = CreateTween();
            flash.TweenProperty(VisualNode, "scale", new Vector3(1.22f, 0.72f, 1.22f), 0.08);
            flash.TweenProperty(VisualNode, "scale", Vector3.One, 0.14);
        }

        if (CurrentHp <= 0)
        {
            CompleteDefeat();
        }
        else
        {
            OnDamaged();
        }
    }

    protected virtual void OnDamaged() { }

    protected void RotateTowardPlayer(float dt, float turnSpeed = 6.5f)
    {
        if (!IsInstanceValid(TargetPlayer) || TargetPlayer == null)
        {
            return;
        }

        Vector3 dir = TargetPlayer.GlobalPosition - GlobalPosition;
        dir.Y = 0f;
        if (dir.LengthSquared() < 0.001f)
        {
            return;
        }

        float targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
        float yaw = Mathf.LerpAngle(GlobalRotation.Y, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
        GlobalRotation = new Vector3(GlobalRotation.X, yaw, GlobalRotation.Z);
    }

    private void CompleteDefeat()
    {
        IsDefeated = true;
        IsActive = false;
        Velocity = Vector3.Zero;
        SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, 0u);
        SetDeferred(CollisionObject3D.PropertyName.CollisionMask, 0u);
        StompArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        DamageArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.RegisterEnemyDefeat, DefeatScore);
        }

        EmitSignal(SignalName.BossDefeated);

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            Tween t = CreateTween();
            t.TweenProperty(VisualNode, "scale", Vector3.Zero, 0.35).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
            t.TweenCallback(Callable.From(() => Visible = false));
        }
        else
        {
            Visible = false;
        }
    }

    private void OnStompAreaBodyEntered(Node3D body)
    {
        if (!IsActive || IsDefeated || body is not PlayerController3D player)
        {
            return;
        }

        if (player.GlobalPosition.Y < GlobalPosition.Y + StompHeightThreshold || player.Velocity.Y > 0.35f)
        {
            return;
        }

        player.ApplyBounce(StompBounceVelocity);
        if (IsVulnerable)
        {
            ApplyDamage(1);
        }
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (!IsActive || IsDefeated || HurtTimer > 0f || body is not PlayerController3D player)
        {
            return;
        }

        if (player.GlobalPosition.Y >= GlobalPosition.Y + StompHeightThreshold && player.Velocity.Y <= 0.35f)
        {
            OnStompAreaBodyEntered(body);
            return;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
        }
    }

    private void SetVulnerableTint(bool vulnerable)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        foreach (Node child in VisualNode.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Name == "WeakpointBeacon")
            {
                mesh.Visible = vulnerable;
            }
        }
    }
}
