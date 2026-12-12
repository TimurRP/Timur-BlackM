using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private bool _allowFlavorText;

    // BlackM
    private Content.Client._BlackM.CharacterDescription.AppearanceEditor? _flavorText;
    private TextEdit? _flavorTextEdit;

    /// <summary>
    /// Refreshes the flavor text editor status.
    /// </summary>
    public void RefreshFlavorText()
    {
        if (_allowFlavorText)
        {
            if (_flavorText != null)
                return;

            // BlackM
            _flavorText = new();
            TabContainer.AddChild(_flavorText);
            TabContainer.SetTabTitle(TabContainer.ChildCount - 1, Loc.GetString("humanoid-profile-editor-flavortext-tab"));
            _flavorTextEdit = _flavorText.CFlavorTextInput;

            _flavorText.OnFlavorTextChanged += OnFlavorTextChange;
            // BlackM
            _flavorText.OnGeneralDescriptionChanged += OnGeneralDescriptionChange;
            _flavorText.OnAutomaticAppearanceChanged += OnAutomaticAppearanceChange;
            _flavorText.UpdateProfile(Profile);
        }
        else
        {
            if (_flavorText == null)
                return;

            TabContainer.RemoveChild(_flavorText);
            _flavorText.OnFlavorTextChanged -= OnFlavorTextChange;
            // BlackM
            _flavorText.OnGeneralDescriptionChanged -= OnGeneralDescriptionChange;
            _flavorText.OnAutomaticAppearanceChanged -= OnAutomaticAppearanceChange;
            _flavorText.Dispose();
            _flavorTextEdit?.Dispose();
            _flavorTextEdit = null;
            _flavorText = null;
        }
    }

    private void OnFlavorTextChange(string content)
    {
        if (Profile is null)
            return;

        Profile = Profile.WithFlavorText(content);
        // BlackM
        _flavorText?.UpdateProfile(Profile, updateInput: false);
        SetDirty();
    }

    // BlackM
    private void OnGeneralDescriptionChange(string content)
    {
        if (Profile == null) return;
        Profile = Profile.WithGeneralDescription(content);
        _flavorText?.UpdateProfile(Profile, updateInput: false);
        SetDirty();
    }

    // BlackM
    private void OnAutomaticAppearanceChange(bool automatic)
    {
        if (Profile == null) return;
        Profile = Profile.WithAutomaticAppearance(automatic);
        _flavorText?.UpdateProfile(Profile, updateInput: false);
        SetDirty();
    }

    private void UpdateFlavorTextEdit()
    {
        // BlackM
        _flavorText?.UpdateProfile(Profile);
    }
}
