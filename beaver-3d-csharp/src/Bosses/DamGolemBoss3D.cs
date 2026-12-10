#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 1 (Valle del Bosque): Gólem de Presa.
/// Alterna persecución / embestida y salto sísmico, quedando vulnerable tras el impacto.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class DamGolemBoss3D : BossBase3D
{
    private enum State
    {
        Wait,
        Charge,
        Leap,
        VulnerableRest
    }

    [Export(PropertyHint.Range, "3.0,15.0,0.5")] public float ChargeSpeed { get; set; } = 6.5f;
    [Export(PropertyHint.Range, "1.0,4.0,0.1")] public float VulnerableDuration { get; set; } = 2.6f;

    private State _state = State.Wait;
    private float _stateTimer = 0.8f;
    private Vector3 _chargeDir = Vector3.Forward;

    public override void ResetBoss()
    {
        base.ResetBoss();
        _state = State.Wait;
        _stateTimer = 0.8f;
    }

    protected override void OnDamaged()
    {
        _state = State.Wait;
        _stateTimer = 0.9f;
    }

    protected override void UpdateBossAI(float dt)
    {
        Vector3 vel = Velocity;
        if (!IsOnFloor())
        {
            vel.Y -= Gravity * dt;
        }
        else if (vel.Y < 0f)
        {
            vel.Y = 0f;
        }

        _stateTimer -= dt;
        float speedMult = IsEnraged ? 1.32f : 1.0f;

        switch (_state)
        {
            case State.Wait:
                vel.X = 0f;
                vel.Z = 0f;
                RotateTowardPlayer(dt);
                if (_stateTimer <= 0f)
                {
                    StartCharge();
                }
                break;

            case State.Charge:
                vel.X = _chargeDir.X * ChargeSpeed * speedMult;
                vel.Z = _chargeDir.Z * ChargeSpeed * speedMult;
                if (IsOnWall() || _stateTimer <= 0f)
                {
                    _state = State.Leap;
                    _stateTimer = 1.4f;
                    vel.Y = 10.5f;
                    vel.X *= 0.45f;
                    vel.Z *= 0.45f;
                }
                break;

            case State.Leap:
                if (IsOnFloor() && vel.Y <= 0f && _stateTimer < 1.25f)
                {
                    vel.X = 0f;
                    vel.Z = 0f;
                    _state = State.VulnerableRest;
                    _stateTimer = VulnerableDuration;
                    SetVulnerable(true);
                }
                break;

            case State.VulnerableRest:
                vel.X = 0f;
                vel.Z = 0f;
                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _state = State.Wait;
                    _stateTimer = IsEnraged ? 0.5f : 0.85f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }

    private void StartCharge()
    {
        if (TargetPlayer != null)
        {
            Vector3 d = TargetPlayer.GlobalPosition - GlobalPosition;
            d.Y = 0f;
            _chargeDir = d.LengthSquared() > 0.001f ? d.Normalized() : Vector3.Forward;
        }

        _state = State.Charge;
        _stateTimer = 1.35f;
    }
}
