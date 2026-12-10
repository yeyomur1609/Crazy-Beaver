#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 3 (Cumbres Heladas): Guardián Glacial.
/// Telegrafía y fija la dirección antes de cada deslizamiento veloz, frena antes de exponer
/// su punto débil (para nunca anunciar vulnerabilidad mientras embiste) y respeta los bordes de la pista.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class FrostRexBoss3D : BossBase3D
{
    private enum State
    {
        PrepareSlide,
        SlideWindup,
        IceSlide,
        BrakeToRecover,
        Recover
    }

    [Export(PropertyHint.Range, "4.0,18.0,0.5")] public float SlideSpeed { get; set; } = 9.5f;
    [Export(PropertyHint.Range, "1.0,4.5,0.1")] public float VulnerableDuration { get; set; } = 2.6f;

    private State _state = State.PrepareSlide;
    private float _stateTimer = 0.9f;
    private Vector3 _slideDir = Vector3.Forward;
    private int _slidesRemaining = 2;

    public override void ResetBoss()
    {
        base.ResetBoss();
        _state = State.PrepareSlide;
        _stateTimer = 0.9f;
        _slidesRemaining = 2;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Rotation = Vector3.Zero;
        }
    }

    protected override void OnDamaged()
    {
        _state = State.PrepareSlide;
        _stateTimer = 1.15f;
        _slidesRemaining = IsEnraged ? 3 : 2;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Rotation = Vector3.Zero;
        }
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
        float mult = IsEnraged ? 1.26f : 1.0f;

        switch (_state)
        {
            case State.PrepareSlide:
                vel.X = 0f;
                vel.Z = 0f;
                RotateTowardPlayer(dt, 9f);
                LerpVisual(Vector3.One, 0f, dt);
                if (_stateTimer <= 0f)
                {
                    LockSlideDirection();
                    _state = State.SlideWindup;
                    _stateTimer = 0.34f;
                }
                break;

            case State.SlideWindup:
                vel.X = 0f;
                vel.Z = 0f;
                LerpVisual(new Vector3(1.16f, 0.78f, 1.16f), 0.18f, dt * 2.5f);
                if (_stateTimer <= 0f)
                {
                    _state = State.IceSlide;
                    _stateTimer = 1.2f;
                }
                break;

            case State.IceSlide:
                vel.X = _slideDir.X * SlideSpeed * mult;
                vel.Z = _slideDir.Z * SlideSpeed * mult;
                LerpVisual(new Vector3(1.06f, 0.84f, 1.12f), -0.14f, dt * 2f);
                VisualNode?.RotateY(dt * 12f);

                if (IsOnWall() || !HasFloorAhead(_slideDir, 1.85f) || _stateTimer <= 0f)
                {
                    _slidesRemaining--;
                    if (_slidesRemaining > 0)
                    {
                        vel.X *= 0.25f;
                        vel.Z *= 0.25f;
                        _state = State.PrepareSlide;
                        _stateTimer = 0.6f;
                    }
                    else
                    {
                        _state = State.BrakeToRecover;
                        _stateTimer = 0.65f;
                    }
                }
                break;

            case State.BrakeToRecover:
                vel.X = Mathf.MoveToward(vel.X, 0f, 24f * dt);
                vel.Z = Mathf.MoveToward(vel.Z, 0f, 24f * dt);
                LerpVisual(new Vector3(1.08f, 0.90f, 1.08f), 0f, dt);

                float horizSpeedSq = vel.X * vel.X + vel.Z * vel.Z;
                if (horizSpeedSq <= 3.0f || _stateTimer <= 0f)
                {
                    vel.X = 0f;
                    vel.Z = 0f;
                    _state = State.Recover;
                    _stateTimer = VulnerableDuration;
                    SetVulnerable(true);
                }
                break;

            case State.Recover:
                vel.X = 0f;
                vel.Z = 0f;
                LerpVisual(new Vector3(1.05f, 0.92f, 1.05f), 0.1f, dt);
                UpdateVulnerableBeacon(_stateTimer);
                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _slidesRemaining = IsEnraged ? 3 : 2;
                    _state = State.PrepareSlide;
                    _stateTimer = 0.75f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }

    private void LockSlideDirection()
    {
        if (TargetPlayer != null)
        {
            Vector3 d = TargetPlayer.GlobalPosition - GlobalPosition;
            d.Y = 0f;
            _slideDir = d.LengthSquared() > 0.001f ? d.Normalized() : -GlobalTransform.Basis.Z;
            float yaw = Mathf.Atan2(-_slideDir.X, -_slideDir.Z);
            GlobalRotation = new Vector3(GlobalRotation.X, yaw, GlobalRotation.Z);
        }
    }

    private void LerpVisual(Vector3 scale, float pitchRad, float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float w = 1f - Mathf.Exp(-14f * dt);
        VisualNode.Scale = VisualNode.Scale.Lerp(scale, w);
        VisualNode.Rotation = new Vector3(
            Mathf.LerpAngle(VisualNode.Rotation.X, pitchRad, w),
            _state == State.IceSlide ? VisualNode.Rotation.Y : Mathf.LerpAngle(VisualNode.Rotation.Y, 0f, w),
            VisualNode.Rotation.Z);
    }
}
