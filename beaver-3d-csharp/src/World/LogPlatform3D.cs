#nullable enable

using Beaver3D.Player;
using Godot;

namespace Beaver3D.World;

/// <summary>Plataforma modular de tronco (Moving, Falling e Impulse) sincronizada con LevelController.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class LogPlatform3D : AnimatableBody3D
{
    public enum LogPlatformMode
    {
        Moving = 0,
        Falling = 1,
        Impulse = 2
    }

    private enum FallingState
    {
        Idle = 0,
        Shaking = 1,
        Dropping = 2,
        Respawning = 3
    }

    private const float MaxTriggerUpwardVelocity = 0.5f;

    [Signal]
    public delegate void LogTriggeredEventHandler(Node3D rider);

    [Signal]
    public delegate void LogResetEventHandler();

    [ExportGroup("Mode")]
    [Export] public LogPlatformMode Mode { get; set; } = LogPlatformMode.Moving;
    [Export] public bool ResetOnPlayerRespawn { get; set; } = true;
    [Export(PropertyHint.Range, "-1.0,2.0,0.05")] public float MinLandingHeightOffset { get; set; } = 0.25f;

    [ExportGroup("Moving Mode")]
    [Export] public Vector3 MoveOffset { get; set; } = new(6.0f, 0f, 0f);
    [Export] public Node3D? WaypointA { get; set; }
    [Export] public Node3D? WaypointB { get; set; }
    [Export(PropertyHint.Range, "0.2,20.0,0.1")] public float MoveSpeed { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "0.0,5.0,0.05")] public float EndpointPauseSeconds { get; set; } = 0.4f;
    [Export(PropertyHint.Range, "0.0,0.4,0.01")] public float LandingDipDepth { get; set; } = 0.1f;

    [ExportGroup("Falling Mode")]
    [Export(PropertyHint.Range, "0.1,3.0,0.05")] public float ShakeDuration { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "0.01,0.3,0.01")] public float ShakeAmplitude { get; set; } = 0.06f;
    [Export(PropertyHint.Range, "5.0,80.0,0.5")] public float FallAcceleration { get; set; } = 36.0f;
    [Export(PropertyHint.Range, "2.0,45.0,0.5")] public float MaxFallSpeed { get; set; } = 24.0f;
    [Export(PropertyHint.Range, "1.0,30.0,0.5")] public float FallDistance { get; set; } = 8.0f;
    [Export(PropertyHint.Range, "0.5,15.0,0.1")] public float RespawnDelay { get; set; } = 3.0f;

    [ExportGroup("Impulse Mode")]
    [Export(PropertyHint.Range, "4.0,35.0,0.5")] public float ImpulseBounceVelocity { get; set; } = 16.5f;
    [Export(PropertyHint.Range, "0.05,2.0,0.05")] public float ImpulseCooldown { get; set; } = 0.2f;

    [ExportGroup("References")]
    [Export] public Area3D? RiderDetectorArea { get; set; }
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public AudioStreamPlayer3D? FeedbackAudio { get; set; }

    private Vector3 _originWorldPos;
    private Vector3 _pointAWorld;
    private Vector3 _pointBWorld;
    private Vector3 _restVisualLocalPos;
    private Vector3 _restVisualLocalScale = Vector3.One;
    private uint _initialCollisionLayer;
    private uint _initialCollisionMask;

    private float _moveProgress;
    private float _moveDirection = 1f;
    private float _endpointPauseTimer;

    private FallingState _fallingState = FallingState.Idle;
    private float _stateTimer;
    private float _fallOffset;
    private float _currentFallSpeed;
    private float _impulseCooldownTimer;

    private Node? _connectedController;
    private Tween? _visualTween;

    public override void _Ready()
    {
        _originWorldPos = GlobalPosition;
        _initialCollisionLayer = CollisionLayer;
        _initialCollisionMask = CollisionMask;

        RiderDetectorArea ??= GetNodeOrNull<Area3D>("RiderDetectorArea");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        FeedbackAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("FeedbackAudio");

        if (VisualNode != null)
        {
            _restVisualLocalPos = VisualNode.Position;
            _restVisualLocalScale = VisualNode.Scale;
            BuildModeVisualIndicator();
        }

        InitializeEndpoints();

        if (Mode == LogPlatformMode.Moving && GlobalPosition.DistanceTo(_pointAWorld) > 0.001f)
        {
            TeleportPlatform(_pointAWorld);
        }
        else
        {
            SyncToPhysics = Mode != LogPlatformMode.Impulse;
        }

        if (RiderDetectorArea != null)
        {
            RiderDetectorArea.BodyEntered += OnRiderEntered;
        }

        if (ResetOnPlayerRespawn && Mode != LogPlatformMode.Impulse)
        {
            ConnectRespawnSignal();
        }
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(RiderDetectorArea) && RiderDetectorArea != null)
        {
            RiderDetectorArea.BodyEntered -= OnRiderEntered;
        }

        if (IsInstanceValid(_connectedController) && _connectedController != null)
        {
            Callable handler = new(this, MethodName.OnPlayerRespawned);
            if (_connectedController.IsConnected("PlayerRespawned", handler))
            {
                _connectedController.Disconnect("PlayerRespawned", handler);
            }
        }

        KillVisualTween();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (_impulseCooldownTimer > 0f)
        {
            _impulseCooldownTimer = Mathf.Max(0f, _impulseCooldownTimer - dt);
            if (_impulseCooldownTimer <= 0f && Mode == LogPlatformMode.Impulse)
            {
                TryLaunchOverlappingRider();
            }
        }

        switch (Mode)
        {
            case LogPlatformMode.Moving:
                UpdateMovingLog(dt);
                break;

            case LogPlatformMode.Falling:
                UpdateFallingLog(dt);
                break;
        }
    }

    public void ResetPlatform()
    {
        KillVisualTween();
        _fallingState = FallingState.Idle;
        _stateTimer = 0f;
        _fallOffset = 0f;
        _currentFallSpeed = 0f;
        _impulseCooldownTimer = 0f;
        _moveProgress = 0f;
        _moveDirection = 1f;
        _endpointPauseTimer = 0f;

        Vector3 targetPos = Mode == LogPlatformMode.Moving ? _pointAWorld : _originWorldPos;
        TeleportPlatform(targetPos);

        CollisionLayer = _initialCollisionLayer;
        CollisionMask = _initialCollisionMask;

        if (IsInstanceValid(RiderDetectorArea) && RiderDetectorArea != null)
        {
            RiderDetectorArea.SetDeferred(Area3D.PropertyName.Monitoring, true);
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Position = _restVisualLocalPos;
            VisualNode.Scale = _restVisualLocalScale;
            VisualNode.Visible = true;
        }

        EmitSignal(SignalName.LogReset);
    }

    private void TeleportPlatform(Vector3 worldPos)
    {
        SyncToPhysics = false;
        GlobalPosition = worldPos;
        ForceUpdateTransform();

        Rid rid = GetRid();
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.Transform, GlobalTransform);
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.LinearVelocity, Vector3.Zero);
        PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.AngularVelocity, Vector3.Zero);
