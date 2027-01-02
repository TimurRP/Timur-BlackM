using System.Numerics;
using Content.Shared._BlackM.Kovak;
using Content.Shared.Body;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Kovak;

public sealed class KovakVoteOfficerPreview : SpriteView
{
    private static readonly ProtoId<JobPrototype> OfficerJob = "SecurityOfficer";
    private static readonly string[] PreviewSlots = ["jumpsuit", "outerClothing", "head", "shoes"];
    private readonly bool _canonical;
    private readonly List<EntityUid> _items = new();
    private EntityUid? _mannequin;

    public KovakVoteOfficerPreview(bool canonical)
    {
        _canonical = canonical;
        MouseFilter = MouseFilterMode.Ignore;
        OverrideDirection = Direction.South;
        Scale = new Vector2(2.5f);
        Stretch = StretchMode.Fit;
        MinSize = MaxSize = new Vector2(78);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var officer = prototypes.Index(OfficerJob);
        var gearId = KovakScenarioRoles.ResolveStartingGear(
            OfficerJob, officer.StartingGear, _canonical);
        if (!prototypes.Resolve(gearId, out var gear))
            return;

        var profile = HumanoidCharacterProfile.DefaultWithSpecies();
        try
        {
            _mannequin = EntMan.SpawnEntity(prototypes.Index(profile.Species).DollPrototype, MapCoordinates.Nullspace);
            EntMan.System<SharedVisualBodySystem>().ApplyProfileTo(_mannequin.Value, profile);

            var inventory = EntMan.System<InventorySystem>();
            foreach (var slot in PreviewSlots)
            {
                var itemId = ((IEquipmentLoadout) gear).GetGear(slot);
                if (string.IsNullOrEmpty(itemId))
                    continue;

                var item = EntMan.SpawnEntity(itemId, MapCoordinates.Nullspace);
                _items.Add(item);
                if (!inventory.TryEquip(_mannequin.Value, item, slot, silent: true, force: true))
                {
                    EntMan.DeleteEntity(item);
                    _items.Remove(item);
                }
            }

            SetEntity(_mannequin);
        }
        catch
        {
            ClearMannequin();
            throw;
        }
    }

    protected override void ExitedTree()
    {
        ClearMannequin();
        base.ExitedTree();
    }

    private void ClearMannequin()
    {
        SetEntity(null);
        EntMan.DeleteEntity(_mannequin);
        _mannequin = null;

        foreach (var item in _items)
        {
            if (EntMan.EntityExists(item))
                EntMan.DeleteEntity(item);
        }

        _items.Clear();
    }
}
