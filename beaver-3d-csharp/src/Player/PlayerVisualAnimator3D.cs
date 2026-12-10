#nullable enable

using System;
using System.Collections.Generic;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Controla animaciones del rig activo (clips de AnimationPlayer si existen, o squash/stretch procedural),
/// además del aura del power-up activo y parpadeo de invulnerabilidad.
/// Se vincula de forma explícita mediante BindRig() desde PlayerController3D.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PlayerVisualAnimator3D : Node3D
{
    [ExportGroup("Animation Names")]
    [Export] public string IdleAnimation { get; set; } = "idle";
    [Export] public string RunAnimation { get; set; } = "run";
    [Export] public string JumpAnimation { get; set; } = "jump";
    [Export] public string FallAnimation { get; set; } = "fall";
    [Export] public string DashAnimation { get; set; } = "dash";
    [Export] public string BounceAnimation { get; set; } = "bounce";

    [ExportGroup("Playback")]
    [Export(PropertyHint.Range, "0.0,0.5,0.01")] public float BlendTime { get; set; } = 0.12f;
    [Export(PropertyHint.Range, "0.0,2.0,0.05")] public float RunSpeedThreshold { get; set; } = 0.25f;

    private readonly HashSet<string> _warnedMissingAnimations = new(StringComparer.Ordinal);
    private PlayerController3D? _controller;
    private PowerUpHandler? _powerUpHandler;
    private CharacterRig3D? _rig;
    private AnimationPlayer? _animationPlayer;
    private MeshInstance3D? _auraNode;
    private Node3D? _bodyPivot;
    private Vector3 _basePivotScale = Vector3.One;
    private Vector3 _basePivotPos = Vector3.Zero;
    private string _currentAnimation = string.Empty;
    private bool _bounceActive;
    private float _bounceTimeRemaining;
    private float _proceduralTime;
    private float _blinkTimer;
    private bool _isInvulnerableVisual;
    private PowerUpDefinition? _activePowerUp;

    public void Bind(PlayerController3D controller, PowerUpHandler? powerUpHandler, CharacterRig3D? rig)
    {
        DisconnectHandlers();

        _controller = controller;
        _powerUpHandler = powerUpHandler;
        _rig = rig;
        _animationPlayer = rig?.AnimationPlayerNode;
        _auraNode = rig?.AuraMesh ?? GetNodeOrNull<MeshInstance3D>("SpiritAura");
        _bodyPivot = rig?.BodyPivot ?? rig;

        if (IsInstanceValid(_bodyPivot) && _bodyPivot != null)
        {
            _basePivotScale = _bodyPivot.Scale;
            _basePivotPos = _bodyPivot.Position;
        }

        if (_controller != null)
        {
            _controller.Jumped += OnJumped;
            _controller.Dashed += OnDashed;
            _controller.Bounced += OnBounced;
        }

        if (_powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged += OnPowerUpChanged;
            _powerUpHandler.InvulnerabilityChanged += OnInvulnerabilityChanged;
            _activePowerUp = _powerUpHandler.ActivePowerUp;
        }

        if (IsInstanceValid(_animationPlayer) && _animationPlayer != null)
        {
            _animationPlayer.AnimationFinished += OnAnimationFinished;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        UpdateAura(dt);
        UpdateInvulnerabilityBlink(dt);

        if (!IsInstanceValid(_controller) || _controller == null)
        {
            return;
        }

        if (IsInstanceValid(_animationPlayer) && _animationPlayer != null)
        {
            UpdateClipPlayback(dt);
        }
        else
        {
            UpdateProceduralMotion(dt);
        }
    }

    public override void _ExitTree()
    {
        DisconnectHandlers();
    }

    private void DisconnectHandlers()
    {
        if (IsInstanceValid(_controller) && _controller != null)
        {
            _controller.Jumped -= OnJumped;
            _controller.Dashed -= OnDashed;
            _controller.Bounced -= OnBounced;
        }

        if (IsInstanceValid(_powerUpHandler) && _powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged -= OnPowerUpChanged;
            _powerUpHandler.InvulnerabilityChanged -= OnInvulnerabilityChanged;
        }

        if (IsInstanceValid(_animationPlayer) && _animationPlayer != null)
        {
            _animationPlayer.AnimationFinished -= OnAnimationFinished;
        }
    }

    private void UpdateClipPlayback(float dt)
    {
        if (_controller == null || _animationPlayer == null)
        {
            return;
        }

        if (_controller.IsDashing)
        {
            PlayAnimation(DashAnimation);
            return;
        }

        if (_bounceActive)
        {
            _bounceTimeRemaining = Mathf.Max(0f, _bounceTimeRemaining - dt);
            if (_animationPlayer.IsPlaying() && _currentAnimation == BounceAnimation && _bounceTimeRemaining > 0f)
            {
                return;
            }

            _bounceActive = false;
        }

        if (!_controller.IsOnFloor())
        {
            PlayAnimation(_controller.Velocity.Y > 0.1f ? JumpAnimation : FallAnimation);
            return;
        }

        Vector2 horizontal = new(_controller.Velocity.X, _controller.Velocity.Z);
        PlayAnimation(horizontal.Length() > RunSpeedThreshold ? RunAnimation : IdleAnimation);
    }

    private void UpdateProceduralMotion(float dt)
    {
        if (!IsInstanceValid(_bodyPivot) || _bodyPivot == null || _controller == null)
        {
            return;
        }

        _proceduralTime += dt;
        Vector3 targetScale = _basePivotScale;
        Vector3 targetPos = _basePivotPos;

        Vector2 horizontal = new(_controller.Velocity.X, _controller.Velocity.Z);
        float speed = horizontal.Length();

        if (_controller.IsDashing)
        {
            targetScale = new Vector3(_basePivotScale.X * 0.88f, _basePivotScale.Y * 0.85f, _basePivotScale.Z * 1.24f);
        }
        else if (!_controller.IsOnFloor())
        {
            float stretch = Mathf.Clamp(_controller.Velocity.Y * 0.015f, -0.14f, 0.18f);
            targetScale = new Vector3(
                _basePivotScale.X * (1f - stretch * 0.5f),
                _basePivotScale.Y * (1f + stretch),
                _basePivotScale.Z * (1f - stretch * 0.5f));
        }
        else if (speed > RunSpeedThreshold)
        {
            float bob = Mathf.Abs(Mathf.Sin(_proceduralTime * 13f)) * 0.06f;
            targetPos += new Vector3(0f, bob, 0f);
            float squash = Mathf.Sin(_proceduralTime * 26f) * 0.04f;
            targetScale = new Vector3(_basePivotScale.X * (1f + squash), _basePivotScale.Y * (1f - squash), _basePivotScale.Z);
        }
        else
        {
            float breath = Mathf.Sin(_proceduralTime * 3.0f) * 0.02f;
            targetScale = new Vector3(_basePivotScale.X * (1f - breath * 0.5f), _basePivotScale.Y * (1f + breath), _basePivotScale.Z);
        }

        float w = 1f - Mathf.Exp(-16f * dt);
        _bodyPivot.Scale = _bodyPivot.Scale.Lerp(targetScale, w);
        _bodyPivot.Position = _bodyPivot.Position.Lerp(targetPos, w);
    }

    private void UpdateAura(float dt)
    {
        if (!IsInstanceValid(_auraNode) || _auraNode == null)
        {
            return;
        }

        _proceduralTime += dt;
        bool active = _activePowerUp != null && _activePowerUp.PowerType != PowerUpType.None;
        _auraNode.Visible = active;
        if (!active || _activePowerUp == null)
        {
            return;
        }

        float pulse = 1f + Mathf.Sin(_proceduralTime * 4.4f) * 0.05f;
        _auraNode.Scale = Vector3.One * pulse;

        if (_auraNode.MaterialOverride is ShaderMaterial shaderMat)
        {
            shaderMat.SetShaderParameter("energy_color", _activePowerUp.AccentColor);
        }
        else if (_auraNode.MaterialOverride is StandardMaterial3D stdMat)
        {
            stdMat.AlbedoColor = new Color(_activePowerUp.AccentColor, 0.28f);
            stdMat.Emission = _activePowerUp.AccentColor;
        }
    }

    private void UpdateInvulnerabilityBlink(float dt)
    {
        if (!_isInvulnerableVisual)
        {
            if (!Visible)
            {
                Visible = true;
            }

            return;
        }

        _blinkTimer += dt;
        Visible = Mathf.FloorToInt(_blinkTimer * 16f) % 2 == 0;
    }

    private void OnJumped()
    {
        _bounceActive = false;
        PlayAnimation(JumpAnimation, restart: true);
    }

    private void OnDashed(Vector3 _)
    {
        _bounceActive = false;
        PlayAnimation(DashAnimation, restart: true);
    }

    private void OnBounced(float _)
    {
        _bounceActive = PlayAnimation(BounceAnimation, restart: true);
        _bounceTimeRemaining = _bounceActive && IsInstanceValid(_animationPlayer) && _animationPlayer != null
            ? Mathf.Max(0f, (float)_animationPlayer.GetAnimation(new StringName(BounceAnimation)).Length)
            : 0f;
    }

    private void OnPowerUpChanged(PowerUpDefinition? activePower, PowerUpDefinition? _)
    {
        _activePowerUp = activePower;
    }

    private void OnInvulnerabilityChanged(bool invulnerable)
    {
        _isInvulnerableVisual = invulnerable;
        _blinkTimer = 0f;
        if (!invulnerable)
        {
            Visible = true;
        }
    }

    private void OnAnimationFinished(StringName animationName)
    {
        if (animationName.ToString() == BounceAnimation)
        {
            _bounceActive = false;
            _bounceTimeRemaining = 0f;
        }
    }

    private bool PlayAnimation(string animationName, bool restart = false)
    {
        if (!IsInstanceValid(_animationPlayer) || _animationPlayer == null || string.IsNullOrWhiteSpace(animationName))
        {
            return false;
        }

        StringName animation = new(animationName);
        if (!_animationPlayer.HasAnimation(animation))
        {
            if (_warnedMissingAnimations.Add(animationName))
            {
                GD.PushWarning($"{nameof(PlayerVisualAnimator3D)} '{Name}': clip '{animationName}' no existe.");
            }

            return false;
        }

        if (!restart && _currentAnimation == animationName)
        {
            return true;
        }

        _animationPlayer.Play(animation, BlendTime);
        _currentAnimation = animationName;
        return true;
    }
}
