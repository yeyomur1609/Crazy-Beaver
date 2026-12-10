#nullable enable

using System.Collections.Generic;
using Beaver3D.Core;
using Godot;

namespace Beaver3D.World;

/// <summary>Checkpoint 3D validado contra LevelController, preservando el material original al desactivarse.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class Checkpoint3D : Area3D
{
    private const float SamePositionEpsilonSq = 0.0004f;

    [Signal]
    public delegate void ActivatedEventHandler(Vector3 spawnPosition);

    [ExportGroup("Spawn")]
    [Export] public Node3D? SpawnPoint { get; set; }
    [Export] public Vector3 SpawnOffset { get; set; } = new(0f, 0.5f, 0f);
    [Export] public bool AllowReactivation { get; set; }

    [ExportGroup("Visuals & Audio")]
    [Export] public Node3D? FlagNode { get; set; }
    [Export(PropertyHint.Range, "0.0,5.0,0.05")] public float FlagRaiseHeight { get; set; } = 1.2f;
    [Export(PropertyHint.Range, "0.05,2.0,0.05")] public float FlagRaiseDuration { get; set; } = 0.35f;
    [Export] public Material? ActiveMaterial { get; set; }
    [Export] public AudioStreamPlayer3D? ActivateAudio { get; set; }

    private readonly Dictionary<MeshInstance3D, Material?> _originalFlagMaterials = new();
    private Node? _connectedController;
    private Tween? _flagTween;
    private Vector3 _flagRestLocalPos;
    private bool _isActive;
    private bool _wasEverActivated;

    public Vector3 SpawnPosition => IsInstanceValid(SpawnPoint) && SpawnPoint != null
        ? SpawnPoint.GlobalPosition
        : GlobalPosition + SpawnOffset;

    public override void _Ready()
    {
        SpawnPoint ??= GetNodeOrNull<Node3D>("SpawnPoint");
        FlagNode ??= GetNodeOrNull<Node3D>("FlagNode");
        ActivateAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("ActivateAudio");

        if (FlagNode != null)
        {
            _flagRestLocalPos = FlagNode.Position;
            CacheOriginalMaterials(FlagNode);
        }

        BodyEntered += OnBodyEntered;
        ConnectController();
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        if (IsInstanceValid(_connectedController) && _connectedController != null)
        {
            Callable handler = new(this, MethodName.OnCheckpointActivated);
            if (_connectedController.IsConnected("CheckpointActivated", handler))
            {
                _connectedController.Disconnect("CheckpointActivated", handler);
            }
        }

        KillFlagTween();
    }

    private void OnBodyEntered(Node3D body)
    {
        if (!body.IsInGroup("player") || _isActive || (_wasEverActivated && !AllowReactivation))
        {
            return;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is not LevelController controller)
        {
            return;
        }

        Vector3 spawn = SpawnPosition;
        if (!controller.SetCheckpoint(spawn))
        {
            return;
        }

        _wasEverActivated = true;
        SetActiveVisual(true);

        if (IsInstanceValid(ActivateAudio) && ActivateAudio != null && ActivateAudio.Stream != null)
        {
            ActivateAudio.Play();
        }

        EmitSignal(SignalName.Activated, spawn);
    }

    private void OnCheckpointActivated(Vector3 checkpointPosition)
    {
        bool isMine = checkpointPosition.DistanceSquaredTo(SpawnPosition) <= SamePositionEpsilonSq;
        if (!isMine && _isActive)
        {
            SetActiveVisual(false);
        }
    }

    private void SetActiveVisual(bool active)
    {
        _isActive = active;
        if (!IsInstanceValid(FlagNode) || FlagNode == null)
        {
            return;
        }

        if (ActiveMaterial != null)
        {
            if (active)
            {
                ApplyMaterialRecursive(FlagNode, ActiveMaterial);
            }
            else
            {
                RestoreOriginalMaterials(FlagNode);
            }
        }

        KillFlagTween();
        Vector3 target = _flagRestLocalPos + (active ? new Vector3(0f, FlagRaiseHeight, 0f) : Vector3.Zero);
        _flagTween = CreateTween();
        _flagTween.TweenProperty(FlagNode, "position", target, FlagRaiseDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
    }

    private void CacheOriginalMaterials(Node node)
    {
        if (node is MeshInstance3D mesh && !_originalFlagMaterials.ContainsKey(mesh))
        {
            _originalFlagMaterials[mesh] = mesh.MaterialOverride;
        }

        foreach (Node child in node.GetChildren())
        {
            CacheOriginalMaterials(child);
        }
    }

    private void RestoreOriginalMaterials(Node node)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.MaterialOverride = _originalFlagMaterials.TryGetValue(mesh, out Material? original) ? original : null;
        }

        foreach (Node child in node.GetChildren())
        {
            RestoreOriginalMaterials(child);
        }
    }

    private static void ApplyMaterialRecursive(Node node, Material material)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.MaterialOverride = material;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyMaterialRecursive(child, material);
        }
    }

    private void KillFlagTween()
    {
        if (_flagTween != null && IsInstanceValid(_flagTween) && _flagTween.IsRunning())
        {
            _flagTween.Kill();
        }

        _flagTween = null;
    }

    private void ConnectController()
    {
        Node? controller = GetTree().GetFirstNodeInGroup("level_controller");
        if (controller == null || !controller.HasSignal("CheckpointActivated"))
        {
            return;
        }

        Callable handler = new(this, MethodName.OnCheckpointActivated);
        if (!controller.IsConnected("CheckpointActivated", handler)
            && controller.Connect("CheckpointActivated", handler) == Error.Ok)
        {
            _connectedController = controller;
        }
    }
}
