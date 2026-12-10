#nullable enable

using System;
using System.Collections.Generic;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de Sistema de Recompensas (trofeos automáticos + tienda con monedas).
/// Traduce categorías, explica requisitos exactos y distingue vista previa desde Título vs ranura cargada.
/// </summary>
public partial class RewardsScreenController : Control
{
    private Label? _summaryLabel;
    private Label? _feedbackLabel;
    private VBoxContainer? _rewardsList;
    private Button? _backButton;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        _summaryLabel = UiNodeLookup.FindNode<Label>(this, "SummaryLabel");
        _feedbackLabel = UiNodeLookup.FindNode<Label>(this, "FeedbackLabel");
        _rewardsList = UiNodeLookup.FindNode<VBoxContainer>(this, "RewardsList");
        _backButton = UiNodeLookup.FindNode<Button>(this, "BackButton");

        if (_backButton != null)
        {
            _backButton.Pressed += OnBackPressed;
            _backButton.GrabFocus();
        }

        if (GameApp.Instance != null && GameApp.Instance.Session.HasLoadedSlot)
        {
            IReadOnlyList<RewardDefinition> newlyUnlocked = GameApp.Instance.Session.EvaluateAutomaticRewards();
            if (newlyUnlocked.Count > 0)
            {
                GameApp.Instance.Session.SaveNow();
                if (_feedbackLabel != null)
                {
                    _feedbackLabel.Text = $"¡Nuevo trofeo desbloqueado: {newlyUnlocked[0].Title}!";
                }
            }
        }

