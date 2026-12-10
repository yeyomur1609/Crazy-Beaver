#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Cámara orbital en tercera persona para el jugador.
/// Suaviza recuperación de obstáculos, limita cabeceo sobre el suelo, soporta joystick derecho
/// y encuadra cómodamente Boss Fights.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class CameraRig3D : Node3D
{
    private const float MinArmLength = 0.7f;
    private const float JoypadOrbitSpeed = 2.4f;
    private const float JoypadDeadzone = 0.22f;

    private static readonly StringName PlayerGroup = "player";
    private static readonly StringName LevelControllerGroup = "level_controller";
    private static readonly StringName PlayerRespawnedSignal = "PlayerRespawned";

    [ExportGroup("Target")]
    [Export] public Node3D? Target { get; set; }
    [Export] public Vector3 TargetOffset { get; set; } = new(0f, 1.35f, 0f);
    [Export(PropertyHint.Range, "0.5,40.0,0.5")] public float FollowSmoothSpeed { get; set; } = 12f;
    [Export] public bool SnapOnPlayerRespawn { get; set; } = true;

    [ExportGroup("Orbit")]
    [Export(PropertyHint.Range, "0.0005,0.02,0.0005")] public float MouseSensitivity { get; set; } = 0.003f;
    [Export(PropertyHint.Range, "-85.0,0.0,1.0")] public float MinPitchDegrees { get; set; } = -62f;
    [Export(PropertyHint.Range, "0.0,85.0,1.0")] public float MaxPitchDegrees { get; set; } = 10f;
    [Export(PropertyHint.Range, "-85.0,85.0,1.0")] public float InitialPitchDegrees { get; set; } = -20f;
    [Export] public bool InvertY { get; set; }
    [Export] public bool CaptureMouseOnReady { get; set; } = true;
    [Export] public bool AllowCursorToggle { get; set; } = true;

    [ExportGroup("Collision")]
    [Export(PropertyHint.Range, "1.0,20.0,0.1")] public float DefaultDistance { get; set; } = 6.0f;
    [Export(PropertyHint.Range, "0.05,1.0,0.05")] public float CollisionMargin { get; set; } = 0.25f;
    [Export(PropertyHint.Range, "1.0,25.0,0.5")] public float RecoverySmoothSpeed { get; set; } = 8f;
    [Export(PropertyHint.Layers3DPhysics)] public uint CollisionMask { get; set; } = 1u;

    [ExportGroup("Nodes")]
    [Export] public SpringArm3D? SpringArm { get; set; }
    [Export] public Camera3D? Camera { get; set; }

    private readonly Godot.Collections.Array<Rid> _rayExclude = new();
    private Node? _connectedLevelController;
    private float _yaw;
    private float _pitch;
    private float _targetPitch;
    private float _preArenaPitch;
    private float _currentDistance;
    private bool _inputActive = true;
    private bool _hasArenaOverride;
    private Vector3 _arenaPivot;
    private float _arenaDistance;
    private Node3D? _arenaBoss;

    public Basis HorizontalBasis => Basis.FromEuler(new Vector3(0f, _yaw, 0f));

    public override void _Ready()
    {
#if GODOT4_1_OR_GREATER
        ProcessPhysicsPriority = 100;
#else
        ProcessPriority = 100;
#endif

        _yaw = GlobalRotation.Y;
        _pitch = ClampPitch(Mathf.DegToRad(InitialPitchDegrees));
        _targetPitch = _pitch;
        _preArenaPitch = _pitch;
        _currentDistance = Mathf.Max(MinArmLength, DefaultDistance);
        TopLevel = true;

        ResolveCameraNodes();
        ResolveTarget();
        ConfigureCollisionRig();

        if (CaptureMouseOnReady && GetTree()?.GetFirstNodeInGroup(LevelControllerGroup) == null)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        if (IsInstanceValid(Target) && Target != null)
        {
            SnapToTarget();
        }
        else
        {
            ApplyRigOrientation();
        }

        if (SnapOnPlayerRespawn)
        {
            ConnectRespawnSignal();
        }
    }

    public override void _ExitTree()
    {
        DisconnectRespawnSignal();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && AllowCursorToggle)
        {
            if (SceneLoader.Instance != null)
            {
                SceneLoader.Instance.SetCursorMode(SceneLoader.CursorMode.UiVisible);
            }
            else
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_inputActive)
        {
            return;
        }

        if (AllowCursorToggle
            && CaptureMouseOnReady
            && @event is InputEventMouseButton mouseButton
            && mouseButton.Pressed
            && mouseButton.ButtonIndex == MouseButton.Left
            && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            if (SceneLoader.Instance != null)
            {
                SceneLoader.Instance.SetCursorMode(SceneLoader.CursorMode.GameplayCaptured);
            }
            else
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }

            return;
        }

        if (@event is not InputEventMouseMotion mouseMotion)
        {
            return;
        }

        bool canOrbit = Input.MouseMode == Input.MouseModeEnum.Captured
            || Input.IsMouseButtonPressed(MouseButton.Right);

        if (!canOrbit)
        {
            return;
        }

        float yDirection = InvertY ? 1f : -1f;
        _yaw = Mathf.Wrap(_yaw - mouseMotion.Relative.X * MouseSensitivity, -Mathf.Pi, Mathf.Pi);
        _pitch = ClampPitch(_pitch + mouseMotion.Relative.Y * MouseSensitivity * yDirection);
        _targetPitch = _pitch;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (!IsInstanceValid(Target))
        {
            Target = null;
            if (ResolveTarget())
            {
                ConfigureCollisionRig();
                SnapToTarget();
            }
        }

        if (_inputActive)
        {
            ApplyJoypadOrbit(dt);
        }

        Vector3 desiredPivot = GlobalPosition;
        float desiredMaxDist = Mathf.Max(MinArmLength, DefaultDistance);

        if (_hasArenaOverride)
        {
            Vector3 focus = _arenaPivot;
            if (IsInstanceValid(Target) && Target != null)
            {
                focus = _arenaPivot.Lerp(Target.GlobalPosition + TargetOffset, 0.35f);
            }

            if (IsInstanceValid(_arenaBoss) && _arenaBoss != null)
            {
                focus = focus.Lerp(_arenaBoss.GlobalPosition + Vector3.Up * 1.1f, 0.2f);
            }

            desiredPivot = focus;
            desiredMaxDist = _arenaDistance;
            float pitchWeight = 1f - Mathf.Exp(-6f * dt);
            _pitch = Mathf.Lerp(_pitch, _targetPitch, pitchWeight);
        }
        else
        {
            if (IsInstanceValid(Target) && Target != null)
            {
                desiredPivot = Target.GlobalPosition + TargetOffset;
            }

            if (Mathf.Abs(_pitch - _targetPitch) > 0.001f)
            {
                float pitchWeight = 1f - Mathf.Exp(-6f * dt);
                _pitch = Mathf.Lerp(_pitch, _targetPitch, pitchWeight);
            }
        }

        float followWeight = 1f - Mathf.Exp(-FollowSmoothSpeed * dt);
        GlobalPosition = GlobalPosition.Lerp(desiredPivot, followWeight);

        ApplyRigOrientation();

        if (IsInstanceValid(SpringArm) && SpringArm != null)
        {
            float armBudget = Mathf.Max(MinArmLength, SpringArm.SpringLength);
            float hitLen = Mathf.Max(MinArmLength, SpringArm.GetHitLength());
            if (hitLen < armBudget - 0.02f)
            {
                _currentDistance = hitLen;
            }
            else
            {
                float recoverWeight = 1f - Mathf.Exp(-RecoverySmoothSpeed * dt);
                _currentDistance = Mathf.Lerp(_currentDistance, desiredMaxDist, recoverWeight);
            }

            SpringArm.SpringLength = Mathf.Clamp(_currentDistance, MinArmLength, Mathf.Max(MinArmLength, desiredMaxDist));
        }
        else if (IsInstanceValid(Camera) && Camera != null)
        {
            UpdateFallbackRaycastCollision(dt, desiredMaxDist);
        }
    }

    public void SetInputActive(bool active) => _inputActive = active;

    public void SetArenaOverride(Vector3 worldPivot, float distance, float pitchDegrees = -28f, Node3D? bossNode = null)
    {
        if (!_hasArenaOverride)
        {
            _preArenaPitch = _pitch;
        }

        _hasArenaOverride = true;
        _arenaPivot = worldPivot;
        _arenaDistance = Mathf.Max(MinArmLength, distance);
        _arenaBoss = bossNode;
        _targetPitch = ClampPitch(Mathf.DegToRad(pitchDegrees));
    }

    public void ClearArenaOverride()
    {
        if (!_hasArenaOverride)
        {
            return;
        }

        _hasArenaOverride = false;
        _arenaBoss = null;
        _targetPitch = _preArenaPitch;
    }

    public void SnapToTarget()
    {
        if (!IsInstanceValid(Target) || Target == null)
        {
            return;
        }

        SnapToPosition(Target.GlobalPosition);
    }

    public void SnapToPosition(Vector3 worldPosition, float? targetYaw = null)
    {
        if (targetYaw.HasValue)
        {
            _yaw = Mathf.Wrap(targetYaw.Value, -Mathf.Pi, Mathf.Pi);
        }

        _pitch = ClampPitch(Mathf.DegToRad(InitialPitchDegrees));
        _targetPitch = _pitch;
        GlobalPosition = worldPosition + TargetOffset;
        _currentDistance = Mathf.Max(MinArmLength, _hasArenaOverride ? _arenaDistance : DefaultDistance);
        ApplyRigOrientation();

        if (IsInstanceValid(SpringArm) && SpringArm != null)
        {
            SpringArm.SpringLength = _currentDistance;
        }
        else if (IsInstanceValid(Camera) && Camera != null)
        {
            ApplyFallbackCameraOffset(_currentDistance);
        }

#if GODOT4_3_OR_GREATER
        ResetPhysicsInterpolation();
        SpringArm?.ResetPhysicsInterpolation();
        Camera?.ResetPhysicsInterpolation();
#endif
    }

    private void ApplyJoypadOrbit(float dt)
    {
        float rx = Input.GetJoyAxis(0, JoyAxis.RightX);
        float ry = Input.GetJoyAxis(0, JoyAxis.RightY);
        if (Mathf.Abs(rx) > JoypadDeadzone)
        {
            _yaw = Mathf.Wrap(_yaw - rx * JoypadOrbitSpeed * dt, -Mathf.Pi, Mathf.Pi);
        }

        if (Mathf.Abs(ry) > JoypadDeadzone)
        {
            float yDirection = InvertY ? 1f : -1f;
            _pitch = ClampPitch(_pitch + ry * JoypadOrbitSpeed * 0.7f * yDirection * dt);
            _targetPitch = _pitch;
        }
    }

    private void ApplyRigOrientation()
    {
        Basis orientation = Basis.FromEuler(new Vector3(_pitch, _yaw, 0f), EulerOrder.Yxz);
        GlobalTransform = new Transform3D(orientation, GlobalPosition);
    }

    private void UpdateFallbackRaycastCollision(float dt, float maxDistance)
    {
        Vector3 pivotPosition = GlobalPosition;
        Vector3 cameraBackDirection = GlobalTransform.Basis.Z.Normalized();
        Vector3 desiredCameraPos = pivotPosition + cameraBackDirection * maxDistance;

        float targetDistance = maxDistance;
        PhysicsDirectSpaceState3D? spaceState = GetWorld3D()?.DirectSpaceState;

        if (spaceState != null)
        {
            PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
                pivotPosition,
                desiredCameraPos,
                CollisionMask,
                _rayExclude);
            query.CollideWithBodies = true;
            query.CollideWithAreas = false;

            Godot.Collections.Dictionary hit = spaceState.IntersectRay(query);
            if (hit.Count > 0)
            {
                Vector3 hitPosition = hit["position"].AsVector3();
                float hitDistance = pivotPosition.DistanceTo(hitPosition);
                targetDistance = Mathf.Clamp(hitDistance - CollisionMargin, MinArmLength, maxDistance);
            }
        }

        if (targetDistance < _currentDistance)
        {
            _currentDistance = targetDistance;
        }
        else
        {
            float weight = 1f - Mathf.Exp(-RecoverySmoothSpeed * dt);
            _currentDistance = Mathf.Lerp(_currentDistance, targetDistance, weight);
        }

        ApplyFallbackCameraOffset(_currentDistance);
    }

    private void ApplyFallbackCameraOffset(float distance)
    {
        if (!IsInstanceValid(Camera) || Camera == null)
        {
            return;
        }

        Vector3 worldOffset = GlobalTransform.Basis.Z.Normalized() * distance;
        Camera.GlobalTransform = new Transform3D(GlobalTransform.Basis, GlobalPosition + worldOffset);
    }

    private void ResolveCameraNodes()
    {
        SpringArm ??= GetNodeOrNull<SpringArm3D>("SpringArm3D");
        Camera ??= SpringArm?.GetNodeOrNull<Camera3D>("Camera3D") ?? GetNodeOrNull<Camera3D>("Camera3D");
    }

    private bool ResolveTarget()
    {
        if (IsInstanceValid(Target))
        {
            return true;
        }

        if (GetTree().GetFirstNodeInGroup(PlayerGroup) is Node3D playerFromGroup)
        {
            Target = playerFromGroup;
            return true;
        }

        if (GetParent() is CharacterBody3D parentCharacter)
        {
            Target = parentCharacter;
            return true;
        }

        return false;
    }

    private void ConfigureCollisionRig()
    {
        _rayExclude.Clear();
        if (IsInstanceValid(Target) && Target is CollisionObject3D targetCollider)
        {
            _rayExclude.Add(targetCollider.GetRid());
        }

        if (!IsInstanceValid(SpringArm) || SpringArm == null)
        {
            return;
        }

        SpringArm.SpringLength = Mathf.Max(MinArmLength, DefaultDistance);
        SpringArm.Margin = CollisionMargin;
        SpringArm.CollisionMask = CollisionMask;
        SpringArm.Position = Vector3.Zero;
        SpringArm.Rotation = Vector3.Zero;
        if (SpringArm.Shape is SphereShape3D existingSphere)
        {
            existingSphere.Radius = CollisionMargin;
        }
        else
        {
            SpringArm.Shape = new SphereShape3D { Radius = CollisionMargin };
        }

        SpringArm.ClearExcludedObjects();
        foreach (Rid excludedRid in _rayExclude)
        {
            SpringArm.AddExcludedObject(excludedRid);
        }

        if (IsInstanceValid(Camera) && Camera != null)
        {
            Camera.Position = Vector3.Zero;
            Camera.Rotation = Vector3.Zero;
        }
    }

    private void ConnectRespawnSignal()
    {
        DisconnectRespawnSignal();

        Node? controller = GetTree().GetFirstNodeInGroup(LevelControllerGroup);
        if (controller == null || !controller.HasSignal(PlayerRespawnedSignal))
        {
            return;
        }

        Callable handler = new(this, MethodName.OnPlayerRespawned);
        if (!controller.IsConnected(PlayerRespawnedSignal, handler)
            && controller.Connect(PlayerRespawnedSignal, handler) == Error.Ok)
        {
            _connectedLevelController = controller;
        }
    }

    private void DisconnectRespawnSignal()
    {
        if (!IsInstanceValid(_connectedLevelController) || _connectedLevelController == null)
        {
            _connectedLevelController = null;
            return;
        }

        Callable handler = new(this, MethodName.OnPlayerRespawned);
        if (_connectedLevelController.IsConnected(PlayerRespawnedSignal, handler))
        {
            _connectedLevelController.Disconnect(PlayerRespawnedSignal, handler);
        }

        _connectedLevelController = null;
    }

    private void OnPlayerRespawned(Vector3 spawnPosition) => SnapToPosition(spawnPosition);

    private float ClampPitch(float pitchRadians)
    {
        float minRad = Mathf.DegToRad(Mathf.Min(MinPitchDegrees, MaxPitchDegrees));
        float maxRad = Mathf.DegToRad(Mathf.Max(MinPitchDegrees, MaxPitchDegrees));
        return Mathf.Clamp(pitchRadians, minRad, maxRad);
    }
}
