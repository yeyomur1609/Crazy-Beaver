# Guía de Arquitectura y Montaje — Crazy Beaver (.NET 8 / Godot 4.3)

## 1. Estructura Reorganizada del Proyecto

```text
beaver-3d-csharp/
├── assets/
│   └── shaders/
│       ├── common/           # bark_grain, worn_metal, spirit_energy, river_surface
│       ├── world_01_forest/  # grass_world, forest_foliage
│       ├── world_02_nocturne/# noir_sky, urban_stone, lunar_glow
│       └── world_03_frost/   # frost_ice, polar_sky
├── resources/
│   ├── GameCatalog.tres      # Catálogo maestro (Mundos, Personajes, Power-Ups, Recompensas)
│   ├── characters/           # Beaver.tres, Otter.tres, Squirrel.tres
│   ├── powerups/             # IronBark.tres, SpiritEdge.tres, FrostTail.tres
│   ├── rewards/              # 7 recompensas (trofeos por boss/estrellas + tienda con monedas)
│   ├── worlds/               # World01_Forest.tres, World02_Nocturne.tres, World03_Frost.tres
│   └── levels/               # W1_01..W1_Boss, W2_01..W2_Boss, W3_01..W3_Boss
├── scenes/
│   ├── boot/Boot.tscn        # Escena inicial (espera Autoloads y abre TitleScreen)
│   ├── ui/                   # TitleScreen, LoadingScreen, WorldMapScreen, RewardsScreen, Hud
│   ├── player/               # BeaverPlayer3D.tscn + rigs/ (BeaverRig, OtterRig, SquirrelRig)
│   ├── powerups/             # SpiritArc3D, FrostBolt3D y pickups de los 3 Power-Ups
│   ├── enemies/              # EnemyPatrol3D, ShellEnemy3D
│   ├── bosses/               # DamGolemBoss3D, NocturneSentinelBoss3D, FrostRexBoss3D
│   ├── level/                # Coin3D, StarMedal3D, QuestionBlock3D, BrickBlock3D, LogPlatform3D, DashBreakable3D, Checkpoint3D, GoalFlag3D, RiftGate3D y props
│   └── levels/               # world_01/, world_02/, world_03/ (9 niveles completos)
└── src/
    ├── Data/                 # Recursos tipados (GameCatalog, WorldDefinition, LevelDefinition, CharacterDefinition, PowerUpDefinition, RewardDefinition, SaveData)
    ├── Core/                 # Autoloads (GameApp, SceneLoader), SaveManager, GameSession y LevelController
    ├── Player/               # PlayerController3D, CameraRig3D, PowerUpHandler, CharacterRig3D, PlayerVisualAnimator3D
    ├── PowerUps/             # PowerUpPickup3D, PowerUpProjectile3D
    ├── World/                # Coin3D, StarMedal3D, QuestionBlock3D, BrickBlock3D, LogPlatform3D, DashBreakable3D, Checkpoint3D, GoalFlag3D, RiftGate3D
    ├── Enemies/              # EnemyPatrol3D, ShellEnemy3D
    ├── Bosses/               # BossBase3D, BossArenaController, DamGolemBoss3D, NocturneSentinelBoss3D, FrostRexBoss3D
    └── UI/                   # BootController, TitleScreenController, LoadingScreenController, WorldMapController, RewardsScreenController, HudController
```

## 2. Capas de Colisión (`project.godot`)

- **Capa 1 (`world`)**: Suelos, bloques (`QuestionBlock3D`, `BrickBlock3D`), plataformas (`LogPlatform3D`), compuerta de arena (`ArenaGate`).
- **Capa 2 (`player`)**: `BeaverPlayer3D` (máscara `1`).
- **Capa 3 (`enemy`)**: Enemigos (`EnemyPatrol3D`, `ShellEnemy3D`) y jefes (`DamGolemBoss3D`, `NocturneSentinelBoss3D`, `FrostRexBoss3D`), máscara `1`.
- **Capa 4 (`triggers`)**: Áreas recolectables (`Coin3D`, `StarMedal3D`, `PowerUpPickup_*`), `Checkpoint3D`, `GoalFlag3D`, `RiftGate3D`, `StompArea`/`DamageArea` y `EntryTrigger` (máscara `2`).

## 3. Grupos y Autoloads

- **Autoloads (`project.godot`)**:
  - `GameApp`: `*res://src/Core/GameApp.cs`
  - `SceneLoader`: `*res://src/Core/SceneLoader.cs`
- **Grupos de escena**:
  - `player`: asignado por `PlayerController3D` en `_EnterTree()`.
  - `level_controller` y `game_manager`: asignados por `LevelController` en `_EnterTree()`.
  - `hud_controller`: asignado por `HudController` en `_EnterTree()`.

## 4. Acciones de Entrada (`InputMap`)

- Movimiento: `move_left` (`A`/Izq), `move_right` (`D`/Der), `move_forward` (`W`/Arr), `move_back` (`S`/Abj).
- Acciones principales: `jump` (`Espacio`), `dash` (`Shift izq.`), `spirit_slash` (`C`, habilidad del Power-Up activo), `activate_resonance` (`R`, usar Power-Up en reserva), `interact` (`E`, portales `RiftGate3D`), `ui_cancel` (`Esc`, Pausa).
