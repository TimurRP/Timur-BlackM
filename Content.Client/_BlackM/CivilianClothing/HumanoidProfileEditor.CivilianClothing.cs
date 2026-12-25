using System.Linq;
using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Shared._BlackM.CivilianClothing;
using Content.Shared.Body;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private readonly List<EntityUid> _civilianClothingDummies = new();

    private void ClearCivilianClothingDummies()
    {
        foreach (var dummy in _civilianClothingDummies)
            _entManager.DeleteEntity(dummy);
        _civilianClothingDummies.Clear();
    }

    private void RefreshCivilianDummyAppearances()
    {
        if (Profile == null)
            return;
        var visual = _entManager.System<SharedVisualBodySystem>();
        foreach (var dummy in _civilianClothingDummies)
            visual.ApplyProfileTo(dummy, Profile);
    }

    private void RebuildCivilianClothingOptions()
    {
        CivilianClothingGrid.DisposeAllChildren();
        ClearCivilianClothingDummies();
        if (Profile == null || !_prototypeManager.TryIndex(Profile.Species, out var species))
            return;
        var sets = _prototypeManager.EnumeratePrototypes<CivilianClothingSetPrototype>()
            .OrderBy(x => x.Priority).ThenBy(x => x.ID, StringComparer.Ordinal);
        var visual = _entManager.System<SharedVisualBodySystem>();
        foreach (var set in sets)
        {
            var selected = Profile.CivilianClothing?.Id == set.ID;
            var seed = selected ? Profile.CivilianClothingSeed : CivilianClothingSetPrototype.StableSeed(set.ID);
            var dummy = _entManager.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
            _civilianClothingDummies.Add(dummy);
            visual.ApplyProfileTo(dummy, Profile);
            _controller.GiveDummyCivilianClothing(dummy, set, seed, Profile.Sex);
            CivilianClothingGrid.AddChild(BuildCivilianClothingCard(set, dummy, selected));
        }
    }

    private Button BuildCivilianClothingCard(CivilianClothingSetPrototype set, EntityUid dummy, bool selected)
    {
        var baseColor = selected ? LobbyPalette.Selected : LobbyPalette.Field;
        var style = new StyleBoxFlat
        {
            BackgroundColor = baseColor,
            BorderColor = selected ? LobbyPalette.Accent : LobbyPalette.Border,
            BorderThickness = new Thickness(selected ? 2 : 1),
            ContentMarginLeftOverride = 6,
            ContentMarginRightOverride = 6,
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 4,
        };
        var card = new Button
        {
            ToggleMode = true,
            Pressed = selected,
            MinSize = new Vector2(140, 140),
            StyleBoxOverride = style,
        };
        var sprite = new SpriteView
        {
            OverrideDirection = Direction.South,
            Scale = new Vector2(1.7f),
            MinSize = new Vector2(115, 105),
            Stretch = Robust.Client.UserInterface.Controls.SpriteView.StretchMode.Fill,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        sprite.SetEntity(dummy);
        var label = new Label
        {
            Text = Loc.GetString(set.Name),
            FontColorOverride = selected ? LobbyPalette.Text : LobbyPalette.Muted,
            HorizontalAlignment = HAlignment.Center,
            StyleClasses = { "LabelTerminalBlackM" },
        };
        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        content.AddChild(sprite);
        content.AddChild(label);
        card.AddChild(content);
        card.OnMouseEntered += _ => style.BackgroundColor = LobbyPalette.Hover;
        card.OnMouseExited += _ => style.BackgroundColor = baseColor;
        card.OnPressed += _ =>
        {
            if (Profile == null)
                return;
            Profile = Profile.WithCivilianClothing(set.ID, Random.Shared.Next());
            ReloadPreview();
        };
        return card;
    }
}
