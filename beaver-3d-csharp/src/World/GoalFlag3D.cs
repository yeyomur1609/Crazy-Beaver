#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.World;

/// <summary>Meta / bandera de nivel estilo Super Mario Bros. Delega la transición en LevelController.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class GoalFlag3D : Area3D
{
    [Signal]
    public delegate void GoalReachedEventHandler(Node3D player, int bonusScore);

    [ExportGroup("Scoring")]
    [Export(PropertyHint.Range, "0,10000,50")] public int BaseBonus { get; set; } = 1000;
    [Export(PropertyHint.Range, "0,10000,50")] public int MaxHeightBonus { get; set; } = 4000;
    [Export(PropertyHint.Range, "0.5,30.0,0.1")] public float PoleHeight { get; set; } = 6.0f;

    [ExportGroup("Transition Override")]
    [Export(PropertyHint.File, "*.tscn")] public string NextScenePath { get; set; } = string.Empty;
    [Export(PropertyHint.Range, "-1.0,10.0,0.1")] public float TransitionDelay { get; set; } = -1.0f;

    [ExportGroup("Visuals & Audio")]
    [Export] public Node3D? PoleBase { get; set; }
    [Export] public Node3D? FlagNode { get; set; }
    [Export(PropertyHint.Range, "0.0,10.0,0.05")] public float FlagLowerDistance { get; set; } = 4.5f;
    [Export(PropertyHint.Range, "0.1,5.0,0.05")] public float FlagLowerDuration { get; set; } = 1.0f;
    [Export] public AudioStreamPlayer3D? GoalAudio { get; set; }

    private bool _isReached;
    private Tween? _flagTween;

    public override void _Ready()
    {
        PoleBase ??= GetNodeOrNull<Node3D>("PoleBase");
        FlagNode ??= GetNodeOrNull<Node3D>("FlagNode");
        GoalAudio ??= GetNodeOrNull<AudioStreamPlayer3D>("GoalAudio");
        BodyEntered += OnBodyEntered;
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        if (_flagTween != null && IsInstanceValid(_flagTween) && _flagTween.IsRunning())
        {
            _flagTween.Kill();
        }
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_isReached || !body.IsInGroup("player"))
        {
            return;
        }

        if (GetTree().GetFirstNodeInGroup("level_controller") is not LevelController controller)
        {
            return;
        }

        int bonus = ComputeBonus(body);
        if (!controller.CompleteLevel(bonus, NextScenePath, TransitionDelay))
        {
            return;
        }

        _isReached = true;
        SetDeferred(Area3D.PropertyName.Monitoring, false);
        PlayFlagLowering();

        if (IsInstanceValid(GoalAudio) && GoalAudio != null && GoalAudio.Stream != null)
        {
            GoalAudio.Play();
        }

        EmitSignal(SignalName.GoalReached, body, bonus);
    }

    private int ComputeBonus(Node3D player)
    {
        float baseY = IsInstanceValid(PoleBase) && PoleBase != null ? PoleBase.GlobalPosition.Y : GlobalPosition.Y;
        float t = PoleHeight > 0f ? Mathf.Clamp((player.GlobalPosition.Y - baseY) / PoleHeight, 0f, 1f) : 0f;
        return Mathf.Max(0, BaseBonus) + Mathf.RoundToInt(Mathf.Max(0, MaxHeightBonus) * t);
    }

    private void PlayFlagLowering()
    {
        if (!IsInstanceValid(FlagNode) || FlagNode == null || FlagLowerDistance <= 0f)
        {
            return;
        }

        Vector3 target = FlagNode.Position - new Vector3(0f, FlagLowerDistance, 0f);
        _flagTween = CreateTween();
        _flagTween.TweenProperty(FlagNode, "position", target, FlagLowerDuration)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }
}