#if GODOT4_3_OR_GREATER
        ResetPhysicsInterpolation();
#endif

        SyncToPhysics = Mode != LogPlatformMode.Impulse;
    }

    private void BuildModeVisualIndicator()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null || VisualNode.GetNodeOrNull("ModeTrimA") != null)
        {
            return;
        }

        Color trimColor;
        Color trimEmission;
        float emissionEnergy;
        switch (Mode)
        {
            case LogPlatformMode.Moving:
                trimColor = new Color(0.24f, 0.78f, 1.0f, 1f);
                trimEmission = new Color(0.14f, 0.55f, 0.95f, 1f);
                emissionEnergy = 1.15f;
                break;

            case LogPlatformMode.Falling:
                trimColor = new Color(0.95f, 0.42f, 0.16f, 1f);
                trimEmission = new Color(0.75f, 0.24f, 0.06f, 1f);
                emissionEnergy = 0.95f;
                break;

            default:
                trimColor = new Color(0.32f, 0.95f, 0.44f, 1f);
                trimEmission = new Color(0.20f, 0.85f, 0.32f, 1f);
                emissionEnergy = 1.6f;
                break;
        }

        StandardMaterial3D trimMat = new()
        {
            AlbedoColor = trimColor,
            Metallic = 0.2f,
            Roughness = 0.3f,
            EmissionEnabled = true,
            Emission = trimEmission,
            EmissionEnergyMultiplier = emissionEnergy
        };

        if (Mode == LogPlatformMode.Impulse)
        {
            MeshInstance3D pad = new()
            {
                Name = "ModeTrimA",
                Position = new Vector3(0f, 0.34f, 0f),
                Mesh = new BoxMesh { Size = new Vector3(0.86f, 0.08f, 2.2f) },
                MaterialOverride = trimMat
            };
            VisualNode.AddChild(pad);
        }
        else
        {
            foreach (float zOff in new[] { -1.25f, 1.25f })
            {
                MeshInstance3D band = new()
                {
                    Name = zOff < 0f ? "ModeTrimA" : "ModeTrimB",
                    Position = new Vector3(0f, 0f, zOff),
                    Mesh = new TorusMesh { InnerRadius = 0.48f, OuterRadius = 0.56f, RingSegments = 12 },
                    RotationDegrees = new Vector3(90f, 0f, 0f),
                    MaterialOverride = trimMat
                };
                VisualNode.AddChild(band);
            }
        }
    }

    private void InitializeEndpoints()
    {
        if (IsInstanceValid(WaypointA) && WaypointA != null && IsInstanceValid(WaypointB) && WaypointB != null)
        {
            _pointAWorld = WaypointA.GlobalPosition;
            _pointBWorld = WaypointB.GlobalPosition;
        }
        else
        {
            _pointAWorld = _originWorldPos;
            _pointBWorld = _originWorldPos + MoveOffset;
        }
    }

    private void UpdateMovingLog(float dt)
    {
        float distance = _pointAWorld.DistanceTo(_pointBWorld);
        if (distance < 0.01f || MoveSpeed <= 0f)
        {
            return;
        }

        if (_endpointPauseTimer > 0f)
        {
            _endpointPauseTimer = Mathf.Max(0f, _endpointPauseTimer - dt);
            return;
        }

        _moveProgress += (_moveDirection * MoveSpeed / distance) * dt;
        if (_moveProgress >= 1f)
        {
            _moveProgress = 1f;
            _moveDirection = -1f;
            _endpointPauseTimer = EndpointPauseSeconds;
        }
        else if (_moveProgress <= 0f)
        {
            _moveProgress = 0f;
            _moveDirection = 1f;
            _endpointPauseTimer = EndpointPauseSeconds;
        }

        float smoothT = 0.5f - 0.5f * Mathf.Cos(_moveProgress * Mathf.Pi);
        GlobalPosition = _pointAWorld.Lerp(_pointBWorld, smoothT);
    }

    private void UpdateFallingLog(float dt)
    {
        switch (_fallingState)
        {
            case FallingState.Shaking:
                _stateTimer += dt;
                if (IsInstanceValid(VisualNode) && VisualNode != null)
                {
                    float offsetX = Mathf.Sin(_stateTimer * 55f) * ShakeAmplitude;
                    float offsetZ = Mathf.Cos(_stateTimer * 48f) * ShakeAmplitude * 0.5f;
                    VisualNode.Position = _restVisualLocalPos + new Vector3(offsetX, 0f, offsetZ);
                }

                if (_stateTimer >= ShakeDuration)
                {
                    if (IsInstanceValid(VisualNode) && VisualNode != null)
                    {
                        VisualNode.Position = _restVisualLocalPos;
                    }

                    _fallingState = FallingState.Dropping;
                    _stateTimer = 0f;
                    _fallOffset = 0f;
                    _currentFallSpeed = 0f;
                }
                break;

            case FallingState.Dropping:
                _currentFallSpeed = Mathf.Min(MaxFallSpeed, _currentFallSpeed + FallAcceleration * dt);
                _fallOffset += _currentFallSpeed * dt;
                GlobalPosition = _originWorldPos + new Vector3(0f, -_fallOffset, 0f);
                if (_fallOffset >= FallDistance)
                {
                    EnterRespawningState();
                }
                break;

            case FallingState.Respawning:
                _stateTimer += dt;
                if (_stateTimer >= RespawnDelay)
                {
                    ResetPlatform();
                }
                break;
        }
    }

    private void EnterRespawningState()
    {
        _fallingState = FallingState.Respawning;
        _stateTimer = 0f;
        CollisionLayer = 0u;
        CollisionMask = 0u;

        if (IsInstanceValid(RiderDetectorArea) && RiderDetectorArea != null)
        {
            RiderDetectorArea.SetDeferred(Area3D.PropertyName.Monitoring, false);
        }

        if (IsInstanceValid(VisualNode) && VisualNode != null)
        {
            VisualNode.Visible = false;
        }
    }

    private void OnRiderEntered(Node3D body)
    {
        if (IsValidTopLanding(body))
        {
            HandleRiderContact(body);
        }
    }

    private void TryLaunchOverlappingRider()
    {
        if (!IsInstanceValid(RiderDetectorArea) || RiderDetectorArea == null)
        {
            return;
        }

        foreach (Node3D body in RiderDetectorArea.GetOverlappingBodies())
        {
            if (IsValidTopLanding(body))
            {
                HandleRiderContact(body);
                return;
            }
        }
    }

    private void HandleRiderContact(Node3D body)
    {
        switch (Mode)
        {
            case LogPlatformMode.Moving:
                PlayLandingDipVisual();
                EmitSignal(SignalName.LogTriggered, body);
                break;

            case LogPlatformMode.Falling:
                if (_fallingState == FallingState.Idle)
                {
                    _fallingState = FallingState.Shaking;
                    _stateTimer = 0f;
                    PlayFeedbackAudio();
                    EmitSignal(SignalName.LogTriggered, body);
                }
                break;

            case LogPlatformMode.Impulse:
                if (_impulseCooldownTimer <= 0f)
                {
                    _impulseCooldownTimer = ImpulseCooldown;
                    LaunchRider(body);
                    PlayImpulseVisual();
                    PlayFeedbackAudio();
                    EmitSignal(SignalName.LogTriggered, body);
                }
                break;
        }
    }

    private bool IsValidTopLanding(Node3D body)
    {
        if (!body.IsInGroup("player"))
        {
            return false;
        }

        if (body.GlobalPosition.Y < GlobalPosition.Y + MinLandingHeightOffset)
        {
            return false;
        }

        if (body is CharacterBody3D characterBody && characterBody.Velocity.Y > MaxTriggerUpwardVelocity)
        {
            return false;
        }

        return true;
    }

    private void LaunchRider(Node3D rider)
    {
        float mult = rider is PlayerController3D p ? p.ImpulseMultiplier : 1.0f;
        float vel = ImpulseBounceVelocity * mult;

        if (rider is PlayerController3D player)
        {
            player.ApplyBounce(vel);
            return;
        }

        if (rider is CharacterBody3D body)
        {
            body.Velocity = new Vector3(body.Velocity.X, vel, body.Velocity.Z);
        }
    }

    private void PlayLandingDipVisual()
    {
        if (LandingDipDepth <= 0f || !IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        KillVisualTween();
        VisualNode.Position = _restVisualLocalPos;
        Vector3 dippedPos = _restVisualLocalPos + new Vector3(0f, -LandingDipDepth, 0f);

        _visualTween = CreateTween();
        _visualTween.SetProcessMode(Tween.TweenProcessMode.Physics);
        _visualTween.TweenProperty(VisualNode, "position", dippedPos, 0.08).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _visualTween.TweenProperty(VisualNode, "position", _restVisualLocalPos, 0.16).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void PlayImpulseVisual()
    {
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            return;
        }

        KillVisualTween();
        VisualNode.Scale = _restVisualLocalScale;
        Vector3 compressed = new(_restVisualLocalScale.X * 1.15f, _restVisualLocalScale.Y * 0.72f, _restVisualLocalScale.Z * 1.15f);
        Vector3 stretched = new(_restVisualLocalScale.X * 0.92f, _restVisualLocalScale.Y * 1.15f, _restVisualLocalScale.Z * 0.92f);

        _visualTween = CreateTween();
        _visualTween.SetProcessMode(Tween.TweenProcessMode.Physics);
        _visualTween.TweenProperty(VisualNode, "scale", compressed, 0.06).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _visualTween.TweenProperty(VisualNode, "scale", stretched, 0.08).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _visualTween.TweenProperty(VisualNode, "scale", _restVisualLocalScale, 0.12).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void PlayFeedbackAudio()
    {
        if (IsInstanceValid(FeedbackAudio) && FeedbackAudio != null && FeedbackAudio.Stream != null)
        {
            FeedbackAudio.Play();
        }
    }

    private void KillVisualTween()
    {
        if (_visualTween != null && IsInstanceValid(_visualTween) && _visualTween.IsRunning())
        {
            _visualTween.Kill();
        }

        _visualTween = null;
    }

    private void ConnectRespawnSignal()
    {
        Node? controller = GetTree().GetFirstNodeInGroup("level_controller");
        if (controller == null || !controller.HasSignal("PlayerRespawned"))
        {
            return;
        }

        Callable handler = new(this, MethodName.OnPlayerRespawned);
        if (!controller.IsConnected("PlayerRespawned", handler) && controller.Connect("PlayerRespawned", handler) == Error.Ok)
        {
            _connectedController = controller;
        }
    }

    private void OnPlayerRespawned(Vector3 _) => ResetPlatform();
}
