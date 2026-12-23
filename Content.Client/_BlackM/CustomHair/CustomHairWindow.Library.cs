using System.Linq;
using System.Text;
using Robust.Shared.Timing;
using Content.Shared._BlackM.CustomHair;

namespace Content.Client._BlackM.CustomHair;

public sealed partial class CustomHairWindow
{
    private HairStyleInfo[] _choices = [];
    private HairStyleInfo? _editing;
    private HairStyleInfo? _loading;
    private TimeSpan _retryPixels;
    private TimeSpan _pixelDeadline;
    private HairRequestKind? _mutation;
    private Guid? _savedId;
    private Guid? _removeId;
    private byte[]? _original;
    private string _baseMarking = string.Empty;
    private HairStyleInfo? Chosen => (uint)GallerySelect.SelectedId < _choices.Length ? _choices[GallerySelect.SelectedId] : null;

    private void ResetDocument(HairStyleInfo? style, byte[]? pixels)
    {
        _loading = null;
        _editing = style;
        _original = pixels;
        _baseMarking = style?.BaseMarking ?? string.Empty;
        _binding = true;
        NameEdit.Text = style?.Name ?? Loc.GetString("custom-hair-blank-name");
        _binding = false;
        _altered = false;
        Bind(pixels == null ? new HairDraft() : HairDraft.FromPayload(pixels));
        Status(_net.CanDraw ? "ready" : "readonly");
    }

    private void RefreshGallery(Guid? prefer = null)
    {
        prefer ??= Chosen?.Id ?? _profile.CustomHairStyleId;
        _choices = _net.Styles.ToArray();
        GallerySelect.Clear();
        if (_choices.Length == 0)
            GallerySelect.AddItem(Loc.GetString("custom-hair-gallery-empty"), -1);
        foreach (var style in _choices)
            GallerySelect.AddItem(style.Name);
        var at = Array.FindIndex(_choices, s => s.Id == prefer);
        GallerySelect.Select(at >= 0 ? at : 0);
        GalleryCount.Text = Loc.GetString("custom-hair-gallery-count", ("count", _choices.Length));
        RefreshControls();
    }

    private void GalleryChanged()
    {
        if (_savedId is {} saved && _net.Styles.FirstOrDefault(s => s.Id == saved) is {} published)
        {
            _savedId = null;
            RefreshGallery(saved);
            _editing = published;
            _baseMarking = published.BaseMarking;
            _altered = false;
            Status("saved");
        }
        else
        {
            RefreshGallery();
        }

        if (_initial)
        {
            _initial = false;
            if (!_altered && !Busy && _profile.CustomHairStyleId != null && Chosen?.Id == _profile.CustomHairStyleId)
                Load(Chosen);
        }
        if (_savedId != null)
        {
            _savedId = null;
            SetDirty();
            Status("conflict");
        }
        if (_loading is {} pending && !_choices.Any(s => s.Id == pending.Id && s.Revision == pending.Revision))
        {
            _loading = null;
            Status("conflict");
        }
        RefreshControls();
    }

    private void Removed(Guid id)
    {
        if (_profile.CustomHairStyleId == id)
            _profile = _profile.WithCustomHairStyle((Guid?) null);
        if (_editing?.Id != id && _loading?.Id != id && _savedId != id)
            return;
        _savedId = null;
        CancelConfirmation();
        ResetDocument(null, null);
        Status("removed");
    }

