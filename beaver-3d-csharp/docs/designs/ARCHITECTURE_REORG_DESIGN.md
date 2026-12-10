# Análisis Integral y Diseño de Reorganización — Beaver 3D

* **Autor:** Equipo / Antigravity (Elephant + Goldfish Review)
* **Estado:** Revisado por Goldfish (`egm-zoom-out`, `egm-design`, `egm-codebase-details`, `egm-inventive-catalyst`) — pendiente de confirmación de decisiones de diseño
* **Fecha:** 2026-12-10

---

## 1. Resumen Ejecutivo y Diagnóstico del Proyecto Actual

El proyecto `beaver-3d-csharp` compila sin advertencias ni errores con `dotnet build` (`Godot.NET.Sdk/4.3.0`) y consta actualmente de **46 archivos** previos a este diseño: **17** scripts C#, **17** escenas `.tscn`, **9** shaders `.gdshader`, `project.godot`, `Beaver3D.csproj` y `docs/VERTICAL_SLICE_SETUP.md`.

### 1.1 Problemas estructurales detectados

1. **Identidad temática y mecánica mezclada en la misma escena/UI:**
   Coexisten elementos clásicos estilo Super Mario Bros (`QuestionBlock3D`, `Coin3D`, `GoalFlag3D`, `ShellEnemy3D`, `BrickBlock3D`) con mecánicas oscuras/espirituales (`noir_sky.gdshader`, `NocturneSpire3D.tscn`, `RiftGate3D.tscn`, `SpiritPowerUp3D.tscn`, `SpiritArc3D.tscn`, `GameManager.Resonance`, `SoulsCollected`). Además, `Hud.tscn:77` declara `"ALMAS DE COBRE: 0"` (sobrescrito al instante en runtime por `HudController.cs:43` `"Fichas: {0}"`) y `"ECOS"` / `"RESONANCIA"`, mientras que `ForestPine3D.tscn`, `grass_world.gdshader` y `forest_foliage.gdshader` están sin usar en `MainLevel.tscn`.
2. **Sin capa persistente (Autoloads) ni flujo de juego:**
   `project.godot` carece de `[autoload]` y apunta `run/main_scene` directamente a `res://scenes/main/MainLevel.tscn`. `GameManager` vive como nodo de escena, así que al cambiar de nivel o volver al menú se pierde el estado. No existen pantalla de inicio, pantalla de carga, guardado en disco ni mapa de mundos.
3. **Monolito de 761 líneas en `GameManager.cs`:**
   Mezcla 7 responsabilidades en un solo archivo: ciclo/recarga de escenas, detección de abismo (`FallRespawnY`), captura de input (`ui_cancel` / `ui_accept`), control directo del ratón sobre `"CameraRig3D"`, economía/vidas, estados de poder (`BeaverPowerState`) y resonancia (`AddCoin` acoplado a `+5` de resonancia).
4. **Contratos rígidos que bloquean nuevos personajes, mundos, jefes y recompensas:**
   - `BeaverPowerState` es un `enum` cerrado en `GameManager.cs` (`Normal`, `ResonantHide`, `SpiritEdge`).
   - `BeaverController3D.cs` acopla `SpiritArcScene`, `SpiritArcResonanceCost` y `CanBreakBlocks` dentro del controlador de movimiento.
   - `GoalFlag3D.tscn` posee `NextScenePath` dentro del prefab y `FallRespawnY` vive en `GameManager` en vez de en los datos del nivel.
   - `docs/VERTICAL_SLICE_SETUP.md` (aunque inventaría los 17 scripts y 17 `.tscn` en su Sección 0) diverge en sus fases de montaje frente a `MainLevel.tscn` (omite 6 subsecciones de escena, coloca `QuestionBlock3D` en `y = 3` en vez de `y = 2.2`, y sus textos/colores reflejan una versión previa a los overrides nocturnos).

### 1.2 Defectos técnicos reales detectados en el código y shaders actuales

