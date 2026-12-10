#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 2 (Ciudad Nocturna): Centinela de la Grieta.
/// Orbita alrededor del centro, telegrafía su picada hacia una posición fija en el suelo
/// y desciende a altura saltable al quedar vulnerable (acepta proyectiles Espirituales).
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class NocturneSentinelBoss3D : BossBase3D
{
    private enum State
    {
        OrbitSweep,
        DiveTelegraph,
        DiveAttack,
        VulnerableHover
    }

    [Export(PropertyHint.Range, "3.0,15.0,0.5")] public float OrbitSpeed { get; set; } = 6.0f;
    [Export(PropertyHint.Range, "1.0,4.5,0.1")] public float VulnerableDuration { get; set; } = 2.8f;

    private State _state = State.OrbitSweep;
    private float _stateTimer = 2.2f;
    private float _orbitAngle;
    private Vector3 _lockedDiveTarget;

    public override void _Ready()
    {
        AllowArmoredProjectileDamage = true;
        base._Ready();
    }

    public override void ResetBoss()
    {
        base.ResetBoss();
        _state = State.OrbitSweep;
        _stateTimer = 2.2f;
        _orbitAngle = 0f;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Rotation = Vector3.Zero;
        }
    }

    protected override void OnDamaged()
    {
        _state = State.OrbitSweep;
        _stateTimer = IsEnraged ? 1.75f : 2.25f;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Rotation = Vector3.Zero;
        }
    }

    protected override void UpdateBossAI(float dt)
    {
        _stateTimer -= dt;
        float speedMult = IsEnraged ? 1.32f : 1.0f;
        Vector3 vel = Velocity;

        switch (_state)
        {
            case State.OrbitSweep:
                float angularRate = (OrbitSpeed * speedMult) / 5.2f;
                _orbitAngle += dt * angularRate;
                Vector3 orbitTarget = SpawnPosition + new Vector3(
                    Mathf.Cos(_orbitAngle) * 5.2f,
                    1.65f,
                    Mathf.Sin(_orbitAngle) * 5.2f);
                Vector3 toOrbit = orbitTarget - GlobalPosition;
                vel = toOrbit.LengthSquared() > 0.01f
                    ? toOrbit.Normalized() * Mathf.Min(OrbitSpeed * speedMult, toOrbit.Length() / Mathf.Max(dt, 0.001f))
                    : Vector3.Zero;
                RotateTowardPlayer(dt, 8f);
                LerpTilt(0f, Vector3.One, dt);

                if (_stateTimer <= 0f)
                {
                    _lockedDiveTarget = TargetPlayer != null
                        ? new Vector3(TargetPlayer.GlobalPosition.X, SpawnPosition.Y + 0.12f, TargetPlayer.GlobalPosition.Z)
                        : SpawnPosition + Vector3.Up * 0.12f;
                    _state = State.DiveTelegraph;
                    _stateTimer = IsEnraged ? 0.36f : 0.46f;
                }
                break;

            case State.DiveTelegraph:
                // Hover aloft and pulse upward before locking straight-line dive.
                vel = Vector3.Up * 1.4f;
                RotateTowardPoint(_lockedDiveTarget, dt, 14f);
                LerpTilt(0.28f, new Vector3(1.12f, 0.88f, 1.12f), dt * 2f);
                if (_stateTimer <= 0f)
                {
                    _state = State.DiveAttack;
                    _stateTimer = 1.1f;
                }
                break;

            case State.DiveAttack:
                Vector3 toDive = _lockedDiveTarget - GlobalPosition;
                if (toDive.LengthSquared() > 0.08f)
                {
                    vel = toDive.Normalized() * (OrbitSpeed * 1.55f * speedMult);
                }

                LerpTilt(-0.32f, new Vector3(0.88f, 1.18f, 0.88f), dt * 2f);

                if (_stateTimer <= 0f || IsOnFloor() || toDive.LengthSquared() <= 0.35f)
                {
                    vel = Vector3.Zero;
                    _state = State.VulnerableHover;
                    _stateTimer = VulnerableDuration;
                    SetVulnerable(true);
                }
                break;

            case State.VulnerableHover:
                float desiredHoverY = SpawnPosition.Y + 0.12f;
                float heightError = desiredHoverY - GlobalPosition.Y;
                float descendY = Mathf.Abs(heightError) > 0.04f
                    ? Mathf.Clamp(heightError * 7.0f, -7.5f, 3.0f)
                    : 0f;
                vel = new Vector3(0f, descendY, 0f);
                LerpTilt(0f, new Vector3(1.04f, 0.94f, 1.04f), dt);
                UpdateVulnerableBeacon(_stateTimer);

                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _state = State.OrbitSweep;
                    _stateTimer = IsEnraged ? 1.85f : 2.3f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }

    private void RotateTowardPoint(Vector3 point, float dt, float turnSpeed)
    {
        Vector3 dir = point - GlobalPosition;
        dir.Y = 0f;
        if (dir.LengthSquared() < 0.001f)
        {
            return;
        }

        float targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
        float yaw = Mathf.LerpAngle(GlobalRotation.Y, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
        GlobalRotation = new Vector3(GlobalRotation.X, yaw, GlobalRotation.Z);
    }

    private void LerpTilt(float pitchRad, Vector3 targetScale, float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float w = 1f - Mathf.Exp(-14f * dt);
        VisualNode.Scale = VisualNode.Scale.Lerp(targetScale, w);
        VisualNode.Rotation = new Vector3(
            Mathf.LerpAngle(VisualNode.Rotation.X, pitchRad, w),
            VisualNode.Rotation.Y,
            VisualNode.Rotation.Z);
    }
}
