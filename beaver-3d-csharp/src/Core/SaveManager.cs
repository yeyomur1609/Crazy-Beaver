#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.Core;

/// <summary>
/// Persistencia local atómica en JSON por ranuras (user://saves/slot_N.json).
/// Tolera bloqueos transitorios en Windows y recupera copias .bak ante corrupción.
/// </summary>
public sealed class SaveManager
{
    public const int MaxSlots = 3;
    private const string SaveDirectoryVirtual = "user://saves";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _saveDirectory;

    public SaveManager(string? overrideDirectory = null)
    {
        _saveDirectory = string.IsNullOrWhiteSpace(overrideDirectory)
            ? ProjectSettings.GlobalizePath(SaveDirectoryVirtual)
            : overrideDirectory;
    }

    public string GetSlotPath(int slotIndex) => Path.Combine(_saveDirectory, $"slot_{slotIndex}.json");
    private string GetBackupPath(int slotIndex) => Path.Combine(_saveDirectory, $"slot_{slotIndex}.json.bak");
    private string GetTempPath(int slotIndex) => Path.Combine(_saveDirectory, $"slot_{slotIndex}.json.tmp");

    public SaveSlotSummary[] ListSlotSummaries(GameCatalog? catalog = null)
    {
        SaveSlotSummary[] summaries = new SaveSlotSummary[MaxSlots];
        for (int i = 0; i < MaxSlots; i++)
        {
            summaries[i] = ReadSlotSummary(i + 1, catalog);
        }

        return summaries;
    }

    public SaveSlotSummary ReadSlotSummary(int slotIndex, GameCatalog? catalog = null)
    {
        if (!IsValidSlot(slotIndex))
        {
            return new SaveSlotSummary { SlotIndex = slotIndex };
        }

        string primary = GetSlotPath(slotIndex);
        string backup = GetBackupPath(slotIndex);
        if (!File.Exists(primary) && !File.Exists(backup))
        {
            return new SaveSlotSummary { SlotIndex = slotIndex, Exists = false };
        }

        SaveData? loaded = TryLoadSlot(slotIndex, catalog, quarantineCorrupt: false, out bool wasCorrupt);
        if (loaded == null)
        {
            return new SaveSlotSummary { SlotIndex = slotIndex, Exists = true, IsCorrupt = wasCorrupt };
        }

        return new SaveSlotSummary
        {
            SlotIndex = slotIndex,
            Exists = true,
            IsCorrupt = false,
            CharacterId = loaded.SelectedCharacterId,
            CurrentWorldId = loaded.CurrentWorldId,
            TotalStars = loaded.GetTotalStars(),
            TotalCoins = loaded.TotalCoins,
            Lives = loaded.Lives,
            CompletedLevels = loaded.CompletedLevelIds.Count,
            PlayTimeSeconds = loaded.PlayTimeSeconds,
            LastPlayedUtc = loaded.LastPlayedUtc
        };
    }

    public SaveData LoadOrCreateSlot(int slotIndex, GameCatalog? catalog = null)
    {
        ValidateSlotIndex(slotIndex);
        SaveData? loaded = TryLoadSlot(slotIndex, catalog, quarantineCorrupt: true, out _);
        return loaded ?? SaveData.CreateNew(slotIndex, catalog);
    }

    public SaveData CreateFreshSlot(int slotIndex, GameCatalog? catalog = null)
    {
        ValidateSlotIndex(slotIndex);
        DeleteSlotFiles(slotIndex);
        SaveData fresh = SaveData.CreateNew(slotIndex, catalog);
        SaveSlot(fresh, catalog);
        return fresh;
    }

