#nullable enable

using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de carga asíncrona con banner estilo Super Mario Bros, color temático por mundo
/// y barra suavizada sin saltos bruscos.
/// </summary>
public partial class LoadingScreenController : Control
{
    private const float MinimumShowcaseSeconds = 0.95f;

    [Export] public Label? WorldCodeLabel { get; set; }
    [Export] public Label? LevelTitleLabel { get; set; }
    [Export] public Label? HintLabel { get; set; }
    [Export] public Label? CharacterBadgeLabel { get; set; }
    [Export] public ProgressBar? ProgressBar { get; set; }
    [Export] public Label? PercentLabel { get; set; }

    private readonly Godot.Collections.Array _progressArray = new();
    private string _targetPath = string.Empty;
    private float _elapsed;
    private float _displayedProgress;
    private bool _requestStarted;
    private bool _dispatched;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        WorldCodeLabel ??= UiNodeLookup.FindNode<Label>(this, "WorldCodeLabel");
        LevelTitleLabel ??= UiNodeLookup.FindNode<Label>(this, "LevelTitleLabel");
        HintLabel ??= UiNodeLookup.FindNode<Label>(this, "HintLabel");
        CharacterBadgeLabel ??= UiNodeLookup.FindNode<Label>(this, "CharacterBadgeLabel");
        ProgressBar ??= UiNodeLookup.FindNode<ProgressBar>(this, "ProgressBar");
        PercentLabel ??= UiNodeLookup.FindNode<Label>(this, "PercentLabel");

        SceneLoader? loader = SceneLoader.Instance;
        if (loader == null || string.IsNullOrWhiteSpace(loader.PendingScenePath))
        {
            loader?.RecoverToTitle("LoadingScreen abierta sin ruta pendiente.");
            return;
        }

        _targetPath = loader.PendingScenePath;
        LevelDefinition? level = loader.PendingLevel;
        CharacterDefinition? ch = GameApp.Instance?.Session.GetSelectedCharacter();
        int lives = GameApp.Instance?.Session.Data.Lives ?? SaveData.DefaultInitialLives;

        if (WorldCodeLabel != null)
        {
            WorldCodeLabel.Text = level != null ? level.ShortCode : "CARGANDO";
        }

        if (LevelTitleLabel != null)
        {
            string sub = level != null && !string.IsNullOrEmpty(level.Subtitle) ? $" — {level.Subtitle}" : string.Empty;
            LevelTitleLabel.Text = level != null ? $"{level.Title}{sub}" : "Preparando escenario...";
        }

        if (HintLabel != null)
        {
            HintLabel.Text = level != null && !string.IsNullOrWhiteSpace(level.HintText)
                ? level.HintText
                : "Consejo: usa Shift izq. para hacer Dash, C para ataque especial y R para tu reserva.";
        }

        if (CharacterBadgeLabel != null)
        {
            CharacterBadgeLabel.Text = $"{ch?.DisplayName ?? "Castor"}   •   Vidas: {lives}";
        }

        ApplyWorldAccentColor(level);

        if (!ResourceLoader.Exists(_targetPath))
        {
            loader.RecoverToTitle($"La escena '{_targetPath}' no existe.");
            return;
        }

        Error err = ResourceLoader.LoadThreadedRequest(_targetPath);
        if (err != Error.Ok)
        {
            loader.RecoverToTitle($"Error al iniciar carga asíncrona de '{_targetPath}': {err}");
            return;
        }

        _requestStarted = true;
    }

    public override void _Process(double delta)
    {
        if (!_requestStarted || _dispatched)
        {
            return;
        }

        float dt = (float)delta;
        _elapsed += dt;
        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(_targetPath, _progressArray);

        float rawProgress = _progressArray.Count > 0 ? _progressArray[0].AsSingle() : 0f;
        float targetProgress = status == ResourceLoader.ThreadLoadStatus.Loaded
            ? Mathf.Clamp(_elapsed / MinimumShowcaseSeconds, 0f, 1f)
            : Mathf.Min(rawProgress, 0.92f);

        _displayedProgress = Mathf.MoveToward(_displayedProgress, targetProgress, dt * 1.8f);

        if (ProgressBar != null)
        {
            ProgressBar.Value = _displayedProgress * 100f;
        }

        if (PercentLabel != null)
        {
            PercentLabel.Text = $"{Mathf.RoundToInt(_displayedProgress * 100f)}%";
        }

        if (status == ResourceLoader.ThreadLoadStatus.Failed || status == ResourceLoader.ThreadLoadStatus.InvalidResource)
        {
            _dispatched = true;
            SceneLoader.Instance?.RecoverToTitle($"Falló la carga asíncrona ({status}) para '{_targetPath}'.");
            return;
        }

        if (status == ResourceLoader.ThreadLoadStatus.Loaded && _elapsed >= MinimumShowcaseSeconds && _displayedProgress >= 0.99f)
        {
            _dispatched = true;
            if (ResourceLoader.LoadThreadedGet(_targetPath) is PackedScene packed)
            {
                SceneLoader.Instance?.CompleteThreadedLoad(packed);
            }
            else
            {
                SceneLoader.Instance?.RecoverToTitle($"El recurso cargado '{_targetPath}' no es una PackedScene.");
            }
        }
    }

    private void ApplyWorldAccentColor(LevelDefinition? level)
    {
        if (level == null || GameApp.Instance == null)
        {
            return;
        }

        WorldDefinition? world = GameApp.Instance.Catalog.GetWorld($"world_0{level.WorldIndex}");
        if (world == null)
        {
            return;
        }

        if (WorldCodeLabel != null)
        {
            WorldCodeLabel.AddThemeColorOverride("font_color", world.ThemeColor.Lerp(Colors.White, 0.35f));
        }

        PanelContainer? card = UiNodeLookup.FindNode<PanelContainer>(this, "Card");
        if (card != null && card.GetThemeStylebox("panel") is StyleBoxFlat panelStyle)
        {
            StyleBoxFlat tinted = (StyleBoxFlat)panelStyle.Duplicate();
            tinted.BorderColor = world.ThemeColor.Lerp(Colors.White, 0.25f);
            card.AddThemeStyleboxOverride("panel", tinted);
        }
    }
}
