#nullable enable

using System;
using System.Text;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Mapa de Mundos y selector de Niveles, Personajes y Recompensas estilo Super Mario Bros.
/// Preserva foco en reconstrucciones, aplica acentos visuales por mundo/estado y soporta Esc.
/// </summary>
public partial class WorldMapController : Control
{
    private Label? _headerStatsLabel;
    private Label? _worldTitleLabel;
    private Label? _worldPowerLabel;
    private Label? _saveFeedbackLabel;
    private HBoxContainer? _worldTabsContainer;
    private VBoxContainer? _levelsContainer;
    private HBoxContainer? _charactersContainer;
    private Button? _backTitleBtn;
    private Tween? _feedbackTween;

    private WorldDefinition? _selectedWorld;
    private string? _lastFocusedCharacterId;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        _headerStatsLabel = UiNodeLookup.FindNode<Label>(this, "HeaderStatsLabel");
        _worldTitleLabel = UiNodeLookup.FindNode<Label>(this, "WorldTitleLabel");
        _worldPowerLabel = UiNodeLookup.FindNode<Label>(this, "WorldPowerLabel");
        _saveFeedbackLabel = UiNodeLookup.FindNode<Label>(this, "SaveFeedbackLabel");
        _worldTabsContainer = UiNodeLookup.FindNode<HBoxContainer>(this, "WorldTabsContainer");
        _levelsContainer = UiNodeLookup.FindNode<VBoxContainer>(this, "LevelsContainer");
        _charactersContainer = UiNodeLookup.FindNode<HBoxContainer>(this, "CharactersContainer");

        if (UiNodeLookup.FindNode<Button>(this, "SaveButton") is Button saveBtn)
        {
            saveBtn.Pressed += OnSavePressed;
        }

        if (UiNodeLookup.FindNode<Button>(this, "RewardsButton") is Button rewardsBtn)
        {
            rewardsBtn.Pressed += () => SceneLoader.Instance?.LoadUiScene(SceneLoader.RewardsScenePath);
        }

        _backTitleBtn = UiNodeLookup.FindNode<Button>(this, "BackTitleButton");
        if (_backTitleBtn != null)
        {
            _backTitleBtn.Pressed += SaveAndReturnToTitle;
        }

        if (GameApp.Instance != null)
        {
            _selectedWorld = GameApp.Instance.Catalog.GetWorld(GameApp.Instance.Session.Data.CurrentWorldId);
        }

