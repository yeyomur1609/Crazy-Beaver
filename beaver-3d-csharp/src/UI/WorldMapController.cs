#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Mapa de Mundos y selector de Niveles, Personajes y Recompensas estilo Super Mario Bros.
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

    private WorldDefinition? _selectedWorld;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        _headerStatsLabel = FindNode<Label>("HeaderStatsLabel");
        _worldTitleLabel = FindNode<Label>("WorldTitleLabel");
        _worldPowerLabel = FindNode<Label>("WorldPowerLabel");
        _saveFeedbackLabel = FindNode<Label>("SaveFeedbackLabel");
        _worldTabsContainer = FindNode<HBoxContainer>("WorldTabsContainer");
        _levelsContainer = FindNode<VBoxContainer>("LevelsContainer");
        _charactersContainer = FindNode<HBoxContainer>("CharactersContainer");

        if (FindNode<Button>("SaveButton") is Button saveBtn)
        {
            saveBtn.Pressed += OnSavePressed;
        }

        if (FindNode<Button>("RewardsButton") is Button rewardsBtn)
        {
            rewardsBtn.Pressed += () => SceneLoader.Instance?.LoadUiScene(SceneLoader.RewardsScenePath);
        }

        if (FindNode<Button>("BackTitleButton") is Button titleBtn)
        {
            titleBtn.Pressed += () =>
            {
                GameApp.Instance?.Session.SaveNow();
                SceneLoader.Instance?.LoadUiScene(SceneLoader.TitleScenePath);
            };
        }

        if (GameApp.Instance != null)
        {
            _selectedWorld = GameApp.Instance.Catalog.GetWorld(GameApp.Instance.Session.Data.CurrentWorldId);
        }

        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshHeader();
        BuildWorldTabs();
        BuildLevelCards();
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

    private void BuildWorldTabs()
    {
        if (_worldTabsContainer == null || GameApp.Instance == null)
        {
            return;
        }

        ClearChildren(_worldTabsContainer);
        GameSession session = GameApp.Instance.Session;

        foreach (WorldDefinition world in GameApp.Instance.Catalog.Worlds)
        {
            bool unlocked = session.IsWorldUnlocked(world.WorldId);
            int stars = session.GetWorldStarCount(world);
            int maxStars = world.Levels.Count * 3;

            Button tab = new()
            {
                Text = unlocked
                    ? $"MUNDO {world.WorldIndex}: {world.Title} (★ {stars}/{maxStars})"
                    : $"MUNDO {world.WorldIndex}: {world.Title} [BLOQUEADO]",
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(240, 48)
            };

            if (_selectedWorld == world)
            {
                tab.Modulate = new Color(1.15f, 1.05f, 0.72f, 1f);
            }

            WorldDefinition captured = world;
            tab.Pressed += () =>
            {
                _selectedWorld = captured;
                session.SetCurrentWorld(captured.WorldId);
                BuildWorldTabs();
                BuildLevelCards();
            };

            _worldTabsContainer.AddChild(tab);
        }
    }

    private void BuildLevelCards()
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
        }

        if (_worldPowerLabel != null)
        {
            PowerUpDefinition? wp = _selectedWorld.WorldPowerUp;
            _worldPowerLabel.Text = wp != null
                ? $"Power-Up del Mundo: {wp.DisplayName} — {wp.Description}"
                : _selectedWorld.Subtitle;
        }

        foreach (LevelDefinition level in _selectedWorld.Levels)
        {
            bool unlocked = session.IsLevelUnlocked(level);
            bool completed = session.IsLevelCompleted(level.LevelId);
            bool[] medals = session.GetLevelMedals(level.LevelId);
            int best = session.GetBestScore(level.LevelId);

            PanelContainer card = new() { CustomMinimumSize = new Vector2(0, 68) };
            MarginContainer margin = new();
            margin.AddThemeConstantOverride("margin_left", 14);
            margin.AddThemeConstantOverride("margin_right", 14);
            margin.AddThemeConstantOverride("margin_top", 8);
            margin.AddThemeConstantOverride("margin_bottom", 8);
            card.AddChild(margin);

            HBoxContainer row = new();
            margin.AddChild(row);

            string starBar =
                $"{(medals[0] ? "★" : "☆")} {(medals[1] ? "★" : "☆")} {(medals[2] ? "★" : "☆")}";
            string statusTag = !unlocked ? "BLOQUEADO" : (completed ? "COMPLETADO" : "DISPONIBLE");

            Label info = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = level.IsBossStage
                    ? $"[JEFE] {level.ShortCode} — {level.Title}   |   {starBar}   |   Récord: {best}   ({statusTag})"
                    : $"{level.ShortCode} — {level.Title}   |   {starBar}   |   Récord: {best}   ({statusTag})"
            };
            row.AddChild(info);

            Button playBtn = new()
            {
                Text = level.IsBossStage ? "¡Desafiar Jefe!" : "Jugar",
                Disabled = !unlocked,
                CustomMinimumSize = new Vector2(150, 42)
            };

            LevelDefinition captured = level;
            playBtn.Pressed += () =>
            {
                session.SetCurrentWorld(_selectedWorld.WorldId);
                session.SaveNow();
                SceneLoader.Instance?.LoadLevel(captured);
            };
            row.AddChild(playBtn);

            _levelsContainer.AddChild(card);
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

        foreach (CharacterDefinition ch in GameApp.Instance.Catalog.Characters)
        {
            bool unlocked = session.IsCharacterUnlocked(ch.CharacterId);
            bool selected = string.Equals(session.Data.SelectedCharacterId, ch.CharacterId, StringComparison.Ordinal);

            Button btn = new()
            {
                CustomMinimumSize = new Vector2(220, 56),
                Disabled = !unlocked,
                Text = selected
                    ? $"[ACTIVO] {ch.DisplayName}\n{ch.BonusLabel}"
                    : unlocked
                        ? $"{ch.DisplayName}\n{ch.BonusLabel}"
                        : $"{ch.DisplayName} [Bloqueado]\nDesbloquear en Recompensas"
            };

            if (selected)
            {
                btn.Modulate = new Color(0.75f, 1.15f, 0.78f, 1f);
            }

            string id = ch.CharacterId;
            btn.Pressed += () =>
            {
                if (session.SelectCharacter(id))
                {
                    RefreshHeader();
                    BuildCharacterStrip();
                }
            };

            _charactersContainer.AddChild(btn);
        }
    }

    private void OnSavePressed()
    {
        if (GameApp.Instance == null)
        {
            return;
        }

        bool saved = GameApp.Instance.Session.SaveNow();
        if (_saveFeedbackLabel != null)
        {
            _saveFeedbackLabel.Text = saved
                ? $"Partida guardada en Ranura {GameApp.Instance.Session.ActiveSlot}."
                : "Error al guardar la partida.";
        }
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            child.QueueFree();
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