    public bool SaveSlot(SaveData data, GameCatalog? catalog = null)
    {
        if (data == null || !IsValidSlot(data.SlotIndex))
        {
            return false;
        }

        Sanitize(data, catalog);
        data.LastPlayedUtc = DateTime.UtcNow.ToString("O");

        try
        {
            Directory.CreateDirectory(_saveDirectory);
            string json = JsonSerializer.Serialize(data, JsonOptions);
            string tmpPath = GetTempPath(data.SlotIndex);
            string targetPath = GetSlotPath(data.SlotIndex);
            string backupPath = GetBackupPath(data.SlotIndex);

            WriteAllTextWithSync(tmpPath, json);
            ReplaceFileWithRetry(tmpPath, targetPath, backupPath);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError($"{nameof(SaveManager)}: error al guardar ranura {data.SlotIndex}: {ex.Message}");
            return false;
        }
    }

    public bool DeleteSlot(int slotIndex)
    {
        if (!IsValidSlot(slotIndex))
        {
            return false;
        }

        DeleteSlotFiles(slotIndex);
        return true;
    }

    private SaveData? TryLoadSlot(int slotIndex, GameCatalog? catalog, bool quarantineCorrupt, out bool wasCorrupt)
    {
        wasCorrupt = false;
        string primary = GetSlotPath(slotIndex);
        string backup = GetBackupPath(slotIndex);

        if (TryDeserializeFile(primary, slotIndex, catalog, out SaveData? primaryData, out bool primaryCorrupt))
        {
            return primaryData;
        }

        if (primaryCorrupt)
        {
            wasCorrupt = true;
            if (quarantineCorrupt)
            {
                QuarantineCorruptFile(primary);
            }
        }

        if (TryDeserializeFile(backup, slotIndex, catalog, out SaveData? backupData, out bool backupCorrupt))
        {
            wasCorrupt = false;
            if (quarantineCorrupt && backupData != null)
            {
                // Restore primary save file from valid backup so future saves rotate .bak cleanly
                SaveSlot(backupData, catalog);
            }

            return backupData;
        }

        if (backupCorrupt)
        {
            wasCorrupt = true;
            if (quarantineCorrupt)
            {
                QuarantineCorruptFile(backup);
            }
        }

        return null;
    }

