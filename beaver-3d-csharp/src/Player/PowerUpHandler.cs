#nullable enable

using System.Collections.Generic;
using Beaver3D.Bosses;
using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Enemies;
using Beaver3D.PowerUps;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Gestiona el Power-Up activo y en reserva del jugador, disparo/habilidad con auto-apuntado sutil,
/// energía individual por ranura (evita recarga por intercambio) y absorción de daño estilo Mario Bros.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpHandler : Node
{
    private const float ReserveSwapCooldownSeconds = 0.35f;
    private const float AimAssistRange = 14.0f;
    private const float AimAssistMinDot = 0.72f;

    private static readonly StringName ActionAbility = "spirit_slash";
    private static readonly StringName ActionReserve = "activate_resonance";

    [Signal]
    public delegate void PowerUpChangedEventHandler(PowerUpDefinition? activePower, PowerUpDefinition? reservePower);

    [Signal]
    public delegate void EnergyChangedEventHandler(int current, int maximum, bool visible, string label, Color barColor);

    [Signal]
    public delegate void InvulnerabilityChangedEventHandler(bool invulnerable);

    [Signal]
    public delegate void AbilityUsedEventHandler(PowerUpType powerType);

    [Signal]
    public delegate void ReserveSwappedEventHandler(PowerUpDefinition? activePower);

    [Export(PropertyHint.Range, "0.2,4.0,0.1")] public float InvulnerabilityDuration { get; set; } = 1.4f;

    public PowerUpDefinition? ActivePowerUp { get; private set; }
    public PowerUpDefinition? ReservePowerUp { get; private set; }
    public float EnergyCurrent { get; private set; }
    public bool IsInvulnerable => _invulnerabilityTimer > 0f;

    private readonly Dictionary<string, PackedScene> _projectileCache = new();
    private PlayerController3D? _player;
    private CharacterRig3D? _rig;
    private float _reserveEnergy;
    private float _attackCooldownTimer;
    private float _swapCooldownTimer;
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

        EnergyCurrent = ActivePowerUp != null ? ActivePowerUp.EnergyMax : 0f;
        _reserveEnergy = ReservePowerUp != null ? ReservePowerUp.EnergyMax : 0f;

        EmitAllSignals();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (_attackCooldownTimer > 0f)
        {
            _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - dt);
        }

        if (_swapCooldownTimer > 0f)
        {
            _swapCooldownTimer = Mathf.Max(0f, _swapCooldownTimer - dt);
        }

        if (_invulnerabilityTimer > 0f)
        {
            _invulnerabilityTimer = Mathf.Max(0f, _invulnerabilityTimer - dt);
            if (_invulnerabilityTimer <= 0f)
            {
                EmitSignal(SignalName.InvulnerabilityChanged, false);
            }
        }

        if (ReservePowerUp != null && ReservePowerUp.EnergyMax > 0 && _reserveEnergy < ReservePowerUp.EnergyMax)
        {
            _reserveEnergy = Mathf.Min(
                ReservePowerUp.EnergyMax,
                _reserveEnergy + ReservePowerUp.EnergyRegenPerSecond * 0.5f * dt);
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
            EquipPowerUp(power, power.EnergyMax);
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
        _reserveEnergy = EnergyCurrent;
        EquipPowerUp(power, power.EnergyMax);
        return true;
    }

    public bool TryActivateReserve()
    {
        if (ReservePowerUp == null || _swapCooldownTimer > 0f)
        {
            return false;
        }

        PowerUpDefinition next = ReservePowerUp;
        float nextEnergy = _reserveEnergy;

        ReservePowerUp = ActivePowerUp;
        _reserveEnergy = EnergyCurrent;
        _swapCooldownTimer = ReserveSwapCooldownSeconds;

        EquipPowerUp(next, nextEnergy, preserveCooldown: _attackCooldownTimer > 0f);
        EmitSignal(SignalName.ReserveSwapped, next);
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

        string path = ActivePowerUp.ProjectileScenePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            GD.PushWarning($"{nameof(PowerUpHandler)}: falta ProjectileScenePath para '{ActivePowerUp.PowerUpId}'.");
            return false;
        }

        if (!_projectileCache.TryGetValue(path, out PackedScene? scene))
        {
            if (!ResourceLoader.Exists(path))
            {
                GD.PushWarning($"{nameof(PowerUpHandler)}: ProjectileScenePath no existe '{path}'.");
                return false;
            }

            scene = ResourceLoader.Load<PackedScene>(path);
            if (scene != null)
            {
                _projectileCache[path] = scene;
            }
        }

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

        Vector3 forward = _player.FacingDirection.LengthSquared() > 0.001f
            ? _player.FacingDirection.Normalized()
            : -_player.GlobalTransform.Basis.Z;
        Vector3 origin = _player.GlobalPosition + Vector3.Up * 0.72f;
        Vector3 spawnPos = ComputeSafeSpawnPosition(origin, forward, 0.52f);
        Vector3 aimDir = ComputeAssistedAimDirection(spawnPos, forward);

        projectile.Launch(spawnPos, aimDir, ActivePowerUp.PowerType);
        _attackCooldownTimer = ActivePowerUp.AttackCooldown;

        if (ActivePowerUp.EnergyMax > 0)
        {
            EnergyCurrent = Mathf.Max(0f, EnergyCurrent - ActivePowerUp.AttackCost);
            EmitEnergySignal();
        }

        EmitSignal(SignalName.AbilityUsed, (int)ActivePowerUp.PowerType);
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

        EmitAllSignals();
        EmitSignal(SignalName.InvulnerabilityChanged, true);
        return true;
    }

    public void ClearActivePowerUp()
    {
        ActivePowerUp = null;
        EnergyCurrent = 0f;
        _invulnerabilityTimer = 0f;
        EmitAllSignals();
        EmitSignal(SignalName.InvulnerabilityChanged, false);
    }

    private void EquipPowerUp(PowerUpDefinition power, float initialEnergy, bool preserveCooldown = false)
    {
        ActivePowerUp = power;
        EnergyCurrent = power.EnergyMax > 0
            ? Mathf.Clamp(initialEnergy, 0f, power.EnergyMax)
            : 0f;

        if (!preserveCooldown)
        {
            _attackCooldownTimer = 0f;
        }

        EmitAllSignals();
    }

    private Vector3 ComputeSafeSpawnPosition(Vector3 chestOrigin, Vector3 dir, float desiredForwardOffset)
    {
        PhysicsDirectSpaceState3D? space = _player?.GetWorld3D()?.DirectSpaceState;
        if (space == null || _player == null)
        {
            return chestOrigin + dir * desiredForwardOffset;
        }

        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            chestOrigin,
            chestOrigin + dir * (desiredForwardOffset + 0.15f),
            1u,
            new Godot.Collections.Array<Rid> { _player.GetRid() });
        query.CollideWithBodies = true;
        query.CollideWithAreas = false;

        Godot.Collections.Dictionary hit = space.IntersectRay(query);
        if (hit.Count > 0)
        {
            Vector3 hitPos = hit["position"].AsVector3();
            float dist = Mathf.Max(0.15f, chestOrigin.DistanceTo(hitPos) - 0.12f);
            return chestOrigin + dir * Mathf.Min(desiredForwardOffset, dist);
        }

        return chestOrigin + dir * desiredForwardOffset;
    }

    private Vector3 ComputeAssistedAimDirection(Vector3 spawnPos, Vector3 horizontalForward)
    {
        if (GetTree() == null)
        {
            return horizontalForward;
        }

        float bestScore = -1f;
        Vector3 bestDir = horizontalForward;
        Node root = GetTree().CurrentScene ?? GetTree().Root;

        CheckAimCandidateInSubtree(root, spawnPos, horizontalForward, ref bestScore, ref bestDir);
        return bestDir;
    }

    private static void CheckAimCandidateInSubtree(
        Node root,
        Vector3 spawnPos,
        Vector3 forward,
        ref float bestScore,
        ref Vector3 bestDir)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is BossBase3D boss && boss.IsActive && !boss.IsDefeated)
            {
                EvaluateTarget(boss.GlobalPosition + Vector3.Up * 0.9f, spawnPos, forward, ref bestScore, ref bestDir);
            }
            else if (child is EnemyPatrol3D enemy && enemy.Visible)
            {
                EvaluateTarget(enemy.GlobalPosition + Vector3.Up * 0.45f, spawnPos, forward, ref bestScore, ref bestDir);
            }
            else if (child is ShellEnemy3D shell && shell.Visible)
            {
                EvaluateTarget(shell.GlobalPosition + Vector3.Up * 0.45f, spawnPos, forward, ref bestScore, ref bestDir);
            }

            if (child.GetChildCount() > 0 && child is not PlayerController3D)
            {
                CheckAimCandidateInSubtree(child, spawnPos, forward, ref bestScore, ref bestDir);
            }
        }
    }

    private static void EvaluateTarget(
        Vector3 targetCenter,
        Vector3 spawnPos,
        Vector3 forward,
        ref float bestScore,
        ref Vector3 bestDir)
    {
        Vector3 toTarget = targetCenter - spawnPos;
        float dist = toTarget.Length();
        if (dist < 0.8f || dist > AimAssistRange)
        {
            return;
        }

        Vector3 flatToTarget = new(toTarget.X, 0f, toTarget.Z);
        if (flatToTarget.LengthSquared() < 0.001f)
        {
            return;
        }

        float dot = forward.Dot(flatToTarget.Normalized());
        if (dot < AimAssistMinDot)
        {
            return;
        }

        float score = dot * (1.2f - dist / (AimAssistRange * 2f));
        if (score > bestScore)
        {
            bestScore = score;
            Vector3 normalized = toTarget.Normalized();
            normalized.Y = Mathf.Clamp(normalized.Y, -0.35f, 0.48f);
            bestDir = normalized.Normalized();
        }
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
