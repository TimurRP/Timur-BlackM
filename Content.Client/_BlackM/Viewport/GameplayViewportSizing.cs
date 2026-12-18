using Content.Client.UserInterface.Systems.Viewport;
using Content.Shared.CCVar;
using Robust.Client.Graphics;

namespace Content.Client._BlackM.Viewport;

/// <summary>
/// Calculates the gameplay render area without changing the eye or the server's visibility range.
/// </summary>
internal static class GameplayViewportSizing
{
    internal static (Vector2i Size, bool FitHeight) Select(
        Vector2i area, int serverMin, int serverMax, int requestedWidth, bool adaptive)
    {
        const int pixelsPerTile = EyeManager.PixelsPerMeter;
        const int height = ViewportUIController.ViewportHeight * pixelsPerTile;

        // Keep the server maximum authoritative if the reported bounds are inconsistent.
        var max = Math.Clamp(serverMax, 1, int.MaxValue / pixelsPerTile);
        var min = Math.Clamp(serverMin, 1, max);

        if (!adaptive || area.X <= 0 || area.Y <= 0)
        {
            var width = requestedWidth >= min && requestedWidth <= max
                ? requestedWidth
                : Math.Clamp(CCVars.ViewportWidth.DefaultValue, min, max);
            return (new Vector2i(width * pixelsPerTile, height), false);
        }

        var widthNumerator = (long) height * area.X;
        var minPixels = min * pixelsPerTile;
        var maxPixels = max * pixelsPerTile;
        // Round up by at most one render pixel to fill both edges when the server permits that width.
        var idealPixels = (widthNumerator + area.Y - 1) / area.Y;
        var widthPixels = (int) Math.Clamp(idealPixels, minPixels, maxPixels);
        // Below the minimum aspect, fit inside rather than losing a meaningful part of the legal view.
        var fitHeight = widthNumerator >= (long) minPixels * area.Y;
        return (new Vector2i(widthPixels, height), fitHeight);
    }
}