| Severidad | Ubicación exacta | Defecto observado | Corrección requerida |
|---|---|---|---|
| **Alta** | [GameManager.cs:L184-L187](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/core/GameManager.cs#L184-L187) y [L401-L430](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/core/GameManager.cs#L401-L430) | **Bucle mortal en abismo:** al caer debajo de `FallRespawnY` (`-12.0f`), `_PhysicsProcess` llama a `DamagePlayerAndRespawn()`. Si el jugador tiene `SpiritEdge` o `ResonantHide`, retorna tras solo degradar poder y poner `_respawnGraceTimer = 0.15s` **sin reposicionar al jugador**, drenando todos los power-ups y quitando 1 vida igual 0.3 s después. | Separar `HandlePitFall()` (siempre reposiciona al checkpoint y descuenta vida o vida+poder según regla) de `DamagePlayer()` por golpe de enemigo. |
| **Alta** | [BrickBlock3D.cs:L31-L47](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/BrickBlock3D.cs#L31-L47) | **Rebote inverso en techo:** en estado `Normal`, `TryHitFromBelow` llama `controller.ApplyBounce(BounceVelocity)` con `BounceVelocity = 7.5f` (**positivo hacia arriba**), impulsando al castor contra el bloque techo una y otra vez. | En golpe inferior sin poder romper el bloque, animar el bloque (`AnimateBump`) y frenar/invertir levemente hacia abajo, nunca `ApplyBounce(+7.5)`. |
| **Alta** | [RiftGate3D.cs:L32-L45](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/RiftGate3D.cs#L32-L45), [L81-L146](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/RiftGate3D.cs#L81-L146) | **Fuga de pantalla negra y pérdida de jugador:** añade un `CanvasLayer` en `GetTree().Root` pero crea el `Tween` sobre `this` (`RiftGate3D`); si la escena cambia en los `0.58 s` del ciclo (`0.25 + 0.08 + 0.25`), el overlay oscuro queda huérfano en `/root`. Además, no bloquea el control durante el fade (si el jugador sale del portal, `MovePlayerToDestination()` falla tras oscurecer la pantalla) ni ignora `IsLevelComplete`. | Mover todos los fades al `SceneLoader` Autoload y bloquear entrada del jugador durante el teletransporte. |
| **Alta** | [ShellEnemy3D.cs:L79-L82](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/ShellEnemy3D.cs#L79-L82), [L135-L204](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/ShellEnemy3D.cs#L135-L204) | **Bloqueo de patrulla y combate roto:** tras patear un caparazón fuera de `PatrolDistance`, `_patrolStart` no se actualiza y al volver a `Patrolling` oscila atrapado en el sitio. Carece de `IsLevelComplete`, `PlayerHitCooldown`, prioridad de pisotón en `DamageArea`, muerte/puntuación (`QueueFree` ausente) y el pateo usa `player.FacingDirection` en lugar del vector `shell - player`. | Rebasar `_patrolStart` al salir de `Stunned`, añadir cooldown/guardia de fin de nivel, dirección relativa de pateo y derrota real con puntaje. |
| **Media** | [SpiritPowerUp3D.cs:L51-L69](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/SpiritPowerUp3D.cs#L51-L69) y [GameManager.cs:L277](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/core/GameManager.cs#L277) | Ejecuta `QueueFree()` aunque `CollectPowerUp` ignore la recogida (`IsPaused`/`IsLevelComplete`), y coger `ResonantHide` teniendo `SpiritEdge` degrada al jugador. | Hacer que `CollectPowerUp` retorne `bool` y no degradar un poder superior (o pasarlo a ranura de reserva). |
| **Media** | [SpiritArc3D.cs:L60-L73](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/SpiritArc3D.cs#L60-L73) y [EnemyPatrol3D.cs:L103-L112](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/level/EnemyPatrol3D.cs#L103-L112) | En estado `Normal`, `SpiritArc3D` atraviesa `BrickBlock3D` (`StrikeFromSpiritArc()` retorna `false` antes del caso `CollisionObject3D` capa 1). `DefeatBySpiritAttack` no comprueba `IsLevelComplete()`. | Devolver `hit = true` ante bloque sólido aunque no rompa y validar `IsLevelComplete()`. |
| **Media** | [QuestionBlock3D.tscn:L58-L79](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scenes/level/QuestionBlock3D.tscn#L58-L79), [BrickBlock3D.tscn:L33-L43](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scenes/level/BrickBlock3D.tscn#L33-L43) | `RewardSpawnPoint` está en `y = 0.55` (incrustando la esfera `r = 0.48` del power-up en el bloque), y los dientes/remaches decorativos están en `-Z` dando la espalda al avance del jugador hacia `-Z`. | Subir `RewardSpawnPoint` a `(0, 1.05, 0)` y orientar detalles hacia `+Z` (cara frontal hacia cámara inicial). |
| **Media** | [GameManager.cs:L134](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/core/GameManager.cs#L134) y [BeaverVisualAnimator3D.cs:L69](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/scripts/player/BeaverVisualAnimator3D.cs#L69) | `ui_accept` incluye `Space` (`jump`), provocando reinicio accidental de Game Over al pulsar salto al morir. `BeaverVisualAnimator3D` depende del orden en el árbol para resolver el grupo `"game_manager"`. | Usar botones de UI explícitos o acción dedicada en Game Over, y vincular el gestor desde `LevelController`/Autoload. |
| **Baja** | [river_surface.gdshader:L20](file:///c:/Users/diego/OneDrive/Escritorio/game/beaver-3d-csharp/assets/materials/river_surface.gdshader#L20) y `bark_grain`/`forest_foliage` | `river_surface.gdshader` tiene el brillo naranja fijo en código (`vec3(1.0, 0.29, 0.11)`) sin `uniform`, y los otros dos shaders tienen defaults morados/rojos sin override en `LogPlatform3D.tscn` ni `ForestPine3D.tscn`. | Exponer `uniform vec4 shimmer_color` en `river_surface.gdshader` y crear materiales `.tres` por bioma. |

---

## 2. Objetivos y Alcance (Simplificados tras Revisión Goldfish)

1. **Interfaz y flujo completo estilo Super Mario Bros:** Pantalla de Inicio (3 ranuras de partida), Pantalla de Carga, Mapa de Mundos/Niveles, HUD limpio estilo Mario Bros, Pausa interactiva, Pantalla de Resumen/Victoria y Game Over con botones navegables.
2. **Núcleo persistente mínimo (2 Autoloads, no 5):** Consolidar la lógica global en **`GameApp`** (contiene servicios C# puros `SaveManager`, `GameSession`, `GameCatalog`, `ProgressionService`) y **`SceneLoader`** (transiciones, `ProcessMode = Always`, desbloqueo de pausa y propiedad única del cursor).
3. **Mundos, Niveles, Power-Ups por Mundo, Boss Fights, Personajes y Recompensas guiados por `Resource` (`.tres`):** Sin crear jerarquías especulativas ni interfaces vacías antes de necesitarlas; se construyen contratos concretos y acotados.
4. **Migración gradual (*Strangler Migration*):** Corregir primero los bugs en sitio y levantar el flujo nuevo (`Boot -> Title -> WorldMap -> Levels`) en paralelo antes de mover o retirar `MainLevel.tscn` y carpetas heredadas, validando cada fase con `dotnet build` **y** carga headless de escenas en Godot.

**No-Objetivos:** multijugador, guardado en nube, editor de niveles in-game, inventario complejo de múltiples ranuras de reserva.

---

## 3. Arquitectura y Estructura Reorganizada Propuesta

### 3.1 Convenciones de carpeta y namespaces (`Beaver3D.*`)

A diferencia de una división rígida por biomas (que rompería shaders compartidos como `bark_grain.gdshader` o plataformas usadas en varios mundos como `LogPlatform3D`), los recursos compartidos viven en `common/` y solo el contenido exclusivo de un mundo vive en `world_XX/`:

```text
beaver-3d-csharp/
├── project.godot                     # [Modify] 2 Autoloads (GameApp, SceneLoader), Boot.tscn como Main Scene, InputMap (pause, ability)
├── Beaver3D.csproj                   # [Modify] Mantener compilación limpia con namespaces Beaver3D.*
├── assets/
│   ├── audio/                        # [Keep] Audio del juego
│   ├── models/                       # [Keep] Modelos .glb (cuando se importen)
│   ├── textures/                     # [Keep] Texturas
│   └── shaders/                      # [Move/Rename desde assets/materials/]
│       ├── common/                   # [Move] bark_grain.gdshader, worn_metal.gdshader, river_surface.gdshader, spirit_energy.gdshader
│       ├── world_01_forest/          # [Move] grass_world.gdshader, forest_foliage.gdshader
│       └── world_02_nocturne/        # [Move] noir_sky.gdshader, urban_stone.gdshader, lunar_glow.gdshader
├── resources/                        # [Create] Datos .tres (Resource)
│   ├── WorldCatalog.tres             # [Create] Índice único de mundos, personajes y recompensas
│   ├── characters/                   # [Create] BeaverHero.tres, ...
│   ├── powerups/                     # [Create] Power-ups por mundo (.tres)
│   ├── worlds/                       # [Create] World01_Forest.tres, World02_Nocturne.tres
│   ├── levels/                       # [Create] W1_01.tres, W1_Boss.tres, W2_01.tres, W2_Boss.tres...
│   └── rewards/                      # [Create] Medallas/desbloqueables (.tres)
├── scenes/
│   ├── boot/
│   │   └── Boot.tscn                 # [Create] Entrada mínima hacia TitleScreen
│   ├── ui/
│   │   ├── TitleScreen.tscn          # [Create] Inicio + 3 ranuras + diorama 3D sin captura de ratón
│   │   ├── LoadingScreen.tscn        # [Create] Pantalla de carga con barra y banner de Mundo-Nivel
│   │   ├── WorldMapScreen.tscn       # [Create] Selector de mundos, niveles, personaje y recompensas
│   │   ├── RewardsScreen.tscn        # [Create] Panel/galería de recompensas desbloqueadas
│   │   └── Hud.tscn                  # [Modify] Rediseño estilo Super Mario Bros + barra de Boss + Pausa interactiva
│   ├── player/
│   │   ├── BeaverPlayer3D.tscn       # [Modify] Cuerpo común + PowerUpHandler + CharacterRig3D explícito
│   │   └── rigs/                     # [Create] Visuales ligeros por personaje (.tscn)
│   ├── level/                        # [Keep/Organize] Prefabs reutilizables (Coin, StarMedal, Blocks, Checkpoint, GoalFlag, Logs, RiftGate, PowerUpPickup)
│   ├── enemies/                      # [Move desde scenes/level/] EnemyPatrol3D.tscn, ShellEnemy3D.tscn
│   ├── bosses/                       # [Create] Bosses y arenas por mundo
│   └── levels/                       # [Create] Escenas jugables por mundo
│       ├── world_01/                 # [Create] W1_01_TimberTrail.tscn, W1_02_RiverLogs.tscn, W1_Boss.tscn
│       └── world_02/                 # [Move/Upgrade desde scenes/main/MainLevel.tscn] W2_01_NocturnePlaza.tscn, W2_Boss.tscn
├── src/                              # [Move/Reorganize gradual desde scripts/]
│   ├── Core/
│   │   ├── GameApp.cs                # [Create] Autoload #1: inicializa catálogo, SaveManager, GameSession y Progression
│   │   ├── SceneLoader.cs            # [Create] Autoload #2: fade global, carga asíncrona/segura, pausa y cursor
│   │   ├── GameSession.cs            # [Create] Estado comprometido de la ranura activa (reemplaza parte global de GameManager)
│   │   ├── SaveManager.cs            # [Create] Clase C# pura (JSON atómico en user://saves/)
│   │   └── LevelController.cs        # [Create] Reglas locales del nivel (run temporal, FallY, checkpoint, fin de nivel)
│   ├── Data/                         # [Create] [GlobalClass] Resource: WorldDefinition, LevelDefinition, CharacterDefinition, PowerUpDefinition, RewardDefinition, SaveData
│   ├── Player/                       # [Move/Refactor desde scripts/player/] PlayerController3D, PlayerVisualAnimator3D, CharacterRig3D, PowerUpHandler, CameraRig3D
│   ├── World/                        # [Move/Fix desde scripts/level/] Coin3D, StarMedal3D, QuestionBlock3D, BrickBlock3D, LogPlatform3D, DashBreakable3D, Checkpoint3D, GoalFlag3D, RiftGate3D
│   ├── Enemies/                      # [Move/Fix desde scripts/level/] EnemyPatrol3D, ShellEnemy3D
│   ├── Bosses/                       # [Create] BossBase3D, BossArenaController + implementaciones concretas
│   ├── PowerUps/                     # [Move/Refactor] PowerUpPickup3D (antes SpiritPowerUp3D), SpiritArc3D + habilidades por mundo
│   └── UI/                           # [Create/Modify] TitleScreenController, LoadingScreenController, WorldMapController, RewardsScreenController, HudController
└── docs/
    ├── VERTICAL_SLICE_SETUP.md       # [Modify] Actualizar al nuevo flujo y corregir desfases
    └── designs/
        └── ARCHITECTURE_REORG_DESIGN.md
```

### 3.2 Inventario completo de migración (los 46 archivos actuales)

| Categoría actual | Archivos exactos (46 total) | Destino / Acción en la migración |
|---|---|---|
| **Config y Docs (3)** | `project.godot`, `Beaver3D.csproj`, `docs/VERTICAL_SLICE_SETUP.md` | `[Modify]` en sitio; actualizar Autoloads, MainScene (`Boot.tscn`), InputMap y guía. |
| **Core (1)** | `scripts/core/GameManager.cs` | `[Split/Replace]` en `GameApp` + `GameSession` + `LevelController` + `PowerUpHandler` (en Fase 1 mantener adaptador temporal si hace falta mientras se migran prefabs). |
| **Player (3 .cs)** | `BeaverController3D.cs`, `BeaverVisualAnimator3D.cs`, `CameraRig3D.cs` | `[Move/Modify]` a `src/Player/`; añadir enlace explícito de rig/animador (`BindRig`), modificadores de personaje y control de cursor delegado a `SceneLoader`. |
| **UI (1 .cs, 1 .tscn)** | `scripts/ui/HudController.cs`, `scenes/ui/Hud.tscn` | `[Move/Modify]` a `src/UI/HudController.cs` + `scenes/ui/Hud.tscn` estilo Super Mario Bros (con barra de Boss y gauge opcional por poder). |
| **Enemigos (2 .cs, 2 .tscn)** | `EnemyPatrol3D.{cs,tscn}`, `ShellEnemy3D.{cs,tscn}` | `[Move/Fix]` a `src/Enemies/` y `scenes/enemies/`; corregir bucle de patrulla de `ShellEnemy3D`, cooldown, puntaje e `IsLevelComplete`. |
| **Power-ups (2 .cs, 2 .tscn)** | `SpiritPowerUp3D.{cs,tscn}`, `SpiritArc3D.{cs,tscn}` | `[Move/Refactor]` a `src/PowerUps/PowerUpPickup3D.cs` y `scenes/level/PowerUpPickup3D.tscn` (propiedad `PowerUpDefinition` reemplaza `PowerType = 2` en `.tscn`). |
| **Objetos de nivel (8 .cs, 8 .tscn)** | `Coin3D`, `QuestionBlock3D`, `BrickBlock3D`, `LogPlatform3D`, `DashBreakable3D`, `Checkpoint3D`, `GoalFlag3D`, `RiftGate3D` | `[Move/Fix]` a `src/World/` y `scenes/level/`; corregir `BrickBlock3D`, `RiftGate3D` (usa `SceneLoader`), `QuestionBlock3D.tscn` (`RewardSpawnPoint` + dientes), `GoalFlag3D` (emite señal a `LevelController` sin `NextScenePath`). |
| **Decorados (2 .tscn)** | `ForestPine3D.tscn`, `NocturneSpire3D.tscn` | `[Keep/Update refs]` en `scenes/level/` (actualizar rutas a `assets/shaders/...`). |
| **Escenas raíz (2 .tscn)** | `BeaverPlayer3D.tscn`, `MainLevel.tscn` | `BeaverPlayer3D.tscn` `[Modify]` in place; `MainLevel.tscn` `[Move/Upgrade]` en Fase 4 a `scenes/levels/world_02/W2_01_NocturnePlaza.tscn` una vez validados Mundo 1 y mapa. |
| **Shaders (9 .gdshader)** | `bark_grain`, `worn_metal`, `river_surface`, `spirit_energy`, `grass_world`, `forest_foliage`, `noir_sky`, `urban_stone`, `lunar_glow` | `[Move/Fix]` a `assets/shaders/{common,world_01_forest,world_02_nocturne}/`; exponer `shimmer_color` en `river_surface.gdshader`. |

> **Regla crítica de migración en Godot 4 (.NET):** Al mover/renombrar `.cs`, `.gdshader` o `.tscn`, actualizar todas las rutas `res://` y propiedades `[Export]` serializadas (p. ej. `PowerType = 2` -> `PowerUp = ExtResource(...)`, `GameManager` -> `LevelController`), limpiar caché `.godot/mono/` si cambia `[GlobalClass]`, y ejecutar tanto `dotnet build` como una prueba headless de Godot (`godot --headless --quit`) instanciando cada `.tscn` para verificar cero recursos rotos.

---

## 4. Diseño Detallado de Sistemas y Flujos Críticos (CUJs)

### 4.1 Ciclo de Pantallas, Pausa y Propiedad del Cursor (`SceneLoader`)

```mermaid
flowchart LR
    Boot["Boot.tscn"] --> Title["TitleScreen.tscn<br/>(Inicio + 3 Slots)"]
    Title -->|"Cargar / Nueva"| Load["LoadingScreen.tscn<br/>(SceneLoader)"]
    Load --> Map["WorldMapScreen.tscn<br/>(Mundos, Niveles, Personaje, Recompensas)"]
    Map -->|"Entrar a Nivel / Boss"| Load
    Load --> Level["Level / BossArena<br/>(LevelController + Hud.tscn)"]
    Level -->|"Meta / Boss derrotado"| Save["GameSession.CommitLevelClear() -> SaveManager"]
    Save --> Load
    Level -->|"Pausa → Mapa / Título"| Load
```

**Máquina de estados de `SceneLoader` (evita bloqueos por pausa y trampas de ratón):**
- `ProcessMode = ProcessModeEnum.Always`, único dueño de un `CanvasLayer` (`Layer = 100`) con `ColorRect` bloqueador (`MouseFilter = Stop` durante transición).
- Estados: `Idle -> FadingOut -> Loading -> Instantiating -> FadingIn -> Idle`.
- **Invariante de Pausa:** Al iniciar cualquier cambio de escena desde Pausa o Game Over, `SceneLoader` fuerza `GetTree().Paused = false` después del fade-out y antes de instanciar la escena destino.
- **Carga con fallback:** Si `ResourceLoader.LoadThreadedRequest(path)` devuelve error o `InvalidResource`, aborta la carga, muestra aviso en `LoadingScreen` / vuelve de forma segura a `TitleScreen` y limpia el overlay (nunca queda negro bloqueado). Para pantallas ligeras (`TitleScreen`, `WorldMap`), puede cargar directo con fade corto y mostrar `LoadingScreen` explícito al entrar a niveles 3D (compilación de shaders / geometría).
- **Propiedad única del cursor:** `SceneLoader` expone `SetCursorMode(CursorMode.UiVisible | CursorMode.GameplayCaptured)`. `CameraRig3D` deja de capturar el ratón unilateralmente en `_Ready()`/`_ExitTree()` y respeta un `bool InputActive` controlado por `LevelController` (así un diorama 3D en `TitleScreen`, la Pausa o la pantalla de Victoria jamás capturan el cursor por accidente).
- **Teletransporte intra-nivel (`RiftGate3D`):** Llama a `SceneLoader.PlayTransitionFade(midpointAction)` bloqueando el control del jugador mientras dure el fade.

### 4.2 Guardado Persistente (`SaveManager` + `GameSession` vs `LevelController`)

**Separación estricta entre estado comprometido (`GameSession`) y estado volátil del intento (`LevelController`):**
- **`LevelController` (vive solo dentro del nivel/arena actual):** gestiona checkpoint activo, `FallRespawnY` (leído de `LevelDefinition`), monedas recogidas en este intento, `StarMedal3D` recogidas temporalmente en este intento y timer del nivel. **Soporte F6 directo:** si se abre un `.tscn` de nivel directamente desde el editor sin pasar por `Boot.tscn`, `LevelController` usa un `[Export] LevelDefinition? FallbackLevel` para que el nivel siga siendo 100% testeable en solitario.
- **`GameSession` (en `GameApp`):** solo consolida `Coins`, `Score`, `CompletedLevelIds`, `LevelCollectedMedals` y `UnlockedRewardIds` cuando `LevelController` confirma `GoalFlag3D` o `BossDefeated` (evitando trampas al salir de pausa o perder una vida).
- **Reglas de Vidas y Game Over:**
  - `Lives` se restaura al mínimo `InitialLives` (`3`) al cargar una ranura o tras un **Game Over**; en Game Over el jugador pierde el intento del nivel actual (sin borrar mundos, medallas ni monedas/recompensas ya guardadas) y vuelve al `WorldMapScreen` o reintenta con `3` vidas.
- **Contrato técnico de `SaveManager` en Windows (`user://saves/slot_{1..3}.json`):**
  - Resuelve rutas reales con `ProjectSettings.GlobalizePath("user://saves")` y `Directory.CreateDirectory(...)`.
  - Escritura segura: escribe `slot_N.json.tmp` con `FileStream(..., FileOptions.WriteThrough)` + `Flush(true)`, y sustituye atómicamente con `File.Replace(tmp, target, bak)` + reintento breve ante bloqueos transitorios de antivirus/OneDrive en Windows.
  - Al leer: valida `SchemaVersion` (rechaza versiones futuras superiores sin sobrescribir, migra versiones anteriores paso a paso), valida IDs contra `GameCatalog` (p. ej. fallback de personaje si falta un `.tres`) y si el archivo falla, intenta recuperar `.bak` moviendo el dañado a `.corrupt`.
  - Al borrar una ranura desde `TitleScreen`: elimina `.json`, `.bak` y `.tmp` para impedir que una ranura borrada "resucite".
  - Persiste tanto `ActivePowerUpId` como `ReservePowerUpId` (si aplica) para que recargar partida mantenga el estado prometido.

### 4.3 Interfaz estilo Super Mario Bros (`Hud.tscn` + Menús)

- **HUD superior clásico (desacoplado y con `MouseFilter = Ignore`):**
  - **Izquierda:** Icono/nombre de Personaje + `× Vidas`, Monedas (`× 00`), y 3 iconos de **Estrella/Medalla** del nivel (hueca / dorada en vivo).
  - **Centro:** Caja de **Power-Up** (muestra icono del poder activo y, si hay reserva, icono secundario).
  - **Derecha:** Etiqueta `MUNDO X-Y`, `PUNTAJE` (`000000`) y `TIEMPO` (si `TimeLimitSeconds > 0`).
  - **Contextual (oculto por defecto):**
    1. Barra inferior de **Vida del Jefe** (solo cuando `BossArenaController` está activo).
    2. Medidor opcional de energía del poder (p. ej. energía de *Filo Espiritual* en Mundo 2), inyectado solo si el poder equipado implementa medidor de recurso — manteniendo limpio el HUD en Mundo 1 y niveles estándar.
- **Menús interactivos (`TitleScreen`, `WorldMapScreen`, `Hud/PausePanel`, `Hud/GameOverPanel`, `RewardsScreen`):** todos navegan tanto con ratón como con teclado/mando (`FocusNeighbor`), con botones explícitos (`Continuar`, `Reiniciar Nivel`, `Mapa de Mundos`, `Guardar`, `Salir al Título`).

### 4.4 Personajes Jugables (`CharacterDefinition` + `CharacterRig3D`)

Para evitar fallos de orden `_Ready()` en Godot y desajustes de cámara/colisión:
- `CharacterDefinition` (`Resource`): `CharacterId`, `DisplayName`, `Portrait`, `VisualRigScene`, `ColliderRadius`, `ColliderHeight`, `CameraTargetOffset`, `ProjectileOriginOffset`, `MoveSpeed`, `JumpVelocity`, `DashSpeed`, `FallGravityMultiplier`, `InnateTraitId` (opcional), `UnlockRewardId`.
- Cada `VisualRigScene` expone un componente ligero `CharacterRig3D` con referencias explícitas a `AnimationPlayer`, `MuzzleSocket` y `AuraSocket` (con fallback a la cápsula actual si falta el `.glb`).
- En `PlayerController3D._Ready()`, el controlador instancia el rig desde `GameSession.SelectedCharacter`, ajusta el `CapsuleShape3D` y `CameraRig3D.TargetOffset`, e invoca explícitamente `PlayerVisualAnimator3D.BindRig(rig)` (eliminando búsquedas recursivas ciegas en `_Ready()`).
- En `TitleScreen` y `WorldMapScreen`, los previews usan únicamente `VisualRigScene` sin cuerpo físico ni cámara de juego.

### 4.5 Power-Ups por Mundo (`PowerUpDefinition` + `PowerUpHandler`)

- **Modelo acotado y componible:** En lugar de crear una jerarquía pesada por cada poder antes de tener 3+ mecánicas, `PowerUpDefinition` (`Resource`) parametriza modificadores cinemáticos (`SpeedScale`, `JumpScale`, `FallGravityScale`, `CanBreakBrickBlocks`, `CanBreakOnDash`, `HasRangedAttack`, `EnergyMax`) más un `AbilityScene` opcional (p. ej. `SpiritArc3D.tscn`).
- **Regla de daño estilo Mario Bros (2 pasos claros):**
  - Con Power-Up activo -> al recibir golpe de enemigo pasa a estado base (`Normal`) con **`InvulnerabilitySeconds = 1.4s`**, parpadeo visual en `Visual` e impulso de retroceso (*knockback*), sin perder vida. (Si había poder en reserva, puede equiparse o activarse manualmente con acción `activate_powerup`).
  - Sin Power-Up -> pierde 1 vida.
  - **Caída al abismo (`FallRespawnY`):** siempre cuenta como pérdida directa de vida + respawn en checkpoint (nunca solo quitar poder en el vacío).
- **Diferenciación por Mundo (reutilizando activos actuales):**
  - *Mundo 1 (Bosque):* **Corteza Férrea / Cola Planeadora** — permite romper `BrickBlock3D` y reduce caída al mantener salto o da impulso extra en troncos.
  - *Mundo 2 (Nocturno):* **Filo Espiritual** — dispara `SpiritArc3D` con `spirit_slash` (`C`) usando su propio recurso recargable (desacoplado de `AddCoin`).

### 4.6 Mundos, Niveles y Boss Fights (`BossBase3D` + `BossArenaController`)

- **`WorldCatalog.tres` -> `WorldDefinition` -> `LevelDefinition`:** Define el grafo lineal/ramificado de niveles de cada mundo y su nivel final de Jefe (`IsBossStage = true`).
- **Contrato anti-softlock de `BossArenaController`:**
  - Al entrar el jugador, cierra las barreras de arena, activa el override de cámara de arena en `CameraRig3D` (enfoque amplio fijo o semi-orbital sin chocar con muros) y muestra la barra de vida del jefe en `HudController`.
  - **Reinicio limpio al morir (`Lives > 0`):** En niveles de jefe, al perder una vida `LevelController` llama `BossArenaController.ResetEncounter()` (devuelve HP a `MaxHp`, fase 1, cancela `Tween`s/timers activos, elimina súbditos y proyectiles de arena, abre la puerta de entrada y respawnea los `QuestionBlock3D`/`ShellEnemy3D` de apoyo en la arena).
  - **Victoria sin empates fatales:** Al llegar HP a `0`, desactiva al instante hitboxes de ataque/proyectiles del jefe para impedir muerte simultánea en el mismo frame, reproduce derrota, suelta la **Llave/Trofeo de Mundo** (o activa salida), guarda en `SaveManager` y desbloquea el siguiente mundo y recompensa asociada.

---

## 5. Alternativas Arquitectónicas Evaluadas

| Decisión | Opción elegida | Alternativa descartada | Motivo técnico de elección |
|---|---|---|---|
| **Cantidad de Autoloads** | **2 Autoloads** (`GameApp` dueño de servicios C# puros + `SceneLoader`) | 5 Autoloads independientes (`GameCatalog`, `SaveManager`, `SceneLoader`, `GameSession`, `ProgressionService`) | Evita sopa de singletons en `/root/`, elimina carreras entre `_Ready()` de Autoloads y simplifica pruebas unitarias de `SaveManager` / `Progression` en C# puro. |
| **Orden de migración de archivos** | **Strangler gradual:** construir nuevo flujo y corregir bugs primero; mover `MainLevel.tscn` y shaders compartidos al validar Fase 4 | Big-Bang en Fase 1 moviendo los 46 archivos y cambiando todos los nombres de clase | Evita romper las 17 escenas `.tscn` antes de tener `TitleScreen`, `WorldMap` y pruebas headless funcionando. |
| **Persistencia en disco** | **`System.Text.Json` + DTO `SaveData` con `SchemaVersion` y `File.Replace`** | `ResourceSaver` con `.tres` en `user://` o `ConfigFile` | `ResourceSaver` ejecuta scripts/recursos embebidos (riesgo ante corrupción/manipulación) y acopla nombres de clase C#; JSON + DTO permite migración explícita `v1 -> v2`. |
| **Personajes múltiples** | **1 escena física `BeaverPlayer3D.tscn` + `CharacterDefinition` + `VisualRigScene` + `BindRig()`** | Escena física duplicada por personaje (`OtterPlayer.tscn`, `BeaverPlayer.tscn`) | Evita mantener duplicados de movimiento, cámara, `SpringArm3D` y capas de colisión; `CharacterDefinition` parametriza altura/radio de cápsula y stats sin duplicar lógica. |
| **Temática Noir/Resonancia vs Mario** | **HUD y sesión base 100% Mario Bros; temática Nocturna preservada como Mundo 2 y medidor contextual por poder** | Mantener "Almas de Cobre / Resonancia" en todos los mundos o borrar todo el trabajo Nocturno/Espiritual | Respeta el estilo Super Mario Bros pedido sin desperdiciar los 9 shaders y 6 mecánicas ya construidas. |

---

## 6. Riesgos Técnicos, Límites y Plan por Fases

### 6.1 Riesgos y mitigaciones

| Riesgo | Impacto | Mitigación |
|---|---|---|
| Ruptura silenciosa de `ext_resource` / `[Export]` en `.tscn` al mover archivos | Escenas abren vacías o pierden referencias aunque `dotnet build` pase | Regla de migración gradual + script/chequeo headless de Godot (`godot --headless --quit` o validación de todas las rutas `res://` en `.tscn`) en cada fase. |
| Corrupción o bloqueo de archivos en Windows (OneDrive / Defender) al guardar | Pérdida de progreso o `IOException` | Escritura `WriteThrough` a `.tmp` + `File.Replace` con reintento + respaldo `.bak` + limpieza completa al borrar ranura. |
| Bloqueo de `SceneTree.Paused` o cursor atrapado en menús | Menús inutilizables o pantalla congelada al salir de pausa | `SceneLoader` (`ProcessMode = Always`) limpia `Paused = false` antes de instanciar destino y centraliza `CursorMode`. |
| Soft-lock en Boss Fight tras morir con vidas restantes | Boss a mitad de vida, puerta cerrada o sin bloques de power-up | `BossArenaController.ResetEncounter()` restaura estado completo de arena, jefe y objetos de apoyo. |
| Desfase entre `CollisionShape3D` y visuales al cambiar personaje | Clips de suelo, pisotones injustos o bloqueo en bloques | `CharacterDefinition` define radio/altura de cápsula + `CameraTargetOffset` aplicados al instanciar el rig. |

### 6.2 Plan de implementación por fases (con verificación en cada fase)

1. **Fase 1 — Corrección de bugs base y núcleo (`GameApp` + `SceneLoader` + `SaveManager` + `LevelController`):**
   Corregir los defectos críticos de la Sección 1.2 (`FallRespawnY` en `GameManager`, `BrickBlock3D`, `RiftGate3D`, `ShellEnemy3D`, `QuestionBlock3D.tscn`, `SpiritArc3D`, `SpiritPowerUp3D`), dividir el monolito en `GameApp`/`GameSession` + `LevelController` + `SceneLoader` + `SaveManager` (con tests unitarios C# para `SaveManager`).
2. **Fase 2 — Flujo de entrada (`Boot` -> `TitleScreen` con 3 slots -> `LoadingScreen` -> `WorldMapScreen`):**
   Implementar pantalla de inicio, selección/borrado de ranuras, pantalla de carga real y mapa navegable inicial con acceso al nivel actual.
3. **Fase 3 — HUD estilo Super Mario Bros, `StarMedal3D`, Personajes y Power-Ups por Mundo:**
   Rediseñar `Hud.tscn`, añadir `CharacterDefinition` + `CharacterRig3D`, `PowerUpDefinition` + `PowerUpHandler` (2 pasos + invulnerabilidad + knockback).
4. **Fase 4 — Mundos, Niveles y Reubicación limpia de escenas/shaders:**
   Construir niveles del **Mundo 1 (Bosque)** reutilizando `grass_world`, `forest_foliage`, `ForestPine3D` y `LogPlatform3D`, y migrar `MainLevel.tscn` como nivel de **Mundo 2 (Nocturno)** actualizando y validando todas las rutas `.tscn`.
5. **Fase 5 — Boss Fights y Sistema de Recompensas:**
   Implementar `BossBase3D`, `BossArenaController`, jefes de Mundo 1 y Mundo 2, y `RewardsScreen` conectada a medallas/jefes/desbloqueos.
6. **Fase 6 — Verificación integral y actualización de `docs/VERTICAL_SLICE_SETUP.md`:**
   Prueba E2E completa de principio a fin y verificación de compilación + integridad de escenas.

---

## 7. Decisiones Abiertas para Confirmar Contigo

Antes de iniciar la Fase 1 y reestructurar código/escenas, confirma estas 4 decisiones:

1. **Tema Nocturno/Espiritual vs Super Mario Bros:** ¿Mantenemos la estética Nocturna/Espiritual (`noir_sky`, `NocturneSpire3D`, `SpiritArc3D`) como **Mundo 2** mientras el HUD global y Mundo 1 siguen estética 100% Super Mario Bros, o prefieres reemplazar por completo la temática espiritual en todo el juego?
2. **Alcance jugable inicial (Mundos y Bosses):** ¿Montamos **2 Mundos completos** aprovechando tus shaders actuales (Mundo 1 Bosque + Mundo 2 Nocturno, con 2 niveles + 1 Boss Fight cada uno) o prefieres **3 Mundos** (agregando p. ej. Mundo 3 Hielo/Volcán)?
3. **Personajes jugables:** ¿Quieres **2–3 personajes distintos** con estadísticas y habilidad propia (p. ej. Castor equilibrado + Nutria/Ardilla desbloqueables) o **variantes/aspectos del Castor**?
4. **Sistema de Recompensas:** ¿Lo enfocamos en **3 Medallas/Estrellas por nivel + desbloqueos por hitos/jefes**, o añadimos también una **tienda** donde gastar monedas para desbloquear personajes/extras?
