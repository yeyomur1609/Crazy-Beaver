#nullable enable

using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.PowerUps;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Gestiona el Power-Up activo y en reserva del jugador, el disparo/habilidad por mundo,
/// el recurso contextual de energía (si el power-up lo usa) y la absorción de daño estilo Mario Bros.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpHandler : Node
{
    private static readonly StringName ActionAbility = "spirit_slash";
    private static readonly StringName ActionReserve = "activate_resonance";

    [Signal]
    public delegate void PowerUpChangedEventHandler(PowerUpDefinition? activePower, PowerUpDefinition? reservePower);

    [Signal]
    public delegate void EnergyChangedEventHandler(int current, int maximum, bool visible, string label, Color barColor);

    [Signal]
    public delegate void InvulnerabilityChangedEventHandler(bool invulnerable);

    [Export(PropertyHint.Range, "0.2,4.0,0.1")] public float InvulnerabilityDuration { get; set; } = 1.4f;

    public PowerUpDefinition? ActivePowerUp { get; private set; }
    public PowerUpDefinition? ReservePowerUp { get; private set; }
    public float EnergyCurrent { get; private set; }
    public bool IsInvulnerable => _invulnerabilityTimer > 0f;

    private PlayerController3D? _player;
    private CharacterRig3D? _rig;
    private float _attackCooldownTimer;
    private float _invulnerabilityTimer;

    public float SpeedMultiplier => ActivePowerUp?.SpeedMultiplier ?? 1.0f;
    public float JumpMultiplier => ActivePowerUp?.JumpMultiplier ?? 1.0f;
    public float FallGravityMultiplier => ActivePowerUp?.FallGravityMultiplier ?? 1.0f;
    public float ImpulseBounceMultiplier => ActivePowerUp?.ImpulseBounceMultiplier ?? 1.0f;
    public bool CanBreakHardBlocks => ActivePowerUp?.CanBreakHardBlocks ?? false;
    public bool CanBreakOnDash => ActivePowerUp?.CanBreakOnDash ?? false;

    public void Initialize(PlayerController3D player, CharacterRig3D? rig)
    {
        _player = player;
        _rig = rig;

        if (GameApp.Instance != null)
        {
            ActivePowerUp = GameApp.Instance.Session.GetActivePowerUp();
            ReservePowerUp = GameApp.Instance.Session.GetReservePowerUp();
        }

        if (ActivePowerUp != null && ActivePowerUp.EnergyMax > 0)
        {
            EnergyCurrent = ActivePowerUp.EnergyMax;
        }

        EmitAllSignals();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (_attackCooldownTimer > 0f)
        {
            _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - dt);
        }

        if (_invulnerabilityTimer > 0f)
        {
            _invulnerabilityTimer = Mathf.Max(0f, _invulnerabilityTimer - dt);
            if (_invulnerabilityTimer <= 0f)
            {
                EmitSignal(SignalName.InvulnerabilityChanged, false);
            }
        }

        if (ActivePowerUp != null && ActivePowerUp.EnergyMax > 0 && EnergyCurrent < ActivePowerUp.EnergyMax)
        {
            float prev = EnergyCurrent;
            EnergyCurrent = Mathf.Min(ActivePowerUp.EnergyMax, EnergyCurrent + ActivePowerUp.EnergyRegenPerSecond * dt);
            if (Mathf.FloorToInt(prev) != Mathf.FloorToInt(EnergyCurrent) || EnergyCurrent >= ActivePowerUp.EnergyMax)
            {
                EmitEnergySignal();
            }
        }
    }

    public void HandleInput(bool controlEnabled)
    {
        if (!controlEnabled || _player == null)
        {
            return;
        }

        if (InputMap.HasAction(ActionReserve) && Input.IsActionJustPressed(ActionReserve))
        {
            TryActivateReserve();
        }

        if (InputMap.HasAction(ActionAbility) && Input.IsActionJustPressed(ActionAbility))
        {
            TryUseAbility();
        }
    }

    public bool CollectPowerUp(PowerUpDefinition power)
    {
        if (power == null || power.PowerType == PowerUpType.None)
        {
            return false;
        }

        if (ActivePowerUp == null)
        {
            EquipPowerUp(power);
            return true;
        }

        if (ActivePowerUp.PowerUpId == power.PowerUpId)
        {
            if (ActivePowerUp.EnergyMax > 0)
            {
                EnergyCurrent = ActivePowerUp.EnergyMax;
                EmitEnergySignal();
            }

            if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
            {
                level.AddScore(200);
            }

            return true;
        }

        ReservePowerUp = ActivePowerUp;
        EquipPowerUp(power);
        return true;
    }

    public bool TryActivateReserve()
    {
        if (ReservePowerUp == null)
        {
            return false;
        }

        PowerUpDefinition next = ReservePowerUp;
        ReservePowerUp = ActivePowerUp;
        EquipPowerUp(next);
        return true;
    }

    public bool TryUseAbility()
    {
        if (_player == null || ActivePowerUp == null || !ActivePowerUp.HasRangedAttack || _attackCooldownTimer > 0f)
        {
            return false;
        }

        if (ActivePowerUp.EnergyMax > 0 && EnergyCurrent < ActivePowerUp.AttackCost)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(ActivePowerUp.ProjectileScenePath)
            || !ResourceLoader.Exists(ActivePowerUp.ProjectileScenePath))
        {
            GD.PushWarning($"{nameof(PowerUpHandler)}: falta ProjectileScenePath para '{ActivePowerUp.PowerUpId}'.");
            return false;
        }

        PackedScene? scene = ResourceLoader.Load<PackedScene>(ActivePowerUp.ProjectileScenePath);
        if (scene == null)
        {
            return false;
        }

        Node instance = scene.Instantiate();
        if (instance is not PowerUpProjectile3D projectile)
        {
            instance.QueueFree();
            return false;
        }

        Node parent = GetTree().CurrentScene ?? _player.GetParent();
        parent.AddChild(projectile);

        Vector3 dir = _player.FacingDirection.LengthSquared() > 0.001f
            ? _player.FacingDirection.Normalized()
            : -_player.GlobalTransform.Basis.Z;
        Vector3 spawnPos = IsInstanceValid(_rig?.MuzzleSocket) && _rig?.MuzzleSocket != null
            ? _rig.MuzzleSocket.GlobalPosition
            : _player.GlobalPosition + Vector3.Up * 0.75f + dir * 0.7f;

        projectile.Launch(spawnPos, dir, ActivePowerUp.PowerType);
        _attackCooldownTimer = ActivePowerUp.AttackCooldown;

        if (ActivePowerUp.EnergyMax > 0)
        {
            EnergyCurrent = Mathf.Max(0f, EnergyCurrent - ActivePowerUp.AttackCost);
            EmitEnergySignal();
        }

        return true;
    }

    public bool TryAbsorbDamage()
    {
        if (_invulnerabilityTimer > 0f)
        {
            return true;
        }

        if (ActivePowerUp == null)
        {
            return false;
        }

        ActivePowerUp = null;
        EnergyCurrent = 0f;
        _invulnerabilityTimer = InvulnerabilityDuration;

        SyncSessionPowerUps();
        EmitAllSignals();
        EmitSignal(SignalName.InvulnerabilityChanged, true);
        return true;
    }

    public void ClearActivePowerUp()
    {
        ActivePowerUp = null;
        EnergyCurrent = 0f;
        _invulnerabilityTimer = 0f;
        SyncSessionPowerUps();
        EmitAllSignals();
        EmitSignal(SignalName.InvulnerabilityChanged, false);
    }

    private void EquipPowerUp(PowerUpDefinition power)
    {
        ActivePowerUp = power;
        EnergyCurrent = power.EnergyMax;
        _attackCooldownTimer = 0f;
        SyncSessionPowerUps();
        EmitAllSignals();
    }

    private void SyncSessionPowerUps()
    {
        GameApp.Instance?.Session.SetPowerUps(
            ActivePowerUp?.PowerUpId ?? string.Empty,
            ReservePowerUp?.PowerUpId ?? string.Empty);
    }

    private void EmitAllSignals()
    {
        EmitSignal(SignalName.PowerUpChanged, ActivePowerUp!, ReservePowerUp!);
        EmitEnergySignal();
    }

    private void EmitEnergySignal()
    {
        bool show = ActivePowerUp != null && ActivePowerUp.EnergyMax > 0;
        int cur = Mathf.RoundToInt(EnergyCurrent);
        int max = ActivePowerUp?.EnergyMax ?? 0;
        string label = ActivePowerUp?.ShortLabel ?? "ENERGÍA";
        Color col = ActivePowerUp?.AccentColor ?? Colors.DeepSkyBlue;
        EmitSignal(SignalName.EnergyChanged, cur, max, show, label, col);
    }
}
