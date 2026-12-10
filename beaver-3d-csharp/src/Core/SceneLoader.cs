#nullable enable

using System;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Autoload (/root/SceneLoader) dueño único de transiciones de escena, pantalla de carga asíncrona,
/// limpieza de pausa al cambiar de escena y propiedad del cursor.
/// </summary>
public partial class SceneLoader : Node
{
    public enum CursorMode
    {
        UiVisible = 0,
        GameplayCaptured = 1
    }

    public const string TitleScenePath = "res://scenes/ui/TitleScreen.tscn";
    public const string WorldMapScenePath = "res://scenes/ui/WorldMapScreen.tscn";
    public const string RewardsScenePath = "res://scenes/ui/RewardsScreen.tscn";
    public const string LoadingScenePath = "res://scenes/ui/LoadingScreen.tscn";

    public static SceneLoader? Instance { get; private set; }

    public string PendingScenePath { get; private set; } = string.Empty;
    public LevelDefinition? PendingLevel { get; private set; }
    public CursorMode CurrentCursorMode { get; private set; } = CursorMode.UiVisible;
    public bool IsTransitioning => _isTransitioning;

    private CanvasLayer _fadeLayer = null!;
    private ColorRect _fadeRect = null!;
    private bool _isTransitioning;
    private CursorMode _targetCursorMode = CursorMode.UiVisible;

