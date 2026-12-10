#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Beaver3D.Player;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// HUD reactivo estilo Super Mario Bros.
/// Muestra Personaje/Vidas, Monedas, 3 Estrellas del nivel, Power-Up activo/reserva, Mundo-Nivel,
/// Puntaje, Tiempo, Barra de Jefe y menús interactivos de Pausa y Game Over.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class HudController : Control
{
    private LevelController? _levelController;
    private PowerUpHandler? _powerUpHandler;

    private Label? _characterLivesLabel;
    private Label? _coinsLabel;
    private Label? _medalsLabel;
    private Label? _powerUpLabel;
    private Label? _reserveLabel;
    private Control? _energyPanel;
    private Label? _energyLabel;
    private ProgressBar? _energyBar;
    private Label? _worldLabel;
    private Label? _scoreLabel;
    private Label? _timerLabel;
    private Label? _statusLabel;

    private Control? _bossPanel;
    private Label? _bossNameLabel;
    private ProgressBar? _bossHealthBar;

    private Control? _pausePanel;
    private Control? _gameOverPanel;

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
        }

        if (IsInstanceValid(_powerUpHandler) && _powerUpHandler != null)
        {
            _powerUpHandler.PowerUpChanged -= OnPowerUpChanged;
            _powerUpHandler.EnergyChanged -= OnEnergyChanged;
        }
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
        _characterLivesLabel = FindNode<Label>("CharacterLivesLabel");
        _coinsLabel = FindNode<Label>("CoinsLabel");
        _medalsLabel = FindNode<Label>("MedalsLabel");
        _powerUpLabel = FindNode<Label>("PowerUpLabel");
        _reserveLabel = FindNode<Label>("ReserveLabel");
        _energyPanel = FindNode<Control>("EnergyPanel");
        _energyLabel = FindNode<Label>("EnergyLabel");
        _energyBar = FindNode<ProgressBar>("EnergyBar");
        _worldLabel = FindNode<Label>("WorldLabel");
        _scoreLabel = FindNode<Label>("ScoreLabel");
        _timerLabel = FindNode<Label>("TimerLabel");
        _statusLabel = FindNode<Label>("StatusLabel");

        _bossPanel = FindNode<Control>("BossPanel");
        _bossNameLabel = FindNode<Label>("BossNameLabel");
        _bossHealthBar = FindNode<ProgressBar>("BossHealthBar");

        _pausePanel = FindNode<Control>("PausePanel");
        _gameOverPanel = FindNode<Control>("GameOverPanel");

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

            if (_worldLabel != null)
            {
                _worldLabel.Text = _levelController.ActiveLevel != null
                    ? _levelController.ActiveLevel.ShortCode
                    : "M1-1";
            }

            OnStatsChanged(_levelController.RunCoins, _levelController.RunScore, _levelController.Lives);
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

    private void BindMenuButtons()
    {
        if (FindNode<Button>("ResumeButton") is Button resumeBtn)
        {
            resumeBtn.Pressed += () => _levelController?.ResumeGame();
        }

        if (FindNode<Button>("RestartPauseButton") is Button restartPauseBtn)
        {
            restartPauseBtn.Pressed += () => _levelController?.RestartCurrentLevel();
        }

        if (FindNode<Button>("WorldMapPauseButton") is Button mapPauseBtn)
        {
            mapPauseBtn.Pressed += () => _levelController?.ReturnToWorldMap();
        }

        if (FindNode<Button>("TitlePauseButton") is Button titlePauseBtn)
        {
            titlePauseBtn.Pressed += () => _levelController?.ReturnToTitle();
        }

        if (FindNode<Button>("RetryGameOverButton") is Button retryBtn)
        {
            retryBtn.Pressed += () => _levelController?.RestartCurrentLevel();
        }

        if (FindNode<Button>("WorldMapGameOverButton") is Button mapGoBtn)
        {
            mapGoBtn.Pressed += () => _levelController?.ReturnToWorldMap();
        }

        if (FindNode<Button>("TitleGameOverButton") is Button titleGoBtn)
        {
            titleGoBtn.Pressed += () => _levelController?.ReturnToTitle();
        }
    }

    private void OnStatsChanged(int coins, int score, int lives)
    {
        if (_characterLivesLabel != null)
        {
            string charName = GameApp.Instance?.Session.GetSelectedCharacter()?.DisplayName.ToUpperInvariant() ?? "CASTOR";
            _characterLivesLabel.Text = $"{charName} × {lives}";
        }

        if (_coinsLabel != null)
        {
            _coinsLabel.Text = $"MONEDAS × {coins:D2}";
        }

        if (_scoreLabel != null)
        {
            _scoreLabel.Text = $"PUNTAJE: {score:D6}";
        }
    }

    private void OnMedalsChanged(bool m0, bool m1, bool m2)
    {
        if (_medalsLabel != null)
        {
            _medalsLabel.Text = $"ESTRELLAS: {(m0 ? "★" : "☆")} {(m1 ? "★" : "☆")} {(m2 ? "★" : "☆")}";
        }
    }

    private void OnTimerChanged(int secondsRemaining)
    {
        if (_timerLabel != null)
        {
            _timerLabel.Text = $"TIEMPO: {secondsRemaining:D3}";
        }
    }

    private void OnPowerUpChanged(PowerUpDefinition? activePower, PowerUpDefinition? reservePower)
    {
        if (_powerUpLabel != null)
        {
            _powerUpLabel.Text = activePower != null
                ? $"PODER: {activePower.DisplayName.ToUpperInvariant()}"
                : "PODER: BASE";
            _powerUpLabel.Modulate = activePower?.AccentColor ?? Colors.White;
        }

        if (_reserveLabel != null)
        {
            _reserveLabel.Text = reservePower != null
                ? $"[R] RESERVA: {reservePower.ShortLabel}"
                : "[R] RESERVA: VACÍA";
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
            _energyBar.Modulate = barColor;
        }
    }

    private void OnPauseStateChanged(bool isPaused)
    {
        if (_pausePanel != null)
        {
            _pausePanel.Visible = isPaused;
            if (isPaused && FindNode<Button>("ResumeButton") is Button resumeBtn)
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
            if (FindNode<Button>("RetryGameOverButton") is Button retryBtn)
            {
                retryBtn.GrabFocus();
            }
        }
    }

    private void OnLevelCompleted(int finalScore, int starsEarned)
    {
        if (_statusLabel != null)
        {
            _statusLabel.Text = $"¡NIVEL COMPLETADO!\n★ {starsEarned}/3   —   PUNTAJE: {finalScore}";
            _statusLabel.Visible = true;
        }
    }

    private T? FindNode<T>(string targetName) where T : Node => FindNodeRecursive<T>(this, targetName);

    private static T? FindNodeRecursive<T>(Node root, string targetName) where T : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is T match && string.Equals(child.Name.ToString(), targetName, StringComparison.Ordinal))
            {
                return match;
            }

            T? nested = FindNodeRecursive<T>(child, targetName);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }
}
