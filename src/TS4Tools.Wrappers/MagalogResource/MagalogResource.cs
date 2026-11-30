// Source: legacy s4pi has no wrapper for type 0xB91E18DB. legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt line 202 names it (0xB91E18DB UNKN .bnry) and nothing else. The layout below comes from a survey of
// every resource of the type in the game install (2,840 resources in 94 packages), not from legacy code.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>A 3-float vector (a protobuf message with fixed32 fields 1 to 3).</summary>
/// <param name="X">Field 1.</param>
/// <param name="Y">Field 2.</param>
/// <param name="Z">Field 3.</param>
public readonly record struct MagalogVector3(float X, float Y, float Z);

/// <summary>A quaternion (a protobuf message with fixed32 fields 1 to 4).</summary>
/// <param name="X">Field 1.</param>
/// <param name="Y">Field 2.</param>
/// <param name="Z">Field 3.</param>
/// <param name="W">Field 4.</param>
public readonly record struct MagalogQuaternion(float X, float Y, float Z, float W);

/// <summary>A pair of 64-bit values of the compact tail of a magalog (meaning not established).</summary>
/// <param name="Unknown1">First value.</param>
/// <param name="Unknown2">Second value.</param>
public readonly record struct MagalogTailPair(ulong Unknown1, ulong Unknown2);

/// <summary>
/// One placed object of a magalog (a record of the second protobuf message). Fields without a plain meaning are
/// <c>UnknownN</c>, where N is the protobuf field number.
/// </summary>
/// <remarks>
/// All names are inferred from the data; no export or source names them. A field that is absent in the message has the
/// value 0 (or null for the two optional fields). Every record in game data has fields 1, 3, 5, 6, 7, 9, 10, 11, 13,
/// 14, 15 and 16.
/// </remarks>
/// <param name="ObjectId">Field 1: an id of the object inside the set (a large runtime-looking number, not a resource id).</param>
/// <param name="Position">Field 3, sub-field 1: where the object is placed.</param>
/// <param name="Rotation">Field 3, sub-field 2: the rotation as a unit quaternion.</param>
/// <param name="Unknown5">Field 5 (0 in game data).</param>
/// <param name="ParentObjectId">Field 6: the <see cref="ObjectId"/> of another object of the same magalog, or 0 for none.</param>
/// <param name="Unknown7">Field 7: non-zero exactly when <see cref="ParentObjectId"/> is; perhaps a slot name hash.</param>
/// <param name="Unknown9">Field 9: a small enum (0 to 9 in game data).</param>
/// <param name="Unknown10">Field 10: a small enum (0, 1 or 6 in game data).</param>
/// <param name="Unknown11">Field 11: a 64-bit value, 0 in most records; perhaps a hash.</param>
/// <param name="Unknown12">Field 12: an optional vector (present in 356 of 51,661 records; looks like a tint).</param>
/// <param name="Unknown13">Field 13: a float from 0.5 to 3.0, 1.0 in nearly all records (perhaps a scale).</param>
/// <param name="Unknown14">Field 14: a float from 0.0 to 1.0, 1.0 in nearly all records.</param>
/// <param name="DefinitionInstance">
/// Field 15: the instance of the object to place. It is the instance of a game resource of type 0xC0DB5AE7, 0x319E4F1D or
/// 0x3C2A8647, and equals the instance of an entry of <see cref="MagalogResource.Links"/> in most cases.
/// </param>
/// <param name="Unknown16">Field 16: a 32-bit value, 0 in most records.</param>
/// <param name="Unknown19">Field 19: an optional enum (1, 2, 4 or 6 in game data).</param>
public sealed record MagalogObject(
    ulong ObjectId,
    MagalogVector3 Position,
    MagalogQuaternion Rotation,
    uint Unknown5,
    ulong ParentObjectId,
    uint Unknown7,
    uint Unknown9,
    uint Unknown10,
    ulong Unknown11,
    MagalogVector3? Unknown12,
    float Unknown13,
    float Unknown14,
    ulong DefinitionInstance,
    uint Unknown16,
    uint? Unknown19);

