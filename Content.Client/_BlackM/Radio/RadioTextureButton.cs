using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Radio;

public sealed class RadioTextureButton : TextureButton
{
    private string? _iconPath;
    private Texture? _normal;
    private Texture? _hover;
    private Texture? _pressed;

    public void SetIcon(IResourceCache resources, string path)
    {
        if (_iconPath == path)
            return;

        _normal = resources.GetResource<TextureResource>(path + ".png").Texture;
        _hover = resources.GetResource<TextureResource>(path + "_hover.png").Texture;
        _pressed = resources.GetResource<TextureResource>(path + "_pressed.png").Texture;
        _iconPath = path;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        TextureNormal = DrawMode switch
        {
            DrawModeEnum.Pressed => _pressed,
            DrawModeEnum.Hover => _hover,
            _ => _normal,
        };
    }
}
