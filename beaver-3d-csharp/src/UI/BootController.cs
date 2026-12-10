#nullable enable

using Beaver3D.Core;
using Godot;

namespace Beaver3D.UI;

/// <summary>Escena de arranque mínima que espera 1 frame para garantizar Autoloads y abre TitleScreen.</summary>
public partial class BootController : Node
{
    public override void _Ready()
    {
        CallDeferred(MethodName.EnterTitle);
    }

    private void EnterTitle()
    {
        if (SceneLoader.Instance != null)
        {
            SceneLoader.Instance.LoadUiScene(SceneLoader.TitleScenePath);
        }
        else if (ResourceLoader.Exists(SceneLoader.TitleScenePath))
        {
            GetTree().ChangeSceneToFile(SceneLoader.TitleScenePath);
        }
    }
}
