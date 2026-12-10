#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// HUD reactivo y amigable estilo Super Mario Bros.
/// Separa EnergyPanel (arriba-izq) de BossPanel (abajo-centro) para cero solapamientos,
/// muestra avisos [C]/[R], alertas de tiempo, toasts no bloqueantes y menús claros en español.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class HudController : Control
{
    private LevelController? _levelController;
    private PowerUpHandler? _powerUpHandler;
    private GameApp? _app;

    private Label? _characterLivesLabel;
    private Label? _coinsLabel;
    private Label? _medalsLabel;
    private Label? _powerUpLabel;
    private Label? _reserveLabel;
    private Control? _energyPanel;
    private Label? _energyLabel;
    private ProgressBar? _energyBar;
    private StyleBoxFlat? _energyFillStyle;
    private Label? _worldLabel;
    private Label? _scoreLabel;
    private Label? _timerLabel;
    private Label? _statusLabel;

    private Control? _bossPanel;
    private Label? _bossNameLabel;
    private ProgressBar? _bossHealthBar;

    private Control? _pausePanel;
    private Label? _pauseLevelLabel;
    private Control? _gameOverPanel;

    private Tween? _toastTween;
    private int _lastMedalsMax = 3;

    public override void _EnterTree()
    {
        if (!IsInGroup("hud_controller"))
        {
            AddToGroup("hud_controller");
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ResolveNodes();
        BindLevelAndPlayer();
        BindMenuButtons();

        _app = GameApp.Instance;
        if (_app != null)
        {
            _app.RewardUnlocked += OnRewardUnlocked;
        }

        CallDeferred(MethodName.SyncInitialMetadata);
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(_levelController) && _levelController != null)
        {
            _levelController.StatsChanged -= OnStatsChanged;
            _levelController.MedalsChanged -= OnMedalsChanged;
            _levelController.TimerChanged -= OnTimerChanged;
            _levelController.PauseStateChanged -= OnPauseStateChanged;
            _levelController.LevelCompleted -= OnLevelCompleted;
            _levelController.GameOver -= OnGameOver;
            _levelController.CheckpointActivated -= OnCheckpointActivated;
            _levelController.OneUpAwarded -= OnOneUpAwarded;
        }

        if (IsInstanceValid(_powerUpHandler) && _powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged -= OnPowerUpChanged;
            _powerUpHandler.EnergyChanged -= OnEnergyChanged;
        }

        if (IsInstanceValid(_app) && _app != null)
        {
            _app.RewardUnlocked -= OnRewardUnlocked;
        }

        _toastTween?.Kill();
    }

    public void UpdateBossBar(string bossName, int currentHp, int maxHp)
    {
        if (!IsInstanceValid(_bossPanel) || _bossPanel == null)
        {
            return;
        }

        _bossPanel.Visible = true;
        if (_bossNameLabel != null)
        {
            _bossNameLabel.Text = bossName.ToUpperInvariant();
        }

        if (_bossHealthBar != null)
        {
            _bossHealthBar.MaxValue = Mathf.Max(1, maxHp);
            _bossHealthBar.Value = Mathf.Clamp(currentHp, 0, maxHp);
        }
    }

    public void HideBossBar()
    {
        if (IsInstanceValid(_bossPanel) && _bossPanel != null)
        {
            _bossPanel.Visible = false;
        }
    }

    private void ResolveNodes()
    {
        _characterLivesLabel = UiNodeLookup.FindNode<Label>(this, "CharacterLivesLabel");
        _coinsLabel = UiNodeLookup.FindNode<Label>(this, "CoinsLabel");
        _medalsLabel = UiNodeLookup.FindNode<Label>(this, "MedalsLabel");
        _powerUpLabel = UiNodeLookup.FindNode<Label>(this, "PowerUpLabel");
        _reserveLabel = UiNodeLookup.FindNode<Label>(this, "ReserveLabel");
        _energyPanel = UiNodeLookup.FindNode<Control>(this, "EnergyPanel");
        _energyLabel = UiNodeLookup.FindNode<Label>(this, "EnergyLabel");
        _energyBar = UiNodeLookup.FindNode<ProgressBar>(this, "EnergyBar");
        _worldLabel = UiNodeLookup.FindNode<Label>(this, "WorldLabel");
        _scoreLabel = UiNodeLookup.FindNode<Label>(this, "ScoreLabel");
        _timerLabel = UiNodeLookup.FindNode<Label>(this, "TimerLabel");
        _statusLabel = UiNodeLookup.FindNode<Label>(this, "StatusLabel");

        _bossPanel = UiNodeLookup.FindNode<Control>(this, "BossPanel");
        _bossNameLabel = UiNodeLookup.FindNode<Label>(this, "BossNameLabel");
        _bossHealthBar = UiNodeLookup.FindNode<ProgressBar>(this, "BossHealthBar");

        _pausePanel = UiNodeLookup.FindNode<Control>(this, "PausePanel");
        _pauseLevelLabel = UiNodeLookup.FindNode<Label>(this, "PauseLevelLabel");
        _gameOverPanel = UiNodeLookup.FindNode<Control>(this, "GameOverPanel");

        if (_energyBar != null && _energyBar.GetThemeStylebox("fill") is StyleBoxFlat fillStyle)
        {
            _energyFillStyle = (StyleBoxFlat)fillStyle.Duplicate();
            _energyBar.AddThemeStyleboxOverride("fill", _energyFillStyle);
        }

        if (_statusLabel != null)
        {
            _statusLabel.Visible = false;
        }

        if (_bossPanel != null)
        {
            _bossPanel.Visible = false;
        }

        if (_pausePanel != null)
        {
            _pausePanel.Visible = false;
        }

        if (_gameOverPanel != null)
        {
            _gameOverPanel.Visible = false;
        }

        if (_energyPanel != null)
        {
            _energyPanel.Visible = false;
        }
    }

    private void BindLevelAndPlayer()
    {
        _levelController = GetTree().GetFirstNodeInGroup("level_controller") as LevelController;
        if (_levelController != null)
        {
            _levelController.StatsChanged += OnStatsChanged;
            _levelController.MedalsChanged += OnMedalsChanged;
            _levelController.TimerChanged += OnTimerChanged;
            _levelController.PauseStateChanged += OnPauseStateChanged;
            _levelController.LevelCompleted += OnLevelCompleted;
            _levelController.GameOver += OnGameOver;
            _levelController.CheckpointActivated += OnCheckpointActivated;
            _levelController.OneUpAwarded += OnOneUpAwarded;
        }

        if (GetTree().GetFirstNodeInGroup("player") is PlayerController3D player)
        {
            _powerUpHandler = player.PowerUpHandler;
            if (_powerUpHandler != null)
            {
                _powerUpHandler.PowerUpChanged += OnPowerUpChanged;
                _powerUpHandler.EnergyChanged += OnEnergyChanged;
                OnPowerUpChanged(_powerUpHandler.ActivePowerUp, _powerUpHandler.ReservePowerUp);
                if (_powerUpHandler.ActivePowerUp != null && _powerUpHandler.ActivePowerUp.EnergyMax > 0)
                {
                    OnEnergyChanged(
                        Mathf.RoundToInt(_powerUpHandler.EnergyCurrent),
                        _powerUpHandler.ActivePowerUp.EnergyMax,
                        true,
                        _powerUpHandler.ActivePowerUp.ShortLabel,
                        _powerUpHandler.ActivePowerUp.AccentColor);
                }
            }
        }
    }

    private void SyncInitialMetadata()
    {
        if (_levelController == null)
        {
            _levelController = GetTree().GetFirstNodeInGroup("level_controller") as LevelController;
        }

        if (_levelController == null)
        {
            return;
        }

        LevelDefinition? level = _levelController.ActiveLevel;
        _lastMedalsMax = Mathf.Clamp(level?.StarMedalCount ?? 3, 1, 5);

        if (_worldLabel != null)
        {
            _worldLabel.Text = level != null ? level.ShortCode : "M1-1";
        }

        if (_pauseLevelLabel != null)
        {
            _pauseLevelLabel.Text = level != null
                ? $"{level.ShortCode} — {level.Title}"
                : "Nivel en curso";
        }

        if (_timerLabel != null && (level == null || level.TimeLimitSeconds <= 0))
        {
            _timerLabel.Text = "Tiempo: ∞";
            _timerLabel.Modulate = Colors.White;
        }

        OnStatsChanged(_levelController.RunCoins, _levelController.RunScore, _levelController.Lives);
    }

    private void BindMenuButtons()
    {
        Button? resumeBtn = UiNodeLookup.FindNode<Button>(this, "ResumeButton");
        Button? restartPauseBtn = UiNodeLookup.FindNode<Button>(this, "RestartPauseButton");
        Button? mapPauseBtn = UiNodeLookup.FindNode<Button>(this, "WorldMapPauseButton");
        Button? titlePauseBtn = UiNodeLookup.FindNode<Button>(this, "TitlePauseButton");

        if (resumeBtn != null) resumeBtn.Pressed += () => _levelController?.ResumeGame();
        if (restartPauseBtn != null) restartPauseBtn.Pressed += () => _levelController?.RestartCurrentLevel();
        if (mapPauseBtn != null) mapPauseBtn.Pressed += () => _levelController?.ReturnToWorldMap();
        if (titlePauseBtn != null) titlePauseBtn.Pressed += () => _levelController?.ReturnToTitle();

        if (resumeBtn != null && titlePauseBtn != null)
        {
            resumeBtn.FocusNeighborTop = titlePauseBtn.GetPath();
            titlePauseBtn.FocusNeighborBottom = resumeBtn.GetPath();
        }

        Button? retryBtn = UiNodeLookup.FindNode<Button>(this, "RetryGameOverButton");
        Button? mapGoBtn = UiNodeLookup.FindNode<Button>(this, "WorldMapGameOverButton");
        Button? titleGoBtn = UiNodeLookup.FindNode<Button>(this, "TitleGameOverButton");

        if (retryBtn != null) retryBtn.Pressed += () => _levelController?.RestartCurrentLevel();
        if (mapGoBtn != null) mapGoBtn.Pressed += () => _levelController?.ReturnToWorldMap();
        if (titleGoBtn != null) titleGoBtn.Pressed += () => _levelController?.ReturnToTitle();

        if (retryBtn != null && titleGoBtn != null)
        {
            retryBtn.FocusNeighborTop = titleGoBtn.GetPath();
            titleGoBtn.FocusNeighborBottom = retryBtn.GetPath();
        }
    }

    private void OnStatsChanged(int coins, int score, int lives)
    {
        if (_characterLivesLabel != null)
        {
            PlayerController3D? player = GetTree().GetFirstNodeInGroup("player") as PlayerController3D;
            string charName = player?.ActiveCharacter?.DisplayName.ToUpperInvariant()
                ?? GameApp.Instance?.Session.GetSelectedCharacter()?.DisplayName.ToUpperInvariant()
                ?? "CASTOR";
            _characterLivesLabel.Text = $"{charName} × {lives}";
        }

        if (_coinsLabel != null)
        {
            _coinsLabel.Text = $"Monedas: {coins:D2}";
        }

        if (_scoreLabel != null)
        {
            _scoreLabel.Text = $"{score:D6} pts";
        }
    }

    private void OnMedalsChanged(bool m0, bool m1, bool m2)
    {
        if (_medalsLabel != null)
        {
            _medalsLabel.Text = $"{(m0 ? "★" : "☆")} {(m1 ? "★" : "☆")} {(m2 ? "★" : "☆")}";
        }
    }

    private void OnTimerChanged(int secondsRemaining)
    {
        if (_timerLabel == null)
        {
            return;
        }

        _timerLabel.Text = $"Tiempo: {secondsRemaining:D3}";
        if (secondsRemaining <= 15)
        {
            float pulse = secondsRemaining % 2 == 0 ? 1.0f : 0.72f;
            _timerLabel.Modulate = new Color(1.0f, 0.34f * pulse, 0.30f * pulse, 1f);
        }
        else if (secondsRemaining <= 30)
        {
            _timerLabel.Modulate = new Color(1.0f, 0.80f, 0.25f, 1f);
        }
        else
        {
            _timerLabel.Modulate = Colors.White;
        }
    }

    private void OnPowerUpChanged(PowerUpDefinition? activePower, PowerUpDefinition? reservePower)
    {
        if (_powerUpLabel != null)
        {
            if (activePower != null)
            {
                string keyHint = activePower.HasRangedAttack ? "  [C]" : string.Empty;
                _powerUpLabel.Text = $"{activePower.DisplayName}{keyHint}";
                _powerUpLabel.Modulate = activePower.AccentColor.Lerp(Colors.White, 0.36f);
            }
            else
            {
                _powerUpLabel.Text = "Sin Power-Up";
                _powerUpLabel.Modulate = new Color(0.80f, 0.85f, 0.94f, 0.72f);
            }
        }

        if (_reserveLabel != null)
        {
            if (reservePower != null)
            {
                _reserveLabel.Text = $"[R] Usar: {reservePower.ShortLabel}";
                _reserveLabel.Modulate = activePower == null
                    ? new Color(1.0f, 0.92f, 0.42f, 1f)
                    : reservePower.AccentColor.Lerp(Colors.White, 0.42f);
            }
            else
            {
                _reserveLabel.Text = "Reserva [R]: —";
                _reserveLabel.Modulate = new Color(0.75f, 0.82f, 0.92f, 0.55f);
            }
        }
    }

    private void OnEnergyChanged(int current, int maximum, bool visible, string label, Color barColor)
    {
        if (_energyPanel != null)
        {
            _energyPanel.Visible = visible;
        }

        if (_energyLabel != null)
        {
            _energyLabel.Text = $"{label}: {current}/{maximum}";
        }

        if (_energyBar != null)
        {
            _energyBar.MaxValue = Mathf.Max(1, maximum);
            _energyBar.Value = Mathf.Clamp(current, 0, maximum);
            if (_energyFillStyle != null)
            {
                _energyFillStyle.BgColor = barColor;
            }
        }
    }

    private void OnPauseStateChanged(bool isPaused)
    {
        if (_pausePanel != null)
        {
            _pausePanel.Visible = isPaused;
            if (isPaused && UiNodeLookup.FindNode<Button>(this, "ResumeButton") is Button resumeBtn)
            {
                resumeBtn.GrabFocus();
            }
        }
    }

    private void OnGameOver()
    {
        if (_pausePanel != null)
        {
            _pausePanel.Visible = false;
        }

        if (_gameOverPanel != null)
        {
            _gameOverPanel.Visible = true;
            if (UiNodeLookup.FindNode<Button>(this, "RetryGameOverButton") is Button retryBtn)
            {
                retryBtn.GrabFocus();
            }
        }
    }

    private void OnCheckpointActivated(Vector3 _) => ShowToast("✓ ¡Punto de control guardado!", 1.8f);
    private void OnOneUpAwarded(int totalLives) => ShowToast($"★ ¡+1 VIDA EXTRA! ({totalLives} vidas)", 2.2f);
    private void OnRewardUnlocked(string _rewardId, string rewardTitle) => ShowToast($"★ ¡Trofeo desbloqueado: {rewardTitle}!", 2.5f);

    private void OnLevelCompleted(int finalScore, int starsEarned)
    {
        _toastTween?.Kill();
        if (_statusLabel == null)
        {
            return;
        }

        string nextInfo = _levelController?.NextResolvedLevel != null
            ? $"Siguiente nivel: {_levelController.NextResolvedLevel.ShortCode} — {_levelController.NextResolvedLevel.Title}"
            : "Regresando al Mapa de Mundos...";
        int metaBonus = _levelController?.LastBonusScore ?? 0;
        int timeBonus = _levelController?.LastTimeBonus ?? 0;

        _statusLabel.Modulate = Colors.White;
        _statusLabel.Text =
            $"¡NIVEL COMPLETADO!\n★ {starsEarned}/{_lastMedalsMax}   •   Puntaje total: {finalScore}\n" +
            $"(Meta: +{metaBonus}  •  Tiempo: +{timeBonus})\n{nextInfo}";
        _statusLabel.Visible = true;
    }

    /// <summary>Mensaje breve no bloqueante (usado por desafíos, interruptores y eventos de nivel).</summary>
    public void ShowMessage(string message, float durationSeconds = 2.0f) => ShowToast(message, durationSeconds);

    private void ShowToast(string message, float durationSeconds)
    {
        if (_statusLabel == null || _levelController?.IsLevelComplete == true)
        {
            return;
        }

        _toastTween?.Kill();
        _statusLabel.Text = message;
        _statusLabel.Modulate = Colors.White;
        _statusLabel.Visible = true;

        _toastTween = CreateTween();
        _toastTween.TweenInterval(durationSeconds);
        _toastTween.TweenProperty(_statusLabel, "modulate:a", 0.0f, 0.35f);
        _toastTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(_statusLabel) && _levelController?.IsLevelComplete != true)
            {
                _statusLabel.Visible = false;
                _statusLabel.Modulate = Colors.White;
            }
        }));
    }
}
