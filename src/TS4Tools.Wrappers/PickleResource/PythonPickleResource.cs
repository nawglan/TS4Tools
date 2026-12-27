using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Versioned Python pickle stored in a package: the 12 ASCII bytes <c>version#NNNN</c>, then a pickle stream.
/// Type IDs: 0x1C99B344 (ANCH), 0xE2249422 (ACCH), 0x346CB93E (TDCH)
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for these types. 0x1C99B344 and 0xE2249422 are only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 64 (0x1C99B344 ANCH .bnry) and 245
/// (0xE2249422 UNKN .bnry); 0x346CB93E is not named anywhere in legacy. The tags ACCH and TDCH are TS4Tools names
/// from the game Python names AC_CACHE and TD_CACHE (TS4ToolsExtensionCorrections.txt and TS4ToolsExtensions.txt in
/// TS4Tools.Core).</para>
/// <para>The layout was verified against game data (all 3171 packages of a full install, 1448 resources):
/// 0x1C99B344 has 442 (2 empty; header versions 0001 in 36, 0002 in 404), 0xE2249422 has 754 (2 empty; 0003 in 2,
/// 0004 in 750) and 0x346CB93E has 252 (none empty; all 0001). Every non-empty resource is protocol 3 (<c>80 03</c>)
/// and ends on STOP at its last byte. Sizes run from 18 bytes to 4.9 MB. The GLOBAL names include
/// <c>_math.Transform</c>, <c>builtins.set</c>, <c>sims4.resources.Types</c> and
/// <c>interactions.constraints.Constraint</c>.</para>
/// <code>
/// char[12] "version#NNNN" (NNNN: four ASCII decimal digits),
/// pickle stream: PROTO (0x80) protocol, opcodes..., STOP ('.') as the last byte
/// </code>
/// <para>The wrapper validates the header and walks the pickle opcode stream with a table of argument sizes. It is a
/// structural walk only: no object is built and nothing is executed, so a hostile pickle cannot run code. The walk
/// must start with PROTO and end on STOP exactly at the last byte, and every argument must lie inside the data. The
/// original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// <para>Opcodes seen in game data (31): PROTO, STOP, MARK, NONE, NEWTRUE, NEWFALSE, BININT, BININT1, BININT2,
/// LONG1, BINFLOAT, BINUNICODE, EMPTY_DICT, EMPTY_LIST, EMPTY_TUPLE, TUPLE, TUPLE1, TUPLE2, TUPLE3, APPEND,
/// APPENDS, SETITEM, SETITEMS, BINGET, LONG_BINGET, BINPUT, LONG_BINPUT, GLOBAL, REDUCE, BUILD, NEWOBJ. The rest of
/// the protocol 0 to 3 set (the text opcodes INT, LONG, FLOAT, STRING, UNICODE, GET, PUT, PERSID, INST; POP,
/// POP_MARK, DUP, DICT, LIST, OBJ, BINPERSID, BINSTRING, SHORT_BINSTRING, LONG4, EXT1/2/4, BINBYTES,
/// SHORT_BINBYTES) and the protocol 4 opcodes (SHORT_BINUNICODE, BINUNICODE8, BINBYTES8, EMPTY_SET, ADDITEMS,
/// FROZENSET, NEWOBJ_EX, STACK_GLOBAL, MEMOIZE, FRAME) come from the Python pickle specification only. Protocol 5
/// opcodes and PROTO values other than 2 to 4 are refused.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class PythonPickleResource : TypedResource
{
    /// <summary>Type ID 0x1C99B344 (tag ANCH).</summary>
    public const uint AnchTypeId = 0x1C99B344;

    /// <summary>Type ID 0xE2249422 (tag ACCH, which legacy Extensions.txt gives as UNKN).</summary>
    public const uint E2249422TypeId = 0xE2249422;

    /// <summary>
    /// Type ID 0x346CB93E (tag TDCH, not named in legacy). The three constants are named <c>&lt;legacy tag or
    /// hex&gt;TypeId</c>; the leading X only makes this one a valid identifier.
    /// </summary>
    public const uint X346CB93ETypeId = 0x346CB93E;

    /// <summary>Highest pickle protocol whose opcodes the walk knows.</summary>
    public const int HighestProtocol = 4;

    private const int HeaderSize = 12; // "version#NNNN"
    private const byte ProtoOpcode = 0x80;
    private const byte StopOpcode = (byte)'.';

    private byte[] _raw = [];
    private IReadOnlyList<string> _globalNames = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The <c>NNNN</c> of the <c>version#NNNN</c> header (1 to 4 in game data); 0 when empty.</summary>
    public int FormatVersion { get; private set; }

    /// <summary>Protocol number from the PROTO opcode (3 in game data); 0 when empty.</summary>
    public int PickleProtocol { get; private set; }

    /// <summary>Length of the pickle stream after the 12-byte header; 0 when empty.</summary>
    public int PayloadLength { get; private set; }

    /// <summary>Number of opcodes in the pickle stream, PROTO and STOP included; 0 when empty.</summary>
    public int OpcodeCount { get; private set; }

    /// <summary>
    /// Distinct <c>module.name</c> strings of the GLOBAL opcodes, in first-seen order. Names pushed by STACK_GLOBAL
    /// (protocol 4) are not resolved, because that would need an evaluated stack.
    /// </summary>
    public IReadOnlyList<string> GlobalNames => _globalNames;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public PythonPickleResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize || !data[..8].SequenceEqual("version#"u8))
            throw new ResourceFormatException("Pickle resource does not start with 'version#NNNN'");

        int version = 0;
        for (int i = 8; i < HeaderSize; i++)
        {
            byte c = data[i];
            if (c is < (byte)'0' or > (byte)'9')
                throw new ResourceFormatException("Pickle resource version is not four decimal digits");
            version = version * 10 + (c - '0');
        }

        var pickle = data[HeaderSize..];
        if (pickle.Length < 3 || pickle[0] != ProtoOpcode)
            throw new ResourceFormatException("Pickle stream does not start with the PROTO opcode");
        int protocol = pickle[1];
        if (protocol is < 2 or > HighestProtocol)
            throw new ResourceFormatException($"Unsupported pickle protocol {protocol}");

        var globals = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int count = Walk(pickle, globals, seen);

        _raw = data.ToArray();
        FormatVersion = version;
        PickleProtocol = protocol;
        PayloadLength = pickle.Length;
        OpcodeCount = count;
        _globalNames = globals.AsReadOnly();
    }

    /// <summary>
    /// Walks the opcode stream without building objects. Each step consumes at least one byte, so the loop is
    /// bounded by the data length. Returns the number of opcodes.
    /// </summary>
    /// <remarks>Opcode argument layouts from the Python pickle specification (Lib/pickletools.py).</remarks>
    private static int Walk(ReadOnlySpan<byte> p, List<string> globals, HashSet<string> seen)
    {
        int pos = 0;
        int count = 0;
        while (pos < p.Length)
        {
            int opPos = pos;
            byte op = p[pos++];
            count++;
            switch (op)
            {
                case StopOpcode:
                    if (opPos != p.Length - 1)
                        throw new ResourceFormatException(
                            $"Pickle STOP at offset {opPos} is followed by {p.Length - 1 - opPos} more bytes");
                    return count;

                // No argument.
                case (byte)'(': // MARK
                case (byte)'0': // POP
                case (byte)'1': // POP_MARK
                case (byte)'2': // DUP
                case (byte)'N': // NONE
                case (byte)'R': // REDUCE
                case (byte)'a': // APPEND
                case (byte)'b': // BUILD
                case (byte)'d': // DICT
                case (byte)'l': // LIST
                case (byte)'s': // SETITEM
                case (byte)'t': // TUPLE
                case (byte)'Q': // BINPERSID
                case (byte)'}': // EMPTY_DICT
                case (byte)'e': // APPENDS
                case (byte)']': // EMPTY_LIST
                case (byte)'o': // OBJ
                case (byte)'u': // SETITEMS
                case (byte)')': // EMPTY_TUPLE
                case 0x81:      // NEWOBJ
                case 0x85:      // TUPLE1
                case 0x86:      // TUPLE2
                case 0x87:      // TUPLE3
                case 0x88:      // NEWTRUE
                case 0x89:      // NEWFALSE
                case 0x8F:      // EMPTY_SET (protocol 4)
                case 0x90:      // ADDITEMS (protocol 4)
                case 0x91:      // FROZENSET (protocol 4)
                case 0x92:      // NEWOBJ_EX (protocol 4)
                case 0x93:      // STACK_GLOBAL (protocol 4)
                case 0x94:      // MEMOIZE (protocol 4)
                    break;

                // Fixed-size argument.
                case (byte)'K': // BININT1
                case (byte)'h': // BINGET
                case (byte)'q': // BINPUT
                case ProtoOpcode:
                case 0x82:      // EXT1
                    pos = Skip(p, pos, 1, op);
                    break;
                case (byte)'M': // BININT2
                case 0x83:      // EXT2
                    pos = Skip(p, pos, 2, op);
                    break;
                case (byte)'J': // BININT
                case (byte)'j': // LONG_BINGET
                case (byte)'r': // LONG_BINPUT
                case 0x84:      // EXT4
                    pos = Skip(p, pos, 4, op);
                    break;
                case (byte)'G': // BINFLOAT
                    pos = Skip(p, pos, 8, op);
                    break;
                case 0x95:      // FRAME (protocol 4): uint64 frame length; the frame's opcodes follow inline
                    Require(p, pos, 8, op);
                    if (BinaryPrimitives.ReadUInt64LittleEndian(p[pos..]) > (ulong)(p.Length - pos - 8))
                        throw new ResourceFormatException($"Pickle FRAME at offset {opPos} is longer than the data");
                    pos += 8;
                    break;

                // Newline-terminated text argument.
                case (byte)'F': // FLOAT
                case (byte)'I': // INT
                case (byte)'L': // LONG
                case (byte)'P': // PERSID
                case (byte)'S': // STRING
                case (byte)'V': // UNICODE
                case (byte)'g': // GET
                case (byte)'p': // PUT
                    pos = SkipLine(p, pos, op, out _);
                    break;
                case (byte)'c': // GLOBAL: module\n name\n
                {
                    pos = SkipLine(p, pos, op, out var module);
                    pos = SkipLine(p, pos, op, out var name);
                    string full = Encoding.UTF8.GetString(module) + "." + Encoding.UTF8.GetString(name);
                    if (seen.Add(full))
                        globals.Add(full);
                    break;
                }
                case (byte)'i': // INST: module\n name\n
                    pos = SkipLine(p, pos, op, out _);
                    pos = SkipLine(p, pos, op, out _);
                    break;

                // Length-prefixed argument.
                case (byte)'U': // SHORT_BINSTRING
                case (byte)'C': // SHORT_BINBYTES (protocol 3)
                case 0x8A:      // LONG1
                case 0x8C:      // SHORT_BINUNICODE (protocol 4)
                    Require(p, pos, 1, op);
                    pos = Skip(p, pos + 1, p[pos], op);
                    break;
                case (byte)'T': // BINSTRING (signed length)
                case 0x8B:      // LONG4 (signed length)
                {
                    Require(p, pos, 4, op);
                    int len = BinaryPrimitives.ReadInt32LittleEndian(p[pos..]);
                    if (len < 0)
                        throw new ResourceFormatException($"Pickle opcode 0x{op:X2} has a negative length {len}");
                    pos = Skip(p, pos + 4, len, op);
                    break;
                }
                case (byte)'X': // BINUNICODE
                case (byte)'B': // BINBYTES (protocol 3)
                {
                    Require(p, pos, 4, op);
                    uint len = BinaryPrimitives.ReadUInt32LittleEndian(p[pos..]);
                    pos = SkipLong(p, pos + 4, len, op);
                    break;
                }
                case 0x8D:      // BINUNICODE8 (protocol 4)
                case 0x8E:      // BINBYTES8 (protocol 4)
                {
                    Require(p, pos, 8, op);
                    ulong len = BinaryPrimitives.ReadUInt64LittleEndian(p[pos..]);
                    pos = SkipLong(p, pos + 8, len, op);
                    break;
                }

                default:
                    throw new ResourceFormatException($"Unknown pickle opcode 0x{op:X2} at offset {opPos}");
            }
        }

        throw new ResourceFormatException("Pickle stream ends without a STOP opcode");
    }

    private static void Require(ReadOnlySpan<byte> p, int pos, int size, byte op)
    {
        if (size > p.Length - pos)
            throw new ResourceFormatException($"Pickle opcode 0x{op:X2} argument is truncated");
    }

    private static int Skip(ReadOnlySpan<byte> p, int pos, int size, byte op)
    {
        Require(p, pos, size, op);
        return pos + size;
    }

    private static int SkipLong(ReadOnlySpan<byte> p, int pos, ulong size, byte op)
    {
        if (pos > p.Length || size > (ulong)(p.Length - pos))
            throw new ResourceFormatException($"Pickle opcode 0x{op:X2} argument is truncated");
        return pos + (int)size;
    }

    private static int SkipLine(ReadOnlySpan<byte> p, int pos, byte op, out ReadOnlySpan<byte> line)
    {
        int nl = p[pos..].IndexOf((byte)'\n');
        if (nl < 0)
            throw new ResourceFormatException($"Pickle opcode 0x{op:X2} text argument has no line end");
        line = p.Slice(pos, nl);
        return pos + nl + 1;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
