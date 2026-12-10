#nullable enable

using System;
using System.Collections.Generic;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Estado de sesión comprometido para la ranura de guardado activa.
/// Separa el progreso guardado en disco del intento temporal manejado por LevelController.
/// </summary>
public sealed class GameSession
{
    private readonly SaveManager _saveManager;
    private readonly GameCatalog _catalog;

    public SaveData Data { get; private set; }
    public GameCatalog Catalog => _catalog;
    public int ActiveSlot => Data.SlotIndex;
    public bool HasLoadedSlot { get; private set; }

    public event Action? SessionChanged;
    public event Action<RewardDefinition>? RewardUnlocked;

    public GameSession(SaveManager saveManager, GameCatalog catalog)
    {
        _saveManager = saveManager;
        _catalog = catalog;
        Data = SaveData.CreateNew(1, catalog);
    }

    public void LoadSlot(int slotIndex, bool createFresh)
    {
        Data = createFresh
            ? _saveManager.CreateFreshSlot(slotIndex, _catalog)
            : _saveManager.LoadOrCreateSlot(slotIndex, _catalog);
        HasLoadedSlot = true;
        SessionChanged?.Invoke();
    }

    public bool SaveNow()
    {
        bool ok = _saveManager.SaveSlot(Data, _catalog);
        if (ok)
        {
            SessionChanged?.Invoke();
        }

        return ok;
    }

    public void AddPlayTime(double deltaSeconds)
    {
        if (deltaSeconds > 0.0)
        {
            Data.PlayTimeSeconds += deltaSeconds;
        }
    }

    public CharacterDefinition? GetSelectedCharacter() => _catalog.GetCharacter(Data.SelectedCharacterId);

    public bool IsCharacterUnlocked(string characterId)
    {
        if (Data.UnlockedCharacterIds.Contains(characterId))
        {
            return true;
        }

        CharacterDefinition? def = _catalog.GetCharacter(characterId);
        return def != null && string.IsNullOrEmpty(def.UnlockRewardId);
    }

    public bool SelectCharacter(string characterId)
    {
        if (!IsCharacterUnlocked(characterId) || _catalog.GetCharacter(characterId) == null)
        {
            return false;
        }

        Data.SelectedCharacterId = characterId;
        SaveNow();
        return true;
    }

    public bool IsWorldUnlocked(string worldId)
    {
        if (Data.UnlockedWorldIds.Contains(worldId))
        {
            return true;
        }

        WorldDefinition? world = _catalog.GetWorld(worldId);
        if (world == null)
        {
            return false;
        }

        return string.IsNullOrEmpty(world.UnlockRequirementWorldId);
    }

    public void SetCurrentWorld(string worldId)
    {
        if (IsWorldUnlocked(worldId))
        {
            Data.CurrentWorldId = worldId;
            SessionChanged?.Invoke();
        }
    }

    public bool IsLevelUnlocked(LevelDefinition level)
    {
        WorldDefinition? world = FindWorldForLevel(level.LevelId);
        if (world != null && !IsWorldUnlocked(world.WorldId))
        {
            return false;
        }

        if (string.IsNullOrEmpty(level.UnlockRequirementLevelId))
        {
            return true;
        }

        return Data.CompletedLevelIds.Contains(level.UnlockRequirementLevelId);
    }

    public bool IsLevelCompleted(string levelId) => Data.CompletedLevelIds.Contains(levelId);

    public bool[] GetLevelMedals(string levelId)
    {
        int expected = Math.Max(1, _catalog.GetLevel(levelId)?.StarMedalCount ?? 3);
        if (Data.LevelStarMedals.TryGetValue(levelId, out bool[]? medals) && medals != null)
        {
            bool[] copy = new bool[expected];
            Array.Copy(medals, copy, Math.Min(expected, medals.Length));
            return copy;
        }

        return new bool[expected];
    }

    public int GetLevelStarCount(string levelId)
    {
        bool[] medals = GetLevelMedals(levelId);
        int count = 0;
        foreach (bool m in medals)
        {
            if (m)
            {
                count++;
            }
        }

        return count;
    }

    public int GetWorldStarCount(WorldDefinition world)
    {
        int count = 0;
        foreach (LevelDefinition level in world.Levels)
        {
            count += GetLevelStarCount(level.LevelId);
        }

        return count;
    }

    public int GetBestScore(string levelId) => Data.LevelBestScores.TryGetValue(levelId, out int s) ? s : 0;

    public PowerUpDefinition? GetActivePowerUp() => _catalog.GetPowerUp(Data.ActivePowerUpId);
    public PowerUpDefinition? GetReservePowerUp() => _catalog.GetPowerUp(Data.ReservePowerUpId);

    public void SetPowerUps(string activePowerUpId, string reservePowerUpId)
    {
        Data.ActivePowerUpId = activePowerUpId;
        Data.ReservePowerUpId = reservePowerUpId;
        SessionChanged?.Invoke();
    }