        RefreshAll(focusDefaultLevel: true);
    }

    public override void _ExitTree()
    {
        _feedbackTween?.Kill();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport()?.SetInputAsHandled();
            SaveAndReturnToTitle();
        }
    }

    private void SaveAndReturnToTitle()
    {
        GameApp.Instance?.Session.SaveNow();
        SceneLoader.Instance?.LoadUiScene(SceneLoader.TitleScenePath);
    }

    private void RefreshAll(bool focusDefaultLevel = false, bool focusSelectedWorldTab = false)
    {
        RefreshHeader();
        BuildWorldTabs(focusSelectedWorldTab);
        BuildLevelCards(focusDefaultLevel);
        BuildCharacterStrip();
    }

    private void RefreshHeader()
    {
        GameApp? app = GameApp.Instance;
        if (app == null || _headerStatsLabel == null)
        {
            return;
        }

        SaveData data = app.Session.Data;
        CharacterDefinition? ch = app.Session.GetSelectedCharacter();
        int totalStars = data.GetTotalStars();
        int maxStars = Math.Max(1, app.Catalog.GetTotalStarsPossible());

        _headerStatsLabel.Text =
            $"Ranura {data.SlotIndex}   |   {ch?.DisplayName ?? "Castor"} × {data.Lives}   |   ★ {totalStars}/{maxStars}   |   Monedas: {data.TotalCoins}   |   Puntaje: {data.TotalScore}";
    }

    private void BuildWorldTabs(bool grabSelectedFocus)
    {
        if (_worldTabsContainer == null || GameApp.Instance == null)
        {
            return;
        }

        ClearChildren(_worldTabsContainer);
        GameSession session = GameApp.Instance.Session;
        Button? focusTarget = null;

        foreach (WorldDefinition world in GameApp.Instance.Catalog.Worlds)
        {
            bool unlocked = session.IsWorldUnlocked(world.WorldId);
            int stars = session.GetWorldStarCount(world);
            int maxStars = 0;
            foreach (LevelDefinition lv in world.Levels)
            {
                if (lv != null)
                {
                    maxStars += Mathf.Max(0, lv.StarMedalCount);
                }
            }

            string lockReason = string.Empty;
            if (!unlocked && !string.IsNullOrEmpty(world.UnlockRequirementWorldId))
            {
                WorldDefinition? reqWorld = GameApp.Instance.Catalog.GetWorld(world.UnlockRequirementWorldId);
                lockReason = reqWorld != null ? $" [Derrota al Jefe M{reqWorld.WorldIndex}]" : " [BLOQUEADO]";
            }

            Button tab = new()
            {
                Text = unlocked
                    ? $"MUNDO {world.WorldIndex}: {world.Title} (★ {stars}/{maxStars})"
                    : $"MUNDO {world.WorldIndex}: {world.Title}{lockReason}",
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(250, 48)
            };

            if (_selectedWorld == world)
            {
                tab.Modulate = world.ThemeColor.Lerp(Colors.White, 0.55f);
                focusTarget = tab;
            }
            else if (!unlocked)
            {
                tab.Modulate = new Color(0.65f, 0.7f, 0.78f, 0.75f);
            }

            WorldDefinition captured = world;
            tab.Pressed += () =>
            {
                _selectedWorld = captured;
                session.SetCurrentWorld(captured.WorldId);
                BuildWorldTabs(grabSelectedFocus: true);
                BuildLevelCards(focusFirstAvailable: false);
            };

            _worldTabsContainer.AddChild(tab);
        }

        if (grabSelectedFocus && focusTarget != null && !focusTarget.Disabled)
        {
            focusTarget.GrabFocus();
        }
    }

    private void BuildLevelCards(bool focusFirstAvailable)
    {
        if (_levelsContainer == null || GameApp.Instance == null)
        {
            return;
        }

        ClearChildren(_levelsContainer);
        if (_selectedWorld == null)
        {
            return;
        }

        GameSession session = GameApp.Instance.Session;
        if (_worldTitleLabel != null)
        {
            _worldTitleLabel.Text = $"MUNDO {_selectedWorld.WorldIndex} — {_selectedWorld.Title.ToUpperInvariant()}";
            _worldTitleLabel.AddThemeColorOverride("font_color", _selectedWorld.ThemeColor.Lerp(Colors.White, 0.45f));
        }

        if (_worldPowerLabel != null)
        {
            PowerUpDefinition? wp = _selectedWorld.WorldPowerUp;
            _worldPowerLabel.Text = wp != null
                ? $"Power-Up del Mundo: {wp.DisplayName} — {wp.Description}"
                : _selectedWorld.Subtitle;
        }

        Button? firstPlayableBtn = null;

        foreach (LevelDefinition level in _selectedWorld.Levels)
        {
            if (level == null)
            {
                continue;
            }

            bool unlocked = session.IsLevelUnlocked(level);
            bool completed = session.IsLevelCompleted(level.LevelId);
            bool[] medals = session.GetLevelMedals(level.LevelId);
            int best = session.GetBestScore(level.LevelId);

            PanelContainer card = new() { CustomMinimumSize = new Vector2(0, 74) };
            card.AddThemeStyleboxOverride("panel", CreateLevelCardStyle(level.IsBossStage, completed, unlocked, _selectedWorld.ThemeColor));

            MarginContainer margin = new();
            margin.AddThemeConstantOverride("margin_left", 14);
            margin.AddThemeConstantOverride("margin_right", 14);
            margin.AddThemeConstantOverride("margin_top", 8);
            margin.AddThemeConstantOverride("margin_bottom", 8);
            card.AddChild(margin);

            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 12);
            margin.AddChild(row);

            StringBuilder stars = new();
            for (int i = 0; i < medals.Length; i++)
            {
                if (i > 0) stars.Append(' ');
                stars.Append(medals[i] ? '★' : '☆');
            }

            string statusText;
            if (!unlocked)
            {
                LevelDefinition? reqLevel = !string.IsNullOrEmpty(level.UnlockRequirementLevelId)
                    ? GameApp.Instance.Catalog.GetLevel(level.UnlockRequirementLevelId)
                    : null;
                statusText = reqLevel != null
                    ? $"Bloqueado — Completa primero {reqLevel.ShortCode}: {reqLevel.Title}"
                    : "Bloqueado";
            }
            else if (completed)
            {
                statusText = $"✓ Completado   •   Récord: {best} pts";
            }
            else
            {
                statusText = level.Subtitle;
            }

            string prefix = level.IsBossStage ? "[JEFE] " : string.Empty;
            Label info = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{prefix}{level.ShortCode} — {level.Title}   |   {stars}\n{statusText}"
            };
            row.AddChild(info);

            Button playBtn = new()
            {
                Text = !unlocked ? "Bloqueado" : (level.IsBossStage ? "¡Desafiar Jefe!" : "Jugar"),
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(158, 44)
            };

            LevelDefinition captured = level;
            playBtn.Pressed += () =>
            {
                session.SetCurrentWorld(_selectedWorld.WorldId);
                session.SaveNow();
                SceneLoader.Instance?.LoadLevel(captured);
            };
            row.AddChild(playBtn);

            if (firstPlayableBtn == null && unlocked)
            {
                firstPlayableBtn = playBtn;
            }

            _levelsContainer.AddChild(card);
        }

        if (focusFirstAvailable)
        {
            (firstPlayableBtn ?? _backTitleBtn)?.GrabFocus();
        }
    }

    private void BuildCharacterStrip()
    {
        if (_charactersContainer == null || GameApp.Instance == null)
        {
            return;
        }

        ClearChildren(_charactersContainer);
        GameSession session = GameApp.Instance.Session;
        Button? focusRestore = null;

        foreach (CharacterDefinition ch in GameApp.Instance.Catalog.Characters)
        {
            if (ch == null)
            {
                continue;
            }

            bool unlocked = session.IsCharacterUnlocked(ch.CharacterId);
            bool selected = string.Equals(session.Data.SelectedCharacterId, ch.CharacterId, StringComparison.Ordinal);

            string secondLine;
            if (!unlocked)
            {
                RewardDefinition? reqReward = !string.IsNullOrEmpty(ch.UnlockRewardId)
                    ? GameApp.Instance.Catalog.GetReward(ch.UnlockRewardId)
                    : null;
                secondLine = reqReward != null && reqReward.CoinCost > 0
                    ? $"Canjear en Recompensas ({reqReward.CoinCost} mon." + (reqReward.RequiredStars > 0 ? $" y {reqReward.RequiredStars} ★)" : ")")
                    : "Desbloquear en Recompensas";
            }
            else
            {
                secondLine = ch.BonusLabel;
            }

            Button btn = new()
            {
                CustomMinimumSize = new Vector2(238, 58),
                Disabled = !unlocked,
                Text = selected
                    ? $"✓ {ch.DisplayName} (Activo)\n{secondLine}"
                    : unlocked
                        ? $"{ch.DisplayName}\n{secondLine}"
                        : $"{ch.DisplayName} [Bloqueado]\n{secondLine}"
            };

            if (selected)
            {
                btn.Modulate = ch.AccentColor.Lerp(Colors.White, 0.5f);
            }

            if (_lastFocusedCharacterId == ch.CharacterId)
            {
                focusRestore = btn;
            }

            string id = ch.CharacterId;
            string charName = ch.DisplayName;
            btn.Pressed += () =>
            {
                if (session.SelectCharacter(id))
                {
                    _lastFocusedCharacterId = id;
                    RefreshHeader();
                    BuildCharacterStrip();
                    ShowSaveFeedback($"Personaje activo: {charName} (guardado).");
                }
            };

            _charactersContainer.AddChild(btn);
        }

        if (focusRestore != null && !focusRestore.Disabled)
        {
            focusRestore.GrabFocus();
        }
    }

    private void OnSavePressed()
    {
        if (GameApp.Instance == null)
        {
            return;
        }

        bool saved = GameApp.Instance.Session.SaveNow();
        ShowSaveFeedback(
            saved ? $"✓ Partida guardada en Ranura {GameApp.Instance.Session.ActiveSlot}." : "Error al guardar la partida.",
            !saved);
    }

    private void ShowSaveFeedback(string message, bool isError = false)
    {
        if (_saveFeedbackLabel == null)
        {
            return;
        }

        _feedbackTween?.Kill();
        _saveFeedbackLabel.Modulate = isError ? new Color(1f, 0.45f, 0.42f, 1f) : new Color(0.58f, 0.96f, 0.62f, 1f);
        _saveFeedbackLabel.Text = message;

        _feedbackTween = CreateTween();
        _feedbackTween.TweenInterval(2.6f);
        _feedbackTween.TweenProperty(_saveFeedbackLabel, "modulate:a", 0.0f, 0.4f);
        _feedbackTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(_saveFeedbackLabel))
            {
                _saveFeedbackLabel.Text = string.Empty;
                _saveFeedbackLabel.Modulate = Colors.White;
            }
        }));
    }

    private static StyleBoxFlat CreateLevelCardStyle(bool isBoss, bool completed, bool unlocked, Color worldTheme)
    {
        Color border = !unlocked
            ? new Color(0.28f, 0.32f, 0.42f, 0.7f)
            : isBoss
                ? new Color(0.95f, 0.36f, 0.32f, 0.95f)
                : completed
                    ? new Color(0.35f, 0.88f, 0.48f, 0.9f)
                    : worldTheme.Lerp(Colors.White, 0.25f);

        Color bg = !unlocked
            ? new Color(0.08f, 0.10f, 0.16f, 0.75f)
            : isBoss
                ? new Color(0.16f, 0.08f, 0.12f, 0.92f)
                : new Color(0.10f, 0.14f, 0.24f, 0.92f);

        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 4,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8
        };
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