/// <summary>
/// Magalog (<c>0xB91E18DB</c>, <c>.bnry</c> in Extensions.txt): a pre-built group of placed objects (a room or styled
/// look) that a catalog set item places in one go. Sims4Studio calls the type <c>MagalogResource</c>.
/// Type ID: 0xB91E18DB
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 202 (0xB91E18DB UNKN .bnry). The layout
/// comes from a survey of every resource of the type in the game install: 2,840 resources in 94 packages. Every byte
/// of all of them is accounted for by the layout below, except the content of the opaque tail blob.</para>
/// <para><see cref="CatalogResource.ObjectCatalogSetResource.MagalogRef"/> points at this type (Sims4Studio's
/// <c>MagalogResource</c>). The survey did not follow that reference to a magalog, so the link is known only from the
/// field's name.</para>
/// <para>All integers are little-endian. <c>LP(x)</c> is a uint32 length followed by that many bytes of the protobuf
/// message x. Message <c>A</c> is a list of resource keys and message <c>B</c> is a list of placed objects.</para>
/// <code>
/// versions 8, 9, 10:  uint32 version, LP(B), LP(A), Tail
/// version 11:         uint32 version, uint32 k, LP(B), LP(A), Tail
/// version 13:         uint32 version, LP(A), uint32 k, LP(B), Tail
/// versions 14, 15:    uint32 version, LP(A), uint32 k, float32 f, LP(B), Tail
/// </code>
/// <para>The names <c>k</c> and <c>f</c> are inferred. <c>k</c> is 0 or 2 and decides the tail: with <c>k</c> = 2 the
/// tail is the compact form, with <c>k</c> = 0 it is an opaque blob. Versions 8 to 10 have no <c>k</c>; their tail is
/// always the blob. <c>f</c> is 3.0 in all version 14 and nearly all version 15 resources and 5.0 in 42 version 15
/// resources.</para>
/// <code>
/// Tail, version 13, 14, 15:  uint32 1, uint32 N, uint64 ids[N], then (k = 2) Compact or (k = 0) blob
/// Tail, version 11, k = 2:   Compact
/// Tail, other:               blob
/// Compact:                   uint32 1, uint32 M, { uint64, uint64 } pairs[M], uint32 0   (ends the resource)
/// </code>
/// <para>The blob is not decoded: it holds resource references and small tables whose grammar is not known. It is kept
/// as raw bytes in <see cref="TailBlob"/>.</para>
/// <para>Message A: <c>repeated A1 (field 1)</c> with <c>A1 { uint32 type = 1; uint32 group = 2; uint64 instance = 3; }</c>,
/// exposed as <see cref="Links"/> resource keys. Message B: <c>optional uint64 field 1</c> (0 in game data) and
/// <c>repeated B2 (field 2)</c>, exposed as <see cref="Objects"/>; see <see cref="MagalogObject"/> for the fields.
/// Every message in game data has minimal varints, ascending field numbers and no unknown fields, but the wrapper does
/// not check that: like the other protobuf wrappers it ignores a field it does not know and refuses a known field with
/// the wrong wire type.</para>
/// <para>All names are inferred from the data. Nothing in the survey names a field, so a value gets a meaning-based name
/// only where the data shows it (position, rotation, parent object id, definition instance, resource keys) and
/// <c>UnknownN</c> otherwise.</para>
/// <para>Only versions 8, 9, 10, 11, 13, 14 and 15 are read; version 12 does not occur in game data and is refused,
/// like any other version. The wrapper also refuses a length that runs past the data, a <c>k</c> other than 0 or 2, a
/// compact tail that does not fit exactly, and more than 65,535 links or objects (the game has at most 64 and 184). The
/// original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class MagalogResource : TypedResource
{
    /// <summary>Type ID for magalog resources.</summary>
    public const uint TypeId = 0xB91E18DB;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 15;

    /// <summary>Largest count of links, objects, ids or pairs the wrapper accepts (the game has at most 184).</summary>
    public const int MaxCount = 65535;

    /// <summary>Largest resource the wrapper reads (the game's largest is 71,575 bytes).</summary>
    public const int MaxResourceSize = 16 * 1024 * 1024;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. Version 12 does not occur in game data and has no known
    /// layout, so it is refused with the others.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [8, 9, 10, 11, 13, 14, 15];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (8, 9, 10, 11, 13, 14 or 15); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// The word that the survey calls <c>k</c> (0 or 2): 2 exactly when the tail is the compact form. Null in versions
    /// 8 to 10, which have none, and when empty.
    /// </summary>
    public uint? K { get; private set; }

    /// <summary>The float that the survey calls <c>f</c> (3.0 or 5.0 in game data), versions 14 and 15 only; otherwise null.</summary>
    public float? F { get; private set; }

    /// <summary>Message A: the resource keys that the object set references, in file order.</summary>
    public IReadOnlyList<ResourceKey> Links { get; private set; } = [];

    /// <summary>Field 1 of message B (0 in game data), or null when absent. Meaning not established.</summary>
    public ulong? ObjectsUnknown1 { get; private set; }

    /// <summary>Message B: the placed objects, in file order.</summary>
    public IReadOnlyList<MagalogObject> Objects { get; private set; } = [];

    /// <summary>
    /// Versions 13 to 15: the 64-bit values (0 to 13 in game data) that precede the tail form; they look like object
    /// definition instance ids. Empty in other versions.
    /// </summary>
    public IReadOnlyList<ulong> TailIds { get; private set; } = [];

    /// <summary>True when the tail is the compact counted form (<see cref="K"/> is 2); false for the opaque blob.</summary>
    public bool HasCompactTail { get; private set; }

    /// <summary>The pairs of the compact tail (0 to 6 in game data); empty unless <see cref="HasCompactTail"/>.</summary>
    public IReadOnlyList<MagalogTailPair> TailPairs { get; private set; } = [];

    /// <summary>The opaque tail blob, not decoded; empty when <see cref="HasCompactTail"/>.</summary>
    public ReadOnlyMemory<byte> TailBlob { get; private set; } = ReadOnlyMemory<byte>.Empty;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public MagalogResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length > MaxResourceSize)
            throw new ResourceFormatException($"Magalog data is {data.Length} bytes, more than the limit of {MaxResourceSize}");

        var reader = new BoundedSpanReader(data, "Magalog");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Magalog", version, MaxSupportedVersion);

        uint? k = null;
        float? f = null;
        ReadOnlySpan<byte> a, b;
        if (version <= 10)
        {
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 11)
        {
            k = ReadK(ref reader);
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 13)
        {
            a = ReadBlock(ref reader, "A");
            k = ReadK(ref reader);
            b = ReadBlock(ref reader, "B");
        }
        else
        {
            a = ReadBlock(ref reader, "A");
            k = ReadK(ref reader);
            f = reader.ReadSingle();
            b = ReadBlock(ref reader, "B");
        }

        var links = ReadLinks(a);
        ulong? bUnknown1 = ReadObjects(b, out var objects);

        ulong[] ids = [];
        if (version >= 13)
        {
            ExpectOne(ref reader, "tail id list");
            int n = reader.CheckCount(reader.ReadUInt32(), 8, "tail ids");
            CheckCap(n, "tail ids");
            ids = new ulong[n];
            for (int i = 0; i < n; i++)
                ids[i] = reader.ReadUInt64();
        }

        bool compact = k == 2;
        MagalogTailPair[] pairs = [];
        int blobOffset = reader.Position;
        if (compact)
        {
            ExpectOne(ref reader, "compact tail");
            int m = reader.CheckCount(reader.ReadUInt32(), 16, "tail pairs");
            CheckCap(m, "tail pairs");
            pairs = new MagalogTailPair[m];
            for (int i = 0; i < m; i++)
                pairs[i] = new MagalogTailPair(reader.ReadUInt64(), reader.ReadUInt64());
            uint terminator = reader.ReadUInt32();
            if (terminator != 0)
                throw new ResourceFormatException($"Magalog: the compact tail ends with {terminator}, expected 0");
            reader.ExpectEnd();
        }

        var raw = data.ToArray();
        _raw = raw;
        Version = version;
        K = k;
        F = f;
        Links = links;
        ObjectsUnknown1 = bUnknown1;
        Objects = objects;
        TailIds = ids;
        HasCompactTail = compact;
        TailPairs = pairs;
        TailBlob = compact ? ReadOnlyMemory<byte>.Empty : raw.AsMemory(blobOffset);
    }

    private static ReadOnlySpan<byte> ReadBlock(scoped ref BoundedSpanReader reader, string name)
    {
        uint length = reader.ReadUInt32();
        int count = reader.CheckCount(length, 1, $"bytes in message {name}");
        return reader.ReadSpan(count);
    }

    private static uint ReadK(ref BoundedSpanReader reader)
    {
        uint k = reader.ReadUInt32();
        if (k != 0 && k != 2)
            throw new ResourceFormatException($"Magalog: the word k is {k}; only 0 and 2 are known");
        return k;
    }

    private static void ExpectOne(ref BoundedSpanReader reader, string what)
    {
        uint one = reader.ReadUInt32();
        if (one != 1)
            throw new ResourceFormatException($"Magalog: the {what} starts with {one}, expected 1");
    }

    private static void CheckCap(int count, string what)
    {
        if (count > MaxCount)
            throw new ResourceFormatException($"Magalog: {count} {what} is more than the limit of {MaxCount}");
    }

    private static ResourceKey[] ReadLinks(ReadOnlySpan<byte> message)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        var links = new List<ResourceKey>();
        foreach (var field in fields)
        {
            if (field.Number != 1)
                continue;
            RequireMessage(field, "link");
            CheckCap(links.Count + 1, "links");
            var entry = ProtobufWireReader.ReadFields(field.Slice(message));
            uint type = ToUInt32(ProtobufWireReader.GetVarint(entry, 1, "Magalog link type"), "link type");
            uint group = ToUInt32(ProtobufWireReader.GetVarint(entry, 2, "Magalog link group"), "link group");
            ulong instance = ProtobufWireReader.GetVarint(entry, 3, "Magalog link instance") ?? 0;
            links.Add(new ResourceKey(type, group, instance));
        }

        return [.. links];
    }

    private static ulong? ReadObjects(ReadOnlySpan<byte> message, out MagalogObject[] objects)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        var list = new List<MagalogObject>();
        foreach (var field in fields)
        {
            if (field.Number != 2)
                continue;
            RequireMessage(field, "object");
            CheckCap(list.Count + 1, "objects");
            list.Add(ReadObject(field.Slice(message)));
        }

        objects = [.. list];
        return ProtobufWireReader.GetVarint(fields, 1, "Magalog objects field 1");
    }

    private static MagalogObject ReadObject(ReadOnlySpan<byte> message)
    {
        var f = ProtobufWireReader.ReadFields(message);
        var position = default(MagalogVector3);
        var rotation = default(MagalogQuaternion);
        if (ProtobufWireReader.GetLengthDelimited(f, 3, "Magalog object transform") is { } tf)
        {
            var tmsg = tf.Slice(message);
            var tfields = ProtobufWireReader.ReadFields(tmsg);
            if (ProtobufWireReader.GetLengthDelimited(tfields, 1, "Magalog position") is { } pf)
            {
                var v = ProtobufWireReader.ReadFields(pf.Slice(tmsg));
                position = new MagalogVector3(Float(v, 1), Float(v, 2), Float(v, 3));
            }

            if (ProtobufWireReader.GetLengthDelimited(tfields, 2, "Magalog rotation") is { } rf)
            {
                var q = ProtobufWireReader.ReadFields(rf.Slice(tmsg));
                rotation = new MagalogQuaternion(Float(q, 1), Float(q, 2), Float(q, 3), Float(q, 4));
            }
        }

        MagalogVector3? unknown12 = null;
        if (ProtobufWireReader.GetLengthDelimited(f, 12, "Magalog object field 12") is { } f12)
        {
            var v = ProtobufWireReader.ReadFields(f12.Slice(message));
            unknown12 = new MagalogVector3(Float(v, 1), Float(v, 2), Float(v, 3));
        }

        ulong? u19 = ProtobufWireReader.GetVarint(f, 19, "Magalog object field 19");
        return new MagalogObject(
            Varint(f, 1),
            position,
            rotation,
            ToUInt32(Varint(f, 5), "object field 5"),
            Varint(f, 6),
            ToUInt32(Varint(f, 7), "object field 7"),
            ToUInt32(Varint(f, 9), "object field 9"),
            ToUInt32(Varint(f, 10), "object field 10"),
            Varint(f, 11),
            unknown12,
            Float(f, 13),
            Float(f, 14),
            Varint(f, 15),
            ToUInt32(Varint(f, 16), "object field 16"),
            u19 is null ? null : ToUInt32(u19, "object field 19"));
    }

    private static ulong Varint(IReadOnlyList<ProtobufField> fields, int number) =>
        ProtobufWireReader.GetVarint(fields, number, $"Magalog object field {number}") ?? 0;

    private static float Float(IReadOnlyList<ProtobufField> fields, int number)
    {
        var field = ProtobufWireReader.FindLast(fields, number);
        if (field is null)
            return 0f;
        if (field.Value.WireType != ProtobufWireType.Fixed32)
            throw new ResourceFormatException(
                $"Magalog float (field {number}) has wire type {field.Value.WireType}, expected Fixed32");
        return BitConverter.UInt32BitsToSingle((uint)field.Value.Value);
    }

    private static void RequireMessage(ProtobufField field, string what)
    {
        if (field.WireType != ProtobufWireType.LengthDelimited)
            throw new ResourceFormatException(
                $"Magalog {what} (field {field.Number}) has wire type {field.WireType}, expected LengthDelimited");
    }

    private static uint ToUInt32(ulong? value, string what)
    {
        if (value is null)
            return 0;
        if (value > uint.MaxValue)
            throw new ResourceFormatException($"Magalog {what} is {value}, which does not fit in 32 bits");
        return (uint)value.Value;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