    public override void _EnterTree()
    {
        if (Instance != null && !ReferenceEquals(Instance, this))
        {
            QueueFree();
            return;
        }

        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        BuildFadeOverlay();
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(Instance, this))
        {
            Instance = null;
        }
    }

    public void SetCursorMode(CursorMode mode)
    {
        CurrentCursorMode = mode;
        Input.MouseMode = mode == CursorMode.GameplayCaptured
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }

    public void LoadUiScene(string scenePath)
    {
        if (_isTransitioning || string.IsNullOrWhiteSpace(scenePath))
        {
            return;
        }

        PendingLevel = null;
        PendingScenePath = string.Empty;
        GameApp.Instance?.SetPlayTimeTracking(false);
        _ = RunSimpleTransitionAsync(scenePath, CursorMode.UiVisible);
    }

    public void LoadLevel(LevelDefinition level)
    {
        if (_isTransitioning)
        {
            return;
        }

        if (level == null || string.IsNullOrWhiteSpace(level.ScenePath))
        {
            RecoverToTitle("LevelDefinition inválido o sin ScenePath.");
            return;
        }

        PendingLevel = level;
        PendingScenePath = level.ScenePath;
        _targetCursorMode = CursorMode.GameplayCaptured;
        _ = RunLoadingScreenTransitionAsync();
    }

    public void LoadSceneWithScreen(string scenePath, CursorMode targetCursor)
    {
        if (_isTransitioning || string.IsNullOrWhiteSpace(scenePath))
        {
            return;
        }

        PendingLevel = GameApp.Instance?.Catalog.GetLevelByScenePath(scenePath);
        PendingScenePath = scenePath;
        _targetCursorMode = targetCursor;
        _ = RunLoadingScreenTransitionAsync(useExplicitCursor: true);
    }

    public void CompleteThreadedLoad(PackedScene loadedScene)
    {
        if (loadedScene == null)
        {
            RecoverToTitle("Escena nula recibida de LoadingScreen.");
            return;
        }

        _ = FinishThreadedTransitionAsync(loadedScene);
    }

    public void RecoverToTitle(string reason)
    {
        GD.PushError($"{nameof(SceneLoader)}: {reason}");
        PendingLevel = null;
        PendingScenePath = string.Empty;
        _isTransitioning = false;
        GetTree().Paused = false;
        GameApp.Instance?.SetPlayTimeTracking(false);
        SetCursorMode(CursorMode.UiVisible);

        if (ResourceLoader.Exists(TitleScenePath))
        {
            GetTree().ChangeSceneToFile(TitleScenePath);
        }

        _fadeRect.Modulate = new Color(1f, 1f, 1f, 0f);
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
    }

    public void PlayTeleportFade(Action midpointAction, float fadeDuration = 0.22f)
    {
        if (_isTransitioning)
        {
            return;
        }

        _ = RunTeleportFadeAsync(midpointAction, fadeDuration);
    }

    private async System.Threading.Tasks.Task RunSimpleTransitionAsync(string scenePath, CursorMode cursorMode)
    {
        _isTransitioning = true;
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Stop;
        SetCursorMode(CursorMode.UiVisible);

        await FadeTo(1f, 0.20f);
        GetTree().Paused = false;

        if (!ResourceLoader.Exists(scenePath))
        {
            RecoverToTitle($"No existe la escena '{scenePath}'.");
            return;
        }

        Error err = GetTree().ChangeSceneToFile(scenePath);
        if (err != Error.Ok)
        {
            RecoverToTitle($"ChangeSceneToFile('{scenePath}') falló: {err}");
            return;
        }

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SetCursorMode(cursorMode);
        await FadeTo(0f, 0.22f);

        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        _isTransitioning = false;
    }

    private async System.Threading.Tasks.Task RunLoadingScreenTransitionAsync(bool useExplicitCursor = false)
    {
        _isTransitioning = true;
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Stop;
        if (!useExplicitCursor)
        {
            _targetCursorMode = CursorMode.GameplayCaptured;
        }

        SetCursorMode(CursorMode.UiVisible);
        await FadeTo(1f, 0.18f);

        GetTree().Paused = false;
        GameApp.Instance?.SetPlayTimeTracking(false);

        if (!ResourceLoader.Exists(LoadingScenePath))
        {
            await RunSimpleTransitionFallback(PendingScenePath, _targetCursorMode);
            return;
        }

        Error err = GetTree().ChangeSceneToFile(LoadingScenePath);
        if (err != Error.Ok)
        {
            RecoverToTitle($"No se pudo abrir LoadingScreen: {err}");
            return;
        }

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await FadeTo(0f, 0.16f);
    }

    private async System.Threading.Tasks.Task FinishThreadedTransitionAsync(PackedScene loadedScene)
    {
        await FadeTo(1f, 0.18f);
        GetTree().Paused = false;

        Error err = GetTree().ChangeSceneToPacked(loadedScene);
        if (err != Error.Ok)
        {
            RecoverToTitle($"ChangeSceneToPacked falló: {err}");
            return;
        }

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SetCursorMode(_targetCursorMode);
        await FadeTo(0f, 0.24f);

        GameApp.Instance?.SetPlayTimeTracking(_targetCursorMode == CursorMode.GameplayCaptured);
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        _isTransitioning = false;
    }

    private async System.Threading.Tasks.Task RunSimpleTransitionFallback(string scenePath, CursorMode cursorMode)
    {
        Error err = GetTree().ChangeSceneToFile(scenePath);
        if (err != Error.Ok)
        {
            RecoverToTitle($"Fallback ChangeSceneToFile('{scenePath}') falló: {err}");
            return;
        }

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SetCursorMode(cursorMode);
        await FadeTo(0f, 0.22f);
        GameApp.Instance?.SetPlayTimeTracking(cursorMode == CursorMode.GameplayCaptured);
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        _isTransitioning = false;
    }

    private async System.Threading.Tasks.Task RunTeleportFadeAsync(Action midpointAction, float fadeDuration)
    {
        _isTransitioning = true;
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Stop;

        await FadeTo(1f, fadeDuration);
        midpointAction.Invoke();
        await ToSignal(GetTree().CreateTimer(0.06), SceneTreeTimer.SignalName.Timeout);
        await FadeTo(0f, fadeDuration);

        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        _isTransitioning = false;
    }

    private SignalAwaiter FadeTo(float targetAlpha, float duration)
    {
        Tween tween = CreateTween();
        tween.SetPauseMode(Tween.TweenPauseMode.Process);
        tween.TweenProperty(_fadeRect, "modulate:a", targetAlpha, Mathf.Max(0.05f, duration));
        return ToSignal(tween, Tween.SignalName.Finished);
    }

    private void BuildFadeOverlay()
    {
        _fadeLayer = new CanvasLayer
        {
            Name = "TransitionFadeLayer",
            Layer = 100,
            ProcessMode = ProcessModeEnum.Always
        };

        _fadeRect = new ColorRect
        {
            Name = "FadeRect",
            Color = new Color(0.04f, 0.04f, 0.08f, 1f),
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ProcessMode = ProcessModeEnum.Always
        };
        _fadeRect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _fadeLayer.AddChild(_fadeRect);
        AddChild(_fadeLayer);
    }
}
