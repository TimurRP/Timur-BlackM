using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class CharacterSetupGui
{
    private HumanoidProfileEditor _editor = default!;

    private void InitializeCharacterTerminal(HumanoidProfileEditor editor)
    {
        _editor = editor;
        _editor.VerticalExpand = true;
        _editor.InitializeTerminal();
        BackgroundPanel.PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = LobbyPalette.Background,
            BorderColor = LobbyPalette.Border,
            BorderThickness = new Thickness(1),
        };
        _createNewCharacterButton.AddStyleClass(StyleNano.StyleClassButtonTerminalBlackM);
        TerminalSounds.Attach(_createNewCharacterButton);
        _editor.TabContainer.OnTabChanged += _ => SelectSection();
        RebuildSections();
        var typography = new LobbyTypography(IoCManager.Resolve<IResourceCache>());
        typography.Apply(this);
        TitleLabel.FontOverride = typography.Title;
        TerminalSounds.AttachAll(this);
    }

    public void PlayIntro()
    {
        TitleLabel.Reveal("> " + Loc.GetString("character-setup-gui-character-setup-label"), 80f);
        if (SectionMenu.ChildCount != _editor.TabContainer.ChildCount)
            RebuildSections();
        else
            SelectSection();
    }

    private static void StyleTerminalSlot(CharacterPickerButton picker)
    {
        if (!picker.HasStyleClass(ContainerButton.StylePseudoClassDisabled))
            picker.SetOnlyStyleClass(StyleNano.StyleClassJobButtonTerminalBlackM);
        TerminalStyler.Apply(picker);
        TerminalSounds.AttachAll(picker);
    }

    private void RebuildSections()
    {
        SectionMenu.RemoveAllChildren();
        var tabs = _editor.TabContainer;
        var group = new ButtonGroup();
        for (var i = 0; i < tabs.ChildCount; i++)
        {
            var index = i;
            var title = tabs.GetActualTabTitle(i).ToUpperInvariant();
            var button = new Button
            {
                Text = title,
                ToolTip = title,
                ClipText = true,
                ToggleMode = true,
                Group = group,
                HorizontalExpand = true,
                MinHeight = 34,
                StyleClasses = { StyleNano.StyleClassButtonTerminalBlackM },
            };
            button.OnPressed += _ =>
            {
                if (index < tabs.ChildCount)
                    tabs.CurrentTab = index;
                SelectSection();
            };
            SectionMenu.AddChild(button);
            TerminalSounds.Attach(button);
        }

        SelectSection();
    }

    private void SelectSection()
    {
        for (var i = 0; i < SectionMenu.ChildCount; i++)
            ((Button)SectionMenu.GetChild(i)).Pressed = i == _editor.TabContainer.CurrentTab;
        TerminalStyler.Apply(_editor, true);
    }
}
