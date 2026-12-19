using System.Numerics;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Research;

internal sealed class BlackMResearchConsoleIcons(IPrototypeManager prototypes, SpriteSystem sprites)
{
    private static readonly ResPath Toolkit = new("/Textures/Objects/Tools/Toolboxes/toolbox_blue.rsi/icon.png");
    private readonly IResourceCache _resources = IoCManager.Resolve<IResourceCache>();
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();

    public TextureRect Technology(TechnologyPrototype technology, TechDisciplinePrototype? discipline, float size)
    {
        var texture = Resolve(technology.Icon);
        if (texture == null)
        {
            foreach (var unlock in technology.RecipeUnlocks)
            {
                if (!prototypes.TryIndex(unlock, out var recipe))
                    continue;

                texture = Resolve(recipe.Icon);
                if (texture == null && recipe.Result is { } result &&
                    prototypes.TryIndex(result, out var entity))
                {
                    texture = EntityIcon(entity);
                }

                if (texture != null)
                    break;
            }
        }

        return TextureBox(texture ?? DisciplineIcon(discipline), size);
    }

    public Control Recipe(LatheRecipePrototype recipe, TechDisciplinePrototype? discipline, float size)
    {
        if (Resolve(recipe.Icon) is { } preview)
            return TextureBox(preview, size);

        if (recipe.Result is { } result &&
            prototypes.TryIndex(result, out var entity) &&
            EntityIcon(entity) is { } icon)
        {
            if (entity.Components.ContainsKey("Sprite"))
            {
                return new EntityPrototypeView(result, _entities)
                {
                    Stretch = SpriteView.StretchMode.Fit,
                    Margin = new Thickness(2),
                    SetSize = InnerSize(size),
                    VerticalAlignment = Control.VAlignment.Center,
                };
            }

            return TextureBox(icon, size);
        }

        return Discipline(discipline, size);
    }

    public TextureRect Discipline(TechDisciplinePrototype? discipline, float size)
    {
        return TextureBox(DisciplineIcon(discipline), size);
    }

    private Texture? DisciplineIcon(TechDisciplinePrototype? discipline)
    {
        if (Resolve(discipline?.Icon) is { } icon)
            return icon;

        return _resources.TryGetResource<TextureResource>(Toolkit, out var toolkit) ? toolkit.Texture : null;
    }

    private Texture? Resolve(SpriteSpecifier? specifier)
    {
        return specifier switch
        {
            SpriteSpecifier.Texture texture when _resources.TryGetResource<TextureResource>(
                SpriteSystem.TextureRoot / texture.TexturePath, out var resource) => resource.Texture,
            SpriteSpecifier.Rsi rsi when _resources.TryGetResource<RSIResource>(
                SpriteSystem.TextureRoot / rsi.RsiPath, out var resource) &&
                resource.RSI.TryGetState(rsi.RsiState, out var state) => state.Frame0,
            SpriteSpecifier.EntityPrototype prototype when prototypes.TryIndex<EntityPrototype>(
                prototype.EntityPrototypeId, out var entity) => EntityIcon(entity),
            _ => null
        };
    }

    private Texture? EntityIcon(EntityPrototype entity)
    {
        if (entity.Abstract ||
            !entity.Components.ContainsKey("Sprite") && !entity.Components.ContainsKey("Icon"))
        {
            return null;
        }

        var icon = sprites.GetPrototypeIcon(entity).Default;
        return ReferenceEquals(icon, sprites.GetFallbackState().Frame0) ||
            ReferenceEquals(icon, sprites.GetFallbackTexture())
            ? null
            : icon;
    }

    private static Vector2 InnerSize(float size)
    {
        return new Vector2(MathF.Max(1, size - 4));
    }

    private static TextureRect TextureBox(Texture? texture, float size)
    {
        return new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            CanShrink = true,
            RectClipContent = true,
            Margin = new Thickness(2),
            SetSize = InnerSize(size),
            VerticalAlignment = Control.VAlignment.Center,
        };
    }
}
