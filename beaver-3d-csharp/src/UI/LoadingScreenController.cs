#nullable enable

using System;
using Beaver3D.Core;
using Beaver3D.Data;
using Godot;

namespace Beaver3D.UI;

/// <summary>
/// Pantalla de carga asíncrona con banner estilo Super Mario Bros (Mundo-Nivel, pista y progreso real).
/// </summary>
public partial class LoadingScreenController : Control
{
    private const float MinimumShowcaseSeconds = 0.65f;

    [Export] public Label? WorldCodeLabel { get; set; }
    [Export] public Label? LevelTitleLabel { get; set; }
    [Export] public Label? HintLabel { get; set; }
    [Export] public Label? CharacterBadgeLabel { get; set; }
    [Export] public ProgressBar? ProgressBar { get; set; }
    [Export] public Label? PercentLabel { get; set; }

    private readonly Godot.Collections.Array _progressArray = new();
    private string _targetPath = string.Empty;
    private float _elapsed;
    private bool _requestStarted;
    private bool _dispatched;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        WorldCodeLabel ??= FindNode<Label>("WorldCodeLabel");
        LevelTitleLabel ??= FindNode<Label>("LevelTitleLabel");
        HintLabel ??= FindNode<Label>("HintLabel");
        CharacterBadgeLabel ??= FindNode<Label>("CharacterBadgeLabel");
        ProgressBar ??= FindNode<ProgressBar>("ProgressBar");
        PercentLabel ??= FindNode<Label>("PercentLabel");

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
            LevelTitleLabel.Text = level != null ? level.Title : "Preparando escenario...";
        }

        if (HintLabel != null)
        {
            HintLabel.Text = level != null && !string.IsNullOrWhiteSpace(level.HintText)
                ? level.HintText
                : "Consejo: usa Shift izq. para hacer Dash y C para habilidades especiales.";
        }

        if (CharacterBadgeLabel != null)
        {
            CharacterBadgeLabel.Text = $"{ch?.DisplayName ?? "Castor"}  ×  {lives}";
        }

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

        _elapsed += (float)delta;
        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(_targetPath, _progressArray);

        float rawProgress = _progressArray.Count > 0 ? _progressArray[0].AsSingle() : 0f;
        float visualProgress = status == ResourceLoader.ThreadLoadStatus.Loaded
            ? Mathf.Clamp(_elapsed / MinimumShowcaseSeconds, 0f, 1f)
            : Mathf.Min(rawProgress, Mathf.Clamp(_elapsed / MinimumShowcaseSeconds, 0f, 0.95f));

        if (ProgressBar != null)
        {
            ProgressBar.Value = visualProgress * 100f;
        }

        if (PercentLabel != null)
        {
            PercentLabel.Text = $"{Mathf.RoundToInt(visualProgress * 100f)}%";
        }

        if (status == ResourceLoader.ThreadLoadStatus.Failed || status == ResourceLoader.ThreadLoadStatus.InvalidResource)
        {
            _dispatched = true;
            SceneLoader.Instance?.RecoverToTitle($"Falló la carga asíncrona ({status}) para '{_targetPath}'.");
            return;
        }

        if (status == ResourceLoader.ThreadLoadStatus.Loaded && _elapsed >= MinimumShowcaseSeconds)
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
