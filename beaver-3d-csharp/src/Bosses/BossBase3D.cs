#nullable enable

using System.Collections.Generic;
using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Clase base para Boss Fights por fases.
/// Gestiona HP, armadura vs vulnerabilidad legible, polling de combate justo, transición Fase 2,
/// parpadeo de i-frames, protección contra bordes y reinicio limpio.
/// </summary>
public abstract partial class BossBase3D : CharacterBody3D
{
    private const float VulnerableExpiryWarningSeconds = 0.75f;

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
    [Export] public bool AllowArmoredProjectileDamage { get; set; } = false;

    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float StompBounceVelocity { get; set; } = 13.0f;
    [Export(PropertyHint.Range, "0.2,4.0,0.05")] public float StompHeightThreshold { get; set; } = 1.15f;
    [Export(PropertyHint.Range, "-2.0,3.0,0.05")] public float StompMaxPlayerVelocityY { get; set; } = 0.35f;
    [Export(PropertyHint.Range, "0.2,3.0,0.05")] public float HurtInvulnSeconds { get; set; } = 0.8f;
    [Export] public Area3D? StompArea { get; set; }
    [Export] public Area3D? DamageArea { get; set; }
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public AudioStreamPlayer3D? StompAudio { get; set; }

    public int CurrentHp { get; protected set; }
    public bool IsActive { get; protected set; }
    public bool IsVulnerable { get; protected set; }
    public bool IsDefeated { get; protected set; }
    public bool IsEnraged => CurrentHp <= Phase2HpThreshold;

    protected Vector3 SpawnPosition { get; private set; }
    protected PlayerController3D? TargetPlayer { get; private set; }
    protected float HurtTimer { get; private set; }
    protected float Gravity { get; private set; } = 28f;

    private readonly List<MeshInstance3D> _visualMeshes = new();
    private Vector3 _initialRotation;
    private uint _initialLayer;
    private uint _initialMask;
    private float _visualClock;
    private float _chillTimer;
    private bool _enragedTriggered;
    private MeshInstance3D? _weakpointBeacon;
    private Vector3 _baseBeaconScale = Vector3.One;
    private Tween? _activeVisualTween;
    private StandardMaterial3D? _armorFlashOverlay;

    public override void _Ready()
    {
        SpawnPosition = GlobalPosition;
        _initialRotation = GlobalRotation;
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
        StompAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("StompAudio");

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            _weakpointBeacon = VisualNode.GetNodeOrNull<MeshInstance3D>("WeakpointBeacon");
            if (_weakpointBeacon != null)
            {
                _baseBeaconScale = _weakpointBeacon.Scale;
            }

            CollectVisualMeshes(VisualNode);
        }