        Refresh();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport()?.SetInputAsHandled();
            OnBackPressed();
        }
    }

    private void Refresh()
    {
        GameApp? app = GameApp.Instance;
        if (app == null)
        {
            return;
        }

        bool hasSlot = app.Session.HasLoadedSlot;
        SaveData data = app.Session.Data;

        if (_summaryLabel != null)
        {
            _summaryLabel.Text = hasSlot
                ? $"Ranura {data.SlotIndex}   |   ★ Estrellas: {data.GetTotalStars()}/{app.Catalog.GetTotalStarsPossible()}   |   Monedas: {data.TotalCoins}   |   Vidas: {data.Lives}"
                : "Vista previa del catálogo — Selecciona una ranura desde Jugar para canjear monedas y ver tus trofeos.";
        }

        if (_rewardsList == null)
        {
            return;
        }

        foreach (Node child in _rewardsList.GetChildren())
        {
            _rewardsList.RemoveChild(child);
            child.QueueFree();
        }

        Button? nextFocusable = null;

        foreach (RewardDefinition reward in app.Catalog.Rewards)
        {
            if (reward == null)
            {
                continue;
            }

            bool unlocked = hasSlot && data.UnlockedRewardIds.Contains(reward.RewardId);
            PanelContainer card = new() { CustomMinimumSize = new Vector2(0, 76) };
            card.AddThemeStyleboxOverride("panel", CreateRewardCardStyle(reward.IconColor, unlocked));

            MarginContainer margin = new();
            margin.AddThemeConstantOverride("margin_left", 14);
            margin.AddThemeConstantOverride("margin_right", 14);
            margin.AddThemeConstantOverride("margin_top", 8);
            margin.AddThemeConstantOverride("margin_bottom", 8);
            card.AddChild(margin);

            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 12);
            margin.AddChild(row);

            string condition = BuildConditionText(app.Catalog, reward);
            string catLabel = TranslateCategory(reward.Category);
            string extraNote = reward.GrantsExtraLives > 0 && reward.CoinCost > 0 ? " (Compra única)" : string.Empty;

            Label info = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{reward.Title}  [{catLabel}]{extraNote}\n{reward.Description}  —  {condition}"
            };
            row.AddChild(info);

            Button actionBtn = new()
            {
                CustomMinimumSize = new Vector2(180, 44)
            };

            if (unlocked)
            {
                actionBtn.Text = "✓ DESBLOQUEADO";
                actionBtn.Disabled = true;
            }
            else if (reward.CoinCost > 0)
            {
                if (!hasSlot)
                {
                    actionBtn.Text = $"{reward.CoinCost} monedas";
                    actionBtn.Disabled = true;
                }
                else
                {
                    bool livesFull = reward.GrantsExtraLives > 0 && data.Lives >= 99;
                    bool canBuy = !livesFull && app.Session.CanPurchaseReward(reward);
                    actionBtn.Text = canBuy
                        ? $"Canjear ({reward.CoinCost})"
                        : GetLockedShopReason(app.Catalog, data, reward, livesFull);
                    actionBtn.Disabled = !canBuy;

                    if (canBuy && nextFocusable == null)
                    {
                        nextFocusable = actionBtn;
                    }

                    string rewardId = reward.RewardId;
                    actionBtn.Pressed += () =>
                    {
                        if (app.Session.TryPurchaseReward(rewardId))
                        {
                            if (_feedbackLabel != null)
                            {
                                _feedbackLabel.Text = $"✓ ¡Has desbloqueado: {reward.Title}!";
                            }

                            Refresh();
                        }
                    };
                }
            }
            else
            {
                actionBtn.Text = "Por Hito";
                actionBtn.Disabled = true;
            }

            row.AddChild(actionBtn);
            _rewardsList.AddChild(card);
        }

        if (GetViewport()?.GuiGetFocusOwner() == null)
        {
            (nextFocusable ?? _backButton)?.GrabFocus();
        }
    }

    private void OnBackPressed()
    {
        if (SceneLoader.Instance == null)
        {
            return;
        }

        string dest = GameApp.Instance != null
            && GameApp.Instance.Session.HasLoadedSlot
            && ResourceLoader.Exists(SceneLoader.WorldMapScenePath)
            ? SceneLoader.WorldMapScenePath
            : SceneLoader.TitleScenePath;

        SceneLoader.Instance.LoadUiScene(dest);
    }

    private static string TranslateCategory(RewardCategory category) => category switch
    {
        RewardCategory.Trophy => "TROFEO",
        RewardCategory.Character => "PERSONAJE",
        RewardCategory.Bonus => "BONIFICACIÓN",
        _ => "RECOMPENSA"
    };

    private static string BuildConditionText(GameCatalog catalog, RewardDefinition reward)
    {
        if (reward.CoinCost > 0)
        {
            string baseCost = $"Costo: {reward.CoinCost} monedas";
            if (reward.RequiredStars > 0)
            {
                baseCost += $" + {reward.RequiredStars} ★";
            }

            if (!string.IsNullOrEmpty(reward.RequiredBossLevelId))
            {
                LevelDefinition? boss = catalog.GetLevel(reward.RequiredBossLevelId);
                baseCost += boss != null ? $" + {boss.ShortCode}" : " + Jefe requerido";
            }

            return baseCost;
        }

        if (!string.IsNullOrEmpty(reward.RequiredBossLevelId))
        {
            LevelDefinition? boss = catalog.GetLevel(reward.RequiredBossLevelId);
            string bossName = boss != null ? $"{boss.ShortCode}: {boss.Title}" : "Jefe del mundo";
            return reward.RequiredStars > 0
                ? $"Hito: Completar {bossName} y {reward.RequiredStars} ★"
                : $"Hito: Derrotar a {bossName}";
        }

        return $"Hito: Conseguir {reward.RequiredStars} ★";
    }

    private static string GetLockedShopReason(GameCatalog catalog, SaveData data, RewardDefinition reward, bool livesFull)
    {
        if (livesFull)
        {
            return "Vidas al máximo";
        }

        if (!string.IsNullOrEmpty(reward.RequiredBossLevelId)
            && !data.CompletedLevelIds.Contains(reward.RequiredBossLevelId))
        {
            LevelDefinition? boss = catalog.GetLevel(reward.RequiredBossLevelId);
            return boss != null ? $"Requiere {boss.ShortCode}" : "Requiere Jefe";
        }

        if (reward.RequiredStars > 0 && data.GetTotalStars() < reward.RequiredStars)
        {
            return $"Requiere {reward.RequiredStars} ★ ({data.GetTotalStars()}/{reward.RequiredStars})";
        }

        int missingCoins = Math.Max(1, reward.CoinCost - data.TotalCoins);
        return $"Faltan {missingCoins} mon.";
    }

    private static StyleBoxFlat CreateRewardCardStyle(Color iconColor, bool unlocked)
    {
        return new StyleBoxFlat
        {
            BgColor = unlocked ? new Color(0.10f, 0.18f, 0.16f, 0.94f) : new Color(0.10f, 0.13f, 0.21f, 0.90f),
            BorderColor = unlocked ? new Color(0.38f, 0.90f, 0.50f, 0.95f) : iconColor.Lerp(Colors.SlateGray, 0.45f),
            BorderWidthLeft = 5,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8
        };
    }
}
