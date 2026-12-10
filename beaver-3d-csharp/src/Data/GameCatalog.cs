#nullable enable

using System;
using Godot;

namespace Beaver3D.Data;

/// <summary>Catálogo raíz del juego que indexa mundos, personajes, power-ups y recompensas.</summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class GameCatalog : Resource
{
    [Export] public Godot.Collections.Array<WorldDefinition> Worlds { get; set; } = new();
    [Export] public Godot.Collections.Array<CharacterDefinition> Characters { get; set; } = new();
    [Export] public Godot.Collections.Array<PowerUpDefinition> PowerUps { get; set; } = new();
    [Export] public Godot.Collections.Array<RewardDefinition> Rewards { get; set; } = new();

    public WorldDefinition? GetDefaultWorld()
    {
        foreach (WorldDefinition world in Worlds)
        {
            if (world != null)
            {
                return world;
            }
        }

        return null;
    }

    public WorldDefinition? GetWorld(string? worldId)
    {
        if (string.IsNullOrWhiteSpace(worldId))
        {
            return GetDefaultWorld();
        }

        foreach (WorldDefinition world in Worlds)
        {
            if (world != null && string.Equals(world.WorldId, worldId, StringComparison.Ordinal))
            {
                return world;
            }
        }

        return null;
    }

    public LevelDefinition? GetLevel(string? levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId))
        {
            return null;
        }

        foreach (WorldDefinition world in Worlds)
        {
            if (world == null)
            {
                continue;
            }

            foreach (LevelDefinition level in world.Levels)
            {
                if (level != null && string.Equals(level.LevelId, levelId, StringComparison.Ordinal))
                {
                    return level;
                }
            }
        }

        return null;
    }

    public LevelDefinition? GetLevelByScenePath(string? scenePath)
    {
        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return null;
        }

        foreach (WorldDefinition world in Worlds)
        {
            if (world == null)
            {
                continue;
            }

            foreach (LevelDefinition level in world.Levels)
            {
                if (level != null && string.Equals(level.ScenePath, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    return level;
                }
            }
        }

        return null;
    }

    public CharacterDefinition? GetDefaultCharacter()
    {
        foreach (CharacterDefinition character in Characters)
        {
            if (character != null)
            {
                return character;
            }
        }

        return null;
    }

    public CharacterDefinition? GetCharacter(string? characterId)
    {
        if (string.IsNullOrWhiteSpace(characterId))
        {
            return GetDefaultCharacter();
        }

        foreach (CharacterDefinition character in Characters)
        {
            if (character != null && string.Equals(character.CharacterId, characterId, StringComparison.Ordinal))
            {
                return character;
            }
        }

        return null;
    }

    public PowerUpDefinition? GetPowerUp(string? powerUpId)
    {
        if (string.IsNullOrWhiteSpace(powerUpId))
        {
            return null;
        }

        foreach (PowerUpDefinition powerUp in PowerUps)
        {
            if (powerUp != null && string.Equals(powerUp.PowerUpId, powerUpId, StringComparison.Ordinal))
            {
                return powerUp;
            }
        }

        return null;
    }

    public PowerUpDefinition? GetPowerUpByType(PowerUpType powerType)
    {
        if (powerType == PowerUpType.None)
        {
            return null;
        }

        foreach (PowerUpDefinition powerUp in PowerUps)
        {
            if (powerUp != null && powerUp.PowerType == powerType)
            {
                return powerUp;
            }
        }

        return null;
    }

    public RewardDefinition? GetReward(string? rewardId)
    {
        if (string.IsNullOrWhiteSpace(rewardId))
        {
            return null;
        }

        foreach (RewardDefinition reward in Rewards)
        {
            if (reward != null && string.Equals(reward.RewardId, rewardId, StringComparison.Ordinal))
            {
                return reward;
            }
        }

        return null;
    }

    public int GetTotalStarsPossible()
    {
        int total = 0;
        foreach (WorldDefinition world in Worlds)
        {
            if (world == null)
            {
                continue;
            }

            foreach (LevelDefinition level in world.Levels)
            {
                if (level != null)
                {
                    total += Mathf.Max(0, level.StarMedalCount);
                }
            }
        }

        return total;
    }
}
