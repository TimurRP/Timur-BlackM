using System.Linq;
using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    internal void InitializeTerminal()
    {
        InitializeTerminalMarkings();
        NameRandomize.OnPressed += _ =>
        {
            if (Profile == null || !_prototypeManager.TryIndex(Profile.Species, out var species))
                return;
            SetName(HumanoidCharacterProfile.RandomName(species, Profile.Gender));
            UpdateNameEdit();
        };

        RandomizeEverythingButton.OnPressed += _ =>
        {
            SetProfile(HumanoidCharacterProfile.RandomForLobby().WithJobFromCvar(_cfgManager), CharacterSlot);
            SetDirty();
        };

        CivilianClothingGrid.OnChildAdded += StyleCivilianCard;
        TraitsList.OnChildAdded += StyleTerminalEntry;
    }

    private static void StyleTerminalEntry(Control entry)
    {
        TerminalStyler.ApplyTree(entry, true);
        TerminalSounds.AttachAll(entry);
    }

    private static void StyleCivilianCard(Control control)
    {
        if (control is not Button card)
            return;
        card.MinSize = card.MaxSize = new Vector2(150, 178);
        foreach (var content in card.Children.OfType<BoxContainer>())
        {
            content.SeparationOverride = 3;
            foreach (var sprite in content.Children.OfType<Robust.Client.UserInterface.Controls.SpriteView>())
            {
                sprite.MinSize = new Vector2(130, 130);
                sprite.Modulate = new Color(0.75f, 1f, 0.8f);
            }
        }
        StyleTerminalEntry(card);
    }
}
