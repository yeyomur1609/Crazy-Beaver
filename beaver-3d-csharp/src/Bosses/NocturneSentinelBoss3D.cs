#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 2 (Ciudad Nocturna): Centinela de la Grieta.
/// Se desplaza por el perímetro lanzando barridos rápidos y desciende al centro vulnerable tras cada ciclo.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class NocturneSentinelBoss3D : BossBase3D
{
    private enum State
    {
        OrbitSweep,
        DiveAttack,
        VulnerableHover
    }

    [Export(PropertyHint.Range, "3.0,15.0,0.5")] public float OrbitSpeed { get; set; } = 6.0f;
    [Export(PropertyHint.Range, "1.0,4.5,0.1")] public float VulnerableDuration { get; set; } = 2.8f;

    private State _state = State.OrbitSweep;
    private float _stateTimer = 2.2f;
    private float _orbitAngle;

    public override void ResetBoss()
    {
        base.ResetBoss();
        _state = State.OrbitSweep;
        _stateTimer = 2.2f;
        _orbitAngle = 0f;
    }

    protected override void OnDamaged()
    {
        _state = State.OrbitSweep;
        _stateTimer = IsEnraged ? 1.7f : 2.2f;
    }

    protected override void UpdateBossAI(float dt)
    {
        _stateTimer -= dt;
        float speedMult = IsEnraged ? 1.35f : 1.0f;
        Vector3 vel = Velocity;

        switch (_state)
        {
            case State.OrbitSweep:
                _orbitAngle += dt * 1.9f * speedMult;
                Vector3 orbitTarget = SpawnPosition + new Vector3(Mathf.Cos(_orbitAngle) * 5.2f, 1.8f, Mathf.Sin(_orbitAngle) * 5.2f);
                Vector3 toOrbit = orbitTarget - GlobalPosition;
                vel = toOrbit.Normalized() * OrbitSpeed * speedMult;
                RotateTowardPlayer(dt, 8f);
                if (_stateTimer <= 0f)
                {
                    _state = State.DiveAttack;
                    _stateTimer = 1.15f;
                }
                break;

            case State.DiveAttack:
                if (TargetPlayer != null)
                {
                    Vector3 d = (TargetPlayer.GlobalPosition + Vector3.Up * 0.4f) - GlobalPosition;
                    vel = d.Normalized() * (OrbitSpeed * 1.45f * speedMult);
                }

                if (_stateTimer <= 0f || IsOnFloor())
                {
                    vel = Vector3.Zero;
                    _state = State.VulnerableHover;
                    _stateTimer = VulnerableDuration;
                    SetVulnerable(true);
                }
                break;

            case State.VulnerableHover:
                if (!IsOnFloor())
                {
                    vel = new Vector3(0f, -Gravity * 0.4f * dt, 0f);
                }
                else
                {
                    vel = Vector3.Zero;
                }

                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _state = State.OrbitSweep;
                    _stateTimer = IsEnraged ? 1.8f : 2.3f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }
}
