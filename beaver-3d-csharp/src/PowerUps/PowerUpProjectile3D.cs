#nullable enable

using Beaver3D.Bosses;
using Beaver3D.Data;
using Beaver3D.Enemies;
using Beaver3D.World;
using Godot;

namespace Beaver3D.PowerUps;

/// <summary>
/// Proyectil unificado para habilidades a distancia de power-ups (Filo Espiritual, Escarcha, etc.).
/// Siempre se destruye al chocar con geometría sólida o bloques, aunque no puedan romperse.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PowerUpProjectile3D : Area3D
{
    [Export(PropertyHint.Range, "1.0,40.0,0.5")] public float Speed { get; set; } = 16f;
    [Export(PropertyHint.Range, "0.1,5.0,0.1")] public float Lifetime { get; set; } = 1.25f;
    [Export] public PowerUpType ElementType { get; set; } = PowerUpType.SpiritEdge;
    [Export(PropertyHint.Range, "0.5,6.0,0.2")] public float FreezeDuration { get; set; } = 2.5f;

    private Vector3 _direction = Vector3.Forward;
    private float _remainingLifetime;
    private bool _launched;
    private bool _spent;

    public override void _Ready()
    {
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
        LookAt(GlobalPosition + _direction, Vector3.Up);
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
                shell.StrikeByPowerAttack(this);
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
