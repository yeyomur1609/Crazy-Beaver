#nullable enable

using Beaver3D.Bosses;
using Beaver3D.Data;
using Beaver3D.Enemies;
using Beaver3D.World;
using Godot;

namespace Beaver3D.PowerUps;

/// <summary>
/// Proyectil unificado para habilidades a distancia de power-ups (Filo Espiritual, Escarcha, etc.).
/// Siempre se destruye al chocar con geometría sólida, bloques o enemigos.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpProjectile3D : Area3D
{
    [Export(PropertyHint.Range, "1.0,40.0,0.5")] public float Speed { get; set; } = 16f;
    [Export(PropertyHint.Range, "0.1,5.0,0.1")] public float Lifetime { get; set; } = 1.25f;
    [Export] public PowerUpType ElementType { get; set; } = PowerUpType.SpiritEdge;
    [Export(PropertyHint.Range, "0.5,6.0,0.2")] public float FreezeDuration { get; set; } = 2.8f;

    private Vector3 _direction = Vector3.Forward;
    private Node3D? _visual;
    private float _remainingLifetime;
    private bool _launched;
    private bool _spent;

    public override void _Ready()
    {
        _visual = GetNodeOrNull<Node3D>("Core") ?? GetNodeOrNull<Node3D>("Visual");
        BodyEntered += OnBodyEntered;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_launched || _spent)
        {
            return;
        }

        float dt = (float)delta;
        GlobalPosition += _direction * Speed * dt;

        if (IsInstanceValid(_visual) && _visual != null)
        {
            if (ElementType == PowerUpType.FrostTail)
            {
                _visual.RotateZ(dt * 8.5f);
            }
            else if (ElementType == PowerUpType.SpiritEdge)
            {
                _visual.RotateY(dt * 10.0f);
            }
        }

        _remainingLifetime -= dt;
        if (_remainingLifetime <= 0f)
        {
            QueueFree();
        }
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
    }

    public void Launch(Vector3 worldPosition, Vector3 direction, PowerUpType elementType)
    {
        GlobalPosition = worldPosition;
        ElementType = elementType;
        _direction = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector3.Forward;
        _remainingLifetime = Lifetime;
        _launched = true;

        Vector3 upAxis = Mathf.Abs(_direction.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
        LookAt(GlobalPosition + _direction, upAxis);
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_spent)
        {
            return;
        }

        bool consumed = false;
        switch (body)
        {
            case BossBase3D boss:
                boss.ReceiveProjectileHit(this, ElementType);
                consumed = true;
                break;

            case EnemyPatrol3D enemy:
                if (ElementType == PowerUpType.FrostTail)
                {
                    enemy.FreezeTemporarily(FreezeDuration);
                }
                else
                {
                    enemy.DefeatByPowerAttack(this);
                }

                consumed = true;
                break;

            case ShellEnemy3D shell:
                if (ElementType == PowerUpType.FrostTail)
                {
                    shell.FreezeTemporarily(FreezeDuration);
                }
                else
                {
                    shell.StrikeByPowerAttack(this);
                }

                consumed = true;
                break;

            case BrickBlock3D block:
                block.StrikeFromPowerProjectile();
                consumed = true;
                break;

            case CollisionObject3D collision when collision.GetCollisionLayerValue(1):
                consumed = true;
                break;
        }

        if (consumed)
        {
            _spent = true;
            SetDeferred(Area3D.PropertyName.Monitoring, false);
            QueueFree();
        }
    }
}
