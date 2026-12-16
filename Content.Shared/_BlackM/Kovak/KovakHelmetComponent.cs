// SPDX-FileCopyrightText: 2026 BlackM Project
// SPDX-License-Identifier: CC-BY-SA-3.0

using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared._BlackM.Kovak;

public sealed partial class ToggleKovakVisorEvent : InstantActionEvent;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class KovakHelmetComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool IsOpen;

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;

    [DataField]
    public string? ClosedEquippedPrefix = null;

    [DataField]
    public string OpenEquippedPrefix = "open";

    [DataField]
    public string ClosedIconState = "icon";

    [DataField]
    public string OpenIconState = "open-icon";

    [DataField]
    public string CloseMessage = "Забрало опущено.";

    [DataField]
    public string OpenMessage = "Забрало поднято.";

    [DataField]
    public Color MessageColor = Color.FromHex("#7B2FBE");

    [DataField]
    public string SpeakerName = "Шлем КОВАК";

    [DataField]
    public SoundSpecifier? CloseSound = new SoundPathSpecifier("/Audio/_BlackM/Kovak/helmet_close.ogg");

    [DataField]
    public SoundSpecifier? OpenSound = new SoundPathSpecifier("/Audio/_BlackM/Kovak/helmet_open.ogg");

    [DataField]
    public float ToggleDelay = 2.5f;
}