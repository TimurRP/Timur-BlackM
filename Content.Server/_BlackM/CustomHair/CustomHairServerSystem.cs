using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.CustomHair;

[CVarDefs]
public sealed class HairServerCVars
{
    public static readonly CVarDef<bool> LocalGuest =
        CVarDef.Create("custom_hair.allow_local_assigned_guest", true, CVar.SERVERONLY);
    public static readonly CVarDef<int> SavesPerMinute =
        CVarDef.Create("custom_hair.saves_per_minute", 3, CVar.SERVERONLY);
    public static readonly CVarDef<int> SavesPerHour =
        CVarDef.Create("custom_hair.saves_per_hour", 30, CVar.SERVERONLY);
}

public sealed partial class CustomHairServerSystem : EntitySystem
{
    [Dependency] private IServerNetManager _net = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private sealed class Budget
    {
        public readonly Queue<TimeSpan> Saves = new();
        public readonly Queue<TimeSpan> Reads = new();
        public readonly Queue<TimeSpan> Lists = new();
        public bool Writing;
        public int Pending;
        public TimeSpan LastSeen;
    }

    private readonly Dictionary<NetUserId, Budget> _budgets = new();
    private readonly Dictionary<string, byte[]> _assets = new();
    private readonly Queue<string> _assetOrder = new();
    private int _accessVersion;
    private int _active;
    private TimeSpan _nextCleanup;

    public event Action<HairStyleInfo>? StyleSaved;
    public event Action<Guid>? StyleDeleted;

    public override void Initialize()
    {
        _net.RegisterNetMessage<MsgHairRequest>(OnRequest, NetMessageAccept.Server);
        _net.RegisterNetMessage<MsgHairReply>(accept: NetMessageAccept.Client);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.RealTime;
        CheckDrawingExpirations(now);
        if (now < _nextCleanup)
            return;
        _nextCleanup = now + TimeSpan.FromMinutes(1);
        foreach (var key in _budgets.Where(p => p.Value.Pending == 0 && now - p.Value.LastSeen >= TimeSpan.FromHours(1)).Select(p => p.Key).ToArray())
            _budgets.Remove(key);
    }

    internal bool HasLibraryAccount(ICommonSession session)
    {
        if (session.AuthType == LoginType.LoggedIn)
            return true;
        var ip = session.Channel.RemoteEndPoint.Address;
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        return session.AuthType == LoginType.GuestAssigned && _cfg.GetCVar(HairServerCVars.LocalGuest) && IPAddress.IsLoopback(ip);
    }

    private void OnRequest(MsgHairRequest request)
    {
        if (!_players.TryGetSessionByChannel(request.MsgChannel, out var player))
            return;
        var write = request.Kind is HairRequestKind.Save or HairRequestKind.Delete;
        if ((write || request.Kind is HairRequestKind.List or HairRequestKind.OwnPixels) && !HasLibraryAccount(player))
        {
            Reply(request, HairReplyCode.Denied);
            return;
        }
        var now = _timing.RealTime;
        if (!_budgets.TryGetValue(player.UserId, out var budget))
            _budgets.Add(player.UserId, budget = new());
        budget.LastSeen = now;
        if (budget.Pending >= 8 || _active >= 128)
        {
            Reply(request, HairReplyCode.Limited);
            return;
        }
        if (write)
        {
            Trim(budget.Saves, now - TimeSpan.FromHours(1));
            var minute = now - TimeSpan.FromMinutes(1);
            if (budget.Writing || budget.Saves.Count >= Math.Clamp(_cfg.GetCVar(HairServerCVars.SavesPerHour), 1, 300)
                || budget.Saves.Count(t => t > minute) >= Math.Clamp(_cfg.GetCVar(HairServerCVars.SavesPerMinute), 1, 30))
            {
                Reply(request, HairReplyCode.Limited);
                return;
            }
            budget.Saves.Enqueue(now);
            budget.Writing = true;
        }
        else
        {
            var list = request.Kind == HairRequestKind.List;
            var queue = list ? budget.Lists : budget.Reads;
            Trim(queue, now - TimeSpan.FromMinutes(1));
            if (queue.Count >= (list ? 24 : 120))
            {
                Reply(request, HairReplyCode.Limited);
                return;
            }
            queue.Enqueue(now);
        }
        budget.Pending++;
        _active++;
        _ = Process(request, player, budget, write);
    }