    public void CommitLevelClear(
        LevelDefinition? level,
        int runCoins,
        int runScore,
        int remainingLives,
        bool[] runMedals,
        string activePowerUpId,
        string reservePowerUpId)
    {
        Data.Lives = Mathf.Clamp(remainingLives, 1, 99);
        Data.ActivePowerUpId = activePowerUpId ?? string.Empty;
        Data.ReservePowerUpId = reservePowerUpId ?? string.Empty;

        // Coins banked in SaveData are used as persistent Rewards Shop currency;
        // 100-coin 1-UP conversions stay strictly inside LevelController per run.
        Data.TotalCoins = Math.Max(0, Data.TotalCoins + Math.Max(0, runCoins));
        Data.TotalScore += Mathf.Max(0, runScore);

        if (level != null && !string.IsNullOrEmpty(level.LevelId))
        {
            if (!Data.CompletedLevelIds.Contains(level.LevelId))
            {
                Data.CompletedLevelIds.Add(level.LevelId);
            }

            int prevBest = GetBestScore(level.LevelId);
            if (runScore > prevBest)
            {
                Data.LevelBestScores[level.LevelId] = runScore;
            }

            bool[] stored = GetLevelMedals(level.LevelId);
            for (int i = 0; i < Math.Min(stored.Length, runMedals.Length); i++)
            {
                stored[i] = stored[i] || runMedals[i];
            }

            Data.LevelStarMedals[level.LevelId] = stored;

            WorldDefinition? completedWorld = FindWorldForLevel(level.LevelId);
            if (completedWorld != null && level.IsBossStage)
            {
                UnlockNextWorld(completedWorld.WorldId);
            }
        }

        EvaluateAutomaticRewards();
        SaveNow();
    }

    public void HandleGameOverReset()
    {
        Data.Lives = SaveData.DefaultInitialLives;
        Data.ActivePowerUpId = string.Empty;
        Data.ReservePowerUpId = string.Empty;
        SaveNow();
    }

    public bool CanPurchaseReward(RewardDefinition reward)
    {
        if (reward == null || Data.UnlockedRewardIds.Contains(reward.RewardId))
        {
            return false;
        }

        if (reward.CoinCost <= 0 || Data.TotalCoins < reward.CoinCost)
        {
            return false;
        }

        if (reward.RequiredStars > 0 && Data.GetTotalStars() < reward.RequiredStars)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(reward.RequiredBossLevelId)
            && !Data.CompletedLevelIds.Contains(reward.RequiredBossLevelId))
        {
            return false;
        }

        return true;
    }

    public bool TryPurchaseReward(string rewardId)
    {
        RewardDefinition? reward = _catalog.GetReward(rewardId);
        if (reward == null || !CanPurchaseReward(reward))
        {
            return false;
        }

        Data.TotalCoins -= reward.CoinCost;
        GrantRewardInternal(reward);
        SaveNow();
        return true;
    }

    public IReadOnlyList<RewardDefinition> EvaluateAutomaticRewards()
    {
        List<RewardDefinition> newlyUnlocked = new();
        int totalStars = Data.GetTotalStars();

        foreach (RewardDefinition reward in _catalog.Rewards)
        {
            if (reward.CoinCost > 0 || Data.UnlockedRewardIds.Contains(reward.RewardId))
            {
                continue;
            }

            bool bossOk = string.IsNullOrEmpty(reward.RequiredBossLevelId)
                || Data.CompletedLevelIds.Contains(reward.RequiredBossLevelId);
            bool starsOk = totalStars >= reward.RequiredStars;
            if (bossOk && starsOk)
            {
                GrantRewardInternal(reward);
                newlyUnlocked.Add(reward);
            }
        }

        return newlyUnlocked;
    }

    private void GrantRewardInternal(RewardDefinition reward)
    {
        if (!Data.UnlockedRewardIds.Contains(reward.RewardId))
        {
            Data.UnlockedRewardIds.Add(reward.RewardId);
        }

        if (!string.IsNullOrEmpty(reward.GrantsCharacterId)
            && !Data.UnlockedCharacterIds.Contains(reward.GrantsCharacterId))
        {
            Data.UnlockedCharacterIds.Add(reward.GrantsCharacterId);
        }

        if (reward.GrantsExtraLives > 0)
        {
            Data.Lives = Mathf.Min(99, Data.Lives + reward.GrantsExtraLives);
        }

        RewardUnlocked?.Invoke(reward);
    }

    private void UnlockNextWorld(string clearedWorldId)
    {
        foreach (WorldDefinition world in _catalog.Worlds)
        {
            if (string.Equals(world.UnlockRequirementWorldId, clearedWorldId, StringComparison.Ordinal)
                && !Data.UnlockedWorldIds.Contains(world.WorldId))
            {
                Data.UnlockedWorldIds.Add(world.WorldId);
                Data.CurrentWorldId = world.WorldId;
            }
        }
    }

    private WorldDefinition? FindWorldForLevel(string levelId)
    {
        foreach (WorldDefinition world in _catalog.Worlds)
        {
            foreach (LevelDefinition level in world.Levels)
            {
                if (string.Equals(level.LevelId, levelId, StringComparison.Ordinal))
                {
                    return world;
                }
            }
        }

        return null;
    }
}
