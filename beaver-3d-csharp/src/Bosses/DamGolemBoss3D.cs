#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 1 (Valle del Bosque): Gólem de Presa.
/// Alterna seguimiento, telegrafiado de embestida (retroceso/agachado), carga con detección de bordes,
/// salto sísmico y descanso vulnerable con aviso previo de fin.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class DamGolemBoss3D : BossBase3D
{
    private enum State
    {
        Wait,
        ChargeWindup,
        Charge,
        LeapPrep,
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
        _stateTimer = 1.2f;
        ResetVisualPose();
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
        float speedMult = IsEnraged ? 1.30f : 1.0f;

        switch (_state)
        {
            case State.Wait:
                vel.X = 0f;
                vel.Z = 0f;
                RotateTowardPlayer(dt);
                LerpVisualPose(Vector3.One, Vector3.Zero, dt);
                if (_stateTimer <= 0f)
                {
                    LockChargeDirection();
                    _state = State.ChargeWindup;
                    _stateTimer = IsEnraged ? 0.34f : 0.44f;
                }
                break;

            case State.ChargeWindup:
                vel.X = 0f;
                vel.Z = 0f;
                // Crouch and tilt back to signal committed charge lane
                LerpVisualPose(new Vector3(1.14f, 0.80f, 1.12f), new Vector3(0.24f, 0f, 0f), dt * 2f);
                if (_stateTimer <= 0f)
                {
                    _state = State.Charge;
                    _stateTimer = 1.35f;
                }
                break;

            case State.Charge:
                vel.X = _chargeDir.X * ChargeSpeed * speedMult;
                vel.Z = _chargeDir.Z * ChargeSpeed * speedMult;
                LerpVisualPose(new Vector3(0.92f, 1.06f, 1.12f), new Vector3(-0.22f, 0f, 0f), dt * 2f);

                if (IsOnWall() || !HasFloorAhead(_chargeDir, 1.85f) || _stateTimer <= 0f)
                {
                    vel.X = 0f;
                    vel.Z = 0f;
                    _state = State.LeapPrep;
                    _stateTimer = 0.28f;
                }
                break;

            case State.LeapPrep:
                vel.X = 0f;
                vel.Z = 0f;
                LerpVisualPose(new Vector3(1.20f, 0.72f, 1.20f), Vector3.Zero, dt * 3f);
                if (_stateTimer <= 0f)
                {
                    _state = State.Leap;
                    _stateTimer = 1.4f;
                    vel.Y = 10.5f;
                    Vector3 hopDir = HasFloorAhead(_chargeDir, 2.5f) ? _chargeDir : Vector3.Zero;
                    vel.X = hopDir.X * ChargeSpeed * 0.42f;
                    vel.Z = hopDir.Z * ChargeSpeed * 0.42f;
                }
                break;

            case State.Leap:
                LerpVisualPose(new Vector3(0.88f, 1.16f, 0.88f), Vector3.Zero, dt * 2f);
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
                LerpVisualPose(new Vector3(1.06f, 0.88f, 1.06f), new Vector3(0.14f, 0f, 0f), dt);
                UpdateVulnerableBeacon(_stateTimer);
                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _state = State.Wait;
                    _stateTimer = IsEnraged ? 0.55f : 0.85f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }

    private void LockChargeDirection()
    {
        if (TargetPlayer != null)
        {
            Vector3 d = TargetPlayer.GlobalPosition - GlobalPosition;
            d.Y = 0f;
            _chargeDir = d.LengthSquared() > 0.001f ? d.Normalized() : -GlobalTransform.Basis.Z;
            float targetYaw = Mathf.Atan2(-_chargeDir.X, -_chargeDir.Z);
            GlobalRotation = new Vector3(GlobalRotation.X, targetYaw, GlobalRotation.Z);
        }
    }

    private void LerpVisualPose(Vector3 targetScale, Vector3 targetRotation, float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float w = 1f - Mathf.Exp(-14f * dt);
        VisualNode.Scale = VisualNode.Scale.Lerp(targetScale, w);
        VisualNode.Rotation = new Vector3(
            Mathf.LerpAngle(VisualNode.Rotation.X, targetRotation.X, w),
            VisualNode.Rotation.Y,
            VisualNode.Rotation.Z);
    }

    private void ResetVisualPose()
    {
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Rotation = Vector3.Zero;
        }
    }
}
