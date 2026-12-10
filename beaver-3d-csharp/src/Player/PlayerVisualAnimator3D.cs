#nullable enable

using System;
using System.Collections.Generic;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Controla animaciones del rig activo (clips de AnimationPlayer con respaldo procedural),
/// squash/stretch expresivo, equipamiento visual diferenciado por Power-Up, orbe de reserva
/// y parpadeo de invulnerabilidad no destructivo (overlay emisivo sin ocultar la silueta).
/// Se vincula de forma explícita mediante Bind() desde PlayerController3D.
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
    private readonly List<MeshInstance3D> _bodyMeshes = new();
    private PlayerController3D? _controller;
    private PowerUpHandler? _powerUpHandler;
    private CharacterRig3D? _rig;
    private AnimationPlayer? _animationPlayer;
    private MeshInstance3D? _auraNode;
    private Node3D? _bodyPivot;

    private Node3D? _powerEquipRoot;
    private Node3D? _ironBarkGroup;
    private Node3D? _spiritEdgeGroup;
    private Node3D? _frostTailGroup;
    private Node3D? _reserveOrbAnchor;
    private MeshInstance3D? _reserveOrbMesh;
    private StandardMaterial3D? _reserveOrbMat;
    private StandardMaterial3D? _spiritBladeMat;
    private StandardMaterial3D? _hitOverlayMat;

    private Vector3 _basePivotScale = Vector3.One;
    private Vector3 _basePivotPos = Vector3.Zero;
    private Vector3 _baseAuraScale = Vector3.One;
    private Vector3 _impulseScaleOffset = Vector3.Zero;
    private float _impulsePitchOffset;

    private string _currentAnimation = string.Empty;
    private bool _bounceActive;
    private float _bounceTimeRemaining;
    private float _proceduralTime;
    private float _blinkTimer;
    private float _hitFlashTimer;
    private bool _isInvulnerableVisual;
    private PowerUpDefinition? _activePowerUp;
    private PowerUpDefinition? _reservePowerUp;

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

        if (IsInstanceValid(_auraNode) && _auraNode != null)
        {
            _baseAuraScale = _auraNode.Scale;
        }

        CacheBodyMeshes();
        BuildPowerEquipmentVisuals();
        if (IsInstanceValid(_rig) && _rig != null)
        {
            ApplyPlayerRenderLayer(_rig);
        }

        if (_controller != null)
        {
            _controller.Jumped += OnJumped;
            _controller.Landed += OnLanded;
            _controller.Dashed += OnDashed;
            _controller.Bounced += OnBounced;
            _controller.KnockedBack += OnKnockedBack;
        }

        if (_powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged += OnPowerUpChanged;
            _powerUpHandler.InvulnerabilityChanged += OnInvulnerabilityChanged;
            _powerUpHandler.AbilityUsed += OnAbilityUsed;
            _powerUpHandler.ReserveSwapped += OnReserveSwapped;
            _activePowerUp = _powerUpHandler.ActivePowerUp;
            _reservePowerUp = _powerUpHandler.ReservePowerUp;
        }

        if (IsInstanceValid(_animationPlayer) && _animationPlayer != null)
        {
            _animationPlayer.AnimationFinished += OnAnimationFinished;
        }

        RefreshAuraAppearance();
        RefreshEquipmentVisibility();
    }

    public void ResetPose()
    {
        _impulseScaleOffset = Vector3.Zero;
        _impulsePitchOffset = 0f;
        _bounceActive = false;
        _bounceTimeRemaining = 0f;
        _hitFlashTimer = 0f;

        if (IsInstanceValid(_bodyPivot) && _bodyPivot != null)
        {
            _bodyPivot.Scale = _basePivotScale;
            _bodyPivot.Position = _basePivotPos;
            _bodyPivot.Rotation = Vector3.Zero;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _proceduralTime += dt;

        if (_hitFlashTimer > 0f)
        {
            _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
        }

        UpdatePowerEquipment(dt);
        UpdateInvulnerabilityVisual(dt);

        if (!IsInstanceValid(_controller) || _controller == null)
        {
            return;
        }

        bool playedClip = IsInstanceValid(_animationPlayer)
            && _animationPlayer != null
            && UpdateClipPlayback(dt);

        if (!playedClip)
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
            _controller.Landed -= OnLanded;
            _controller.Dashed -= OnDashed;
            _controller.Bounced -= OnBounced;
            _controller.KnockedBack -= OnKnockedBack;
        }

        if (IsInstanceValid(_powerUpHandler) && _powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged -= OnPowerUpChanged;
            _powerUpHandler.InvulnerabilityChanged -= OnInvulnerabilityChanged;
            _powerUpHandler.AbilityUsed -= OnAbilityUsed;
            _powerUpHandler.ReserveSwapped -= OnReserveSwapped;
        }

        if (IsInstanceValid(_animationPlayer) && _animationPlayer != null)
        {
            _animationPlayer.AnimationFinished -= OnAnimationFinished;
        }
    }

    /// <summary>
    /// Mueve las mallas del personaje a la capa de render 2 para que la sombra blob (Decal, cull_mask = 1)
    /// solo se proyecte sobre el escenario y nunca sobre el propio personaje.
    /// </summary>
    private static void ApplyPlayerRenderLayer(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is VisualInstance3D visual)
            {
                visual.Layers = 2u;
            }

            if (child.GetChildCount() > 0)
            {
                ApplyPlayerRenderLayer(child);
            }
        }
    }

    private void CacheBodyMeshes()
    {
        _bodyMeshes.Clear();
        if (!IsInstanceValid(_bodyPivot) || _bodyPivot == null)
        {
            return;
        }

        CollectMeshes(_bodyPivot);
    }

    private void CollectMeshes(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child == _powerEquipRoot)
            {
                continue;
            }

            if (child is MeshInstance3D mesh)
            {
                _bodyMeshes.Add(mesh);
            }

            if (child.GetChildCount() > 0)
            {
                CollectMeshes(child);
            }
        }
    }

    private void BuildPowerEquipmentVisuals()
    {
        if (!IsInstanceValid(_bodyPivot) || _bodyPivot == null)
        {
            return;
        }

        if (IsInstanceValid(_powerEquipRoot) && _powerEquipRoot != null)
        {
            _powerEquipRoot.QueueFree();
        }

        _powerEquipRoot = new Node3D { Name = "PowerEquipmentRoot" };
        _bodyPivot.AddChild(_powerEquipRoot);

        // 1) IronBark: orbital armored bark-gold shield plates
        _ironBarkGroup = new Node3D { Name = "IronBarkVisual", Position = new Vector3(0f, 0.52f, 0f), Visible = false };
        StandardMaterial3D barkShieldMat = new()
        {
            AlbedoColor = new Color(0.95f, 0.72f, 0.22f, 1f),
            Metallic = 0.48f,
            Roughness = 0.34f,
            EmissionEnabled = true,
            Emission = new Color(0.42f, 0.26f, 0.04f, 1f)
        };
        for (int i = 0; i < 3; i++)
        {
            float angle = i * (Mathf.Tau / 3f);
            MeshInstance3D plate = new()
            {
                Position = new Vector3(Mathf.Cos(angle) * 0.56f, 0f, Mathf.Sin(angle) * 0.56f),
                Rotation = new Vector3(0f, -angle + Mathf.Pi * 0.5f, 0f),
                Mesh = new BoxMesh { Size = new Vector3(0.28f, 0.36f, 0.08f) },
                MaterialOverride = barkShieldMat
            };
            _ironBarkGroup.AddChild(plate);
        }
        _powerEquipRoot.AddChild(_ironBarkGroup);

        // 2) SpiritEdge: twin glowing spirit blades orbiting the sides
        _spiritEdgeGroup = new Node3D { Name = "SpiritEdgeVisual", Position = new Vector3(0f, 0.58f, 0f), Visible = false };
        _spiritBladeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.75f, 0.45f, 1.0f, 1f),
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = new Color(0.65f, 0.35f, 1.0f, 1f),
            EmissionEnergyMultiplier = 1.6f
        };
        for (int side = -1; side <= 1; side += 2)
        {
            MeshInstance3D blade = new()
            {
                Position = new Vector3(side * 0.52f, 0.04f, -0.05f),
                RotationDegrees = new Vector3(18f, 0f, side * -18f),
                Mesh = new PrismMesh { Size = new Vector3(0.14f, 0.56f, 0.24f) },
                MaterialOverride = _spiritBladeMat
            };
            _spiritEdgeGroup.AddChild(blade);
        }
        _powerEquipRoot.AddChild(_spiritEdgeGroup);

        // 3) FrostTail: high-contrast glacial prism shards + frosted halo ring
        _frostTailGroup = new Node3D { Name = "FrostTailVisual", Position = new Vector3(0f, 0.52f, 0f), Visible = false };
        StandardMaterial3D frostShardMat = new()
        {
            AlbedoColor = new Color(0.22f, 0.72f, 0.98f, 1f),
            Metallic = 0.22f,
            Roughness = 0.18f,
            EmissionEnabled = true,
            Emission = new Color(0.25f, 0.85f, 1.0f, 1f),
            EmissionEnergyMultiplier = 1.35f
        };
        MeshInstance3D ring = new()
        {
            Mesh = new TorusMesh { InnerRadius = 0.46f, OuterRadius = 0.54f, RingSegments = 14 },
            MaterialOverride = frostShardMat
        };
        _frostTailGroup.AddChild(ring);
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.Pi * 0.5f;
            MeshInstance3D shard = new()
            {
                Position = new Vector3(Mathf.Cos(angle) * 0.56f, 0.06f, Mathf.Sin(angle) * 0.56f),
                Rotation = new Vector3(0.3f, angle, 0.25f),
                Mesh = new PrismMesh { Size = new Vector3(0.16f, 0.32f, 0.16f) },
                MaterialOverride = frostShardMat
            };
            _frostTailGroup.AddChild(shard);
        }
        _powerEquipRoot.AddChild(_frostTailGroup);

        // 4) Reserve power-up shoulder orb indicator
        _reserveOrbAnchor = new Node3D { Name = "ReserveOrb", Position = new Vector3(0.38f, 1.05f, 0.22f), Visible = false };
        _reserveOrbMat = new StandardMaterial3D
        {
            AlbedoColor = Colors.Gold,
            Metallic = 0.3f,
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = Colors.Gold,
            EmissionEnergyMultiplier = 1.5f
        };
        _reserveOrbMesh = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f },
            MaterialOverride = _reserveOrbMat
        };
        _reserveOrbAnchor.AddChild(_reserveOrbMesh);
        _powerEquipRoot.AddChild(_reserveOrbAnchor);

        _hitOverlayMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1f, 1f, 1f, 0f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.45f, 0.35f, 1f),
            EmissionEnergyMultiplier = 1.5f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
    }

    private bool UpdateClipPlayback(float dt)
    {
        if (_controller == null || _animationPlayer == null)
        {
            return false;
        }

        if (_controller.IsDashing)
        {
            return PlayAnimation(DashAnimation);
        }

        if (_bounceActive)
        {
            _bounceTimeRemaining = Mathf.Max(0f, _bounceTimeRemaining - dt);
            if (_animationPlayer.IsPlaying() && _currentAnimation == BounceAnimation && _bounceTimeRemaining > 0f)
            {
                return true;
            }

            _bounceActive = false;
        }

        if (!_controller.IsOnFloor())
        {
            return PlayAnimation(_controller.Velocity.Y > 0.1f ? JumpAnimation : FallAnimation);
        }

        Vector2 horizontal = new(_controller.Velocity.X, _controller.Velocity.Z);
        return PlayAnimation(horizontal.Length() > RunSpeedThreshold ? RunAnimation : IdleAnimation);
    }

    private void UpdateProceduralMotion(float dt)
    {
        if (!IsInstanceValid(_bodyPivot) || _bodyPivot == null || _controller == null)
        {
            return;
        }

        Vector3 targetScale = _basePivotScale;
        Vector3 targetPos = _basePivotPos;
        float targetPitch = 0f;

        Vector2 horizontal = new(_controller.Velocity.X, _controller.Velocity.Z);
        float speed = horizontal.Length();

        if (_controller.IsDashing)
        {
            targetScale = new Vector3(_basePivotScale.X * 0.86f, _basePivotScale.Y * 0.86f, _basePivotScale.Z * 1.26f);
            targetPitch = -0.26f;
        }
        else if (!_controller.IsOnFloor())
        {
            float vertFactor = Mathf.Clamp(Mathf.Abs(_controller.Velocity.Y) * 0.014f, 0f, 0.18f);
            float glideFlare = _controller.IsGliding ? 0.08f : 0f;
            targetScale = new Vector3(
                _basePivotScale.X * (1f - vertFactor * 0.48f + glideFlare),
                _basePivotScale.Y * (1f + vertFactor - glideFlare * 0.4f),
                _basePivotScale.Z * (1f - vertFactor * 0.48f));
            targetPitch = _controller.Velocity.Y >= 0f ? -0.10f : (_controller.IsGliding ? 0.16f : 0.10f);
        }
        else if (speed > RunSpeedThreshold)
        {
            float stride = Mathf.Clamp(speed / 9.0f, 0.4f, 1.35f);
            float bob = Mathf.Abs(Mathf.Sin(_proceduralTime * 13f)) * 0.065f * stride;
            targetPos += new Vector3(0f, bob, 0f);
            float squash = Mathf.Sin(_proceduralTime * 26f) * 0.042f * stride;
            targetScale = new Vector3(
                _basePivotScale.X * (1f + squash * 0.7f),
                _basePivotScale.Y * (1f - squash),
                _basePivotScale.Z * (1f + squash * 0.7f));
            targetPitch = -0.09f * stride;
        }
        else
        {
            float breath = Mathf.Sin(_proceduralTime * 3.0f) * 0.024f;
            targetScale = new Vector3(
                _basePivotScale.X * (1f - breath * 0.5f),
                _basePivotScale.Y * (1f + breath),
                _basePivotScale.Z * (1f - breath * 0.5f));
        }

        // Decay impulse reactions smoothly
        float impulseDecay = 1f - Mathf.Exp(-18f * dt);
        _impulseScaleOffset = _impulseScaleOffset.Lerp(Vector3.Zero, impulseDecay);
        _impulsePitchOffset = Mathf.Lerp(_impulsePitchOffset, 0f, impulseDecay);

        targetScale += _impulseScaleOffset;
        targetPitch += _impulsePitchOffset;

        float w = 1f - Mathf.Exp(-18f * dt);
        _bodyPivot.Scale = _bodyPivot.Scale.Lerp(targetScale, w);
        _bodyPivot.Position = _bodyPivot.Position.Lerp(targetPos, w);
        _bodyPivot.Rotation = new Vector3(
            Mathf.LerpAngle(_bodyPivot.Rotation.X, targetPitch, w),
            _bodyPivot.Rotation.Y,
            _bodyPivot.Rotation.Z);
    }

    private void UpdatePowerEquipment(float dt)
    {
        if (IsInstanceValid(_auraNode) && _auraNode != null)
        {
            bool active = _activePowerUp != null && _activePowerUp.PowerType != PowerUpType.None;
            _auraNode.Visible = active;
            if (active)
            {
                float pulse = 1f + Mathf.Sin(_proceduralTime * 4.4f) * 0.05f;
                _auraNode.Scale = _baseAuraScale * pulse;
            }
        }

        if (IsInstanceValid(_ironBarkGroup) && _ironBarkGroup != null && _ironBarkGroup.Visible)
        {
            _ironBarkGroup.RotateY(dt * 2.2f);
        }

        if (IsInstanceValid(_spiritEdgeGroup) && _spiritEdgeGroup != null && _spiritEdgeGroup.Visible)
        {
            bool canFire = _powerUpHandler == null
                || _activePowerUp == null
                || _powerUpHandler.EnergyCurrent >= _activePowerUp.AttackCost;
            _spiritEdgeGroup.RotateY(dt * (canFire ? 3.8f : 1.3f));
            float s = canFire ? (1.0f + Mathf.Sin(_proceduralTime * 6f) * 0.06f) : 0.72f;
            _spiritEdgeGroup.Scale = Vector3.One * s;
            if (_spiritBladeMat != null)
            {
                _spiritBladeMat.EmissionEnergyMultiplier = canFire ? 1.8f : 0.45f;
            }
        }

        if (IsInstanceValid(_frostTailGroup) && _frostTailGroup != null && _frostTailGroup.Visible)
        {
            _frostTailGroup.RotateY(-dt * 2.6f);
        }

        if (IsInstanceValid(_reserveOrbAnchor) && _reserveOrbAnchor != null && _reserveOrbAnchor.Visible)
        {
            _reserveOrbAnchor.Position = new Vector3(
                0.38f,
                1.04f + Mathf.Sin(_proceduralTime * 3.4f) * 0.07f,
                0.22f);
            _reserveOrbAnchor.RotateY(dt * 3.2f);
        }
    }

    private void RefreshAuraAppearance()
    {
        if (!IsInstanceValid(_auraNode) || _auraNode == null)
        {
            return;
        }

        bool active = _activePowerUp != null && _activePowerUp.PowerType != PowerUpType.None;
        _auraNode.Visible = active;
        if (!active || _activePowerUp == null)
        {
            return;
        }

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

    private void RefreshEquipmentVisibility()
    {
        PowerUpType activeType = _activePowerUp?.PowerType ?? PowerUpType.None;
        if (IsInstanceValid(_ironBarkGroup) && _ironBarkGroup != null)
        {
            _ironBarkGroup.Visible = activeType == PowerUpType.IronBark;
        }

        if (IsInstanceValid(_spiritEdgeGroup) && _spiritEdgeGroup != null)
        {
            _spiritEdgeGroup.Visible = activeType == PowerUpType.SpiritEdge;
        }

        if (IsInstanceValid(_frostTailGroup) && _frostTailGroup != null)
        {
            _frostTailGroup.Visible = activeType == PowerUpType.FrostTail;
        }

        if (IsInstanceValid(_reserveOrbAnchor) && _reserveOrbAnchor != null)
        {
            bool hasReserve = _reservePowerUp != null && _reservePowerUp.PowerType != PowerUpType.None;
            _reserveOrbAnchor.Visible = hasReserve;
            if (hasReserve && _reservePowerUp != null && _reserveOrbMat != null)
            {
                _reserveOrbMat.AlbedoColor = _reservePowerUp.AccentColor;
                _reserveOrbMat.Emission = _reservePowerUp.AccentColor;
            }
        }
    }

    private void UpdateInvulnerabilityVisual(float dt)
    {
        if (_hitOverlayMat == null)
        {
            return;
        }

        if (!_isInvulnerableVisual && _hitFlashTimer <= 0f)
        {
            SetHitOverlayActive(null);
            return;
        }

        float alpha;
        Color flashColor;
        if (_hitFlashTimer > 0f)
        {
            alpha = 0.72f * (_hitFlashTimer / 0.25f);
            flashColor = new Color(1f, 0.35f, 0.28f, alpha);
        }
        else
        {
            _blinkTimer += dt;
            alpha = 0.12f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_blinkTimer * 24f));
            flashColor = new Color(1f, 0.96f, 0.85f, alpha);
        }

        _hitOverlayMat.AlbedoColor = flashColor;
        _hitOverlayMat.Emission = new Color(flashColor.R, flashColor.G, flashColor.B, 1f);
        SetHitOverlayActive(_hitOverlayMat);
    }

    private void SetHitOverlayActive(Material? mat)
    {
        foreach (MeshInstance3D mesh in _bodyMeshes)
        {
            if (IsInstanceValid(mesh))
            {
                mesh.MaterialOverlay = mat;
            }
        }
    }

    private void OnJumped()
    {
        _bounceActive = false;
        _impulseScaleOffset = new Vector3(-0.12f, 0.22f, -0.12f);
        _impulsePitchOffset = -0.08f;
        PlayAnimation(JumpAnimation, restart: true);
    }

    private void OnLanded(float impactSpeed)
    {
        float strength = Mathf.Clamp(impactSpeed / 18f, 0.08f, 0.30f);
        _impulseScaleOffset = new Vector3(strength * 0.65f, -strength, strength * 0.65f);
        _impulsePitchOffset = 0.09f;
    }

    private void OnDashed(Vector3 _)
    {
        _bounceActive = false;
        _impulseScaleOffset = new Vector3(-0.12f, -0.10f, 0.24f);
        _impulsePitchOffset = -0.18f;
        PlayAnimation(DashAnimation, restart: true);
    }

    private void OnBounced(float _)
    {
        _impulseScaleOffset = new Vector3(-0.16f, 0.28f, -0.16f);
        _impulsePitchOffset = -0.10f;
        _bounceActive = PlayAnimation(BounceAnimation, restart: true);
        _bounceTimeRemaining = _bounceActive && IsInstanceValid(_animationPlayer) && _animationPlayer != null
            ? Mathf.Max(0f, (float)_animationPlayer.GetAnimation(new StringName(BounceAnimation)).Length)
            : 0f;
    }

    private void OnAbilityUsed(PowerUpType _)
    {
        _impulseScaleOffset = new Vector3(-0.08f, 0.08f, 0.14f);
        _impulsePitchOffset = -0.12f;
    }

    private void OnReserveSwapped(PowerUpDefinition? _)
    {
        _impulseScaleOffset = new Vector3(-0.10f, 0.16f, -0.10f);
    }

    private void OnKnockedBack()
    {
        _hitFlashTimer = 0.25f;
        _impulseScaleOffset = new Vector3(0.18f, -0.22f, 0.18f);
        _impulsePitchOffset = 0.22f;
    }

    private void OnPowerUpChanged(PowerUpDefinition? activePower, PowerUpDefinition? reservePower)
    {
        _activePowerUp = activePower;
        _reservePowerUp = reservePower;
        RefreshAuraAppearance();
        RefreshEquipmentVisibility();
    }

    private void OnInvulnerabilityChanged(bool invulnerable)
    {
        _isInvulnerableVisual = invulnerable;
        _blinkTimer = 0f;
        if (invulnerable)
        {
            _hitFlashTimer = 0.25f;
        }
        else if (_hitFlashTimer <= 0f)
        {
            SetHitOverlayActive(null);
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