        _armorFlashOverlay = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.55f, 0.85f, 1.0f, 0.45f),
            EmissionEnabled = true,
            Emission = new Color(0.35f, 0.78f, 1.0f, 1.0f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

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
        if (IsInstanceValid(_activeVisualTween) && _activeVisualTween != null)
        {
            _activeVisualTween.Kill();
            _activeVisualTween = null;
        }

        GlobalPosition = SpawnPosition;
        GlobalRotation = _initialRotation;
        Velocity = Vector3.Zero;
        CurrentHp = Mathf.Max(1, MaxHp);
        IsActive = false;
        IsVulnerable = false;
        IsDefeated = false;
        _enragedTriggered = false;
        HurtTimer = 0f;
        _chillTimer = 0f;
        Visible = true;
        CollisionLayer = _initialLayer;
        CollisionMask = _initialMask;
#if GODOT4_3_OR_GREATER
        ResetPhysicsInterpolation();
#endif

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Scale = Vector3.One;
            VisualNode.Rotation = Vector3.Zero;
            VisualNode.Visible = true;
            SetVisualOverlay(null);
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
        _visualClock += dt;

        if (GlobalPosition.Y < SpawnPosition.Y - 6.0f)
        {
            GlobalPosition = SpawnPosition;
            Velocity = Vector3.Zero;
#if GODOT4_3_OR_GREATER
            ResetPhysicsInterpolation();
#endif
        }

        if (HurtTimer > 0f)
        {
            HurtTimer = Mathf.Max(0f, HurtTimer - dt);
        }

        if (_chillTimer > 0f)
        {
            _chillTimer = Mathf.Max(0f, _chillTimer - dt);
            if (_chillTimer <= 0f)
            {
                SetVisualOverlay(null);
            }
        }

        UpdateHurtBlink();

        if (!IsInstanceValid(TargetPlayer))
        {
            TargetPlayer = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
        }

        float aiDelta = _chillTimer > 0f ? dt * 0.72f : dt;
        UpdateBossAI(aiDelta);
        PollCombatOverlaps();
    }

    protected abstract void UpdateBossAI(float dt);

    public virtual void ReceiveProjectileHit(Node3D projectile, PowerUpType elementType)
    {
        if (!IsActive || IsDefeated || HurtTimer > 0f || !AllowProjectileDamage)
        {
            return;
        }

        if (!IsVulnerable && !AllowArmoredProjectileDamage)
        {
            if (elementType == PowerUpType.FrostTail)
            {
                _chillTimer = 1.15f;
                if (_armorFlashOverlay != null)
                {
                    _armorFlashOverlay.AlbedoColor = new Color(0.45f, 0.85f, 1.0f, 0.35f);
                    _armorFlashOverlay.Emission = new Color(0.25f, 0.72f, 1.0f, 1.0f);
                    SetVisualOverlay(_armorFlashOverlay);
                }
            }

            PlayArmorDeflectFeedback();
            return;
        }

        ApplyDamage(1);
    }

    protected void SetVulnerable(bool vulnerable)
    {
        IsVulnerable = vulnerable;
        SetVulnerableTint(vulnerable);
    }

    protected void UpdateVulnerableBeacon(float remainingSeconds)
    {
        if (!IsVulnerable || !IsInstanceValid(_weakpointBeacon) || _weakpointBeacon == null)
        {
            return;
        }

        float pulse = 1.0f + Mathf.Sin(_visualClock * 10f) * 0.14f;
        _weakpointBeacon.Scale = _baseBeaconScale * pulse;
        if (remainingSeconds <= VulnerableExpiryWarningSeconds)
        {
            _weakpointBeacon.Visible = Mathf.FloorToInt(remainingSeconds * 16f) % 2 == 0;
        }
        else
        {
            _weakpointBeacon.Visible = true;
        }
    }

    protected void ApplyDamage(int amount)
    {
        if (IsDefeated || HurtTimer > 0f)
        {
            return;
        }

        bool wasEnraged = _enragedTriggered;
        CurrentHp = Mathf.Max(0, CurrentHp - amount);
        HurtTimer = HurtInvulnSeconds;
        SetVulnerable(false);
        EmitSignal(SignalName.HealthChanged, CurrentHp, MaxHp, BossName);

        if (IsInstanceValid(StompAudio) && StompAudio != null && StompAudio.Stream != null)
        {
            StompAudio.Play();
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            _activeVisualTween?.Kill();
            _activeVisualTween = CreateTween();
            _activeVisualTween.TweenProperty(VisualNode, "scale", new Vector3(1.22f, 0.72f, 1.22f), 0.08);
            _activeVisualTween.TweenProperty(VisualNode, "scale", Vector3.One, 0.14);
        }

        if (CurrentHp <= 0)
        {
            CompleteDefeat();
            return;
        }

        if (!wasEnraged && IsEnraged)
        {
            _enragedTriggered = true;
            OnEnterEnraged();
        }

        OnDamaged();
    }

    protected virtual void OnDamaged() { }

    protected virtual void OnEnterEnraged()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        foreach (Node child in VisualNode.GetChildren())
        {
            if (child is MeshInstance3D mesh && (mesh.Name == "Eyes" || mesh.Name == "Visor" || mesh.Name == "SpiritRing"))
            {
                if (mesh.MaterialOverride is StandardMaterial3D std)
                {
                    std.Emission = new Color(1.0f, 0.22f, 0.14f, 1.0f);
                    std.EmissionEnergyMultiplier = 3.2f;
                }
            }
        }
    }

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

    protected bool HasFloorAhead(Vector3 moveDir, float probeDistance = 1.6f)
    {
        PhysicsDirectSpaceState3D? space = GetWorld3D()?.DirectSpaceState;
        if (space == null || moveDir.LengthSquared() < 0.001f)
        {
            return true;
        }

        Vector3 start = GlobalPosition + moveDir.Normalized() * probeDistance + Vector3.Up * 0.45f;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(start, start + Vector3.Down * 1.4f, 1u);
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;
        return space.IntersectRay(query).Count > 0;
    }

    private void PollCombatOverlaps()
    {
        if (!IsActive || IsDefeated)
        {
            return;
        }

        if (IsInstanceValid(StompArea) && StompArea != null)
        {
            foreach (Node3D body in StompArea.GetOverlappingBodies())
            {
                if (body is PlayerController3D player && IsStompContact(player))
                {
                    HandleStomp(player);
                    return;
                }
            }
        }

        if (IsInstanceValid(DamageArea) && DamageArea != null && HurtTimer <= 0f)
        {
            foreach (Node3D body in DamageArea.GetOverlappingBodies())
            {
                if (body is PlayerController3D player)
                {
                    if (IsStompContact(player))
                    {
                        HandleStomp(player);
                    }
                    else if (player.PowerUpHandler == null || !player.PowerUpHandler.IsInvulnerable)
                    {
                        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
                        {
                            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
                        }
                    }

                    return;
                }
            }
        }
    }

    private void CompleteDefeat()
    {
        IsDefeated = true;
        IsActive = false;
        Velocity = Vector3.Zero;
        SetVisualOverlay(null);
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Visible = true;
        }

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
            _activeVisualTween?.Kill();
            _activeVisualTween = CreateTween();
            _activeVisualTween.TweenProperty(VisualNode, "scale", Vector3.Zero, 0.35).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
            _activeVisualTween.TweenCallback(Callable.From(() => Visible = false));
        }
        else
        {
            Visible = false;
        }
    }

    private void OnStompAreaBodyEntered(Node3D body)
    {
        if (!IsActive || IsDefeated || body is not PlayerController3D player || !IsStompContact(player))
        {
            return;
        }

        HandleStomp(player);
    }

    private void HandleStomp(PlayerController3D player)
    {
        if (HurtTimer > 0f)
        {
            player.ApplyBounce(StompBounceVelocity * 0.85f);
            return;
        }

        if (IsVulnerable)
        {
            player.ApplyBounce(StompBounceVelocity);
            ApplyDamage(1);
        }
        else
        {
            // Deflect bounce safely away so armored contact gives unmistakable feedback
            Vector3 push = player.GlobalPosition - GlobalPosition;
            push.Y = 0f;
            Vector3 dir = push.LengthSquared() > 0.001f ? push.Normalized() : Vector3.Back;
            player.Velocity = new Vector3(dir.X * 4.5f, player.Velocity.Y, dir.Z * 4.5f);
            player.ApplyBounce(StompBounceVelocity * 0.9f);
            PlayArmorDeflectFeedback();
        }
    }

    private void OnDamageAreaBodyEntered(Node3D body)
    {
        if (!IsActive || IsDefeated || HurtTimer > 0f || body is not PlayerController3D player)
        {
            return;
        }

        if (IsStompContact(player))
        {
            HandleStomp(player);
            return;
        }

        if (player.PowerUpHandler != null && player.PowerUpHandler.IsInvulnerable)
        {
            return;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            level.CallDeferred(LevelController.MethodName.DamagePlayerAndRespawn, GlobalPosition);
        }
    }

    private bool IsStompContact(PlayerController3D player)
    {
        if (player.GlobalPosition.Y < GlobalPosition.Y + StompHeightThreshold)
        {
            return false;
        }

        float relativeVertical = player.Velocity.Y - Velocity.Y;
        return relativeVertical <= StompMaxPlayerVelocityY || player.Velocity.Y <= StompMaxPlayerVelocityY;
    }

    private void PlayArmorDeflectFeedback()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null || _activeVisualTween?.IsRunning() == true)
        {
            return;
        }

        _activeVisualTween = CreateTween();
        _activeVisualTween.TweenProperty(VisualNode, "scale", new Vector3(1.08f, 0.92f, 1.08f), 0.05);
        _activeVisualTween.TweenProperty(VisualNode, "scale", Vector3.One, 0.09);
    }

    private void UpdateHurtBlink()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null || IsDefeated)
        {
            return;
        }

        if (HurtTimer <= 0f)
        {
            if (!VisualNode.Visible)
            {
                VisualNode.Visible = true;
            }

            return;
        }

        VisualNode.Visible = Mathf.FloorToInt(HurtTimer * 18f) % 2 == 0;
    }

    private void CollectVisualMeshes(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Name != "WeakpointBeacon")
            {
                _visualMeshes.Add(mesh);
            }

            if (child.GetChildCount() > 0)
            {
                CollectVisualMeshes(child);
            }
        }
    }

    private void SetVisualOverlay(Material? mat)
    {
        foreach (MeshInstance3D mesh in _visualMeshes)
        {
            if (IsInstanceValid(mesh))
            {
                mesh.MaterialOverlay = mat;
            }
        }
    }

    private void SetVulnerableTint(bool vulnerable)
    {
        if (IsInstanceValid(_weakpointBeacon) && _weakpointBeacon != null)
        {
            _weakpointBeacon.Visible = vulnerable;
            if (!vulnerable)
            {
                _weakpointBeacon.Scale = _baseBeaconScale;
            }
        }
    }
}
