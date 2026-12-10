#nullable enable

using System;
using Beaver3D.Bosses;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Controlador local de un nivel o arena de jefe.
/// Gestiona el intento actual, transición suave de respawn, resguardo ante SceneLoader.IsTransitioning,
/// avance automático a NextLevelId al completar y consolidación limpia de progreso al llegar a la meta.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class LevelController : Node
{
    private const float PostRespawnGraceSeconds = 0.35f;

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
    public delegate void OneUpAwardedEventHandler(int totalLives);

    [Signal]
    public delegate void LevelCompletedEventHandler(int finalScore, int starsEarned);

    [Signal]
    public delegate void GameOverEventHandler();

    [ExportGroup("Level Metadata")]
    [Export] public LevelDefinition? FallbackLevel { get; set; }
    [Export(PropertyHint.Range, "-500.0,0.0,0.5")] public float DefaultFallRespawnY { get; set; } = -12.0f;
    [Export(PropertyHint.Range, "1,99,1")] public int StandaloneInitialLives { get; set; } = 3;
    [Export(PropertyHint.Range, "0.5,8.0,0.2")] public float VictoryHoldSeconds { get; set; } = 2.8f;

    [ExportGroup("Scene References")]
    [Export] public Node3D? PlayerNode { get; set; }
    [Export] public BossArenaController? BossArena { get; set; }

    private bool[] _runMedals = new bool[3];
    private LevelDefinition? _activeLevel;
    private PlayerController3D? _player;
    private PowerUpHandler? _powerUpHandler;
    private float _fallRespawnY = -12.0f;
    private float _respawnGraceTimer;
    private float _spawnYaw;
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
    public int LastBonusScore { get; private set; }
    public int LastTimeBonus { get; private set; }
    public LevelDefinition? NextResolvedLevel { get; private set; }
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

        CallDeferred(MethodName.EmitAllInitialState);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (SceneLoader.Instance?.IsTransitioning == true)
        {
            return;
        }

        if (@event.IsActionPressed(ActionPause) && !_isGameOver && !_isLevelComplete)
        {
            TogglePause();
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || SceneLoader.Instance?.IsTransitioning == true)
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
            EmitSignal(SignalName.OneUpAwarded, Lives);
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
        if (_isPaused || _isGameOver || _isLevelComplete || medalIndex < 0 || medalIndex >= _runMedals.Length)
        {
            return false;
        }

        if (_runMedals[medalIndex])
        {
            return false;
        }

        _runMedals[medalIndex] = true;
        RunScore += 500;
        EmitSignal(
            SignalName.MedalsChanged,
            _runMedals.Length > 0 && _runMedals[0],
            _runMedals.Length > 1 && _runMedals[1],
            _runMedals.Length > 2 && _runMedals[2]);
        EmitStats();
        return true;
    }

    public bool SetCheckpoint(Vector3 checkpointPosition) => SetCheckpoint(checkpointPosition, null);

    public bool SetCheckpoint(Vector3 checkpointPosition, float? spawnYaw)
    {
        if (_isGameOver || _isLevelComplete)
        {
            return false;
        }

        CurrentSpawnPosition = checkpointPosition;
        if (spawnYaw.HasValue)
        {
            _spawnYaw = spawnYaw.Value;
        }

        EmitSignal(SignalName.CheckpointActivated, checkpointPosition);
        return true;
    }

    public void DamagePlayerAndRespawn(Vector3 hitSourcePosition = default)
    {
        if (_isPaused || _isGameOver || _isLevelComplete || _respawnGraceTimer > 0f)
        {
            return;
        }

        if (_powerUpHandler != null && _powerUpHandler.IsInvulnerable)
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

        _respawnGraceTimer = PostRespawnGraceSeconds + 0.3f;
        Vector3 spawn = CurrentSpawnPosition;
        if (spawn.Y <= _fallRespawnY)
        {
            spawn.Y = _fallRespawnY + 1.5f;
        }

        Vector3 spawnForward = new(-Mathf.Sin(_spawnYaw), 0f, -Mathf.Cos(_spawnYaw));
        PlayerController3D? player = ResolvePlayer();

        if (SceneLoader.Instance != null && !SceneLoader.Instance.IsTransitioning)
        {
            player?.SetControlEnabled(false);
            SceneLoader.Instance.PlayTeleportFade(() =>
            {
                if (!IsInstanceValid(this) || _isGameOver || _isLevelComplete)
                {
                    return;
                }

                ApplyPlayerRespawn(player, spawn, spawnForward);
                player?.SetControlEnabled(true);
            }, 0.18f);
        }
        else
        {
            ApplyPlayerRespawn(player, spawn, spawnForward);
        }
    }

    public bool CompleteLevel(int bonusScore, string nextScenePathOverride = "", float delayOverride = -1f)
    {
        if (_isGameOver || _isLevelComplete)
        {
            return false;
        }

        _isLevelComplete = true;
        GameApp.Instance?.SetPlayTimeTracking(false);

        int clampedBonus = Mathf.Max(0, bonusScore);
        int timeBonus = _hasTimer ? Mathf.Max(0, Mathf.CeilToInt(_timeRemaining)) * 5 : 0;
        LastBonusScore = clampedBonus;
        LastTimeBonus = timeBonus;
        RunScore += clampedBonus + timeBonus;

        PlayerController3D? player = ResolvePlayer();
        player?.SetControlEnabled(false);
        player?.CameraRig?.SetInputActive(false);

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

        NextResolvedLevel = ResolveNextLevel(nextScenePathOverride);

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
        if (_isGameOver || _isLevelComplete || SceneLoader.Instance?.IsTransitioning == true)
        {
            return;
        }

        SetPaused(!_isPaused);
    }

    public void ResumeGame() => SetPaused(false);

    public void RestartCurrentLevel()
    {
        if (SceneLoader.Instance?.IsTransitioning == true)
        {
            return;
        }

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
        if (SceneLoader.Instance?.IsTransitioning == true)
        {
            return;
        }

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
        if (SceneLoader.Instance?.IsTransitioning == true)
        {
            return;
        }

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

    private void ApplyPlayerRespawn(PlayerController3D? player, Vector3 spawn, Vector3 spawnForward)
    {
        player?.OnRespawned(spawn, spawnForward);
        player?.CameraRig?.SnapToPosition(spawn, _spawnYaw);
        BossArena?.ResetEncounter();

        if (_hasTimer && _activeLevel != null && _timeRemaining <= 0f)
        {
            _timeRemaining = _activeLevel.TimeLimitSeconds;
            _lastDisplayedSecond = _activeLevel.TimeLimitSeconds;
            EmitSignal(SignalName.TimerChanged, _lastDisplayedSecond);
        }

        EmitSignal(SignalName.PlayerRespawned, spawn);
    }

    private void EmitAllInitialState()
    {
        EmitStats();
        EmitSignal(
            SignalName.MedalsChanged,
            _runMedals.Length > 0 && _runMedals[0],
            _runMedals.Length > 1 && _runMedals[1],
            _runMedals.Length > 2 && _runMedals[2]);
        if (_hasTimer)
        {
            EmitSignal(SignalName.TimerChanged, Mathf.CeilToInt(_timeRemaining));
        }
    }

    private LevelDefinition? ResolveNextLevel(string nextScenePathOverride)
    {
        GameCatalog? catalog = GameApp.Instance?.Catalog;
        if (catalog == null)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(nextScenePathOverride))
        {
            return catalog.GetLevelByScenePath(nextScenePathOverride);
        }

        if (_activeLevel != null && !string.IsNullOrEmpty(_activeLevel.NextLevelId))
        {
            return catalog.GetLevel(_activeLevel.NextLevelId);
        }

        return null;
    }

    private void NavigateAfterVictory(string nextScenePathOverride)
    {
        if (SceneLoader.Instance == null)
        {
            GetTree().ReloadCurrentScene();
            return;
        }

        LevelDefinition? nextLevel = NextResolvedLevel ?? ResolveNextLevel(nextScenePathOverride);
        if (nextLevel != null && ResourceLoader.Exists(nextLevel.ScenePath))
        {
            SceneLoader.Instance.LoadLevel(nextLevel);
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

        int medalCount = Mathf.Clamp(_activeLevel?.StarMedalCount ?? 3, 1, 5);
        _runMedals = new bool[medalCount];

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
                Array.Copy(saved, _runMedals, Mathf.Min(saved.Length, _runMedals.Length));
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
            _spawnYaw = _player.GlobalRotation.Y;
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
