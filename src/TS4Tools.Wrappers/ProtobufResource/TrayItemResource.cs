using TS4Tools.Resources;

namespace TS4Tools.Wrappers.ProtobufResource;

/// <summary>
/// Tray item metadata (<c>TRAY</c>, <c>.trayitem</c>): an 8-byte header followed by one protobuf message that
/// Sims4Studio calls <c>TrayMetadata</c>.
/// Type ID: 0x2A8A5E22
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 79 (0x2A8A5E22 TRAY .trayitem), and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 38-41 map the tray file extensions
/// (<c>trayitem</c>, <c>blueprint</c>, <c>bpi</c>, <c>householdbinary</c>) to their types.</para>
/// <para>The layout was verified against every resource of this type in the game install (101 resources in 17
/// packages): 100 have the header below with <c>U1</c> = 0 and a declared length equal to the resource length minus 8,
/// and the message parses as protobuf in all 100; one (in Delta/EP20/ClientDeltaBuild0.package) is empty.</para>
/// <code>
/// uint32 U1 (0), uint32 messageLength (= resource length - 8), byte[messageLength] TrayMetadata (protobuf)
/// </code>
/// <para>There is no schema to cite: the protobuf message is checked for well-formed wire format by
/// <see cref="ProtobufWireReader"/> and exposed as <see cref="Fields"/>. The names <c>U1</c> and <c>TrayMetadata</c>
/// come from a Sims4Studio JSON export of <c>2A8A5E22:00000001:0275FA44B0F3D320</c>. Only the fields whose values match
/// that export for the same key get a property: field 1 is <c>id</c> (it equals the instance in all 100 game
/// resources) and field 4 is <c>name</c> ("L'Amour"). Other fields have no names here.</para>
/// <para>A non-zero <c>U1</c> is refused because no game resource has one. The original bytes are kept and written
/// back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class TrayItemResource : TypedResource
{
    /// <summary>Type ID for tray item metadata.</summary>
    public const uint TypeId = 0x2A8A5E22;

    private const int HeaderSize = 8; // U1 + message length

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>First header word (Sims4Studio's <c>U1</c>); 0 in all game data.</summary>
    public uint U1 { get; private set; }

    /// <summary>Declared length of the protobuf message; equals the resource length minus 8.</summary>
    public uint MessageLength { get; private set; }

    /// <summary>The protobuf message bytes (Sims4Studio's <c>TrayMetadata</c>); empty when the resource is empty.</summary>
    public ReadOnlyMemory<byte> Message => _raw.Length == 0 ? ReadOnlyMemory<byte>.Empty : _raw.AsMemory(HeaderSize);

    /// <summary>Top-level protobuf fields of <see cref="Message"/>; offsets are relative to <see cref="Message"/>.</summary>
    public IReadOnlyList<ProtobufField> Fields { get; private set; } = [];

    /// <summary>Field 1 (<c>id</c>): the tray item id, equal to the resource instance in game data; null when absent.</summary>
    public ulong? Id { get; private set; }

    /// <summary>Field 4 (<c>name</c>): the display name of the tray item; null when absent.</summary>
    public string? Name { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public TrayItemResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"Tray item data is {data.Length} bytes, shorter than its 8-byte header");

        uint u1 = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (u1 != 0)
            throw new ResourceFormatException($"Tray item header word U1 is {u1}; only 0 is known");

        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (declared != (uint)(data.Length - HeaderSize))
            throw new ResourceFormatException(
                $"Tray item declares a {declared}-byte message but {data.Length - HeaderSize} bytes follow the header");

        var message = data[HeaderSize..];
        var fields = ProtobufWireReader.ReadFields(message);
        ulong? id = ProtobufWireReader.GetVarint(fields, 1, "Tray item id");
        var nameField = ProtobufWireReader.GetLengthDelimited(fields, 4, "Tray item name");
        string? name = nameField is { } nf ? Encoding.UTF8.GetString(nf.Slice(message)) : null;

        _raw = data.ToArray();
        U1 = u1;
        MessageLength = declared;
        Fields = fields;
        Id = id;
        Name = name;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
