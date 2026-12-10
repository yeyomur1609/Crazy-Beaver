#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de inicio estilo Super Mario Bros con diorama 3D y selección de 3 ranuras de guardado.
/// </summary>
public partial class TitleScreenController : Control
{
    [Export] public Node3D? DioramaPivot { get; set; }
    [Export] public Label? FeedbackLabel { get; set; }
    [Export] public Button? PlayButton { get; set; }
    [Export] public Button? RewardsButton { get; set; }
    [Export] public Button? QuitButton { get; set; }
    [Export] public Control? SlotsPanel { get; set; }

    private int _pendingDeleteSlot = -1;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        DioramaPivot ??= GetNodeOrNull<Node3D>("SubViewportContainer/SubViewport/DioramaRoot/BeaverSpinPivot");
        FeedbackLabel ??= FindNode<Label>("FeedbackLabel");
        PlayButton ??= FindNode<Button>("PlayButton");
        RewardsButton ??= FindNode<Button>("RewardsButton");
        QuitButton ??= FindNode<Button>("QuitButton");
        SlotsPanel ??= FindNode<Control>("SlotsPanel");

        if (PlayButton != null)
        {
            PlayButton.Pressed += OnPlayButtonPressed;
            PlayButton.GrabFocus();
        }

        if (RewardsButton != null)
        {
            RewardsButton.Pressed += OnRewardsPressed;
        }

        if (QuitButton != null)
        {
            QuitButton.Pressed += OnQuitPressed;
        }

        BindSlotButtons();
        RefreshSlots();
    }

    public override void _Process(double delta)
    {
        if (IsInstanceValid(DioramaPivot) && DioramaPivot != null)
        {
            DioramaPivot.RotateY((float)delta * 0.65f);
        }
    }

    private void OnPlayButtonPressed()
    {
        if (SlotsPanel != null)
        {
            SlotsPanel.Visible = true;
            RefreshSlots();
        }
    }

    private void OnRewardsPressed()
    {
        SceneLoader.Instance?.LoadUiScene(SceneLoader.RewardsScenePath);
    }

    private void OnQuitPressed()
    {
        GetTree().Quit();
    }

    private void BindSlotButtons()
    {
        for (int slot = 1; slot <= SaveManager.MaxSlots; slot++)
        {
            int capturedSlot = slot;
            Button? selectBtn = FindNode<Button>($"Slot{slot}PlayButton");
            Button? deleteBtn = FindNode<Button>($"Slot{slot}DeleteButton");

            if (selectBtn != null)
            {
                selectBtn.Pressed += () => OnSlotPlayPressed(capturedSlot);
            }

            if (deleteBtn != null)
            {
                deleteBtn.Pressed += () => OnSlotDeletePressed(capturedSlot);
            }
        }
    }

    private void RefreshSlots()
    {
        GameApp? app = GameApp.Instance;
        if (app == null)
        {
            return;
        }

        SaveSlotSummary[] summaries = app.SaveManager.ListSlotSummaries(app.Catalog);
        foreach (SaveSlotSummary summary in summaries)
        {
            Label? info = FindNode<Label>($"Slot{summary.SlotIndex}InfoLabel");
            Button? playBtn = FindNode<Button>($"Slot{summary.SlotIndex}PlayButton");
            Button? delBtn = FindNode<Button>($"Slot{summary.SlotIndex}DeleteButton");

            if (!summary.Exists)
            {
                if (info != null)
                {
                    info.Text = $"RANURA {summary.SlotIndex} — VACÍA\nComienza una nueva aventura";
                }

                if (playBtn != null)
                {
                    playBtn.Text = "Nueva Partida";
                }

                if (delBtn != null)
                {
                    delBtn.Visible = false;
                }

                continue;
            }

            if (summary.IsCorrupt)
            {
                if (info != null)
                {
                    info.Text = $"RANURA {summary.SlotIndex} — DAÑADA\nSe creará una partida nueva al iniciar";
                }

                if (playBtn != null)
                {
                    playBtn.Text = "Reiniciar";
                }

                if (delBtn != null)
                {
                    delBtn.Visible = true;
                    delBtn.Text = "Borrar";
                }

                continue;
            }

            WorldDefinition? world = app.Catalog.GetWorld(summary.CurrentWorldId);
            CharacterDefinition? ch = app.Catalog.GetCharacter(summary.CharacterId);
            string worldTitle = world != null ? $"M{world.WorldIndex}: {world.Title}" : summary.CurrentWorldId;
            string charName = ch?.DisplayName ?? summary.CharacterId;
            int totalStarsPossible = Math.Max(1, app.Catalog.GetTotalStarsPossible());

            if (info != null)
            {
                info.Text = $"RANURA {summary.SlotIndex} — {charName} | {worldTitle}\n★ {summary.TotalStars}/{totalStarsPossible}   Monedas: {summary.TotalCoins}   Vidas: {summary.Lives}";
            }

            if (playBtn != null)
            {
                playBtn.Text = "Continuar";
            }

            if (delBtn != null)
            {
                delBtn.Visible = true;
                delBtn.Text = _pendingDeleteSlot == summary.SlotIndex ? "¿Confirmar?" : "Borrar";
            }
        }
    }

    private void OnSlotPlayPressed(int slot)
    {
        GameApp? app = GameApp.Instance;
        if (app == null)
        {
            return;
        }

        _pendingDeleteSlot = -1;
        SaveSlotSummary summary = app.SaveManager.ReadSlotSummary(slot, app.Catalog);
        bool fresh = !summary.Exists || summary.IsCorrupt;
        app.Session.LoadSlot(slot, createFresh: fresh);

        if (fresh)
        {
            app.Session.SaveNow();
        }

        SceneLoader.Instance?.LoadUiScene(SceneLoader.WorldMapScenePath);
    }

    private void OnSlotDeletePressed(int slot)
    {
        GameApp? app = GameApp.Instance;
        if (app == null)
        {
            return;
        }

        if (_pendingDeleteSlot != slot)
        {
            _pendingDeleteSlot = slot;
            if (FeedbackLabel != null)
            {
                FeedbackLabel.Text = $"Pulsa de nuevo para borrar la Ranura {slot}.";
            }

            RefreshSlots();
            return;
        }

        _pendingDeleteSlot = -1;
        app.SaveManager.DeleteSlot(slot);
        if (FeedbackLabel != null)
        {
            FeedbackLabel.Text = $"Ranura {slot} eliminada.";
        }

        RefreshSlots();
    }

    private T? FindNode<T>(string targetName) where T : Node
    {
        return FindNodeRecursive<T>(this, targetName);
    }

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
