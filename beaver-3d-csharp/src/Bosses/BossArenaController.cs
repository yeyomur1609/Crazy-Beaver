#nullable enable

using Beaver3D.Player;
using Beaver3D.UI;
using Beaver3D.World;
using Godot;

namespace Beaver3D.Bosses;

/// <summary>
/// Controla la arena de Boss Fight: bloquea la entrada sin atrapar al jugador, encuadra cámara
/// con jefe + jugador, vincula HUD del jefe y suelta el GoalFlag3D de victoria al derrotarlo.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class BossArenaController : Node3D
{
    [Export] public BossBase3D? Boss { get; set; }
    [Export] public Area3D? EntryTrigger { get; set; }
    [Export] public StaticBody3D? ArenaGate { get; set; }
    [Export] public GoalFlag3D? VictoryGoal { get; set; }
    [Export] public Marker3D? CameraPivot { get; set; }
    [Export(PropertyHint.Range, "6.0,25.0,0.5")] public float ArenaCameraDistance { get; set; } = 12.5f;

    private bool _encounterActive;
    private bool _encounterCleared;

    public override void _Ready()
    {
        Boss ??= GetNodeOrNull<BossBase3D>("Boss");
        EntryTrigger ??= GetNodeOrNull<Area3D>("EntryTrigger");
        ArenaGate ??= GetNodeOrNull<StaticBody3D>("ArenaGate");
        VictoryGoal ??= GetNodeOrNull<GoalFlag3D>("VictoryGoal");
        CameraPivot ??= GetNodeOrNull<Marker3D>("CameraPivot");

        SetGateClosed(false);
        SetVictoryGoalActive(false);

        if (EntryTrigger != null)
        {
            EntryTrigger.BodyEntered += OnEntryBodyEntered;
        }

        if (Boss != null)
        {
            Boss.BossDefeated += OnBossDefeated;
            Boss.HealthChanged += OnBossHealthChanged;
        }
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(EntryTrigger) && EntryTrigger != null)
        {
            EntryTrigger.BodyEntered -= OnEntryBodyEntered;
        }

        if (IsInstanceValid(Boss) && Boss != null)
        {
            Boss.BossDefeated -= OnBossDefeated;
            Boss.HealthChanged -= OnBossHealthChanged;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_encounterActive || _encounterCleared)
        {
            return;
        }

        // Prevent horizontal dash/jump bypass past the EntryTrigger volume.
        if (IsInstanceValid(ArenaGate) && ArenaGate != null
            && GetTree().GetFirstNodeInGroup("player") is PlayerController3D player)
        {
            if (player.GlobalPosition.Z <= ArenaGate.GlobalPosition.Z - 2.2f)
            {
                BeginEncounter(player);
            }
        }
    }

    public void ResetEncounter()
    {
        if (_encounterCleared)
        {
            return;
        }

        _encounterActive = false;
        SetGateClosed(false);
        EntryTrigger?.SetDeferred(Area3D.PropertyName.Monitoring, true);
        Boss?.ResetBoss();

        PlayerController3D? player = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
        player?.CameraRig?.ClearArenaOverride();

        if (GetTree().GetFirstNodeInGroup("hud_controller") is HudController hud)
        {
            hud.HideBossBar();
        }
    }

    private void OnEntryBodyEntered(Node3D body)
    {
        if (_encounterActive || _encounterCleared || body is not PlayerController3D player)
        {
            return;
        }

        BeginEncounter(player);
    }

    private void BeginEncounter(PlayerController3D player)
    {
        if (_encounterActive || _encounterCleared)
        {
            return;
        }

        _encounterActive = true;
        EntryTrigger?.SetDeferred(Area3D.PropertyName.Monitoring, false);
        SetGateClosed(true);

        Vector3 pivot = IsInstanceValid(CameraPivot) && CameraPivot != null
            ? CameraPivot.GlobalPosition
            : GlobalPosition + new Vector3(0f, 2.2f, 0f);
        player.CameraRig?.SetArenaOverride(pivot, ArenaCameraDistance, -28f, Boss);

        Boss?.StartEncounter(player);
    }

    private void OnBossHealthChanged(int hp, int maxHp, string bossName)
    {
        if (_encounterActive && GetTree().GetFirstNodeInGroup("hud_controller") is HudController hud)
        {
            hud.UpdateBossBar(bossName, hp, maxHp);
        }
    }

    private void OnBossDefeated()
    {
        _encounterCleared = true;
        _encounterActive = false;
        SetGateClosed(false);
        SetVictoryGoalActive(true);

        PlayerController3D? player = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
        player?.CameraRig?.ClearArenaOverride();

        if (GetTree().GetFirstNodeInGroup("hud_controller") is HudController hud)
        {
            hud.HideBossBar();
        }
    }

    private void SetGateClosed(bool closed)
    {
        if (!IsInstanceValid(ArenaGate) || ArenaGate == null)
        {
            return;
        }

        ArenaGate.Visible = closed;
        ArenaGate.SetDeferred(CollisionObject3D.PropertyName.CollisionLayer, closed ? 1u : 0u);
    }

    private void SetVictoryGoalActive(bool active)
    {
        if (!IsInstanceValid(VictoryGoal) || VictoryGoal == null)
        {
            return;
        }

        VictoryGoal.Visible = active;
        VictoryGoal.SetDeferred(Area3D.PropertyName.Monitoring, active);
        VictoryGoal.SetDeferred(Area3D.PropertyName.Monitorable, active);
    }
}
