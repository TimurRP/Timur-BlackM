using System.Linq;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Stylesheets;

namespace Content.Client.Lobby.UI.Roles;

public sealed partial class RequirementsSelector
{
    private TerminalPriorityMeter? _meter;
    private int[] _meterValues = Array.Empty<int>();

    private void InitializeTerminalPriority((string, int)[] items)
    {
        TitleLabel.AddStyleClass(StyleNano.StyleClassLabelTerminalBlackM);
        if (items.Length != 4)
            return;

        _options.Visible = false;
        HorizontalExpand = true;
        TitleLabel.ClipText = true;
        TitleLabel.HorizontalExpand = true;
        TitleLabel.MinWidth = 120;
        OptionsContainer.SetWidth = float.NaN;
        _meterValues = items.Select(i => i.Item2).ToArray();
        _meter = new TerminalPriorityMeter();
        _meter.SetLabels(items.Select(i => Loc.GetString(i.Item1)).ToArray());
        _meter.OnSelected += index =>
        {
            var id = _meterValues[index];
            Select(id);
            OnSelected?.Invoke(id);
        };
        OptionsContainer.AddChild(_meter);
    }

    private void UpdateTerminalPriority(int id)
    {
        if (_meter == null)
            return;

        _meter.Select(Array.IndexOf(_meterValues, id));
        TitleLabel.FontColorOverride = _meter.Selected switch
        {
            0 => Color.FromHex("#D1AE78"),
            1 => Color.FromHex("#D39238"),
            2 => Color.FromHex("#F0A52D"),
            _ => Color.FromHex("#FFD166"),
        };
    }
}
