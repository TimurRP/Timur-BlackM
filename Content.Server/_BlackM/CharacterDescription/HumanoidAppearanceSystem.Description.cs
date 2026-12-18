using System.Linq;
using Content.Shared._BlackM.CharacterDescription;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.CharacterDescription;

public sealed partial class BlackMCharacterDescriptionSystem : EntitySystem
{
    [Dependency] private AppearanceDescriptionSystem _description = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedHideableHumanoidLayersSystem _layers = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IConfigurationManager _config = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CharacterDescriptionComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<CharacterDescriptionComponent> ent, ref ExaminedEvent args)
    {
        if (!_config.GetCVar(CCVars.FlavorText) || !args.IsInDetailsRange)
            return;

        var identity = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(ent, identity);
        var mask = identity.Cancelled || identity.TotalCoverage == IdentityBlockerCoverage.FULL;

        var pressureSuit = _inventory.TryGetSlotEntity(ent, "outerClothing", out var suit) &&
            HasComp<Content.Server.Atmos.Components.PressureProtectionComponent>(suit);
        bool Worn(string slot) => _inventory.TryGetSlotEntity(ent, slot, out _);
        bool Visible(HumanoidVisualLayers layer)
        {
            if (_layers.IsBlackMDescriptionLayerHidden(ent, layer))
                return false;
            return layer switch
            {
                HumanoidVisualLayers.Chest or HumanoidVisualLayers.LArm or HumanoidVisualLayers.RArm or HumanoidVisualLayers.LLeg or HumanoidVisualLayers.RLeg => !Worn("jumpsuit") && !Worn("outerClothing"),
                HumanoidVisualLayers.LHand or HumanoidVisualLayers.RHand => !Worn("gloves") && !pressureSuit,
                HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot => !Worn("shoes") && !pressureSuit,
                _ => true
            };
        }

        var hasBody = HasComp<BodyComponent>(ent);
        var parts = new HashSet<string>();
        var markings = new List<Marking>();
        var skin = Color.White;
        if (hasBody && _body.TryGetOrgansWithComponent<OrganComponent>(ent.Owner, out var organs))
        {
            foreach (var organ in organs)
            {
                if (organ.Comp.Category is not {} category) continue;
                parts.Add(category.Id);
                if (category.Id == "Head" && TryComp<VisualOrganComponent>(organ, out var visibleOrgan))
                    skin = visibleOrgan.Profile.SkinColor;
                if (TryComp<VisualOrganMarkingsComponent>(organ, out var marked))
                    foreach (var list in marked.Markings.Values) markings.AddRange(list);
            }
        }
        var faceVisible = !mask && Visible(HumanoidVisualLayers.Head) && (!hasBody || parts.Contains("Head"));
        var description = _description.Describe(skin, markings, HairStyles.DefaultHairStyle.Id,
            ent.Comp.Automatic, ent.Comp.Face, ent.Comp.General, Visible, faceVisible, !pressureSuit);
        var additional = new List<string>();
        if (!string.IsNullOrWhiteSpace(description.Additional)) additional.Add(description.Additional);
        if (hasBody)
        {
            AddMissing("Left", "Arm", "Hand", HumanoidVisualLayers.LArm, HumanoidVisualLayers.LHand);
            AddMissing("Right", "Arm", "Hand", HumanoidVisualLayers.RArm, HumanoidVisualLayers.RHand);
            AddMissing("Left", "Leg", "Foot", HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot);
            AddMissing("Right", "Leg", "Foot", HumanoidVisualLayers.RLeg, HumanoidVisualLayers.RFoot);
        }
        var message = new FormattedMessage();
        Label("appearance-face-label", description.Face);
        Label("appearance-general-label", description.General);
        Label("appearance-additional-label", string.Join("; ", additional));
        if (message.Nodes.Count != 0) args.PushMessage(message);

        void AddMissing(string side, string parent, string child, HumanoidVisualLayers parentLayer, HumanoidVisualLayers childLayer)
        {
            var absent = !parts.Contains(parent + side);
            var type = absent && Visible(parentLayer) ? parent : (!parts.Contains(child + side) || absent) && Visible(childLayer) ? child : null;
            if (type != null) additional.Add(Loc.GetString($"appearance-missing-{side.ToLowerInvariant()}-{type.ToLowerInvariant()}"));
        }
        void Label(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (message.Nodes.Count != 0) message.PushNewline();
            message.PushColor(Color.LightSkyBlue);
            message.AddText(Loc.GetString(key));
            message.Pop();
            message.AddText(" " + value);
        }
    }
}
