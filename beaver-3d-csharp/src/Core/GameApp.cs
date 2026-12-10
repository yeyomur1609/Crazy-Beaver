#nullable enable

using Beaver3D.Data;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Autoload raíz (/root/GameApp) que agrupa el catálogo, el gestor de guardado y la sesión activa.
/// </summary>
public partial class GameApp : Node
{
    public const string DefaultCatalogPath = "res://resources/GameCatalog.tres";

    [Export(PropertyHint.File, "*.tres")] public string CatalogPath { get; set; } = DefaultCatalogPath;

    [Signal]
    public delegate void SessionUpdatedEventHandler();

    [Signal]
    public delegate void RewardUnlockedEventHandler(string rewardId, string rewardTitle);

    public static GameApp? Instance { get; private set; }

    public GameCatalog Catalog { get; private set; } = new();
    public SaveManager SaveManager { get; private set; } = null!;
    public GameSession Session { get; private set; } = null!;

    private bool _trackPlayTime;

    public override void _EnterTree()
    {
        if (Instance != null && !ReferenceEquals(Instance, this))
        {
            QueueFree();
            return;
        }

        Instance = this;
        ProcessMode = ProcessModeEnum.Always;

        if (ResourceLoader.Exists(CatalogPath))
        {
            Catalog = ResourceLoader.Load<GameCatalog>(CatalogPath) ?? new GameCatalog();
        }
        else
        {
            GD.PushWarning($"{nameof(GameApp)}: no se encontró '{CatalogPath}', se usa catálogo vacío.");
        }

        SaveManager = new SaveManager();
        Session = new GameSession(SaveManager, Catalog);
        Session.SessionChanged += OnSessionChanged;
        Session.RewardUnlocked += OnRewardUnlocked;
    }

    public override void _Process(double delta)
    {
        if (_trackPlayTime && !GetTree().Paused)
        {
            Session.AddPlayTime(delta);
        }
    }

    public override void _ExitTree()
    {
        if (Session != null)
        {
            Session.SessionChanged -= OnSessionChanged;
            Session.RewardUnlocked -= OnRewardUnlocked;
        }

        if (ReferenceEquals(Instance, this))
        {
            Instance = null;
        }
    }

    public void SetPlayTimeTracking(bool enabled) => _trackPlayTime = enabled;

    private void OnSessionChanged() => EmitSignal(SignalName.SessionUpdated);

    private void OnRewardUnlocked(RewardDefinition reward) =>
        EmitSignal(SignalName.RewardUnlocked, reward.RewardId, reward.Title);
}
