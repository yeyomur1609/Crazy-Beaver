#nullable enable

using System.Collections.Generic;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Controlador 3D del personaje jugable (CharacterBody3D).
/// Carga dimensiones, rig y estadísticas desde CharacterDefinition y aplica modificadores de PowerUpHandler.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class PlayerController3D : CharacterBody3D
{
    private const float FastBreakHorizontalSpeed = 6.8f;

    private static readonly StringName PlayerGroup = "player";
    private static readonly StringName TryHitFromBelowMethod = "TryHitFromBelow";

    private static readonly StringName ActionMoveLeft = "move_left";
    private static readonly StringName ActionMoveRight = "move_right";
    private static readonly StringName ActionMoveForward = "move_forward";
    private static readonly StringName ActionMoveBack = "move_back";
    private static readonly StringName ActionJump = "jump";
    private static readonly StringName ActionDash = "dash";

    [Signal]
    public delegate void JumpedEventHandler();

    [Signal]
    public delegate void LandedEventHandler(float impactSpeed);

    [Signal]
    public delegate void DashedEventHandler(Vector3 direction);

    [Signal]
    public delegate void BouncedEventHandler(float bounceVelocity);

    [Signal]
    public delegate void KnockedBackEventHandler();

    [ExportGroup("Character Fallback")]
    [Export] public CharacterDefinition? FallbackCharacter { get; set; }
    [Export(PropertyHint.Range, "1.0,20.0,0.5")] public float MoveSpeed { get; set; } = 7.5f;
    [Export(PropertyHint.Range, "1.0,120.0,1.0")] public float GroundAcceleration { get; set; } = 45.0f;
    [Export(PropertyHint.Range, "1.0,120.0,1.0")] public float GroundFriction { get; set; } = 50.0f;
    [Export(PropertyHint.Range, "1.0,80.0,1.0")] public float AirAcceleration { get; set; } = 22.0f;
    [Export(PropertyHint.Range, "0.0,60.0,1.0")] public float AirFriction { get; set; } = 8.0f;
    [Export(PropertyHint.Range, "1.0,30.0,0.5")] public float TurnSmoothSpeed { get; set; } = 12.0f;

    [ExportGroup("Jump & Gravity")]
    [Export(PropertyHint.Range, "2.0,30.0,0.5")] public float JumpVelocity { get; set; } = 11.5f;
    [Export(PropertyHint.Range, "5.0,80.0,0.5")] public float Gravity { get; set; } = 28.0f;
    [Export(PropertyHint.Range, "1.0,3.0,0.05")] public float FallGravityMultiplier { get; set; } = 1.35f;
    [Export(PropertyHint.Range, "0.1,1.0,0.05")] public float JumpCutMultiplier { get; set; } = 0.48f;
    [Export(PropertyHint.Range, "0.0,0.5,0.01")] public float CoyoteTime { get; set; } = 0.14f;
    [Export(PropertyHint.Range, "0.0,0.5,0.01")] public float JumpBufferTime { get; set; } = 0.14f;
    [Export(PropertyHint.Range, "5.0,60.0,1.0")] public float MaxFallSpeed { get; set; } = 32.0f;

    [ExportGroup("Dash")]
    [Export(PropertyHint.Range, "5.0,40.0,0.5")] public float DashSpeed { get; set; } = 16.0f;
    [Export(PropertyHint.Range, "0.05,0.6,0.01")] public float DashDuration { get; set; } = 0.18f;
    [Export(PropertyHint.Range, "0.1,5.0,0.05")] public float DashCooldown { get; set; } = 0.85f;
    [Export] public bool AllowAirDash { get; set; } = true;

    [ExportGroup("References")]
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public CameraRig3D? CameraRig { get; set; }
    [Export] public PowerUpHandler? PowerUpHandler { get; set; }
    [Export] public CollisionShape3D? BodyCollider { get; set; }

    private float _coyoteTimer;
    private float _jumpBufferTimer;
    private float _dashTimer;
    private float _dashCooldownTimer;
    private Vector3 _facingDirection = Vector3.Forward;
    private Vector3 _dashDirection = Vector3.Forward;
    private bool _wasDashing;
    private bool _wasOnFloor;
    private bool _airDashUsed;
    private bool _canCutJump;
    private bool _hasPendingBounce;
    private float _pendingBounceVelocity;
    private bool _controlEnabled = true;
    private CharacterDefinition? _activeCharacter;
    private readonly Dictionary<ulong, float> _surfaceGrips = new();
    private Vector3 _externalAcceleration;

    /// <summary>Agarre del suelo actual (1 = normal, &lt;1 = resbaladizo). Usa el valor más bajo de las zonas activas.</summary>
    public float SurfaceGrip
    {
        get
        {
            float grip = 1f;
            foreach (float g in _surfaceGrips.Values)
            {
                grip = Mathf.Min(grip, g);
            }

            return grip;
        }
    }

    public void RegisterSurfaceGrip(Node source, float grip)
        => _surfaceGrips[source.GetInstanceId()] = Mathf.Clamp(grip, 0.05f, 1f);

    public void UnregisterSurfaceGrip(Node source)
        => _surfaceGrips.Remove(source.GetInstanceId());

    /// <summary>Aceleración externa acumulada (corrientes de viento, etc.). Se consume en el siguiente paso de física.</summary>
    public void AddExternalAcceleration(Vector3 acceleration) => _externalAcceleration += acceleration;

    public bool IsDashing => _dashTimer > 0f;
    public Vector3 FacingDirection => _facingDirection;
    public bool ControlEnabled => _controlEnabled;
    public bool CanBreakBlocks => PowerUpHandler != null && PowerUpHandler.CanBreakHardBlocks;
    public bool CanBreakOnDash
    {
        get
        {
            if (IsDashing)
            {
                return true;
            }

            if (PowerUpHandler != null && PowerUpHandler.CanBreakOnDash)
            {
                float horizSpeedSq = Velocity.X * Velocity.X + Velocity.Z * Velocity.Z;
                return horizSpeedSq >= FastBreakHorizontalSpeed * FastBreakHorizontalSpeed;
            }

            return false;
        }
    }

    public bool IsGliding
        => !IsOnFloor() && Velocity.Y < -0.5f && (FallGravityMultiplier * (PowerUpHandler?.FallGravityMultiplier ?? 1.0f)) < 1.25f;

    public float ImpulseMultiplier => PowerUpHandler?.ImpulseBounceMultiplier ?? 1.0f;
    public CharacterDefinition? ActiveCharacter => _activeCharacter;

    public override void _EnterTree()
    {
        if (!IsInGroup(PlayerGroup))
        {
            AddToGroup(PlayerGroup);
        }
    }

    public override void _Ready()
    {
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        CameraRig ??= GetNodeOrNull<CameraRig3D>("CameraRig3D");
        PowerUpHandler ??= GetNodeOrNull<PowerUpHandler>("PowerUpHandler");
        BodyCollider ??= GetNodeOrNull<CollisionShape3D>("CollisionShape3D");

        ApplyCharacterDefinition();
        ValidateRequiredInputActions();
        _wasOnFloor = IsOnFloor();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        UpdateTimersBeforeMove(dt);

        PowerUpHandler?.HandleInput(_controlEnabled);

        Vector2 moveInput = _controlEnabled ? ReadMoveInput() : Vector2.Zero;
        Vector3 moveDirection = ComputeCameraRelativeDirection(moveInput);

        if (moveDirection.LengthSquared() > 0.001f)
        {
            _facingDirection = moveDirection.Normalized();
        }

        if (_controlEnabled && IsActionJustPressedSafe(ActionJump))
        {
            _jumpBufferTimer = JumpBufferTime;
        }

        Vector3 velocity = Velocity;

        if (_hasPendingBounce)
        {
            velocity.Y = _pendingBounceVelocity;
            _hasPendingBounce = false;
            _pendingBounceVelocity = 0f;
            _dashTimer = 0f;
            _wasDashing = false;
            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;
            _canCutJump = false;
            _airDashUsed = false;
        }
        else if (_controlEnabled && IsActionJustPressedSafe(ActionDash))
        {
            TryStartDash(moveDirection);
        }

        float effectiveMoveSpeed = MoveSpeed * (PowerUpHandler?.SpeedMultiplier ?? 1.0f);

        if (_dashTimer > 0f)
        {
            velocity.X = _dashDirection.X * DashSpeed;
            velocity.Z = _dashDirection.Z * DashSpeed;
            velocity.Y = 0f;
            RotateVisualToward(_dashDirection, dt);
        }
        else
        {
            if (_wasDashing)
            {
                ClampHorizontalSpeed(ref velocity, effectiveMoveSpeed);
                _wasDashing = false;
            }

            ApplyHorizontalMovement(ref velocity, moveDirection, effectiveMoveSpeed, dt);
            ApplyJumpAndGravity(ref velocity, dt);

            if (_externalAcceleration != Vector3.Zero)
            {
                velocity += _externalAcceleration * dt;
                velocity.Y = Mathf.Min(velocity.Y, 20f);
            }

            if (moveDirection.LengthSquared() > 0.001f)
            {
                RotateVisualToward(_facingDirection, dt);
            }
        }

        float preSlideVelY = velocity.Y;
        _externalAcceleration = Vector3.Zero;
        Velocity = velocity;
        MoveAndSlide();

        bool onFloor = IsOnFloor();
        if (onFloor && !_wasOnFloor && preSlideVelY < -2.0f)
        {
            EmitSignal(SignalName.Landed, Mathf.Abs(preSlideVelY));
        }

        _wasOnFloor = onFloor;

        if (onFloor && Velocity.Y <= 0f)
        {
            _coyoteTimer = CoyoteTime;
            _airDashUsed = false;
            _canCutJump = false;
        }

        if (_jumpBufferTimer > 0f)
        {
            _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
        }

        NotifyCeilingBlocks();
    }

    public void ApplyBounce(float bounceVelocity)
    {
        if (bounceVelocity <= 0f)
        {
            return;
        }

        _pendingBounceVelocity = _hasPendingBounce
            ? Mathf.Max(_pendingBounceVelocity, bounceVelocity)
            : bounceVelocity;
        _hasPendingBounce = true;
        _dashTimer = 0f;
        _wasDashing = false;
        _airDashUsed = false;

        EmitSignal(SignalName.Bounced, bounceVelocity);
    }

    public void ApplyKnockback(Vector3 impulse)
    {
        _dashTimer = 0f;
        _wasDashing = false;
        _hasPendingBounce = false;
        Velocity = impulse;
        EmitSignal(SignalName.KnockedBack);
    }

    public void CancelUpwardVelocityOnCeilingBump()
    {
        if (Velocity.Y > -1.5f)
        {
            Velocity = new Vector3(Velocity.X, -1.5f, Velocity.Z);
        }

        _canCutJump = false;
    }

    public void SetControlEnabled(bool enabled)
    {
        _controlEnabled = enabled;
        if (enabled)
        {
            return;
        }

        _dashTimer = 0f;
        _wasDashing = false;
        _jumpBufferTimer = 0f;
        _hasPendingBounce = false;
        _pendingBounceVelocity = 0f;
        _canCutJump = false;
        Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
    }

    public void OnRespawned(Vector3 spawnPosition) => OnRespawned(spawnPosition, null);

    public void OnRespawned(Vector3 spawnPosition, Vector3? facingDirection)
    {
        GlobalPosition = spawnPosition;
        Velocity = Vector3.Zero;
        _dashTimer = 0f;
        _dashCooldownTimer = 0f;
        _wasDashing = false;
        _wasOnFloor = false;
        _coyoteTimer = 0f;
        _jumpBufferTimer = 0f;
        _hasPendingBounce = false;
        _pendingBounceVelocity = 0f;
        _canCutJump = false;
        _airDashUsed = false;

        if (facingDirection.HasValue && facingDirection.Value.LengthSquared() > 0.001f)
        {
            Vector3 flat = new(facingDirection.Value.X, 0f, facingDirection.Value.Z);
            if (flat.LengthSquared() > 0.001f)
            {
                _facingDirection = flat.Normalized();
                if (IsInstanceValid(VisualNode) && VisualNode != null)
                {
                    float targetLocalYaw = Mathf.Atan2(-_facingDirection.X, -_facingDirection.Z) - GlobalRotation.Y;
                    VisualNode.Rotation = new Vector3(0f, targetLocalYaw, 0f);
                }
            }
        }

        if (VisualNode is PlayerVisualAnimator3D animator)
        {
            animator.ResetPose();
        }

#if GODOT4_3_OR_GREATER
        ResetPhysicsInterpolation();
#endif
    }

    private void ApplyCharacterDefinition()
    {
        _activeCharacter = GameApp.Instance?.Session.GetSelectedCharacter() ?? FallbackCharacter;
        if (_activeCharacter != null)
        {
            MoveSpeed = _activeCharacter.MoveSpeed;
            JumpVelocity = _activeCharacter.JumpVelocity;
            DashSpeed = _activeCharacter.DashSpeed;
            FallGravityMultiplier = _activeCharacter.FallGravityMultiplier;
            AirAcceleration = _activeCharacter.AirAcceleration;

            if (IsInstanceValid(BodyCollider) && BodyCollider?.Shape is CapsuleShape3D capsule)
            {
                CapsuleShape3D localCapsule = (CapsuleShape3D)capsule.Duplicate();
                localCapsule.Radius = _activeCharacter.ColliderRadius;
                localCapsule.Height = _activeCharacter.ColliderHeight;
                BodyCollider.Shape = localCapsule;
                BodyCollider.Position = new Vector3(0f, _activeCharacter.ColliderHeight * 0.5f, 0f);
            }

            if (IsInstanceValid(CameraRig) && CameraRig != null)
            {
                CameraRig.TargetOffset = _activeCharacter.CameraTargetOffset;
            }
        }

        CharacterRig3D? boundRig = null;
        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            if (_activeCharacter?.VisualRigScene != null)
            {
                foreach (Node child in VisualNode.GetChildren())
                {
                    if (child.Name == "PlaceholderVisual" && child is Node3D placeholder)
                    {
                        placeholder.Visible = false;
                    }
                    else if (child is CharacterRig3D)
                    {
                        child.QueueFree();
                    }
                }

                Node rigNode = _activeCharacter.VisualRigScene.Instantiate();
                VisualNode.AddChild(rigNode);
                boundRig = rigNode as CharacterRig3D ?? rigNode.GetNodeOrNull<CharacterRig3D>("CharacterRig3D");
            }
            else
            {
                boundRig = VisualNode.GetNodeOrNull<CharacterRig3D>("PlaceholderVisual");
            }

            if (boundRig == null)
            {
                boundRig = CreateFallbackRig();
                VisualNode.AddChild(boundRig);
            }

            if (VisualNode is PlayerVisualAnimator3D animator)
            {
                animator.Bind(this, PowerUpHandler, boundRig);
            }
        }

        PowerUpHandler?.Initialize(this, boundRig);
    }

    private static CharacterRig3D CreateFallbackRig()
    {
        CharacterRig3D rig = new() { Name = "FallbackRig" };
        Node3D pivot = new() { Name = "BodyPivot" };
        MeshInstance3D body = new()
        {
            Position = new Vector3(0f, 0.58f, 0f),
            Mesh = new CapsuleMesh { Radius = 0.35f, Height = 1.1f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.34f, 0.18f) }
        };
        pivot.AddChild(body);
        rig.AddChild(pivot);
        rig.BodyPivot = pivot;
        return rig;
    }

    private void UpdateTimersBeforeMove(float dt)
    {
        if (_coyoteTimer > 0f && !IsOnFloor())
        {
            _coyoteTimer = Mathf.Max(0f, _coyoteTimer - dt);
        }

        if (_dashTimer > 0f)
        {
            _dashTimer = Mathf.Max(0f, _dashTimer - dt);
        }

        if (_dashCooldownTimer > 0f)
        {
            _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
        }
    }

    private void ApplyHorizontalMovement(ref Vector3 velocity, Vector3 moveDirection, float targetMoveSpeed, float dt)
    {
        bool grounded = IsOnFloor();
        float accel = grounded ? GroundAcceleration : AirAcceleration;
        float friction = grounded ? GroundFriction : AirFriction;

        if (grounded)
        {
            float grip = SurfaceGrip;
            if (grip < 0.999f)
            {
                accel *= Mathf.Lerp(0.25f, 1f, grip);
                friction *= grip * 0.45f;
                targetMoveSpeed *= 1.0f + (1f - grip) * 0.15f;
            }
        }

        Vector3 currentHorizontal = new(velocity.X, 0f, velocity.Z);
        Vector3 targetHorizontal = moveDirection * targetMoveSpeed;
        float rate = moveDirection.LengthSquared() > 0.001f ? accel : friction;

        Vector3 nextHorizontal = currentHorizontal.MoveToward(targetHorizontal, rate * dt);
        velocity.X = nextHorizontal.X;
        velocity.Z = nextHorizontal.Z;
    }

    private static void ClampHorizontalSpeed(ref Vector3 velocity, float maxSpeed)
    {
        Vector3 horizontal = new(velocity.X, 0f, velocity.Z);
        if (horizontal.LengthSquared() > maxSpeed * maxSpeed)
        {
            horizontal = horizontal.Normalized() * maxSpeed;
            velocity.X = horizontal.X;
            velocity.Z = horizontal.Z;
        }
    }

    private void ApplyJumpAndGravity(ref Vector3 velocity, float dt)
    {
        float jumpMult = PowerUpHandler?.JumpMultiplier ?? 1.0f;
        float fallMult = FallGravityMultiplier * (PowerUpHandler?.FallGravityMultiplier ?? 1.0f);

        if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
        {
            velocity.Y = JumpVelocity * jumpMult;
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            _canCutJump = true;
            EmitSignal(SignalName.Jumped);
            return;
        }

        if (_canCutJump && velocity.Y > 0f && !IsActionPressedSafe(ActionJump))
        {
            velocity.Y *= JumpCutMultiplier;
            _canCutJump = false;
        }

        if (!IsOnFloor())
        {
            float gravityScale = velocity.Y < 0f ? fallMult : 1f;
            velocity.Y = Mathf.Max(-MaxFallSpeed, velocity.Y - Gravity * gravityScale * dt);
        }
        else if (velocity.Y < 0f)
        {
            velocity.Y = 0f;
        }
    }

    private void TryStartDash(Vector3 moveDirection)
    {
        if (_dashTimer > 0f || _dashCooldownTimer > 0f)
        {
            return;
        }

        bool grounded = IsOnFloor();
        if (!grounded && (!AllowAirDash || _airDashUsed))
        {
            return;
        }

        Vector3 direction = moveDirection.LengthSquared() > 0.001f
            ? moveDirection.Normalized()
            : _facingDirection;

        _facingDirection = direction;
        _dashDirection = direction;
        _dashTimer = DashDuration;
        _dashCooldownTimer = DashCooldown;
        _wasDashing = true;
        _canCutJump = false;

        if (!grounded)
        {
            _airDashUsed = true;
        }

        EmitSignal(SignalName.Dashed, _dashDirection);
    }

    private void NotifyCeilingBlocks()
    {
        if (!IsOnCeiling())
        {
            return;
        }

        int collisionCount = GetSlideCollisionCount();
        for (int i = 0; i < collisionCount; i++)
        {
            KinematicCollision3D? collision = GetSlideCollision(i);
            if (collision == null || collision.GetNormal().Y >= -0.5f)
            {
                continue;
            }

            if (collision.GetCollider() is GodotObject collider && collider.HasMethod(TryHitFromBelowMethod))
            {
                collider.Call(TryHitFromBelowMethod, this);
            }
        }
    }

    private Vector3 ComputeCameraRelativeDirection(Vector2 input)
    {
        if (input.LengthSquared() < 0.0001f)
        {
            return Vector3.Zero;
        }

        Basis horizontalBasis = ResolveCameraHorizontalBasis();
        Vector3 direction = horizontalBasis.X * input.X + horizontalBasis.Z * input.Y;
        direction.Y = 0f;

        return direction.LengthSquared() > 1f
            ? direction.Normalized()
            : direction;
    }

    private Basis ResolveCameraHorizontalBasis()
    {
        if (IsInstanceValid(CameraRig) && CameraRig != null)
        {
            return CameraRig.HorizontalBasis;
        }

        Camera3D? activeCamera = GetViewport()?.GetCamera3D();
        if (IsInstanceValid(activeCamera) && activeCamera != null)
        {
            Vector3 forward = -activeCamera.GlobalTransform.Basis.Z;
            forward.Y = 0f;
            if (forward.LengthSquared() > 0.0001f)
            {
                forward = forward.Normalized();
                float yaw = Mathf.Atan2(-forward.X, -forward.Z);
                return Basis.FromEuler(new Vector3(0f, yaw, 0f));
            }
        }

        return Basis.Identity;
    }

    private void RotateVisualToward(Vector3 horizontalWorldDirection, float dt)
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        float targetWorldYaw = Mathf.Atan2(-horizontalWorldDirection.X, -horizontalWorldDirection.Z);
        float targetLocalYaw = targetWorldYaw - GlobalRotation.Y;
        float weight = 1f - Mathf.Exp(-TurnSmoothSpeed * dt);
        float nextLocalYaw = Mathf.LerpAngle(VisualNode.Rotation.Y, targetLocalYaw, weight);
        VisualNode.Rotation = new Vector3(VisualNode.Rotation.X, nextLocalYaw, VisualNode.Rotation.Z);
    }

    private static Vector2 ReadMoveInput()
    {
        float x = GetActionStrengthSafe(ActionMoveRight) - GetActionStrengthSafe(ActionMoveLeft);
        float y = GetActionStrengthSafe(ActionMoveBack) - GetActionStrengthSafe(ActionMoveForward);
        Vector2 input = new(x, y);
        return input.LengthSquared() > 1f ? input.Normalized() : input;
    }

    private static float GetActionStrengthSafe(StringName action)
        => InputMap.HasAction(action) ? Input.GetActionStrength(action) : 0f;

    private static bool IsActionJustPressedSafe(StringName action)
        => InputMap.HasAction(action) && Input.IsActionJustPressed(action);

    private static bool IsActionPressedSafe(StringName action)
        => InputMap.HasAction(action) && Input.IsActionPressed(action);

    private void ValidateRequiredInputActions()
    {
        StringName[] requiredActions =
        {
            ActionMoveLeft,
            ActionMoveRight,
            ActionMoveForward,
            ActionMoveBack,
            ActionJump,
            ActionDash
        };

        foreach (StringName action in requiredActions)
        {
            if (!InputMap.HasAction(action))
            {
                GD.PushWarning($"{nameof(PlayerController3D)} '{Name}': falta la acción '{action}' en el InputMap.");
            }
        }
    }
}
