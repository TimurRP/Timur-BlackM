using System.IO;
using System.Text;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.CustomHair;

public enum HairRequestKind : byte
{
    List,
    Save,
    Delete,
    OwnPixels,
    WorldPixels,
    AccessChanged,
    ModeratedRemoval,
}

public enum HairReplyCode : byte
{
    Ok,
    Invalid,
    Limited,
    Denied,
    Conflict,
    Unavailable,
}

public abstract class HairWireMessage : NetMessage
{
    public const int PacketLimit = 2304;
    public const int NameLimit = 48;
    public const int BaseLimit = 80;
    private static readonly Encoding WireEncoding = Encoding.UTF8;
    public override MsgGroups MsgGroup => MsgGroups.Command;

    protected static void Need(NetIncomingMessage b, int n)
    {
        if (n < 0 || (b.Position & 7) != 0 || b.LengthBits - b.Position < n * 8)
            throw new InvalidDataException("Invalid hair message length.");
    }

    protected static void Start(NetIncomingMessage b)
    {
        if (b.LengthBits - b.Position > PacketLimit * 8)
            throw new InvalidDataException("Hair message too large.");
        Need(b, 1);
    }

    protected static void End(NetIncomingMessage b)
    {
        if (b.LengthBits != b.Position)
            throw new InvalidDataException("Trailing hair data.");
    }

    protected static string ReadText(NetIncomingMessage b, int max)
    {
        Need(b, 1);
        var n = b.ReadByte();
        if (n > max)
            throw new InvalidDataException("Hair text too long.");
        Need(b, n);
        var text = WireEncoding.GetString(b.ReadBytes(n));
        if (text.Contains('\uFFFD'))
            throw new InvalidDataException("Invalid UTF-8 in hair text.");
        return text;
    }

    protected static void WriteText(NetOutgoingMessage b, string s, int max)
    {
        var n = WireEncoding.GetByteCount(s);
        if (n > max)
            throw new ArgumentException("Hair text too long.");
        b.Write((byte)n);
        if (n != 0)
            b.Write(WireEncoding.GetBytes(s));
    }

    protected static Guid ReadId(NetIncomingMessage b)
    {
        Need(b, 16);
        return new Guid(b.ReadBytes(16));
    }

    protected static byte[] ReadPixels(NetIncomingMessage b)
    {
        var bits = b.LengthBits - b.Position;
        var n = (int)(bits / 8);
        if ((bits & 7) != 0 || n is < HairPixelCodec.MinLength or > HairPixelCodec.MaxLength)
            throw new InvalidDataException("Invalid hair payload size.");
        return b.ReadBytes(n);
    }
}

public sealed class MsgHairRequest : HairWireMessage
{
    public HairRequestKind Kind;
    public Guid StyleId;
    public int Revision;
    public int Body;
    public int Head;
    public string Name = string.Empty;
    public string BaseMarking = string.Empty;
    public string Hash = string.Empty;
    public byte[] Pixels = Array.Empty<byte>();

    public override void ReadFromBuffer(NetIncomingMessage b, IRobustSerializer serializer)
    {
        Start(b);
        Kind = (HairRequestKind)b.ReadByte();
        if (Kind != HairRequestKind.List)
            StyleId = ReadId(b);
        switch (Kind)
        {
            case HairRequestKind.List:
                break;
            case HairRequestKind.Save:
                Need(b, 4);
                Revision = b.ReadInt32();
                Name = ReadText(b, NameLimit);
                BaseMarking = ReadText(b, BaseLimit);
                Pixels = ReadPixels(b);
                break;
            case HairRequestKind.Delete:
                Need(b, 4);
                Revision = b.ReadInt32();
                break;
            case HairRequestKind.WorldPixels:
                Need(b, 8);
                Body = b.ReadInt32();
                Head = b.ReadInt32();
                goto case HairRequestKind.OwnPixels;
            case HairRequestKind.OwnPixels:
                Hash = ReadText(b, 64);
                break;
            default:
                throw new InvalidDataException("Unknown hair request.");
        }
        End(b);
    }

