#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.Player;

/// <summary>
/// Cámara orbital en tercera persona para el jugador.
/// Respeta la propiedad de cursor de SceneLoader/LevelController y soporta encuadre especial para Boss Fights.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class CameraRig3D : Node3D
{
    private const float MinArmLength = 0.5f;

    private static readonly StringName PlayerGroup = "player";
    private static readonly StringName LevelControllerGroup = "level_controller";
    private static readonly StringName PlayerRespawnedSignal = "PlayerRespawned";

    [ExportGroup("Target")]
    [Export] public Node3D? Target { get; set; }
    [Export] public Vector3 TargetOffset { get; set; } = new(0f, 1.35f, 0f);
    [Export(PropertyHint.Range, "0.5,40.0,0.5")] public float FollowSmoothSpeed { get; set; } = 10f;
    [Export] public bool SnapOnPlayerRespawn { get; set; } = true;

    [ExportGroup("Orbit")]
    [Export(PropertyHint.Range, "0.0005,0.02,0.0005")] public float MouseSensitivity { get; set; } = 0.003f;
    [Export(PropertyHint.Range, "-85.0,0.0,1.0")] public float MinPitchDegrees { get; set; } = -65f;
    [Export(PropertyHint.Range, "0.0,85.0,1.0")] public float MaxPitchDegrees { get; set; } = 25f;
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
    private float _currentDistance;
    private bool _inputActive = true;
    private bool _hasArenaOverride;
    private Vector3 _arenaPivot;
    private float _arenaDistance;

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
        _currentDistance = Mathf.Max(MinArmLength, DefaultDistance);
        TopLevel = true;

        ResolveCameraNodes();
        ResolveTarget();
        ConfigureCollisionRig();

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

        if (_hasArenaOverride)
        {
            Vector3 targetPos = IsInstanceValid(Target) && Target != null
                ? _arenaPivot.Lerp(Target.GlobalPosition + TargetOffset, 0.35f)
                : _arenaPivot;
            float w = 1f - Mathf.Exp(-FollowSmoothSpeed * dt);
            GlobalPosition = GlobalPosition.Lerp(targetPos, w);
            if (IsInstanceValid(SpringArm) && SpringArm != null)
            {
                SpringArm.SpringLength = Mathf.Lerp(SpringArm.SpringLength, _arenaDistance, w);
            }
        }
        else if (IsInstanceValid(Target) && Target != null)
        {
            Vector3 desiredPivot = Target.GlobalPosition + TargetOffset;
            float followWeight = 1f - Mathf.Exp(-FollowSmoothSpeed * dt);
            GlobalPosition = GlobalPosition.Lerp(desiredPivot, followWeight);
            if (IsInstanceValid(SpringArm) && SpringArm != null)
            {
                SpringArm.SpringLength = Mathf.Lerp(SpringArm.SpringLength, Mathf.Max(MinArmLength, DefaultDistance), followWeight);
            }
        }

        ApplyRigOrientation();

        if (!IsInstanceValid(SpringArm) && IsInstanceValid(Camera) && Camera != null)
        {
            UpdateFallbackRaycastCollision(dt);
        }
    }

    public void SetInputActive(bool active) => _inputActive = active;

    public void SetArenaOverride(Vector3 worldPivot, float distance, float pitchDegrees = -28f)
    {
        _hasArenaOverride = true;
        _arenaPivot = worldPivot;
        _arenaDistance = Mathf.Max(MinArmLength, distance);
        _pitch = ClampPitch(Mathf.DegToRad(pitchDegrees));
    }

    public void ClearArenaOverride()
    {
        _hasArenaOverride = false;
        if (IsInstanceValid(SpringArm) && SpringArm != null)
        {
            SpringArm.SpringLength = Mathf.Max(MinArmLength, DefaultDistance);
        }
    }

    public void SnapToTarget()
    {
        if (!IsInstanceValid(Target) || Target == null)
        {
            return;
        }

        SnapToPosition(Target.GlobalPosition);
    }

    public void SnapToPosition(Vector3 worldPosition)
    {
        GlobalPosition = worldPosition + TargetOffset;
        _currentDistance = Mathf.Max(MinArmLength, DefaultDistance);
        ApplyRigOrientation();
#if GODOT4_3_OR_GREATER
        ResetPhysicsInterpolation();
#endif

        if (!IsInstanceValid(SpringArm) && IsInstanceValid(Camera) && Camera != null)
        {
            ApplyFallbackCameraOffset(_currentDistance);
#if GODOT4_3_OR_GREATER
            Camera.ResetPhysicsInterpolation();
#endif
        }
    }

    private void ApplyRigOrientation()
    {
        Basis orientation = Basis.FromEuler(new Vector3(_pitch, _yaw, 0f), EulerOrder.Yxz);
        GlobalTransform = new Transform3D(orientation, GlobalPosition);
    }

    private void UpdateFallbackRaycastCollision(float dt)
    {
        float maxDistance = Mathf.Max(MinArmLength, _hasArenaOverride ? _arenaDistance : DefaultDistance);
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
                targetDistance = Mathf.Clamp(hitDistance - CollisionMargin, 0f, maxDistance);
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
        SpringArm.Shape ??= new SphereShape3D { Radius = CollisionMargin };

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
