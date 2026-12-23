using System.Linq;
using Content.Client.Lobby;
using Content.Shared._BlackM.CustomHair;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.CustomHair;

public sealed partial class CustomHairClientSystem : EntitySystem
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IClientPreferencesManager _prefs = default!;
    [Dependency] private CustomHairAppearanceSystem _appearance = default!;

    private readonly Dictionary<string, byte[]> _cache = new();
    private readonly LinkedList<string> _order = new();
    private readonly Dictionary<string, LinkedListNode<string>> _nodes = new();
    private readonly record struct PixelSource(string Hash, HairRequestKind Kind, Guid Style, int Body, int Head);

    private sealed class PixelFetch(PixelSource source)
    {
        public PixelSource Source = source;
        public readonly Queue<PixelSource> Alternatives = new();
    }

    private readonly Dictionary<string, PixelFetch> _fetches = new();
    private readonly Dictionary<PixelSource, TimeSpan> _deniedUntil = new();
    private readonly Queue<PixelSource> _deniedOrder = new();
    private readonly Queue<TimeSpan> _burst = new();
    private readonly Queue<TimeSpan> _reads = new();
    private TimeSpan _resumeReads;

    public IReadOnlyList<HairStyleInfo> Styles { get; private set; } = Array.Empty<HairStyleInfo>();
    public bool CanDraw { get; private set; }
    public bool MutationPending { get; private set; }
    private int _accessVersion;
    private bool _listPending;
    private bool _refreshAfterPending;
    public event Action? AccessChanged;
    public Guid LastSavedStyleId { get; private set; }
    public event Action<string>? PixelsReceived;
    public event Action? CacheCleared;
    public event Action? StylesChanged;
    public event Action<Guid>? ModeratedStyleRemoved;
    public event Action<HairReplyCode>? OperationCompleted;
    public event Action<HairRequestKind, HairReplyCode, Guid, string>? RequestCompleted;

    public override void Initialize()
    {
        _net.Disconnect += OnDisconnect;
    }

    public override void Shutdown()
    {
        _net.Disconnect -= OnDisconnect;
        Clear();
    }

    private void OnDisconnect(object? sender, NetDisconnectedArgs args) => Clear();

    private void Clear()
    {
        _cache.Clear();
        _order.Clear();
        _nodes.Clear();
        _fetches.Clear();
        _deniedUntil.Clear();
        _deniedOrder.Clear();
        _burst.Clear();
        _reads.Clear();
        _resumeReads = TimeSpan.Zero;
        Styles = Array.Empty<HairStyleInfo>();
        LastSavedStyleId = Guid.Empty;
        _accessVersion = 0;
        _listPending = false;
        _refreshAfterPending = false;
        CanDraw = false;
        MutationPending = false;
        AccessChanged?.Invoke();
        CacheCleared?.Invoke();
        StylesChanged?.Invoke();
    }

    public void RefreshStyles()
    {
        if (_listPending)
        {
            _refreshAfterPending = true;
            return;
        }
        _listPending = _net.ServerChannel is { IsConnected: true };
        Send(new MsgHairRequest { Kind = HairRequestKind.List });
    }

    public void SaveStyle(Guid? id, int expectedRevision, string name, string baseMarking, byte[] pixels)
    {
        if (pixels.Length is < HairPixelCodec.MinLength or > HairPixelCodec.MaxLength
            || System.Text.Encoding.UTF8.GetByteCount(name) > HairWireMessage.NameLimit
            || System.Text.Encoding.UTF8.GetByteCount(baseMarking) > HairWireMessage.BaseLimit)
        {
            RequestCompleted?.Invoke(HairRequestKind.Save, HairReplyCode.Invalid, id ?? Guid.Empty, string.Empty);
            OperationCompleted?.Invoke(HairReplyCode.Invalid);
            return;
        }
        Send(new MsgHairRequest
        {
            Kind = HairRequestKind.Save, StyleId = id ?? Guid.Empty, Revision = expectedRevision,
            Name = name, BaseMarking = baseMarking, Pixels = pixels
        });
    }

    public void DeleteStyle(Guid id, int expectedRevision) =>
        Send(new MsgHairRequest { Kind = HairRequestKind.Delete, StyleId = id, Revision = expectedRevision });

    private void Send(MsgHairRequest m)
    {
        if (_net.ServerChannel is not { IsConnected: true })
        {
            RequestCompleted?.Invoke(m.Kind, HairReplyCode.Unavailable, m.StyleId, m.Hash);
            if (m.Kind is HairRequestKind.Save or HairRequestKind.Delete or HairRequestKind.List)
                OperationCompleted?.Invoke(HairReplyCode.Unavailable);
            return;
        }
        if (m.Kind is HairRequestKind.Save or HairRequestKind.Delete)
        {
            if (MutationPending)
                return;
            MutationPending = true;
        }
        _net.ClientSendMessage(m);
    }

    public bool TryGetPixels(string hash, out byte[] pixels)
    {
        if (!_cache.TryGetValue(hash, out pixels!))
            return false;
        Touch(hash);
        return true;
    }

    public void RequestOwn(Guid id, string hash)
    {
        if (id != Guid.Empty)
            RequestPixels(new PixelSource(hash, HairRequestKind.OwnPixels, id, 0, 0));
    }

    public void RequestHead(NetEntity body, NetEntity head, string hash)
    {
        if (!TryGetEntity(body, out var bodyUid) || !TryComp(bodyUid, out TransformComponent? bodyTransform)
            || bodyTransform.MapUid == null || !TryGetEntity(head, out var ent)
            || !TryComp<CustomHairAppearanceComponent>(ent, out var state) || state.AssetHash != hash
            || state.StyleId == Guid.Empty)
            return;
        RequestPixels(new PixelSource(hash, HairRequestKind.WorldPixels, state.StyleId, body.Id, head.Id));
    }

    private void RequestPixels(PixelSource source)
    {
        if (_net.ServerChannel is not { IsConnected: true } || source.Hash.Length != 64 || TryGetPixels(source.Hash, out _))
            return;
        var now = _timing.RealTime;
        if (_deniedUntil.TryGetValue(source, out var until) && now < until)
            return;
        if (_fetches.TryGetValue(source.Hash, out var existing))
        {
            if (existing.Source != source && existing.Alternatives.Count < 8 && !existing.Alternatives.Contains(source))
                existing.Alternatives.Enqueue(source);
            return;
        }
        if (_fetches.Count >= 6 || !AdmitRead(now))
            return;
        _fetches.Add(source.Hash, new PixelFetch(source));
        SendPixels(source);
    }

    private bool AdmitRead(TimeSpan now)
    {
        if (now < _resumeReads)
            return false;
        while (_burst.TryPeek(out var t) && now - t >= TimeSpan.FromSeconds(1))
            _burst.Dequeue();
        while (_reads.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromMinutes(1))
            _reads.Dequeue();
        if (_burst.Count >= 8 || _reads.Count >= 96)
            return false;
        _burst.Enqueue(now);
        _reads.Enqueue(now);
        return true;
    }

    private void SendPixels(PixelSource source)
    {
        Send(new MsgHairRequest { Kind = source.Kind, StyleId = source.Style, Body = source.Body,
            Head = source.Head, Hash = source.Hash });
    }

    private void RememberDenied(PixelSource source, TimeSpan now)
    {
        while (_deniedOrder.TryPeek(out var first) && (_deniedOrder.Count >= 256 || _deniedUntil[first] <= now))
            _deniedUntil.Remove(_deniedOrder.Dequeue());
        if (_deniedUntil.TryAdd(source, now + TimeSpan.FromSeconds(12)))
            _deniedOrder.Enqueue(source);
    }

    private void FinishPixels(MsgHairReply reply)
    {
        if (!_fetches.TryGetValue(reply.Hash, out var fetch) || fetch.Source.Kind != reply.Kind || fetch.Source.Style != reply.StyleId)
            return;
        var now = _timing.RealTime;
        var code = reply.Code;
        if (code == HairReplyCode.Ok && HairPixelCodec.TryCanonicalize(reply.Pixels, out var pixels))
        {
            _fetches.Remove(reply.Hash);
            if (_cache.TryAdd(reply.Hash, pixels))
            {
                _nodes.Add(reply.Hash, _order.AddLast(reply.Hash));
                if (_order.Count > 128 && _order.First is { } first)
                {
                    _cache.Remove(first.Value);
                    _nodes.Remove(first.Value);
                    _order.RemoveFirst();
                }
            }
            else
                Touch(reply.Hash);
            PixelsReceived?.Invoke(reply.Hash);
            return;
        }

        if (code == HairReplyCode.Ok)
            code = HairReplyCode.Invalid;
        if (code == HairReplyCode.Limited)
            _resumeReads = now + TimeSpan.FromSeconds(2);
        else
            RememberDenied(fetch.Source, now);

        var advanced = false;
        while (fetch.Alternatives.TryDequeue(out var next))
        {
            if (_deniedUntil.TryGetValue(next, out var until) && now < until)
                continue;
            if (_net.ServerChannel is { IsConnected: true } && AdmitRead(now))
            {
                advanced = true;
                fetch.Source = next;
                SendPixels(next);
            }
            break;
        }
        if (!advanced)
            _fetches.Remove(reply.Hash);
        if (reply.Kind == HairRequestKind.OwnPixels)
            RequestCompleted?.Invoke(reply.Kind, code, reply.StyleId, reply.Hash);
    }

    private void Touch(string hash)
    {
        if (_nodes.TryGetValue(hash, out var node))
        {
            _order.Remove(node);
            _order.AddLast(node);
        }
    }

    private void RefreshLocalReferences(HairStyleInfo[] styles)
    {
        var lookup = styles.ToDictionary(s => s.Id);
        var mine = Styles.Select(s => s.Id).ToHashSet();
        if (_prefs.Preferences is { } prefs)
        {
            foreach (var profile in prefs.Characters.Values)
            {
                if (profile.CustomHairStyleId is not { } id)
                    continue;
                mine.Add(id);
                profile.SetCustomHairStyle(lookup.GetValueOrDefault(id));
            }
        }
        if (mine.Count == 0)
            return;
        var heads = AllEntityQuery<CustomHairAppearanceComponent>();
        while (heads.MoveNext(out var head, out var appearance))
        {
            if (!IsClientSide(head) || !mine.Contains(appearance.StyleId))
                continue;
            var style = lookup.GetValueOrDefault(appearance.StyleId);
            _appearance.SetAppearance(head, style?.Id ?? Guid.Empty, style?.AssetHash, style?.Revision ?? 0);
        }
    }

    private void RemoveModeratedStyle(Guid id)
    {
        if (id == Guid.Empty)
            return;
        ModeratedStyleRemoved?.Invoke(id);
        if (_prefs.Preferences is { } prefs)
        {
            foreach (var profile in prefs.Characters.Values)
            {
                if (profile.CustomHairStyleId == id)
                    profile.SetCustomHairStyle(null);
            }
        }
        var heads = AllEntityQuery<CustomHairAppearanceComponent>();
        while (heads.MoveNext(out var head, out var appearance))
        {
            if (IsClientSide(head) && appearance.StyleId == id)
                _appearance.SetAppearance(head, Guid.Empty, null, 0);
        }
        Styles = Styles.Where(s => s.Id != id).ToArray();
        StylesChanged?.Invoke();
        RefreshStyles();
    }

    internal void OnReply(MsgHairReply reply)
    {
        if (reply.Code == HairReplyCode.Ok && reply.Kind is (HairRequestKind.AccessChanged or HairRequestKind.List) &&
            reply.AccessVersion >= _accessVersion)
        {
            _accessVersion = reply.AccessVersion;
            var changed = CanDraw != reply.CanDraw;
            CanDraw = reply.CanDraw;
            if (changed)
                AccessChanged?.Invoke();
        }
        if (reply.Kind == HairRequestKind.List && reply.Code != HairReplyCode.Ok)
            RequestCompleted?.Invoke(reply.Kind, reply.Code, reply.StyleId, reply.Hash);
        switch (reply.Kind)
        {
            case HairRequestKind.ModeratedRemoval:
                if (reply.Code == HairReplyCode.Ok)
                    RemoveModeratedStyle(reply.StyleId);
                break;
            case HairRequestKind.OwnPixels:
            case HairRequestKind.WorldPixels:
                FinishPixels(reply);
                break;
            case HairRequestKind.List:
                _listPending = false;
                if (_refreshAfterPending)
                {
                    _refreshAfterPending = false;
                    RefreshStyles();
                    return;
                }
                if (reply.Code == HairReplyCode.Ok)
                {
                    RefreshLocalReferences(reply.Styles);
                    Styles = reply.Styles;
                    StylesChanged?.Invoke();
                }
                else
                    OperationCompleted?.Invoke(reply.Code);
                break;
            case HairRequestKind.Save:
            case HairRequestKind.Delete:
                MutationPending = false;
                if (reply.Code == HairReplyCode.Ok && reply.Kind == HairRequestKind.Save)
                    LastSavedStyleId = reply.StyleId;
                RequestCompleted?.Invoke(reply.Kind, reply.Code, reply.StyleId, reply.Hash);
                OperationCompleted?.Invoke(reply.Code);
                if (reply.Code is HairReplyCode.Ok or HairReplyCode.Conflict)
                    RefreshStyles();
                break;
        }
    }
}
 
public sealed partial class HairTransportController : UIController
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IEntityManager _entities = default!;

    public override void Initialize()
    {
        _net.RegisterNetMessage<MsgHairRequest>(accept: NetMessageAccept.Server);
        _net.RegisterNetMessage<MsgHairReply>(Dispatch, NetMessageAccept.Client);
    }

    private void Dispatch(MsgHairReply reply)
    {
        if (_entities.TrySystem<CustomHairClientSystem>(out var hair))
            hair.OnReply(reply);
    }
}