    private static void Trim(Queue<TimeSpan> entries, TimeSpan cutoff)
    {
        while (entries.TryPeek(out var first) && first <= cutoff)
            entries.Dequeue();
    }

    private async Task Process(MsgHairRequest m, ICommonSession player, Budget budget, bool write)
    {
        try
        {
            var owner = player.UserId;
            switch (m.Kind)
            {
                case HairRequestKind.List:
                {
                    var version = _accessVersion;
                    var styles = await _db.ListHairStylesAsync(owner);
                    var access = await _db.GetHairDrawingAccessAsync(owner);
                    if (version == _accessVersion && player.Channel.IsConnected)
                        TrackDrawingExpiration(owner, access.ExpiresUtc);
                    else if (player.Channel.IsConnected)
                        RefreshModeratedAccess(owner);
                    Reply(m, HairReplyCode.Ok, styles: styles, canDraw: access.CanDraw, version: version);
                    break;
                }
                case HairRequestKind.Save:
                {
                    var name = m.Name.Trim();
                    if (m.Revision < 0 || (m.StyleId == Guid.Empty) != (m.Revision == 0)
                        || name.Length is < 1 or > 32 || name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '_' or '\''))
                        || !ValidBase(m.BaseMarking) || !HairPixelCodec.TryCanonicalize(m.Pixels, out var bytes))
                    {
                        Reply(m, HairReplyCode.Invalid);
                        break;
                    }
                    if (!await _db.IsCustomHairGrantedAsync(owner))
                    {
                        Reply(m, HairReplyCode.Denied);
                        break;
                    }
                    var hash = Hash(bytes);
                    var saved = await _db.SaveHairStyleAsync(owner, m.StyleId == Guid.Empty ? null : m.StyleId, m.Revision, name, m.BaseMarking, hash, bytes);
                    if (saved == null)
                    {
                        Reply(m, HairReplyCode.Conflict);
                        break;
                    }
                    Remember(hash, bytes);
                    _prefs.RefreshCustomHairStyle(owner, saved.Id, saved);
                    StyleSaved?.Invoke(saved);
                    Reply(m, HairReplyCode.Ok, id: saved.Id);
                    break;
                }
                case HairRequestKind.Delete:
                {
                    
                    if (m.Revision <= 0 || !await _db.DeleteHairStyleAsync(owner, m.StyleId, m.Revision))
                    {
                        Reply(m, HairReplyCode.Conflict);
                        break;
                    }
                    _prefs.RefreshCustomHairStyle(owner, m.StyleId, null);
                    StyleDeleted?.Invoke(m.StyleId);
                    Reply(m, HairReplyCode.Ok);
                    break;
                }
                case HairRequestKind.OwnPixels:
                case HairRequestKind.WorldPixels:
                {
                    if (!ValidHash(m.Hash) || m.StyleId == Guid.Empty)
                    {
                        Reply(m, HairReplyCode.Invalid);
                        break;
                    }
                    var world = m.Kind == HairRequestKind.WorldPixels;
                    if (world ? !Visible(player, m) : (await _db.GetHairStyleAsync(owner, m.StyleId))?.AssetHash != m.Hash)
                    {
                        Reply(m, HairReplyCode.Denied);
                        break;
                    }
                    if (!_assets.TryGetValue(m.Hash, out var bytes))
                    {
                        bytes = await _db.GetHairAssetAsync(m.Hash);
                        if (bytes == null || !HairPixelCodec.TryCanonicalize(bytes, out var canonical) || Hash(canonical) != m.Hash)
                        {
                            Reply(m, HairReplyCode.Unavailable);
                            break;
                        }
                        Remember(m.Hash, bytes = canonical);
                    }
                    if (world && !Visible(player, m))
                    {
                        Reply(m, HairReplyCode.Denied);
                        break;
                    }
                    Reply(m, HairReplyCode.Ok, pixels: bytes);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Custom hair operation {m.Kind} failed: {ex}");
            Reply(m, HairReplyCode.Unavailable);
        }
        finally
        {
            budget.Pending--;
            _active--;
            if (write)
                budget.Writing = false;
        }
    }

