// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 636-684 (Vertex), 686-773 (Face), 775-842 (Group)
// and 844-908 (Material). Legacy keeps each field private behind read-only properties and builds the objects
// only from a file or a GEOM. This model is a set of plain mutable classes with public constructors, so that the
// GEOM export can build a model in code. The legacy float[3] and float[4] fields are Vector3 and Vector4, and the
// three s and three t values of a face are three Vector2 (X is s, Y is t).

namespace TS4Tools.Morphs.Meshes;

/// <summary>A vertex of an MS3D model (15 bytes in the file).</summary>
public sealed class Ms3dVertex
{
    /// <summary>Creates a vertex at the origin with no bone.</summary>
    public Ms3dVertex()
    {
    }

    /// <summary>Creates a vertex with a position and a bone.</summary>
    /// <param name="position">The position.</param>
    /// <param name="boneId">The index of the joint, or <see cref="NoJoint"/> for none.</param>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 655-661
    public Ms3dVertex(Vector3 position, byte boneId)
    {
        Position = position;
        BoneId = boneId;
    }

    /// <summary>
    /// The joint index byte that means "no joint": 0xFF, the byte of the -1 that MilkShape and MorphMaker write.
    /// </summary>
    public const byte NoJoint = 0xFF;

    /// <summary>The flags (1 selected, 2 hidden, 4 selected 2, 8 dirty).</summary>
    public byte Flags { get; set; }

    /// <summary>The position.</summary>
    public Vector3 Position { get; set; }

    /// <summary>
    /// The index of the first joint of the vertex (legacy <c>Bone0</c>) as an unsigned byte, or
    /// <see cref="NoJoint"/> for none. Its weight is <see cref="Ms3dVertexExtra.Weight0"/>, or 100 % when the model
    /// has no vertex extras.
    /// </summary>
    /// <remarks>
    /// Legacy keeps the index as a signed byte. Planned difference from legacy: the byte is unsigned, so that the
    /// joints 128 to 254 that MorphMaker writes for a rig with more than 128 joints keep their index (see
    /// <see cref="Ms3dModel.GetBones"/>). The bytes of the file are the same.
    /// </remarks>
    public byte BoneId { get; set; } = NoJoint;

    /// <summary>The number of triangle corners that use the vertex, as the file stores it (not checked).</summary>
    public byte ReferenceCount { get; set; }
}

/// <summary>A triangle of an MS3D model (70 bytes in the file).</summary>
public sealed class Ms3dTriangle
{
    /// <summary>Creates a triangle whose corners are all vertex 0, with zero normals and texture coordinates.</summary>
    public Ms3dTriangle()
    {
    }

    /// <summary>The flags (1 selected, 2 hidden, 4 selected 2).</summary>
    public ushort Flags { get; set; }

    /// <summary>The index of the vertex of each of the three corners.</summary>
    public ushort[] VertexIndices { get; } = new ushort[3];

    /// <summary>The normal of each of the three corners.</summary>
    public Vector3[] Normals { get; } = new Vector3[3];

    /// <summary>
    /// The texture coordinate of each of the three corners: X is the s value and Y the t value of the file.
    /// </summary>
    public Vector2[] TextureCoordinates { get; } = new Vector2[3];

    /// <summary>The smoothing group (1 to 32 in MilkShape; not checked).</summary>
    public byte SmoothingGroup { get; set; }

    /// <summary>The index of the group of the triangle. It must name a group of the model.</summary>
    public byte GroupIndex { get; set; }
}

/// <summary>A group of triangles of an MS3D model (a mesh, in MorphMaker one GEOM).</summary>
public sealed class Ms3dGroup
{
    private byte[] _rawName = new byte[Ms3dText.NameSize];

    /// <summary>Creates a group with an empty name, no triangle and no material.</summary>
    public Ms3dGroup()
    {
    }

    /// <summary>Creates a group with a name and no material.</summary>
    /// <param name="name">The name; at most 32 UTF-8 bytes.</param>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 799-816
    public Ms3dGroup(string name)
    {
        Name = name;
    }

    /// <summary>The flags (1 selected, 2 hidden).</summary>
    public byte Flags { get; set; }

    /// <summary>The 32 bytes of the name field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 32 bytes.</exception>
    public byte[] RawName
    {
        get => _rawName;
        set => _rawName = Ms3dText.CopyField(value, Ms3dText.NameSize, nameof(RawName));
    }

