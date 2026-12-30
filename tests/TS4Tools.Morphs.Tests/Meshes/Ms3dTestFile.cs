namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>
/// Builds MS3D files byte by byte from the layout of the format (legacy_references/TS4MorphMaker/src/MS3D.cs lines
/// 236-341 give the read order, the nested readers the fields), with no use of Ms3dWriter. Each field that a test
/// patches or whose offset a test expects has a named mark.
/// </summary>
internal sealed class Ms3dTestFile
{
    private readonly List<byte> _bytes = [];

    /// <summary>The offset of each named field.</summary>
    public Dictionary<string, int> Marks { get; } = [];

    /// <summary>The offsets where the file may end: the start of each optional section, and the end.</summary>
    public List<int> Boundaries { get; } = [];

    public byte[] Bytes => [.. _bytes];

    public int Position => _bytes.Count;

    public Ms3dTestFile Mark(string name)
    {
        Marks[name] = _bytes.Count;
        return this;
    }

    public Ms3dTestFile U8(byte value)
    {
        _bytes.Add(value);
        return this;
    }

    public Ms3dTestFile I8(sbyte value) => U8((byte)value);

    public Ms3dTestFile U16(ushort value)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, value);
        return Raw(b);
    }

    public Ms3dTestFile I32(int value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, value);
        return Raw(b);
    }

    public Ms3dTestFile U32(uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, value);
        return Raw(b);
    }

    public Ms3dTestFile F32(params float[] values)
    {
        Span<byte> b = stackalloc byte[4];
        foreach (float value in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(b, value);
            Raw(b);
        }

        return this;
    }

    public Ms3dTestFile Raw(ReadOnlySpan<byte> value)
    {
        foreach (byte b in value)
            _bytes.Add(b);
        return this;
    }

    /// <summary>A fixed text field: the UTF-8 bytes, then NUL bytes up to the size.</summary>
    public Ms3dTestFile Text(string value, int size)
    {
        byte[] text = Encoding.UTF8.GetBytes(value);
        if (text.Length > size)
            throw new ArgumentException("text too long", nameof(value));
        Raw(text);
        return Raw(new byte[size - text.Length]);
    }

    /// <summary>A comment: index, byte length, bytes.</summary>
    public Ms3dTestFile Comment(int index, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return I32(index).I32(bytes.Length).Raw(bytes);
    }

    /// <summary>The name of the group: "body", a NUL, then bytes that a C string does not see.</summary>
    public static readonly byte[] GroupRawName = MakeGroupName();

    private static byte[] MakeGroupName()
    {
        var name = new byte[32];
        "body\0junk"u8.CopyTo(name);
        return name;
    }

    /// <summary>
    /// A file with every section: 3 vertices, 1 triangle, 1 group, 1 material, 2 joints with key frames, comments
    /// of each kind and a model comment, vertex extras of <paramref name="vertexExtraSubversion"/>, joint colours
    /// and the model extra.
    /// </summary>
    public static Ms3dTestFile Full(int vertexExtraSubversion = 3)
    {
        var f = new Ms3dTestFile();
        f.Mark("id").Raw("MS3D000000"u8).Mark("version").I32(4);

        f.Mark("vertexCount").U16(3).Mark("vertices");
        f.U8(1).F32(1f, 2f, 3f).Mark("v0.bone").I8(0).U8(1);
        f.U8(0).F32(-1f, 0.5f, 2f).I8(1).U8(1);
        f.U8(0).Mark("v2.position").F32(0f, 0f, -4f).Mark("v2.bone").I8(-1).U8(1);

        f.Mark("triangleCount").U16(1);
        f.U16(2).Mark("t0.index0").U16(0).Mark("t0.index1").U16(1).Mark("t0.index2").U16(2);
        f.Mark("t0.normals").F32(0f, 0f, 1f, 0f, 1f, 0f, 1f, 0f, 0f);
        f.F32(0.1f, 0.2f, 0.3f).F32(0.4f, 0.5f, 0.6f);
        f.U8(1).Mark("t0.group").U8(0);

        f.Mark("groupCount").U16(1);
        f.U8(0).Raw(GroupRawName).Mark("g0.triangleCount").U16(1).Mark("g0.triangle0").U16(0).Mark("g0.material").I8(0);

        f.Mark("materialCount").U16(1);
        f.Text("skin", 32).F32(0.1f, 0.2f, 0.3f, 1f).F32(0.4f, 0.5f, 0.6f, 1f).F32(0.7f, 0.8f, 0.9f, 1f)
            .F32(0f, 0f, 0f, 1f).F32(8f, 1f).U8(2).Text("tex.png", 128).Text("alpha.png", 128);

        f.Mark("fps").F32(30f).F32(1.5f).I32(60);

        f.Mark("jointCount").U16(2);
        f.U8(8).Text("root", 32).Text("", 32).F32(0f, 0.5f, 0f).F32(0f, 1f, 0f).Mark("j0.rotationCount").U16(1).U16(2);
        f.F32(0f, 0.1f, 0.2f, 0.3f);
        f.F32(0f, 1f, 2f, 3f).F32(1f, 4f, 5f, 6f);
        f.U8(0).Text("spine", 32).Text("root", 32).F32(0.1f, 0f, 0f).F32(0f, 0.5f, 0f).U16(0).U16(0);

        f.Boundaries.Add(f.Position);
        f.Mark("commentSubversion").I32(1);
        f.Mark("groupCommentCount").U32(1).Mark("groupComment0.index").Comment(0, "group note");
        f.Mark("materialCommentCount").U32(1).Mark("materialComment0.index").I32(0)
            .Mark("materialComment0.length").I32(6).Raw("mat \u00e9"u8);
        f.Mark("jointCommentCount").U32(1).Mark("jointComment0.index").Comment(1, "spine");
        f.Mark("hasModelComment").U32(1).Comment(7, "model");

        f.Boundaries.Add(f.Position);
        f.Mark("vertexExtraSubversion").I32(vertexExtraSubversion);
        if (vertexExtraSubversion > 0)
        {
            f.Mark("extras");
            for (int i = 0; i < 3; i++)
            {
                if (i == 1)
                    f.Mark("e1.bone1");
                f.I8((sbyte)(i == 0 ? 1 : -1)).I8(-1).I8(-1).U8((byte)(i == 0 ? 60 : 100)).U8((byte)(i == 0 ? 40 : 0)).U8(0);
                if (vertexExtraSubversion >= 2)
                    f.U32((uint)(100 + i));
                if (vertexExtraSubversion == 3)
                    f.U32(0xFF000000u + (uint)i);
            }
        }

        f.Boundaries.Add(f.Position);
        f.Mark("jointExtraSubversion").I32(1).Mark("colors").F32(1f, 0f, 0f).F32(0f, 1f, 0f);

        f.Boundaries.Add(f.Position);
        f.Mark("modelExtraSubversion").I32(1).Mark("jointSize").F32(0.012f).I32(1).F32(0.5f);
        f.Boundaries.Add(f.Position);
        return f;
    }

    /// <summary>The smallest valid file: the header and empty lists, with no optional section.</summary>
    public static Ms3dTestFile Empty(int version = 4)
    {
        var f = new Ms3dTestFile();
        f.Raw("MS3D000000"u8).I32(version).U16(0).U16(0).U16(0).U16(0).F32(24f, 0f).I32(0).U16(0);
        return f;
    }

    /// <summary>Copies the bytes and writes a value at a mark.</summary>
    public byte[] Patch(string mark, Action<Ms3dTestFile> write, int extraOffset = 0)
    {
        var patch = new Ms3dTestFile();
        write(patch);
        byte[] bytes = Bytes;
        patch.Bytes.CopyTo(bytes, Marks[mark] + extraOffset);
        return bytes;
    }
}