    private bool ValidBase(string id)
    {
        if (id.Length == 0)
            return true;
        if (!_markings.MarkingsByLayer(HumanoidVisualLayers.Hair).TryGetValue(id, out var proto))
            return false;
        return _markings.CanBeApplied("Human", Sex.Male, proto) || _markings.CanBeApplied("Human", Sex.Female, proto)
            || _markings.CanBeApplied("Human", Sex.Unsexed, proto);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool ValidHash(string hash) => hash.Length == 64 && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private void Remember(string hash, byte[] bytes)
    {
        if (!_assets.TryAdd(hash, bytes))
            return;
        _assetOrder.Enqueue(hash);
        if (_assetOrder.Count > 256)
            _assets.Remove(_assetOrder.Dequeue());
    }

    private bool Visible(ICommonSession player, MsgHairRequest m)
    {
        if (!m.MsgChannel.IsConnected || !TryGetEntity(new NetEntity(m.Head), out var head)
            || !TryGetEntity(new NetEntity(m.Body), out var body)
            || !TryComp<CustomHairAppearanceComponent>(head, out var style)
            || style.StyleId != m.StyleId || style.AssetHash != m.Hash || style.Revision <= 0
            || !TryComp<OrganComponent>(head, out var organ) || (organ.Body ?? head.Value) != body.Value
            || player.AttachedEntity == null || !TryComp(body, out TransformComponent? xform) || xform.MapUid == null)
            return false;
        var target = _xform.GetMapCoordinates(body.Value, xform);
        var requiredMask = MetaData(body.Value).VisibilityMask | MetaData(head.Value).VisibilityMask;
        return Near(player.AttachedEntity.Value) || player.ViewSubscriptions.Any(Near);

        bool Near(EntityUid viewer)
        {
            if (!TryComp(viewer, out TransformComponent? viewXform) || xform.MapID != viewXform.MapID)
                return false;
            TryComp<EyeComponent>(viewer, out var eye);
            var mask = (eye?.VisibilityMask ?? EyeComponent.DefaultVisibilityMask) | EyeComponent.DefaultVisibilityMask;
            if ((mask & requiredMask) != requiredMask)
                return false;
            var relative = _xform.GetWorldPosition(viewXform) - target.Position + (eye?.Offset ?? default);
            var range = _cfg.GetCVar(CVars.NetMaxUpdateRange) * 0.5f * MathF.Max(0.1f, eye?.PvsScale ?? 1f);
            return MathF.Abs(relative.X) <= range && MathF.Abs(relative.Y) <= range;
        }
    }

    internal void PublishAccess(ICommonSession session, bool canDraw)
    {
        _accessVersion++;
        if (session.Channel.IsConnected)
            session.Channel.SendMessage(new MsgHairReply { Kind = HairRequestKind.AccessChanged, Code = HairReplyCode.Ok,
                CanDraw = canDraw, AccessVersion = _accessVersion });
    }

    private static void Reply(MsgHairRequest m, HairReplyCode code, Guid? id = null, HairStyleInfo[]? styles = null, byte[]? pixels = null,
        bool canDraw = false, int version = 0)
    {
        if (!m.MsgChannel.IsConnected)
            return;
        m.MsgChannel.SendMessage(new MsgHairReply
        {
            Kind = m.Kind, Code = code, StyleId = id ?? m.StyleId, Hash = m.Hash, CanDraw = canDraw, AccessVersion = version,
            Styles = styles ?? Array.Empty<HairStyleInfo>(), Pixels = pixels ?? Array.Empty<byte>()
        });
    }
}
