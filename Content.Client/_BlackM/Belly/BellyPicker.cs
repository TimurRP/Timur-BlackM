using System.Linq;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Humanoid;
using Content.Shared._BlackM.Belly;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Belly;

public sealed class BellyPicker : BoxContainer
{
    private readonly Slider _slider = new()
    {
        HorizontalExpand = true,
        VerticalAlignment = VAlignment.Center,
        MinValue = 0,
        MaxValue = 0,
        Rounded = true,
    };
    private readonly Label _value = new()
    {
        HorizontalExpand = true,
        Align = Label.AlignMode.Right,
        VerticalAlignment = VAlignment.Center,
    };
    private readonly Label _beta = new()
    {
        Text = Loc.GetString("belly-picker-beta"),
        FontColorOverride = LobbyPalette.DisabledText,
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(0, 2, 0, 0),
    };
    private readonly List<BellySizePrototype> _sizes = new();

    private IEntityManager? _entities;
    private IPrototypeManager? _proto;
    private MarkingsViewModel? _model;
    private BellyAccessClientSystem? _access;
    private Func<HumanoidCharacterProfile?>? _profile;
    private HumanoidCharacterProfile? _shown;
    private bool _connected;
    private bool _updating;
    private Font? _small;

    public BellyPicker()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        HorizontalExpand = true;
        Visible = false;

        var header = new BoxContainer { HorizontalExpand = true, SeparationOverride = 8 };
        header.AddChild(new Label
        {
            Text = Loc.GetString("belly-picker-title"),
            VerticalAlignment = VAlignment.Center,
        });
        header.AddChild(_beta);
        header.AddChild(_value);
        AddChild(header);
        AddChild(_slider);

        _slider.OnValueChanged += _ => OnSlider();
    }

    public void Configure(IEntityManager entities, IPrototypeManager proto, MarkingsViewModel model, Func<HumanoidCharacterProfile?> profile)
    {
        Disconnect();
        _entities = entities;
        _proto = proto;
        _model = model;
        _profile = profile;
        _sizes.Clear();
        _sizes.AddRange(proto.EnumeratePrototypes<BellySizePrototype>().OrderBy(s => s.Size));
        _updating = true;
        _slider.MaxValue = _sizes.Count;
        _updating = false;
        if (IsInsideTree)
            Connect();
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        Connect();
        Refresh();
    }

    protected override void ExitedTree()
    {
        Disconnect();
        _shown = null;
        base.ExitedTree();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _small ??= LobbyTypography.CreateBodyFont(IoCManager.Resolve<IResourceCache>(), 11);
        if (_beta.FontOverride != _small)
            _beta.FontOverride = _small;
        if (!ReferenceEquals(_profile?.Invoke(), _shown))
            Refresh();
    }

    private void Connect()
    {
        if (_connected || _entities == null || _model == null)
            return;

        _access = _entities.System<BellyAccessClientSystem>();
        _access.AccessChanged += Refresh;
        _model.MarkingsChanged += OnMarkingsChanged;
        _model.MarkingsReset += Refresh;
        _model.OrganDataChanged += Refresh;
        _connected = true;
    }

    private void Disconnect()
    {
        if (!_connected)
            return;

        if (_access != null)
            _access.AccessChanged -= Refresh;
        if (_model != null)
        {
            _model.MarkingsChanged -= OnMarkingsChanged;
            _model.MarkingsReset -= Refresh;
            _model.OrganDataChanged -= Refresh;
        }

        _access = null;
        _connected = false;
    }

    private void OnMarkingsChanged(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer)
    {
        if (layer == BellyAccess.Layer && !_updating)
            Refresh();
    }

    private bool TryGetOrgan(out ProtoId<OrganCategoryPrototype> organ)
    {
        organ = default;
        if (_model == null)
            return false;

        foreach (var (key, data) in _model.OrganData)
        {
            var layers = data.Layers;
            if (!layers.Contains(BellyAccess.Layer))
                continue;

            organ = key;
            return true;
        }

        return false;
    }

    private List<ProtoId<MarkingPrototype>> Current(ProtoId<OrganCategoryPrototype> organ)
    {
        var result = new List<ProtoId<MarkingPrototype>>();
        if (_model?.SelectedMarkings(organ, BellyAccess.Layer) is not { } list || _proto == null)
            return result;

        foreach (var marking in list)
        {
            if (BellyAccess.IsBellyMarking(_proto, marking.MarkingId))
                result.Add(marking.MarkingId);
        }

        return result;
    }

    private int CurrentIndex(ProtoId<OrganCategoryPrototype> organ)
    {
        var current = Current(organ);
        if (current.Count == 0)
            return 0;

        var index = _sizes.FindIndex(s => s.Marking == current[0]);
        return index < 0 ? 0 : index + 1;
    }

    private void OnSlider()
    {
        if (_updating)
            return;

        if (_model == null || _access?.CanUse != true || !TryGetOrgan(out var organ))
        {
            Refresh();
            return;
        }

        var index = Math.Clamp((int) MathF.Round(_slider.Value), 0, _sizes.Count);
        if (index == CurrentIndex(organ))
        {
            UpdateLabel(index);
            return;
        }

        _updating = true;
        foreach (var marking in Current(organ))
        {
            _model.TryDeselectMarking(organ, BellyAccess.Layer, marking);
        }

        if (index > 0)
            _model.TrySelectMarking(organ, BellyAccess.Layer, _sizes[index - 1].Marking);
        _updating = false;

        Refresh();
    }

    private void UpdateLabel(int index)
    {
        _value.Text = index == 0
            ? Loc.GetString("belly-picker-none")
            : Loc.GetString($"belly-picker-{_sizes[index - 1].ID}");
    }

    private void Refresh()
    {
        _shown = _profile?.Invoke();
        if (_shown?.Species != "Human" || _sizes.Count == 0 || !TryGetOrgan(out var organ))
        {
            Visible = false;
            return;
        }

        Visible = true;
        var allowed = _access?.CanUse == true;
        var index = CurrentIndex(organ);

        _updating = true;
        _slider.Value = index;
        _slider.Disabled = !allowed;
        _updating = false;

        UpdateLabel(index);
        _value.FontColorOverride = allowed ? null : LobbyPalette.Muted;
    }
}