    private static bool TryDeserializeFile(
        string path,
        int expectedSlot,
        GameCatalog? catalog,
        out SaveData? data,
        out bool corrupt)
    {
        data = null;
        corrupt = false;
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            string raw = File.ReadAllText(path);
            SaveData? parsed = JsonSerializer.Deserialize<SaveData>(raw, JsonOptions);
            if (parsed == null || parsed.SchemaVersion > SaveData.CurrentSchemaVersion || parsed.SchemaVersion < 1)
            {
                corrupt = true;
                return false;
            }

            parsed.SlotIndex = expectedSlot;
            Sanitize(parsed, catalog);
            data = parsed;
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"{nameof(SaveManager)}: archivo inválido '{path}': {ex.Message}");
            corrupt = true;
            return false;
        }
    }

    private static void Sanitize(SaveData data, GameCatalog? catalog)
    {
        data.SchemaVersion = SaveData.CurrentSchemaVersion;
        data.Lives = data.Lives < 1 ? SaveData.DefaultInitialLives : Mathf.Clamp(data.Lives, 1, 99);
        data.TotalCoins = Mathf.Max(0, data.TotalCoins);
        data.TotalScore = Mathf.Max(0, data.TotalScore);
        data.PlayTimeSeconds = Math.Max(0.0, data.PlayTimeSeconds);

        data.UnlockedCharacterIds ??= new List<string>();
        data.UnlockedWorldIds ??= new List<string>();
        data.CompletedLevelIds ??= new List<string>();
        data.UnlockedRewardIds ??= new List<string>();
        data.LevelBestScores ??= new Dictionary<string, int>(StringComparer.Ordinal);
        data.LevelStarMedals ??= new Dictionary<string, bool[]>(StringComparer.Ordinal);

        string fallbackCharacter = catalog?.GetDefaultCharacter()?.CharacterId ?? "beaver";
        if (!data.UnlockedCharacterIds.Contains(fallbackCharacter))
        {
            data.UnlockedCharacterIds.Add(fallbackCharacter);
        }

        CharacterDefinition? resolvedChar = catalog?.GetCharacter(data.SelectedCharacterId);
        if (string.IsNullOrWhiteSpace(data.SelectedCharacterId)
            || (catalog != null && resolvedChar == null)
            || (resolvedChar != null && !string.IsNullOrEmpty(resolvedChar.UnlockRewardId) && !data.UnlockedCharacterIds.Contains(resolvedChar.CharacterId)))
        {
            data.SelectedCharacterId = fallbackCharacter;
        }

        string fallbackWorld = catalog?.GetDefaultWorld()?.WorldId ?? "world_01";
        if (!data.UnlockedWorldIds.Contains(fallbackWorld))
        {
            data.UnlockedWorldIds.Add(fallbackWorld);
        }

        WorldDefinition? resolvedWorld = catalog?.GetWorld(data.CurrentWorldId);
        if (string.IsNullOrWhiteSpace(data.CurrentWorldId)
            || (catalog != null && resolvedWorld == null)
            || (resolvedWorld != null && !string.IsNullOrEmpty(resolvedWorld.UnlockRequirementWorldId) && !data.UnlockedWorldIds.Contains(resolvedWorld.WorldId)))
        {
            data.CurrentWorldId = fallbackWorld;
        }

        if (catalog != null)
        {
            if (!string.IsNullOrEmpty(data.ActivePowerUpId) && catalog.GetPowerUp(data.ActivePowerUpId) == null)
            {
                data.ActivePowerUpId = string.Empty;
            }

            if (!string.IsNullOrEmpty(data.ReservePowerUpId) && catalog.GetPowerUp(data.ReservePowerUpId) == null)
            {
                data.ReservePowerUpId = string.Empty;
            }
        }

        foreach (string key in new List<string>(data.LevelStarMedals.Keys))
        {
            int expectedCount = Math.Max(1, catalog?.GetLevel(key)?.StarMedalCount ?? 3);
            bool[] current = data.LevelStarMedals[key];
            if (current == null || current.Length != expectedCount)
            {
                bool[] fixedArray = new bool[expectedCount];
                if (current != null)
                {
                    Array.Copy(current, fixedArray, Math.Min(expectedCount, current.Length));
                }

                data.LevelStarMedals[key] = fixedArray;
            }
        }
    }

    private void DeleteSlotFiles(int slotIndex)
    {
        TryDeleteFile(GetSlotPath(slotIndex));
        TryDeleteFile(GetBackupPath(slotIndex));
        TryDeleteFile(GetTempPath(slotIndex));
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"{nameof(SaveManager)}: no se pudo eliminar '{path}': {ex.Message}");
        }
    }

    private static void QuarantineCorruptFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            string corruptPath = $"{path}.{DateTime.UtcNow:yyyyMMddHHmmss}.corrupt";
            File.Move(path, corruptPath, overwrite: true);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"{nameof(SaveManager)}: no se pudo aislar archivo corrupto '{path}': {ex.Message}");
        }
    }

    private static void WriteAllTextWithSync(string path, string content)
    {
        using FileStream stream = new(path, FileMode.Create, System.IO.FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        using StreamWriter writer = new(stream);
        writer.Write(content);
        writer.Flush();
        stream.Flush(true);
    }

    private static void ReplaceFileWithRetry(string tmpPath, string targetPath, string backupPath)
    {
        const int maxAttempts = 4;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (File.Exists(targetPath))
                {
                    File.Replace(tmpPath, targetPath, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tmpPath, targetPath, overwrite: true);
                }

                return;
            }
            catch (IOException) when (attempt < maxAttempts)
            {
                Thread.Sleep(25 * attempt);
            }
        }

        if (File.Exists(targetPath))
        {
            File.Copy(targetPath, backupPath, overwrite: true);
        }

        File.Move(tmpPath, targetPath, overwrite: true);
    }

    private static bool IsValidSlot(int slotIndex) => slotIndex >= 1 && slotIndex <= MaxSlots;

    private static void ValidateSlotIndex(int slotIndex)
    {
        if (!IsValidSlot(slotIndex))
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), $"La ranura debe estar entre 1 y {MaxSlots}.");
        }
    }
}
