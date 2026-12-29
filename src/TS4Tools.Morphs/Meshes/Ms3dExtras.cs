// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1029-1055 (Comment: the data and its read and
// write; the constructor from a GEOM at lines 1057-1075 and the parsers at lines 1077-1199 belong to the GEOM
// export and import), lines 1207-1276 (VertexExtra) and lines 1278-1304 (ModelExtra).

namespace TS4Tools.Morphs.Meshes;

/// <summary>A comment of an MS3D model: the index of the group, material or joint, and the text.</summary>
/// <remarks>
/// The text is stored as its bytes. <see cref="Text"/> decodes them as UTF-8 and the setter writes UTF-8. Legacy
/// reads and writes the text as chars of a UTF-8 reader and writer, and writes the number of chars as the length
/// (MS3D.cs lines 1042-1055), which is wrong for a text with a char above U+007F. Planned difference from legacy:
/// the file stores a number of bytes, as MilkShape writes it, and the writer writes the number of bytes.
/// </remarks>
public sealed class Ms3dComment
{
    private byte[] _rawText = [];

    /// <summary>Creates a comment with index 0 and an empty text.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1036-1040
    public Ms3dComment()
    {
    }

    /// <summary>Creates a comment.</summary>
    /// <param name="index">The index of the group, material or joint that the comment belongs to.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentException">The text has a lone surrogate, which UTF-8 cannot store.</exception>
    public Ms3dComment(int index, string text)
    {
        Index = index;
        Text = text;
    }

    /// <summary>
    /// The index of the group, material or joint that the comment belongs to. For a comment of a kind it must name
    /// an element of that kind. The model comment stores it too, and it is not checked there.
    /// </summary>
    public int Index { get; set; }

    /// <summary>The bytes of the text as the file has them (no terminating NUL). The setter takes a copy.</summary>
    public byte[] RawText
    {
        get => _rawText;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _rawText = (byte[])value.Clone();
        }
    }

    /// <summary>The text: <see cref="RawText"/> decoded as UTF-8. The setter stores the UTF-8 bytes.</summary>
    /// <exception cref="ArgumentException">The text has a lone surrogate, which UTF-8 cannot store.</exception>
    public string Text
    {
        get => Encoding.UTF8.GetString(_rawText);
        set => _rawText = Ms3dText.Encode(value, nameof(Text));
    }

    /// <summary>The text.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1201-1204
    public override string ToString() => Text;
}

/// <summary>
/// The extra data of a vertex (the section of the vertex extra subversion): three more joints with weights, and
/// from subversion 2 a vertex ID, from subversion 3 a tag value.
/// </summary>
/// <remarks>
/// <para>Weights 0 to 2 belong to <see cref="Ms3dVertex.BoneId"/>, <see cref="Bone1"/> and <see cref="Bone2"/>.
/// The weight of <see cref="Bone3"/> is the rest (<see cref="Ms3dModel.GetBoneWeights"/>).</para>
/// <para>Legacy keeps the vertex ID and the tag value in one array of 1 or 2 values and reads the tag value as
/// its second value, so it throws for a file of subversion 2 (MS3D.cs line 1231), and for subversion 1 the array
/// is null (lines 1233-1251). Planned difference from legacy: each value is null when the subversion does not
/// store it, and nothing throws.</para>
/// </remarks>
public sealed class Ms3dVertexExtra
{
    /// <summary>Creates an extra with no joints (<see cref="Ms3dVertex.NoJoint"/>) and zero weights.</summary>
    public Ms3dVertexExtra()
    {
    }

    /// <summary>
    /// The index of the second joint of the vertex as an unsigned byte (see <see cref="Ms3dVertex.BoneId"/>), or
    /// <see cref="Ms3dVertex.NoJoint"/> for none.
    /// </summary>
    public byte Bone1 { get; set; } = Ms3dVertex.NoJoint;

    /// <summary>
    /// The index of the third joint of the vertex as an unsigned byte (see <see cref="Ms3dVertex.BoneId"/>), or
    /// <see cref="Ms3dVertex.NoJoint"/> for none.
    /// </summary>
    public byte Bone2 { get; set; } = Ms3dVertex.NoJoint;

    /// <summary>
    /// The index of the fourth joint of the vertex as an unsigned byte (see <see cref="Ms3dVertex.BoneId"/>), or
    /// <see cref="Ms3dVertex.NoJoint"/> for none.
    /// </summary>
    public byte Bone3 { get; set; } = Ms3dVertex.NoJoint;

    /// <summary>The stored weight of <see cref="Ms3dVertex.BoneId"/>.</summary>
    public byte Weight0 { get; set; }

    /// <summary>The stored weight of <see cref="Bone1"/>.</summary>
    public byte Weight1 { get; set; }

    /// <summary>The stored weight of <see cref="Bone2"/>.</summary>
    public byte Weight2 { get; set; }

    /// <summary>
    /// The vertex ID (MorphMaker stores the GEOM vertex ID here), or null for subversion 1. It must be set for
    /// subversion 2 and 3 and null for subversion 1.
    /// </summary>
    public uint? VertexId { get; set; }

    /// <summary>
    /// The tag value (legacy <c>VertexColor</c>; MorphMaker stores the GEOM tag value, a vertex colour in
    /// MilkShape), or null below subversion 3. It must be set for subversion 3 and null below.
    /// </summary>
    public uint? TagValue { get; set; }
}

/// <summary>The extra data of the model (model extra subversion 1).</summary>
// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1278-1304
public sealed class Ms3dModelExtra
{
    /// <summary>Creates the extra with the values of a new MorphMaker model: joint size 0.012, mode 1, alpha 0.5.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1291-1296
    public Ms3dModelExtra()
    {
    }

    /// <summary>The size in which MilkShape draws a joint.</summary>
    public float JointSize { get; set; } = 0.012f;

    /// <summary>
    /// The transparency mode: 0 simple, 1 depth buffered with the alpha reference, 2 depth sorted triangles
    /// (not checked).
    /// </summary>
    public int TransparencyMode { get; set; } = 1;

    /// <summary>The alpha reference for transparency mode 1.</summary>
    public float AlphaRef { get; set; } = 0.5f;
}