    private void PermissionChanged()
    {
        CancelConfirmation();
        if (!_net.CanDraw) Status("readonly");
        else Status(_altered ? "dirty" : "ready");
        RefreshControls();
    }
    private void Load(HairStyleInfo? style)
    {
        if (style == null || _mutation != null) return;
        if (_net.TryGetPixels(style.AssetHash, out var pixels))
        {
            ResetDocument(style, pixels);
            return;
        }
        _loading = style;
        _retryPixels = _clock.RealTime + TimeSpan.FromSeconds(4);
        _pixelDeadline = _clock.RealTime + TimeSpan.FromSeconds(12);
        Status("loading");
        RefreshControls();
        _net.RequestOwn(style.Id, style.AssetHash);
    }
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_loading is not {} style || _clock.RealTime < _retryPixels)
            return;
        if (_clock.RealTime >= _pixelDeadline)
        {
            _loading = null;
            Status("unavailable");
            RefreshControls();
            return;
        }
        _retryPixels = _clock.RealTime + TimeSpan.FromSeconds(4);
        if (_net.TryGetPixels(style.AssetHash, out var bytes))
            ResetDocument(style, bytes);
        else
            _net.RequestOwn(style.Id, style.AssetHash);
    }
    private void PixelsArrived(string hash)
    {
        if (_loading is {} style && style.AssetHash == hash && _net.TryGetPixels(hash, out var pixels))
            ResetDocument(style, pixels);
    }
    private void Apply(HairStyleInfo? style)
    {
        if (style != null && !_net.Styles.Any(s => s.Id == style.Id && s.Revision == style.Revision))
        {
            Status("conflict");
            return;
        }
        _select?.Invoke(style);
        Dismiss();
    }
    private void Save(bool asCopy)
    {
        if (!Writing) return;
        var style = asCopy ? null : _editing;
        if (style == null && _choices.Length >= 8) { Status("full"); return; }
        var name = NameEdit.Text.Trim();
        if (name.Length is < 1 or > 32 || Encoding.UTF8.GetByteCount(name) > HairWireMessage.NameLimit ||
            name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '_' or '\'')))
        {
            Status("invalid-name");
            return;
        }
        if (!_draft.TryToPayload(out var payload)) { Status("empty"); return; }
        _mutation = HairRequestKind.Save;
        _submitted = payload;
        Status("saving");
        RefreshControls();
        _net.SaveStyle(style?.Id, style?.Revision ?? 0, name, _baseMarking, payload);
    }
    private byte[]? _submitted;

    private void DeleteChoice()
    {
        if (Busy || Chosen is not {} chosen) return;
        Confirm("delete", () =>
        {
            _mutation = HairRequestKind.Delete;
            _removeId = chosen.Id;
            RefreshControls();
            _net.DeleteStyle(chosen.Id, chosen.Revision);
        });
    }

    private void Completed(HairRequestKind kind, HairReplyCode code, Guid id, string hash)
    {
        if (kind == HairRequestKind.OwnPixels)
        {
            if (_loading?.AssetHash != hash || code == HairReplyCode.Ok) return;
            _loading = null;
            Error(code);
            RefreshControls();
            return;
        }
        if (kind == HairRequestKind.List)
        {
            if (code != HairReplyCode.Ok && _mutation == null)
            {
                _savedId = null;
                Error(code);
                RefreshControls();
            }
            return;
        }
        if (kind != _mutation) { RefreshControls(); return; }
        _mutation = null;
        if (code != HairReplyCode.Ok)
        {
            _submitted = null;
            _removeId = null;
            Error(code);
        }
        else if (kind == HairRequestKind.Save)
        {
            _savedId = id;
            _original = _submitted;
            _submitted = null;
            Status("saved");
        }
        else if (kind == HairRequestKind.Delete)
        {
            if (_editing?.Id == _removeId)
            {
                if (_altered)
                {
                    _editing = null;
                    _original = null;
                }
                else
                    ResetDocument(null, null);
            }
            if (_profile.CustomHairStyleId == _removeId)
                _select?.Invoke(null);
            _removeId = null;
            Status("removed");
        }
        RefreshControls();
    }
    private void Error(HairReplyCode code) => Status(code switch
    {
        HairReplyCode.Denied => "denied",
        HairReplyCode.Limited => "limited",
        HairReplyCode.Conflict => "conflict",
        HairReplyCode.Invalid => "invalid",
        _ => "unavailable"
    });
}
