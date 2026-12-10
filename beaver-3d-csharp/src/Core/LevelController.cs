#nullable enable

using System;
using Beaver3D.Bosses;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Controlador local de un nivel o arena de jefe.
/// Gestiona el intento actual (monedas, medallas, checkpoint, abismo, tiempo, pausa, Game Over y victoria)
/// y consolida el progreso en GameApp.Session únicamente al completar el nivel o derrotar al jefe.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class LevelController : Node
{
    private const float PostRespawnGraceSeconds = 0.25f;

    private static readonly StringName PlayerGroup = "player";
    private static readonly StringName LevelControllerGroup = "level_controller";
    private static readonly StringName LegacyGameManagerGroup = "game_manager";
    private static readonly StringName ActionPause = "ui_cancel";

    [Signal]
    public delegate void StatsChangedEventHandler(int coins, int score, int lives);

    [Signal]
    public delegate void MedalsChangedEventHandler(bool medal0, bool medal1, bool medal2);

    [Signal]
    public delegate void TimerChangedEventHandler(int secondsRemaining);

    [Signal]
    public delegate void PauseStateChangedEventHandler(bool isPaused);

    [Signal]
    public delegate void PlayerRespawnedEventHandler(Vector3 spawnPosition);

    [Signal]
    public delegate void CheckpointActivatedEventHandler(Vector3 checkpointPosition);

    [Signal]
    public delegate void LevelCompletedEventHandler(int finalScore, int starsEarned);

    [Signal]
    public delegate void GameOverEventHandler();

    [ExportGroup("Level Metadata")]
    [Export] public LevelDefinition? FallbackLevel { get; set; }
    [Export(PropertyHint.Range, "-500.0,0.0,0.5")] public float DefaultFallRespawnY { get; set; } = -12.0f;
    [Export(PropertyHint.Range, "1,99,1")] public int StandaloneInitialLives { get; set; } = 3;
    [Export(PropertyHint.Range, "0.5,8.0,0.2")] public float VictoryHoldSeconds { get; set; } = 2.6f;

    [ExportGroup("Scene References")]
    [Export] public Node3D? PlayerNode { get; set; }
    [Export] public BossArenaController? BossArena { get; set; }

    private readonly bool[] _runMedals = new bool[3];
    private LevelDefinition? _activeLevel;
    private PlayerController3D? _player;
    private PowerUpHandler? _powerUpHandler;
    private float _fallRespawnY = -12.0f;
    private float _respawnGraceTimer;
    private float _timeRemaining;
    private int _lastDisplayedSecond = -1;
    private bool _hasTimer;
    private bool _isPaused;
    private bool _isGameOver;
    private bool _isLevelComplete;

    public LevelDefinition? ActiveLevel => _activeLevel;
    public int RunCoins { get; private set; }
    public int RunScore { get; private set; }
    public int Lives { get; private set; }
    public Vector3 CurrentSpawnPosition { get; private set; }
    public bool IsPaused => _isPaused;
    public bool IsGameOver => _isGameOver;
    public bool IsLevelComplete => _isLevelComplete;
    public int StarsCollectedInRun
    {
        get
        {
            int count = 0;
            foreach (bool m in _runMedals)
            {
                if (m)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public override void _EnterTree()
    {
        if (!IsInGroup(LevelControllerGroup))
        {
            AddToGroup(LevelControllerGroup);
        }

        if (!IsInGroup(LegacyGameManagerGroup))
        {
            AddToGroup(LegacyGameManagerGroup);
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ResolveLevelMetadata();
        ResolveInitialSessionState();
        ResolvePlayer();

        BossArena ??= FindBossArena();

        if (SceneLoader.Instance != null)
        {
            SceneLoader.Instance.SetCursorMode(SceneLoader.CursorMode.GameplayCaptured);
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        GameApp.Instance?.SetPlayTimeTracking(true);
        CallDeferred(MethodName.EmitAllInitialState);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionPause) && !_isGameOver && !_isLevelComplete)
        {
            TogglePause();
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_isPaused || _isGameOver || _isLevelComplete)
        {
            return;
        }

        float dt = (float)delta;
        if (_respawnGraceTimer > 0f)
        {
            _respawnGraceTimer = Mathf.Max(0f, _respawnGraceTimer - dt);
        }

        if (_hasTimer)
        {
            _timeRemaining = Mathf.Max(0f, _timeRemaining - dt);
            int sec = Mathf.CeilToInt(_timeRemaining);
            if (sec != _lastDisplayedSecond)
            {
                _lastDisplayedSecond = sec;
                EmitSignal(SignalName.TimerChanged, sec);
            }

            if (_timeRemaining <= 0f)
            {
                HandlePitFallOrFatalHit();
                return;
            }
        }

        PlayerController3D? player = ResolvePlayer();
        if (player != null && _respawnGraceTimer <= 0f && player.GlobalPosition.Y < _fallRespawnY)
        {
            HandlePitFallOrFatalHit();
        }
    }

    public void AddCoin(int amount)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || amount <= 0)
        {
            return;
        }

        RunCoins += amount;
        while (RunCoins >= 100)
        {
            RunCoins -= 100;
            Lives = Mathf.Min(99, Lives + 1);
        }

        EmitStats();
    }

    public void AddScore(int points)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || points <= 0)
        {
            return;
        }

        RunScore += points;
        EmitStats();
    }

    public void RegisterEnemyDefeat(int scoreAwarded)
    {
        AddScore(scoreAwarded);
    }

    public bool CollectStarMedal(int medalIndex)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || medalIndex < 0 || medalIndex >= 3)
        {
            return false;
        }

        if (_runMedals[medalIndex])
        {
            return false;
        }

        _runMedals[medalIndex] = true;
        RunScore += 500;
        EmitSignal(SignalName.MedalsChanged, _runMedals[0], _runMedals[1], _runMedals[2]);
        EmitStats();
        return true;
    }

    public bool SetCheckpoint(Vector3 checkpointPosition)
    {
        if (_isGameOver || _isLevelComplete)
        {
            return false;
        }

        CurrentSpawnPosition = checkpointPosition;
        EmitSignal(SignalName.CheckpointActivated, checkpointPosition);
        return true;
    }

    /// <summary>
    /// Daño proveniente de un enemigo, proyectil o jefe:
    /// si el jugador tiene un Power-Up equipado, absorbe el golpe y queda invulnerable 1.4 s;
    /// en estado base pierde una vida y reaparece en el checkpoint.
    /// </summary>
    public void DamagePlayerAndRespawn(Vector3 hitSourcePosition = default)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || _respawnGraceTimer > 0f)
        {
            return;
        }

        PlayerController3D? player = ResolvePlayer();
        if (_powerUpHandler != null && _powerUpHandler.TryAbsorbDamage())
        {
            _respawnGraceTimer = PostRespawnGraceSeconds;
            if (player != null && hitSourcePosition != Vector3.Zero)
            {
                Vector3 away = player.GlobalPosition - hitSourcePosition;
                away.Y = 0f;
                Vector3 pushDir = away.LengthSquared() > 0.001f ? away.Normalized() : -player.FacingDirection;
                player.ApplyKnockback(pushDir * 7.5f + Vector3.Up * 5.0f);
            }

            return;
        }

        HandlePitFallOrFatalHit();
    }

    /// <summary>
    /// Caída al abismo o golpe letal sin power-up: nunca solo degrada poder; siempre respawnea o activa Game Over.
    /// </summary>
    public void HandlePitFallOrFatalHit()
    {
        if (_isGameOver || _isLevelComplete || _respawnGraceTimer > 0f)
        {
            return;
        }

        _powerUpHandler?.ClearActivePowerUp();
        Lives = Mathf.Max(0, Lives - 1);
        EmitStats();

        if (Lives <= 0)
        {
            TriggerGameOver();
            return;
        }

        _respawnGraceTimer = PostRespawnGraceSeconds;
        Vector3 spawn = CurrentSpawnPosition;
        if (spawn.Y <= _fallRespawnY)
        {
            spawn.Y = _fallRespawnY + 1.5f;
        }

        PlayerController3D? player = ResolvePlayer();
        player?.OnRespawned(spawn);
        BossArena?.ResetEncounter();

        if (_hasTimer && _activeLevel != null && _timeRemaining <= 0f)
        {
            _timeRemaining = _activeLevel.TimeLimitSeconds;
        }

        EmitSignal(SignalName.PlayerRespawned, spawn);
    }

    public bool CompleteLevel(int bonusScore, string nextScenePathOverride = "", float delayOverride = -1f)
    {
        if (_isGameOver || _isLevelComplete)
        {
            return false;
        }

        _isLevelComplete = true;
        GameApp.Instance?.SetPlayTimeTracking(false);

        int timeBonus = _hasTimer ? Mathf.Max(0, Mathf.CeilToInt(_timeRemaining)) * 5 : 0;
        RunScore += Mathf.Max(0, bonusScore) + timeBonus;

        PlayerController3D? player = ResolvePlayer();
        player?.SetControlEnabled(false);

        string activePowerId = _powerUpHandler?.ActivePowerUp?.PowerUpId ?? string.Empty;
        string reservePowerId = _powerUpHandler?.ReservePowerUp?.PowerUpId ?? string.Empty;

        GameApp.Instance?.Session.CommitLevelClear(
            _activeLevel,
            RunCoins,
            RunScore,
            Lives,
            _runMedals,
            activePowerId,
            reservePowerId);

        EmitStats();
        EmitSignal(SignalName.LevelCompleted, RunScore, StarsCollectedInRun);

        double wait = delayOverride >= 0f ? delayOverride : VictoryHoldSeconds;
        GetTree().CreateTimer(Mathf.Max(0.5f, (float)wait), processAlways: false).Connect(
            SceneTreeTimer.SignalName.Timeout,
            Callable.From(() =>
            {
                if (IsInstanceValid(this) && !IsQueuedForDeletion())
                {
                    NavigateAfterVictory(nextScenePathOverride);
                }
            }),
            (uint)ConnectFlags.OneShot);

        return true;
    }

    public void TogglePause()
    {
        if (_isGameOver || _isLevelComplete)
        {
            return;
        }

        SetPaused(!_isPaused);
    }

    public void ResumeGame() => SetPaused(false);

    public void RestartCurrentLevel()
    {
        SetPaused(false);
        _isGameOver = false;
        string currentPath = _activeLevel?.ScenePath ?? GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
        if (!string.IsNullOrEmpty(currentPath) && SceneLoader.Instance != null)
        {
            if (_activeLevel != null)
            {
                SceneLoader.Instance.LoadLevel(_activeLevel);
            }
            else
            {
                SceneLoader.Instance.LoadSceneWithScreen(currentPath, SceneLoader.CursorMode.GameplayCaptured);
            }

            return;
        }

        GetTree().Paused = false;
        GetTree().ReloadCurrentScene();
    }

    public void ReturnToWorldMap()
    {
        SetPaused(false);
        if (SceneLoader.Instance != null && ResourceLoader.Exists(SceneLoader.WorldMapScenePath))
        {
            SceneLoader.Instance.LoadUiScene(SceneLoader.WorldMapScenePath);
        }
        else
        {
            RestartCurrentLevel();
        }
    }

    public void ReturnToTitle()
    {
        SetPaused(false);
        if (SceneLoader.Instance != null && ResourceLoader.Exists(SceneLoader.TitleScenePath))
        {
            SceneLoader.Instance.LoadUiScene(SceneLoader.TitleScenePath);
        }
    }

    public void EmitStats()
    {
        EmitSignal(SignalName.StatsChanged, RunCoins, RunScore, Lives);
    }

    private void EmitAllInitialState()
    {
        EmitStats();
        EmitSignal(SignalName.MedalsChanged, _runMedals[0], _runMedals[1], _runMedals[2]);
        if (_hasTimer)
        {
            EmitSignal(SignalName.TimerChanged, Mathf.CeilToInt(_timeRemaining));
        }
    }

    private void NavigateAfterVictory(string nextScenePathOverride)
    {
        if (SceneLoader.Instance == null)
        {
            GetTree().ReloadCurrentScene();
            return;
        }

        if (!string.IsNullOrEmpty(nextScenePathOverride) && ResourceLoader.Exists(nextScenePathOverride))
        {
            SceneLoader.Instance.LoadSceneWithScreen(nextScenePathOverride, SceneLoader.CursorMode.GameplayCaptured);
            return;
        }

        if (ResourceLoader.Exists(SceneLoader.WorldMapScenePath))
        {
            SceneLoader.Instance.LoadUiScene(SceneLoader.WorldMapScenePath);
            return;
        }

        RestartCurrentLevel();
    }

    private void TriggerGameOver()
    {
        _isGameOver = true;
        GameApp.Instance?.SetPlayTimeTracking(false);
        GameApp.Instance?.Session.HandleGameOverReset();
        SetPaused(true, emitPauseSignal: false);
        EmitSignal(SignalName.GameOver);
    }

    private void SetPaused(bool paused, bool emitPauseSignal = true)
    {
        _isPaused = paused;
        GetTree().Paused = paused;

        if (SceneLoader.Instance != null)
        {
            SceneLoader.Instance.SetCursorMode(paused
                ? SceneLoader.CursorMode.UiVisible
                : SceneLoader.CursorMode.GameplayCaptured);
        }
        else
        {
            Input.MouseMode = paused ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        }

        if (_player?.CameraRig != null)
        {
            _player.CameraRig.SetInputActive(!paused && !_isGameOver && !_isLevelComplete);
        }

        if (emitPauseSignal)
        {
            EmitSignal(SignalName.PauseStateChanged, paused);
        }
    }

    private void ResolveLevelMetadata()
    {
        _activeLevel = SceneLoader.Instance?.PendingLevel;

        if (_activeLevel == null && GameApp.Instance != null)
        {
            string scenePath = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
            _activeLevel = GameApp.Instance.Catalog.GetLevelByScenePath(scenePath);
        }

        _activeLevel ??= FallbackLevel;
        _fallRespawnY = _activeLevel?.FallRespawnY ?? DefaultFallRespawnY;

        if (_activeLevel != null && _activeLevel.TimeLimitSeconds > 0)
        {
            _hasTimer = true;
            _timeRemaining = _activeLevel.TimeLimitSeconds;
            _lastDisplayedSecond = _activeLevel.TimeLimitSeconds;
        }
    }

    private void ResolveInitialSessionState()
    {
        if (GameApp.Instance != null)
        {
            Lives = Mathf.Max(1, GameApp.Instance.Session.Data.Lives);
            if (_activeLevel != null)
            {
                bool[] saved = GameApp.Instance.Session.GetLevelMedals(_activeLevel.LevelId);
                Array.Copy(saved, _runMedals, 3);
            }
        }
        else
        {
            Lives = Mathf.Max(1, StandaloneInitialLives);
        }
    }

    private PlayerController3D? ResolvePlayer()
    {
        if (IsInstanceValid(_player) && _player != null)
        {
            return _player;
        }

        if (IsInstanceValid(PlayerNode) && PlayerNode is PlayerController3D exportedPlayer)
        {
            _player = exportedPlayer;
        }
        else if (GetTree().GetFirstNodeInGroup(PlayerGroup) is PlayerController3D groupedPlayer)
        {
            _player = groupedPlayer;
        }

        if (_player != null)
        {
            CurrentSpawnPosition = _player.GlobalPosition;
            _powerUpHandler = _player.PowerUpHandler;
        }

        return _player;
    }

    private BossArenaController? FindBossArena()
    {
        Node? root = GetTree().CurrentScene;
        if (root == null)
        {
            return null;
        }

        return FindBossArenaRecursive(root);
    }

    private static BossArenaController? FindBossArenaRecursive(Node node)
    {
        if (node is BossArenaController arena)
        {
            return arena;
        }

        foreach (Node child in node.GetChildren())
        {
            BossArenaController? found = FindBossArenaRecursive(child);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
