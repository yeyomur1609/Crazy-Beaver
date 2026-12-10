#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de inicio estilo Super Mario Bros con diorama 3D limpio y selector de 3 ranuras.
/// Oculta MenuPanel cuando SlotsPanel está abierto para no tapar el diorama 3D y soporta Esc/Volver.
/// </summary>
public partial class TitleScreenController : Control
{
    [Export] public Node3D? DioramaPivot { get; set; }
    [Export] public Label? FeedbackLabel { get; set; }
    [Export] public Button? PlayButton { get; set; }
    [Export] public Button? RewardsButton { get; set; }
    [Export] public Button? QuitButton { get; set; }
    [Export] public Control? MenuPanel { get; set; }
    [Export] public Control? SlotsPanel { get; set; }
    [Export] public Button? CloseSlotsButton { get; set; }

    private int _pendingDeleteSlot = -1;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        DioramaPivot ??= GetNodeOrNull<Node3D>("SubViewportContainer/SubViewport/DioramaRoot/BeaverSpinPivot");
        FeedbackLabel ??= UiNodeLookup.FindNode<Label>(this, "FeedbackLabel");
        PlayButton ??= UiNodeLookup.FindNode<Button>(this, "PlayButton");
        RewardsButton ??= UiNodeLookup.FindNode<Button>(this, "RewardsButton");
        QuitButton ??= UiNodeLookup.FindNode<Button>(this, "QuitButton");
        MenuPanel ??= UiNodeLookup.FindNode<Control>(this, "MenuPanel");
        SlotsPanel ??= UiNodeLookup.FindNode<Control>(this, "SlotsPanel");
        CloseSlotsButton ??= UiNodeLookup.FindNode<Button>(this, "CloseSlotsButton");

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

        if (CloseSlotsButton != null)
        {
            CloseSlotsButton.Pressed += CloseSlotsPanel;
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

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel") && SlotsPanel != null && SlotsPanel.Visible)
        {
            GetViewport()?.SetInputAsHandled();
            if (_pendingDeleteSlot != -1)
            {
                _pendingDeleteSlot = -1;
                if (FeedbackLabel != null)
                {
                    FeedbackLabel.Text = "Borrado cancelado.";
                }

                RefreshSlots();
            }
            else
            {
                CloseSlotsPanel();
            }
        }
    }

    private void OnPlayButtonPressed()
    {
        if (SlotsPanel != null)
        {
            SlotsPanel.Visible = true;
            if (MenuPanel != null)
            {
                MenuPanel.Visible = false;
            }

            RefreshSlots();
            UiNodeLookup.FindNode<Button>(this, "Slot1PlayButton")?.GrabFocus();
        }
    }

    private void CloseSlotsPanel()
    {
        _pendingDeleteSlot = -1;
        if (FeedbackLabel != null)
        {
            FeedbackLabel.Text = string.Empty;
        }

        if (SlotsPanel != null)
        {
            SlotsPanel.Visible = false;
        }

        if (MenuPanel != null)
        {
            MenuPanel.Visible = true;
        }

        PlayButton?.GrabFocus();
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
            Button? selectBtn = UiNodeLookup.FindNode<Button>(this, $"Slot{slot}PlayButton");
            Button? deleteBtn = UiNodeLookup.FindNode<Button>(this, $"Slot{slot}DeleteButton");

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
            Label? info = UiNodeLookup.FindNode<Label>(this, $"Slot{summary.SlotIndex}InfoLabel");
            Button? playBtn = UiNodeLookup.FindNode<Button>(this, $"Slot{summary.SlotIndex}PlayButton");
            Button? delBtn = UiNodeLookup.FindNode<Button>(this, $"Slot{summary.SlotIndex}DeleteButton");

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
                    delBtn.Text = _pendingDeleteSlot == summary.SlotIndex ? "¿Confirmar?" : "Borrar";
                    delBtn.Modulate = _pendingDeleteSlot == summary.SlotIndex
                        ? new Color(1.1f, 0.55f, 0.55f, 1f)
                        : Colors.White;
                }

                continue;
            }

            WorldDefinition? world = app.Catalog.GetWorld(summary.CurrentWorldId);
            CharacterDefinition? ch = app.Catalog.GetCharacter(summary.CharacterId);
            string worldTitle = world != null ? $"M{world.WorldIndex}: {world.Title}" : summary.CurrentWorldId;
            string charName = ch?.DisplayName ?? summary.CharacterId;
            int totalStarsPossible = Math.Max(1, app.Catalog.GetTotalStarsPossible());
            int totalLevels = Math.Max(1, app.Catalog.Worlds.Count * 3);
            int mins = Math.Max(0, (int)Math.Round(summary.PlayTimeSeconds / 60.0));

            if (info != null)
            {
                info.Text =
                    $"RANURA {summary.SlotIndex} — {charName} | {worldTitle}\n" +
                    $"★ {summary.TotalStars}/{totalStarsPossible}   •   Monedas: {summary.TotalCoins}   •   Vidas: {summary.Lives}   •   Niveles: {summary.CompletedLevels}/{totalLevels} ({mins}m)";
            }

            if (playBtn != null)
            {
                playBtn.Text = "Continuar";
            }

            if (delBtn != null)
            {
                delBtn.Visible = true;
                bool armed = _pendingDeleteSlot == summary.SlotIndex;
                delBtn.Text = armed ? "¿Confirmar?" : "Borrar";
                delBtn.Modulate = armed ? new Color(1.15f, 0.5f, 0.5f, 1f) : Colors.White;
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
                FeedbackLabel.Text = $"Pulsa de nuevo para confirmar el borrado de la Ranura {slot} (Esc para cancelar).";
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
}