    /// <summary>
    /// The name: the bytes of <see cref="RawName"/> up to the first NUL, as UTF-8. The setter writes the UTF-8
    /// bytes and fills the rest of the field with NUL bytes.
    /// </summary>
    /// <exception cref="ArgumentException">The name has a NUL char, a lone surrogate, or more than 32 UTF-8 bytes.</exception>
    public string Name
    {
        get => Ms3dText.DecodeField(_rawName);
        set => _rawName = Ms3dText.EncodeField(value, Ms3dText.NameSize, nameof(Name));
    }

    /// <summary>The indices of the triangles of the group.</summary>
    public List<ushort> TriangleIndices { get; } = [];

    /// <summary>The index of the material of the group, or -1 for none.</summary>
    public sbyte MaterialIndex { get; set; } = -1;
}

/// <summary>A material of an MS3D model (361 bytes in the file).</summary>
public sealed class Ms3dMaterial
{
    private byte[] _rawName = new byte[Ms3dText.NameSize];
    private byte[] _rawTexture = new byte[Ms3dText.PathSize];
    private byte[] _rawAlphaMap = new byte[Ms3dText.PathSize];

    /// <summary>Creates a material with empty names and zero values.</summary>
    public Ms3dMaterial()
    {
    }

    /// <summary>The 32 bytes of the name field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 32 bytes.</exception>
    public byte[] RawName
    {
        get => _rawName;
        set => _rawName = Ms3dText.CopyField(value, Ms3dText.NameSize, nameof(RawName));
    }

    /// <summary>The 128 bytes of the texture field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 128 bytes.</exception>
    public byte[] RawTexture
    {
        get => _rawTexture;
        set => _rawTexture = Ms3dText.CopyField(value, Ms3dText.PathSize, nameof(RawTexture));
    }

    /// <summary>The 128 bytes of the alpha map field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 128 bytes.</exception>
    public byte[] RawAlphaMap
    {
        get => _rawAlphaMap;
        set => _rawAlphaMap = Ms3dText.CopyField(value, Ms3dText.PathSize, nameof(RawAlphaMap));
    }

    /// <summary>The name: the bytes of <see cref="RawName"/> up to the first NUL, as UTF-8.</summary>
    /// <exception cref="ArgumentException">The name has a NUL char, a lone surrogate, or more than 32 UTF-8 bytes.</exception>
    public string Name
    {
        get => Ms3dText.DecodeField(_rawName);
        set => _rawName = Ms3dText.EncodeField(value, Ms3dText.NameSize, nameof(Name));
    }

    /// <summary>The texture file: the bytes of <see cref="RawTexture"/> up to the first NUL, as UTF-8.</summary>
    /// <exception cref="ArgumentException">The text has a NUL char, a lone surrogate, or more than 128 UTF-8 bytes.</exception>
    public string Texture
    {
        get => Ms3dText.DecodeField(_rawTexture);
        set => _rawTexture = Ms3dText.EncodeField(value, Ms3dText.PathSize, nameof(Texture));
    }

    /// <summary>The alpha map file: the bytes of <see cref="RawAlphaMap"/> up to the first NUL, as UTF-8.</summary>
    /// <exception cref="ArgumentException">The text has a NUL char, a lone surrogate, or more than 128 UTF-8 bytes.</exception>
    public string AlphaMap
    {
        get => Ms3dText.DecodeField(_rawAlphaMap);
        set => _rawAlphaMap = Ms3dText.EncodeField(value, Ms3dText.PathSize, nameof(AlphaMap));
    }

    /// <summary>The ambient colour (RGBA).</summary>
    public Vector4 Ambient { get; set; }

    /// <summary>The diffuse colour (RGBA).</summary>
    public Vector4 Diffuse { get; set; }

    /// <summary>The specular colour (RGBA).</summary>
    public Vector4 Specular { get; set; }

    /// <summary>The emissive colour (RGBA).</summary>
    public Vector4 Emissive { get; set; }

    /// <summary>The shininess (0 to 128 in MilkShape; not checked).</summary>
    public float Shininess { get; set; }

    /// <summary>The transparency (0 to 1 in MilkShape; not checked).</summary>
    public float Transparency { get; set; }

    /// <summary>The mode (unused by MilkShape).</summary>
    public byte Mode { get; set; }
}
