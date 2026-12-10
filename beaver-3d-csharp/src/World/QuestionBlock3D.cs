#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.World;

/// <summary>Bloque "?" interactivo estilo Super Mario Bros.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class QuestionBlock3D : StaticBody3D
{
    [Signal]
    public delegate void BlockActivatedEventHandler(Node3D? activator, int remainingUses);

    [Signal]
    public delegate void BlockDepletedEventHandler();

    [ExportGroup("Interaction")]
    [Export] public Area3D? BottomHitArea { get; set; }
    [Export(PropertyHint.Range, "0.0,10.0,0.05")] public float MinUpwardVelocity { get; set; } = 0.1f;
    [Export] public bool RequirePlayerBelowBlock { get; set; } = true;
    [Export(PropertyHint.Range, "1,20,1")] public int MaxUses { get; set; } = 1;

    [ExportGroup("Bounce & Visuals")]
    [Export] public Node3D? VisualNode { get; set; }
    [Export] public Material? UsedMaterial { get; set; }
    [Export(PropertyHint.Range, "0.05,1.5,0.05")] public float BounceHeight { get; set; } = 0.35f;
    [Export(PropertyHint.Range, "0.02,0.5,0.01")] public float BounceUpDuration { get; set; } = 0.08f;
    [Export(PropertyHint.Range, "0.02,0.5,0.01")] public float BounceDownDuration { get; set; } = 0.12f;
    [Export] public AudioStreamPlayer3D? HitAudio { get; set; }

    [ExportGroup("Reward")]
    [Export] public PackedScene? RewardScene { get; set; }
    [Export] public Node3D? RewardSpawnPoint { get; set; }
    [Export(PropertyHint.Range, "0.2,3.0,0.05")] public float RewardSpawnHeightOffset { get; set; } = 1.1f;
    [Export(PropertyHint.Range, "0.0,2.0,0.05")] public float RewardPopHeight { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "0.05,1.0,0.01")] public float RewardPopDuration { get; set; } = 0.22f;
    [Export] public bool GrantDirectRewardWhenNoScene { get; set; } = true;
    [Export(PropertyHint.Range, "1,99,1")] public int DirectCoinReward { get; set; } = 1;
    [Export(PropertyHint.Range, "0,10000,10")] public int DirectScoreReward { get; set; } = 100;

    private int _remainingUses;
    private bool _isBouncing;
    private Vector3 _restVisualLocalPos;
    private Tween? _bounceTween;

    public bool IsUsed => _remainingUses <= 0;

    public override void _Ready()
    {
        _remainingUses = Mathf.Max(1, MaxUses);
        BottomHitArea ??= GetNodeOrNull<Area3D>("BottomHitArea");
        RewardSpawnPoint ??= GetNodeOrNull<Node3D>("RewardSpawnPoint");
        VisualNode ??= GetNodeOrNull<Node3D>("Visual");
        HitAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("HitAudio");

        if (BottomHitArea != null)
        {
            BottomHitArea.BodyEntered += OnBottomHitAreaBodyEntered;
        }
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(BottomHitArea) && BottomHitArea != null)
        {
            BottomHitArea.BodyEntered -= OnBottomHitAreaBodyEntered;
        }

        if (_bounceTween != null && IsInstanceValid(_bounceTween) && _bounceTween.IsRunning())
        {
            _bounceTween.Kill();
        }
    }

    public bool TryHitFromBelow(Node3D? activator)
    {
        if (IsUsed || _isBouncing)
        {
            return false;
        }

        if (activator != null && RequirePlayerBelowBlock && activator.GlobalPosition.Y >= GlobalPosition.Y)
        {
            return false;
        }

        ExecuteActivation(activator);
        return true;
    }

    private void OnBottomHitAreaBodyEntered(Node3D body)
    {
        if (IsUsed || _isBouncing || !body.IsInGroup("player"))
        {
            return;
        }

        if (body is CharacterBody3D characterBody)
        {
            if (characterBody.IsOnFloor() && !characterBody.IsOnCeiling() && characterBody.Velocity.Y <= 0f)
            {
                return;
            }

            if (!characterBody.IsOnCeiling() && characterBody.Velocity.Y < MinUpwardVelocity)
            {
                return;
            }
        }

        TryHitFromBelow(body);
    }

    private void ExecuteActivation(Node3D? activator)
    {
        _remainingUses--;
        PlayBounceAnimation();

        if (IsInstanceValid(HitAudio) && HitAudio != null && HitAudio.Stream != null)
        {
            HitAudio.Play();
        }

        if (RewardScene != null)
        {
            CallDeferred(MethodName.SpawnRewardDeferred);
        }
        else if (GrantDirectRewardWhenNoScene)
        {
            CallDeferred(MethodName.SpawnDirectCoinBurst);
            if (GetTree().GetFirstNodeInGroup("level_controller") is LevelController level)
            {
                level.CallDeferred(LevelController.MethodName.AddCoin, DirectCoinReward);
                if (DirectScoreReward > 0)
                {
                    level.CallDeferred(LevelController.MethodName.AddScore, DirectScoreReward);
                }
            }
        }

        Variant activatorVariant = activator != null ? Variant.From(activator) : default;
        EmitSignal(SignalName.BlockActivated, activatorVariant, _remainingUses);

        if (IsUsed)
        {
            MarkAsUsed();
        }
    }

    private void PlayBounceAnimation()
    {
        _isBouncing = true;
        if (!IsInstanceValid(VisualNode) || VisualNode == null)
        {
            _isBouncing = false;
            return;
        }

        _restVisualLocalPos = VisualNode.Position;
        Vector3 peak = _restVisualLocalPos + new Vector3(0f, BounceHeight, 0f);
        if (_bounceTween != null && IsInstanceValid(_bounceTween) && _bounceTween.IsRunning())
        {
            _bounceTween.Kill();
        }

        _bounceTween = CreateTween();
        _bounceTween.TweenProperty(VisualNode, "position", peak, BounceUpDuration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _bounceTween.TweenProperty(VisualNode, "position", _restVisualLocalPos, BounceDownDuration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _bounceTween.TweenCallback(Callable.From(() => _isBouncing = false));
    }

    private void SpawnRewardDeferred()
    {
        if (!IsInsideTree() || RewardScene == null)
        {
            return;
        }

        Node rewardInstance = RewardScene.Instantiate();
        Node spawnParent = GetParent() ?? this;
        Vector3 startPos = IsInstanceValid(RewardSpawnPoint) && RewardSpawnPoint != null
            ? RewardSpawnPoint.GlobalPosition
            : GlobalPosition + new Vector3(0f, RewardSpawnHeightOffset, 0f);

        if (rewardInstance is Node3D rewardBeforeAdd)
        {
            rewardBeforeAdd.Position = spawnParent is Node3D parent3D
                ? parent3D.ToLocal(startPos)
                : startPos;
        }

        spawnParent.AddChild(rewardInstance);

        if (rewardInstance is Node3D reward3D)
        {
            reward3D.GlobalPosition = startPos;
            if (reward3D is not PhysicsBody3D && RewardPopHeight > 0f && RewardPopDuration > 0f)
            {
                Vector3 targetPos = startPos + new Vector3(0f, RewardPopHeight, 0f);
                Tween popTween = reward3D.CreateTween();
                popTween.TweenProperty(reward3D, "global_position", targetPos, RewardPopDuration)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
            }
        }
    }

    private void SpawnDirectCoinBurst()
    {
        if (!IsInsideTree())
        {
            return;
        }

        Vector3 startPos = IsInstanceValid(RewardSpawnPoint) && RewardSpawnPoint != null
            ? RewardSpawnPoint.GlobalPosition
            : GlobalPosition + new Vector3(0f, RewardSpawnHeightOffset, 0f);
        MeshInstance3D coinBurst = new()
        {
            TopLevel = true,
            RotationDegrees = new Vector3(90f, 0f, 0f),
            Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.28f, Height = 0.08f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.84f, 0.16f),
                Metallic = 0.7f,
                Roughness = 0.2f,
                EmissionEnabled = true,
                Emission = new Color(0.55f, 0.4f, 0.04f)
            }
        };
        AddChild(coinBurst);
        coinBurst.GlobalPosition = startPos;

        Tween t = coinBurst.CreateTween();
        t.TweenProperty(coinBurst, "global_position:y", startPos.Y + 1.0f, 0.22f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(coinBurst, "rotation_degrees:y", 540f, 0.36f);
        t.TweenProperty(coinBurst, "scale", Vector3.Zero, 0.14f);
        t.TweenCallback(Callable.From(coinBurst.QueueFree));
    }

    private void MarkAsUsed()
    {
        if (UsedMaterial != null && IsInstanceValid(VisualNode) && VisualNode != null)
        {
            ApplyUsedMaterialRecursive(VisualNode, UsedMaterial);
        }

        if (IsInstanceValid(BottomHitArea) && BottomHitArea != null)
        {
            BottomHitArea.SetDeferred(Area3D.PropertyName.Monitoring, false);
            BottomHitArea.SetDeferred(Area3D.PropertyName.Monitorable, false);
        }

        EmitSignal(SignalName.BlockDepleted);
    }

    private static void ApplyUsedMaterialRecursive(Node node, Material material)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.MaterialOverride = material;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyUsedMaterialRecursive(child, material);
        }
    }
}
