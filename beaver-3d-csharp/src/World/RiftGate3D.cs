#nullable enable

using Beaver3D.Core;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.World;

/// <summary>
/// Portal de teletransporte dentro de un nivel. Orienta jugador y cámara al marcador de destino
/// y aplica enfriamiento post-llegada para evitar rebotes accidentales.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class RiftGate3D : Area3D
{
    private const float PostArrivalCooldownSeconds = 0.6f;
    private static readonly StringName InteractAction = "interact";

    [Export] public NodePath DestinationMarkerPath { get; set; } = new();
    [Export] public Label3D? PromptLabel { get; set; }
    [Export(PropertyHint.Range, "0.05,1.0,0.05")] public float FadeDuration { get; set; } = 0.22f;

    private PlayerController3D? _nearbyPlayer;
    private bool _isTransitioning;
    private float _cooldownTimer;

    public override void _Ready()
    {
        CollisionLayer = 8;
        CollisionMask = 2;
        PromptLabel ??= GetNodeOrNull<Label3D>("PromptLabel");
        if (PromptLabel != null)
        {
            PromptLabel.Text = "[E] ATRAVESAR";
            PromptLabel.Visible = false;
        }

        BodyEntered += OnBodyEntered;
        BodyExited += OnBodyExited;
    }

    public override void _Process(double delta)
    {
        if (_cooldownTimer > 0f)
        {
            _cooldownTimer = Mathf.Max(0f, _cooldownTimer - (float)delta);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_isTransitioning || _cooldownTimer > 0f || _nearbyPlayer == null
            || !@event.IsActionPressed(InteractAction) || !CanUsePortal())
        {
            return;
        }

        GetViewport()?.SetInputAsHandled();
        ExecuteTeleport(_nearbyPlayer);
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        BodyExited -= OnBodyExited;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body is not PlayerController3D player)
        {
            return;
        }

        _nearbyPlayer = player;
        if (IsInstanceValid(PromptLabel) && PromptLabel != null)
        {
            PromptLabel.Visible = true;
        }
    }

    private void OnBodyExited(Node3D body)
    {
        if (body != _nearbyPlayer)
        {
            return;
        }

        _nearbyPlayer = null;
        if (IsInstanceValid(PromptLabel) && PromptLabel != null)
        {
            PromptLabel.Visible = false;
        }
    }

    private void ExecuteTeleport(PlayerController3D player)
    {
        Node3D? destination = GetNodeOrNull<Node3D>(DestinationMarkerPath);
        if (!IsInstanceValid(destination) || destination == null)
        {
            GD.PushError($"{nameof(RiftGate3D)} '{Name}': DestinationMarkerPath '{DestinationMarkerPath}' inválido.");
            return;
        }

        _isTransitioning = true;
        _cooldownTimer = PostArrivalCooldownSeconds;
        player.SetControlEnabled(false);

        Vector3 destPos = destination.GlobalPosition;
        Vector3 arrivalForward = destination.GlobalTransform.Basis.Z;
        arrivalForward.Y = 0f;
        if (arrivalForward.LengthSquared() < 0.001f)
        {
            arrivalForward = Vector3.Back;
        }

        arrivalForward = arrivalForward.Normalized();
        float arrivalYaw = Mathf.Atan2(-arrivalForward.X, -arrivalForward.Z);

        if (SceneLoader.Instance != null)
        {
            SceneLoader.Instance.PlayTeleportFade(() =>
            {
                if (IsInstanceValid(player) && IsInstanceValid(destination))
                {
                    player.OnRespawned(destPos, arrivalForward);
                    player.CameraRig?.SnapToPosition(destPos, arrivalYaw);
                    player.SetControlEnabled(true);
                }

                _isTransitioning = false;
                _cooldownTimer = PostArrivalCooldownSeconds;
            }, FadeDuration);
        }
        else
        {
            player.OnRespawned(destPos, arrivalForward);
            player.CameraRig?.SnapToPosition(destPos, arrivalYaw);
            player.SetControlEnabled(true);
            _isTransitioning = false;
        }
    }

    private bool CanUsePortal()
    {
        if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
        {
            return !level.IsPaused && !level.IsGameOver && !level.IsLevelComplete;
        }

        return !GetTree().Paused;
    }
}
