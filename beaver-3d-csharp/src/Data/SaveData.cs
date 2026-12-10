#nullable enable

using System;
using System.Collections.Generic;

namespace Beaver3D.Data;

/// <summary>DTO serializable de una ranura de guardado en JSON.</summary>
public sealed class SaveData
{
    public const int CurrentSchemaVersion = 1;
    public const int DefaultInitialLives = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public int SlotIndex { get; set; } = 1;
    public string LastPlayedUtc { get; set; } = string.Empty;
    public double PlayTimeSeconds { get; set; }

    public string SelectedCharacterId { get; set; } = "beaver";
    public List<string> UnlockedCharacterIds { get; set; } = new() { "beaver" };

    public int Lives { get; set; } = DefaultInitialLives;
    public int TotalCoins { get; set; }
    public int TotalScore { get; set; }

    public string ActivePowerUpId { get; set; } = string.Empty;
    public string ReservePowerUpId { get; set; } = string.Empty;

    public string CurrentWorldId { get; set; } = "world_01";
    public List<string> UnlockedWorldIds { get; set; } = new() { "world_01" };
    public List<string> CompletedLevelIds { get; set; } = new();
    public Dictionary<string, int> LevelBestScores { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, bool[]> LevelStarMedals { get; set; } = new(StringComparer.Ordinal);

    public List<string> UnlockedRewardIds { get; set; } = new();

    public static SaveData CreateNew(int slotIndex, GameCatalog? catalog = null)
    {
        string firstWorldId = catalog != null && catalog.Worlds.Count > 0
            ? catalog.Worlds[0].WorldId
            : "world_01";
        string firstCharacterId = catalog != null && catalog.Characters.Count > 0
            ? catalog.Characters[0].CharacterId
            : "beaver";

        return new SaveData
        {
            SchemaVersion = CurrentSchemaVersion,
            SlotIndex = slotIndex,
            LastPlayedUtc = DateTime.UtcNow.ToString("O"),
            SelectedCharacterId = firstCharacterId,
            UnlockedCharacterIds = new List<string> { firstCharacterId },
            Lives = DefaultInitialLives,
            CurrentWorldId = firstWorldId,
            UnlockedWorldIds = new List<string> { firstWorldId }
        };
    }

    public int GetTotalStars()
    {
        int count = 0;
        foreach (bool[] medals in LevelStarMedals.Values)
        {
            if (medals == null)
            {
                continue;
            }

            foreach (bool collected in medals)
            {
                if (collected)
                {
                    count++;
                }
            }
        }

        return count;
    }
}

/// <summary>Resumen ligero para mostrar las 3 ranuras en la pantalla de inicio.</summary>
public sealed class SaveSlotSummary
{
    public int SlotIndex { get; init; }
    public bool Exists { get; init; }
    public bool IsCorrupt { get; init; }
    public string CharacterId { get; init; } = "beaver";
    public string CurrentWorldId { get; init; } = "world_01";
    public int TotalStars { get; init; }
    public int TotalCoins { get; init; }
    public int Lives { get; init; } = SaveData.DefaultInitialLives;
    public int CompletedLevels { get; init; }
    public double PlayTimeSeconds { get; init; }
    public string LastPlayedUtc { get; init; } = string.Empty;
}
