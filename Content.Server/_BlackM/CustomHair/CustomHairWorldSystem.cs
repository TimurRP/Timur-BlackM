using Content.Shared._BlackM.CustomHair;

namespace Content.Server._BlackM.CustomHair;

public sealed partial class CustomHairWorldSystem : EntitySystem
{
    [Dependency] private CustomHairServerSystem _hair = default!;
    [Dependency] private CustomHairAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        _hair.StyleSaved += OnSaved;
        _hair.StyleDeleted += OnDeleted;
    }

    public override void Shutdown()
    {
        _hair.StyleSaved -= OnSaved;
        _hair.StyleDeleted -= OnDeleted;
    }

    private void OnSaved(HairStyleInfo style) => Refresh(style.Id, style.AssetHash, style.Revision);
    private void OnDeleted(Guid id) => Refresh(id, null, 0);

    private void Refresh(Guid id, string? hash, int revision)
    {
        var query = AllEntityQuery<CustomHairAppearanceComponent>();
        while (query.MoveNext(out var head, out var appearance))
        {
            if (appearance.StyleId == id)
                _appearance.SetAppearance(head, id, hash, revision);
        }
    }
}
