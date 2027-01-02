using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.CustomHair;

public sealed class SponsorGlowIcon : TextureRect
{
    private const int Directions = 12;
    private static readonly float[] Radii = { 1f, 2f, 3f };
    private static readonly Color GlowColor = Color.FromHex("#FF7A3D");

    private readonly SponsorShine _clock;
    private readonly BaseButton _button;

    public SponsorGlowIcon(SponsorShine clock, BaseButton button)
    {
        _clock = clock;
        _button = button;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Texture is { } texture)
        {
            var box = GetDrawDimensions(texture);
            var pulse = 0.5f - 0.5f * MathF.Cos(MathF.Tau * _clock.Time / SponsorShine.Cycle);
            var strength = 0.4f + 0.6f * pulse;
            if (_button.IsHovered)
                strength = MathF.Min(1f, strength + 0.3f);

            foreach (var radius in Radii)
            {
                var alpha = 0.035f * strength * (1.5f - radius / Radii[^1]);
                var color = GlowColor.WithAlpha(alpha);
                for (var i = 0; i < Directions; i++)
                {
                    var angle = MathF.Tau * i / Directions;
                    var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius * UIScale;
                    handle.DrawTextureRect(texture, box.Translated(offset), color);
                }
            }
        }

        base.Draw(handle);
    }
}