    public override void WriteToBuffer(NetOutgoingMessage b, IRobustSerializer serializer)
    {
        b.Write((byte)Kind);
        if (Kind != HairRequestKind.List)
            b.Write(StyleId.ToByteArray());
        switch (Kind)
        {
            case HairRequestKind.Save:
                b.Write(Revision);
                WriteText(b, Name, NameLimit);
                WriteText(b, BaseMarking, BaseLimit);
                b.Write(Pixels);
                break;
            case HairRequestKind.Delete:
                b.Write(Revision);
                break;
            case HairRequestKind.WorldPixels:
                b.Write(Body);
                b.Write(Head);
                goto case HairRequestKind.OwnPixels;
            case HairRequestKind.OwnPixels:
                WriteText(b, Hash, 64);
                break;
        }
    }
}

public sealed class MsgHairReply : HairWireMessage
{
    public HairRequestKind Kind;
    public HairReplyCode Code;
    public bool CanDraw;
    public int AccessVersion;
    public Guid StyleId;
    public string Hash = string.Empty;
    public HairStyleInfo[] Styles = Array.Empty<HairStyleInfo>();
    public byte[] Pixels = Array.Empty<byte>();

    public override void ReadFromBuffer(NetIncomingMessage b, IRobustSerializer serializer)
    {
        Start(b);
        Need(b, 2);
        Kind = (HairRequestKind)b.ReadByte();
        Code = (HairReplyCode)b.ReadByte();
        StyleId = ReadId(b);
        if (Code == HairReplyCode.Ok && Kind is (HairRequestKind.List or HairRequestKind.AccessChanged))
        {
            Need(b, 5);
            CanDraw = b.ReadByte() == 1;
            AccessVersion = b.ReadInt32();
        }
        if (Kind is HairRequestKind.OwnPixels or HairRequestKind.WorldPixels)
        {
            Hash = ReadText(b, 64);
            if (Code == HairReplyCode.Ok)
                Pixels = ReadPixels(b);
        }
        else if (Kind == HairRequestKind.List && Code == HairReplyCode.Ok)
        {
            Need(b, 1);
            var n = b.ReadByte();
            if (n > 8)
                throw new InvalidDataException("Invalid hair library size.");
            Styles = new HairStyleInfo[n];
            for (var i = 0; i < n; i++)
            {
                var id = ReadId(b);
                Need(b, 4);
                var rev = b.ReadInt32();
                Styles[i] = new HairStyleInfo(id, ReadText(b, NameLimit), ReadText(b, BaseLimit), ReadText(b, 64), rev);
            }
        }
        End(b);
    }

    public override void WriteToBuffer(NetOutgoingMessage b, IRobustSerializer serializer)
    {
        b.Write((byte)Kind);
        b.Write((byte)Code);
        b.Write(StyleId.ToByteArray());
        if (Code == HairReplyCode.Ok && Kind is (HairRequestKind.List or HairRequestKind.AccessChanged))
        {
            b.Write((byte)(CanDraw ? 1 : 0));
            b.Write(AccessVersion);
        }
        if (Kind is HairRequestKind.OwnPixels or HairRequestKind.WorldPixels)
        {
            WriteText(b, Hash, 64);
            if (Code == HairReplyCode.Ok)
                b.Write(Pixels);
        }
        else if (Kind == HairRequestKind.List && Code == HairReplyCode.Ok)
        {
            b.Write((byte)Styles.Length);
            foreach (var style in Styles)
            {
                b.Write(style.Id.ToByteArray());
                b.Write(style.Revision);
                WriteText(b, style.Name, NameLimit);
                WriteText(b, style.BaseMarking, BaseLimit);
                WriteText(b, style.AssetHash, 64);
            }
        }
    }
}
