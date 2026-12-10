#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de Sistema de Recompensas (trofeos por hitos/bosses + tienda con monedas para personajes y vidas).
/// </summary>
public partial class RewardsScreenController : Control
{
    private Label? _summaryLabel;
    private Label? _feedbackLabel;
    private VBoxContainer? _rewardsList;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SceneLoader.Instance?.SetCursorMode(SceneLoader.CursorMode.UiVisible);

        _summaryLabel = FindNode<Label>("SummaryLabel");
        _feedbackLabel = FindNode<Label>("FeedbackLabel");
        _rewardsList = FindNode<VBoxContainer>("RewardsList");

        if (FindNode<Button>("BackButton") is Button backBtn)
        {
            backBtn.Pressed += OnBackPressed;
            backBtn.GrabFocus();
        }

        GameApp.Instance?.Session.EvaluateAutomaticRewards();
        Refresh();
    }

    private void Refresh()
    {
        GameApp? app = GameApp.Instance;
        if (app == null)
        {
            return;
        }

        SaveData data = app.Session.Data;
        if (_summaryLabel != null)
        {
            _summaryLabel.Text =
                $"Ranura {data.SlotIndex}   |   ★ Estrellas: {data.GetTotalStars()}/{app.Catalog.GetTotalStarsPossible()}   |   Monedas: {data.TotalCoins}   |   Vidas: {data.Lives}";
        }

        if (_rewardsList == null)
        {
            return;
        }

        foreach (Node child in _rewardsList.GetChildren())
        {
            child.QueueFree();
        }

        foreach (RewardDefinition reward in app.Catalog.Rewards)
        {
            bool unlocked = data.UnlockedRewardIds.Contains(reward.RewardId);
            PanelContainer card = new() { CustomMinimumSize = new Vector2(0, 72) };
            MarginContainer margin = new();
            margin.AddThemeConstantOverride("margin_left", 14);
            margin.AddThemeConstantOverride("margin_right", 14);
            margin.AddThemeConstantOverride("margin_top", 8);
            margin.AddThemeConstantOverride("margin_bottom", 8);
            card.AddChild(margin);

            HBoxContainer row = new();
            margin.AddChild(row);

            string condition = reward.CoinCost > 0
                ? $"Costo: {reward.CoinCost} monedas" + (reward.RequiredStars > 0 ? $" (y {reward.RequiredStars} ★)" : string.Empty)
                : (!string.IsNullOrEmpty(reward.RequiredBossLevelId)
                    ? "Hito: Derrotar Jefe del mundo"
                    : $"Hito: Conseguir {reward.RequiredStars} ★");

            Label info = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Text = $"{reward.Title}  [{reward.Category}]\n{reward.Description}  —  {condition}"
            };
            row.AddChild(info);

            Button actionBtn = new()
            {
                CustomMinimumSize = new Vector2(150, 44)
            };

            if (unlocked)
            {
                actionBtn.Text = "DESBLOQUEADO";
                actionBtn.Disabled = true;
            }
            else if (reward.CoinCost > 0)
            {
                bool canBuy = app.Session.CanPurchaseReward(reward);
                actionBtn.Text = $"Canjear ({reward.CoinCost})";
                actionBtn.Disabled = !canBuy;
                string rewardId = reward.RewardId;
                actionBtn.Pressed += () =>
                {
                    if (app.Session.TryPurchaseReward(rewardId))
                    {
                        if (_feedbackLabel != null)
                        {
                            _feedbackLabel.Text = $"¡Has desbloqueado: {reward.Title}!";
                        }

                        Refresh();
                    }
                };
            }
            else
            {
                actionBtn.Text = "BLOQUEADO";
                actionBtn.Disabled = true;
            }

            row.AddChild(actionBtn);
            _rewardsList.AddChild(card);
        }
    }

    private void OnBackPressed()
    {
        if (SceneLoader.Instance == null)
        {
            return;
        }

        string dest = GameApp.Instance != null && GameApp.Instance.Session.Data.PlayTimeSeconds >= 0.0
            && ResourceLoader.Exists(SceneLoader.WorldMapScenePath)
            && !string.IsNullOrEmpty(GameApp.Instance.Session.Data.LastPlayedUtc)
            ? SceneLoader.WorldMapScenePath
            : SceneLoader.TitleScenePath;

        SceneLoader.Instance.LoadUiScene(dest);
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
