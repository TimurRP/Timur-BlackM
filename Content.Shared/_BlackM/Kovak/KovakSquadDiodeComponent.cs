// SPDX-FileCopyrightText: 2026 BlackM Project
// SPDX-License-Identifier: CC-BY-SA-3.0

using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Kovak;

[RegisterComponent, NetworkedComponent]
public sealed partial class KovakSquadDiodeComponent : Component
{
    [DataField(required: true)]
    public string Slot = default!;

    [DataField(required: true)]
    public SpriteSpecifier.Rsi Mask = default!;
}
