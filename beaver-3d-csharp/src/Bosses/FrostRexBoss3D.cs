#nullable enable

using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Jefe del Mundo 3 (Cumbres Heladas): Guardián Glacial.
/// Realiza deslizamientos rápidos por la pista de hielo hasta chocar o agotarse, quedando vulnerable.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class FrostRexBoss3D : BossBase3D
{
    private enum State
    {
        PrepareSlide,
        IceSlide,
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
    }

    protected override void OnDamaged()
    {
        _state = State.PrepareSlide;
        _stateTimer = 0.8f;
        _slidesRemaining = IsEnraged ? 3 : 2;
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
        float mult = IsEnraged ? 1.28f : 1.0f;

        switch (_state)
        {
            case State.PrepareSlide:
                vel.X = 0f;
                vel.Z = 0f;
                RotateTowardPlayer(dt, 9f);
                if (_stateTimer <= 0f)
                {
                    if (TargetPlayer != null)
                    {
                        Vector3 d = TargetPlayer.GlobalPosition - GlobalPosition;
                        d.Y = 0f;
                        _slideDir = d.LengthSquared() > 0.001f ? d.Normalized() : Vector3.Forward;
                    }

                    _state = State.IceSlide;
                    _stateTimer = 1.25f;
                }
                break;

            case State.IceSlide:
                vel.X = _slideDir.X * SlideSpeed * mult;
                vel.Z = _slideDir.Z * SlideSpeed * mult;
                if (IsOnWall() || _stateTimer <= 0f)
                {
                    _slidesRemaining--;
                    if (_slidesRemaining > 0)
                    {
                        _state = State.PrepareSlide;
                        _stateTimer = 0.45f;
                    }
                    else
                    {
                        _state = State.Recover;
                        _stateTimer = VulnerableDuration;
                        SetVulnerable(true);
                    }
                }
                break;

            case State.Recover:
                vel.X = Mathf.MoveToward(vel.X, 0f, 18f * dt);
                vel.Z = Mathf.MoveToward(vel.Z, 0f, 18f * dt);
                if (_stateTimer <= 0f)
                {
                    SetVulnerable(false);
                    _slidesRemaining = IsEnraged ? 3 : 2;
                    _state = State.PrepareSlide;
                    _stateTimer = 0.7f;
                }
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }
}
