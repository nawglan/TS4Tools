// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 236-341 (the read constructor), with the readers of
// the nested types: Vertex lines 663-672, Face lines 721-746, Group lines 818-829, Material lines 857-881, Joint
// lines 968-993 with Keyframe lines 926-932, Comment lines 1042-1048, VertexExtra lines 1233-1251 and ModelExtra
// lines 1284-1289.
//
// Planned differences from legacy. Legacy reads with a BinaryReader and checks nothing; a library must not trust
// a file (AGENTS.md, "Security for .package parsing"), and a model that the import takes must be one that it can
// use. Each refusal throws MeshFileException with the offset of the value:
// - Id and version. Legacy reads both and checks neither (lines 239-240). This reader takes the id "MS3D000000"
//   and the versions 3 and 4. MilkShape writes 4 (and MorphMaker, line 440); the MS3D loader of Irrlicht
//   (source/Irrlicht/CMS3DMeshFileLoader.cpp) takes 3 and 4 with one layout, "version 3 and 4 (1.3 to 1.8)", so
//   files of version 3 exist. No other version is known, and its layout cannot be known.
// - Counts. Legacy allocates an array from each count before it reads the items (lines 242, 248, 254, 260, 269,
//   280, 286, 292, 306, 315, 823, 983, 988, 1046). This reader checks each count against the bytes that remain,
//   with the smallest size of an item, before it allocates, so a short file with a large count fails at once.
// - Indices. Legacy checks no index, and the import then reads out of its arrays (GEOM.cs lines 994-1031). This
//   reader refuses a triangle vertex index that names no vertex, a triangle group index that names no group
//   (every MilkShape triangle belongs to a group, and the byte cannot say "none"), a group triangle index that
//   names no triangle, a group material index other than -1 and the index of a material, and a group, material
//   or joint comment whose index names no element of its kind. A joint index of a vertex or a vertex extra must
//   be 0xFF (the -1 that MilkShape writes for "no joint") or the index of a joint, read as an unsigned byte: the
//   import makes the joint list of the GEOM from the joints of the model (GEOM.cs lines 1126-1131), so another
//   value names no bone. Legacy reads the byte as signed; MorphMaker writes joints 128 to 254 of a rig with more
//   than 128 joints (the horse rigs) as negative values, and the unsigned reading keeps them (Ms3dRules). The model
//   comment stores an index too; nothing reads it, so it is kept and not checked.
// - Groups. A triangle names its group in one byte, so a group past index 255 can hold no triangle that names
//   it. This reader refuses more than 256 groups (legacy reads any number; MorphMaker makes one for each GEOM).
// - Text fields. Legacy reads a name as 32 chars of a UTF-8 reader (lines 821, 859, 971-972), so a byte above
//   0x7F moves every later field, and a comment as commentLength chars (line 1046). This reader reads a name as
//   32 bytes, a texture and an alpha map as 128 bytes, and a comment as its stored number of bytes (Ms3dText).
// - Numbers. Legacy takes any float. This reader refuses NaN and infinity in every float field: MilkShape and
//   MorphMaker write none, a NaN position or normal would go into a game mesh, and the writer could not promise
//   to give back the bits of a NaN.
// - End of the file. Legacy catches EndOfStreamException around the optional sections (lines 274-340), so a file
//   that ends inside one of them is read with the part that was there. This reader takes a file that ends at the
//   start of an optional section (that section and the later ones are absent, as in legacy), and refuses a file
//   that ends inside a section or inside the part before the optional sections. It refuses bytes after the last
//   section, because a write would drop them (DECISIONS.md D-0025: a reader drops no byte after its last field).
// - Subversions. Legacy reads the data of a section for any subversion above 0 with the layout of subversion 1
//   (comments, joint extra, model extra; lines 277, 313, 326), and for a vertex extra subversion above 3 it reads
//   the joints and weights only (lines 1240-1250), so the next section starts at a wrong place. The format, as
//   the comments of legacy give it (lines 61, 70, 72, 74, 1207-1217, 1280-1282), has subversion 1 of the comment,
//   joint extra and model extra sections and 1 to 3 of the vertex extras. This reader takes those and 0 (a
//   present section with no data, which legacy reads as such), and refuses every other value, because the
//   layout of its data is not known.
// - Model comment. Legacy reads a comment for any flag above 0 and writes the flag back (lines 297-301). The
//   flag is "one or zero" (line 68); this reader refuses other values, which the model could not give back.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// Reads a MilkShape 3D (MS3D) binary model as TS4 MorphMaker reads it.
/// </summary>
/// <remarks>
/// <para>Every file that cannot be read throws <see cref="MeshFileException"/> with
/// <see cref="MeshFileException.Offset"/> set to the place of the value that is wrong. The reader takes the
/// versions 3 and 4, a file that ends at the start of an optional section after the joints, and nothing after the
/// last section. It refuses a count that the file cannot hold, an index that names nothing, a subversion whose
/// layout is not known, and a float that is NaN or infinite.</para>
/// <para>A model that was read and not changed writes back the same bytes with <see cref="Ms3dWriter"/>.</para>
/// </remarks>
public static class Ms3dReader
{
    /// <summary>Reads a model from the bytes of a file.</summary>
    /// <param name="data">The whole file.</param>
    /// <returns>The model.</returns>
    /// <exception cref="MeshFileException">The data is not an MS3D file that this reader takes.</exception>
    public static Ms3dModel Read(ReadOnlySpan<byte> data)
    {
        var c = new Cursor(data);
        var model = new Ms3dModel();

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 238-240
        var id = c.Take(Ms3dRules.Id.Length, "the id");
        if (!id.SequenceEqual(Ms3dRules.Id))
            throw Error(0, $"the file does not start with the id MS3D000000");
        int versionAt = c.Position;
        int version = c.I32("the version");
        if (!Ms3dRules.IsVersion(version))
            throw Error(versionAt, $"the version is {version}; only versions 3 and 4 are known");
        model.Version = version;

        int vertexStart = ReadVertices(ref c, model);
        int triangleStart = ReadTriangles(ref c, model);
        var materialIndexOffsets = ReadGroups(ref c, model);
        ReadMaterials(ref c, model);

        for (int g = 0; g < model.Groups.Count; g++)
        {
            sbyte index = model.Groups[g].MaterialIndex;
            if (!Ms3dRules.IsMaterialIndex(index, model.Materials.Count))
                throw Error(
                    materialIndexOffsets[g],
                    $"group {g + 1} has the material index {index}, {Ms3dRules.MaterialIndexRule(model.Materials.Count, "file")}");
        }

        for (int t = 0; t < model.Triangles.Count; t++)
        {
            byte index = model.Triangles[t].GroupIndex;
            if (index >= model.Groups.Count)
                throw Error(
                    triangleStart + (t * Ms3dRules.TriangleSize) + Ms3dRules.TriangleSize - 1,
                    $"triangle {t + 1} has the group index {index}, but the file has {MessageText.Count(model.Groups.Count, "group", "groups")}");
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 265-267
        model.AnimationFps = c.F32("the animation frames per second");
        model.CurrentTime = c.F32("the current time");
        model.TotalFrames = c.I32("the total frames");

        ReadJoints(ref c, model);

        for (int v = 0; v < model.Vertices.Count; v++)
        {
            byte bone = model.Vertices[v].BoneId;
            if (!Ms3dRules.IsJointIndex(bone, model.Joints.Count))
                throw Error(
                    vertexStart + (v * Ms3dRules.VertexSize) + 13,
                    $"vertex {v + 1} has the joint index {bone}, {Ms3dRules.JointIndexRule(model.Joints.Count, "file")}");
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 274-340. Each optional section may be absent,
        // with the later ones, when the file ends where it would start.
        if (c.AtEnd)
            return model;
        ReadComments(ref c, model);
        if (c.AtEnd)
            return model;
        ReadVertexExtras(ref c, model);
        if (c.AtEnd)
            return model;
        ReadJointExtras(ref c, model);
        if (c.AtEnd)
            return model;
        ReadModelExtra(ref c, model);
        if (!c.AtEnd)
            throw Error(c.Position, $"the file has {MessageText.Count(c.Remaining, "byte", "bytes")} after the last section");
        return model;
    }

    /// <summary>Reads a model from a stream, from its current position to its end.</summary>
    /// <param name="stream">The stream. It is left open.</param>
    /// <returns>The model.</returns>
    /// <exception cref="MeshFileException">The data is not an MS3D file that this reader takes.</exception>
    public static Ms3dModel Read(Stream stream)
    {
        CheckStream(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads a model from a stream, from its current position to its end.</summary>
    /// <param name="stream">The stream. It is left open.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model.</returns>
    /// <exception cref="MeshFileException">The data is not an MS3D file that this reader takes.</exception>
    public static async Task<Ms3dModel> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        CheckStream(stream);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Read(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 241-246 and 663-672
    private static int ReadVertices(ref Cursor c, Ms3dModel model)
    {
        int count = c.Count16("vertex", Ms3dRules.VertexSize);
        int start = c.Position;
        model.Vertices.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            model.Vertices.Add(new Ms3dVertex
            {
                Flags = c.U8("a vertex"),
                Position = c.V3("the position of a vertex"),
                BoneId = c.U8("a vertex"),
                ReferenceCount = c.U8("a vertex"),
            });
        }

        return start;
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 247-252 and 721-746
    private static int ReadTriangles(ref Cursor c, Ms3dModel model)
    {
        int count = c.Count16("triangle", Ms3dRules.TriangleSize);
        int start = c.Position;
        model.Triangles.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            var triangle = new Ms3dTriangle { Flags = c.U16("a triangle") };
            for (int k = 0; k < 3; k++)
            {
                int at = c.Position;
                ushort index = c.U16("a triangle");
                if (index >= model.Vertices.Count)
                    throw Error(
                        at,
                        $"triangle {i + 1} has the vertex index {index}, but the file has {MessageText.Count(model.Vertices.Count, "vertex", "vertices")}");
                triangle.VertexIndices[k] = index;
            }

            for (int k = 0; k < 3; k++)
                triangle.Normals[k] = c.V3("the normal of a triangle");
            // The file stores the three s values, then the three t values.
            for (int k = 0; k < 3; k++)
                triangle.TextureCoordinates[k] = new Vector2(c.F32("the texture coordinate of a triangle"), 0f);
            for (int k = 0; k < 3; k++)
                triangle.TextureCoordinates[k].Y = c.F32("the texture coordinate of a triangle");
            triangle.SmoothingGroup = c.U8("a triangle");
            triangle.GroupIndex = c.U8("a triangle");
            model.Triangles.Add(triangle);
        }

        return start;
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 253-258 and 818-829
    private static List<int> ReadGroups(ref Cursor c, Ms3dModel model)
    {
        int countAt = c.Position;
        int count = c.Count16("group", Ms3dRules.MinGroupSize);
        if (count > Ms3dRules.MaxGroups)
            throw Error(
                countAt,
                $"the file has {count} groups; a triangle names its group in one byte, so at most " +
                $"{Ms3dRules.MaxGroups} can be used");
        model.Groups.Capacity = count;
        var materialIndexOffsets = new List<int>(count);
        for (int i = 0; i < count; i++)
        {
            var group = new Ms3dGroup { Flags = c.U8("a group") };
            group.RawName = c.Take(Ms3dText.NameSize, "the name of a group").ToArray();
            int indexCount = c.Count16("group triangle", 2);
            group.TriangleIndices.Capacity = indexCount;
            for (int k = 0; k < indexCount; k++)
            {
                int at = c.Position;
                ushort index = c.U16("the triangles of a group");
                if (index >= model.Triangles.Count)
                    throw Error(
                        at,
                        $"group {i + 1} has the triangle index {index}, but the file has {MessageText.Count(model.Triangles.Count, "triangle", "triangles")}");
                group.TriangleIndices.Add(index);
            }

            materialIndexOffsets.Add(c.Position);
            group.MaterialIndex = c.I8("the material index of a group");
            model.Groups.Add(group);
        }

        return materialIndexOffsets;
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 259-264 and 857-881
    private static void ReadMaterials(ref Cursor c, Ms3dModel model)
    {
        int count = c.Count16("material", Ms3dRules.MaterialSize);
        model.Materials.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            var material = new Ms3dMaterial
            {
                RawName = c.Take(Ms3dText.NameSize, "the name of a material").ToArray(),
                Ambient = c.V4("the ambient colour of a material"),
                Diffuse = c.V4("the diffuse colour of a material"),
                Specular = c.V4("the specular colour of a material"),
                Emissive = c.V4("the emissive colour of a material"),
                Shininess = c.F32("the shininess of a material"),
                Transparency = c.F32("the transparency of a material"),
                Mode = c.U8("a material"),
                RawTexture = c.Take(Ms3dText.PathSize, "the texture of a material").ToArray(),
                RawAlphaMap = c.Take(Ms3dText.PathSize, "the alpha map of a material").ToArray(),
            };
            model.Materials.Add(material);
        }
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 268-273, 968-993 and 926-932
    private static void ReadJoints(ref Cursor c, Ms3dModel model)
    {
        int count = c.Count16("joint", Ms3dRules.MinJointSize);
        model.Joints.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            var joint = new Ms3dJoint
            {
                Flags = c.U8("a joint"),
                RawName = c.Take(Ms3dText.NameSize, "the name of a joint").ToArray(),
                RawParentName = c.Take(Ms3dText.NameSize, "the parent name of a joint").ToArray(),
                Rotation = c.V3("the rotation of a joint"),
                Position = c.V3("the position of a joint"),
            };
            int countsAt = c.Position;
            ushort rotationCount = c.U16("the rotation key frame count of a joint");
            ushort translationCount = c.U16("the translation key frame count of a joint");
            c.CheckCount(rotationCount + translationCount, Ms3dRules.KeyframeSize, "key frame", countsAt);
            joint.RotationKeyframes.Capacity = rotationCount;
            for (int k = 0; k < rotationCount; k++)
                joint.RotationKeyframes.Add(ReadKeyframe(ref c));
            joint.TranslationKeyframes.Capacity = translationCount;
            for (int k = 0; k < translationCount; k++)
                joint.TranslationKeyframes.Add(ReadKeyframe(ref c));
            model.Joints.Add(joint);
        }
    }

    private static Ms3dKeyframe ReadKeyframe(ref Cursor c) =>
        new(c.F32("the time of a key frame"), c.V3("the value of a key frame"));

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 276-302
    private static void ReadComments(ref Cursor c, Ms3dModel model)
    {
        int at = c.Position;
        int subversion = c.I32("the comment subversion");
        if (!Ms3dRules.IsCommentSubversion(subversion))
            throw Error(at, $"the comment subversion is {subversion}; only 0 and 1 are known");
        model.CommentSubversion = subversion;
        if (subversion == 0)
            return;

        ReadCommentList(ref c, model.GroupComments, "group", "groups", model.Groups.Count);
        ReadCommentList(ref c, model.MaterialComments, "material", "materials", model.Materials.Count);
        ReadCommentList(ref c, model.JointComments, "joint", "joints", model.Joints.Count);

        int flagAt = c.Position;
        uint hasModelComment = c.U32("the model comment flag");
        if (hasModelComment > 1)
            throw Error(flagAt, $"the model comment flag is {hasModelComment}; it must be 0 or 1");
        if (hasModelComment == 1)
            model.ModelComment = ReadComment(ref c, "the model comment", null);
    }

    private static void ReadCommentList(ref Cursor c, List<Ms3dComment> list, string one, string many, int elementCount)
    {
        // The labels are made into text only on the path of an error (Label).
        int count = c.Count32(new Label(one, " comment"), Ms3dRules.MinCommentSize);
        list.Capacity = count;
        for (int i = 0; i < count; i++)
            list.Add(ReadComment(ref c, new Label(one, " comment", i + 1), (one, many, elementCount)));
    }

    /// <summary>
    /// Reads one comment. <paramref name="indexOf"/> gives the kind and the number of the elements that the index
    /// names, or is null to skip the index check (the model comment).
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1042-1048
    private static Ms3dComment ReadComment(ref Cursor c, Label what, (string One, string Many, int Count)? indexOf)
    {
        int indexAt = c.Position;
        int index = c.I32(what);
        if (indexOf is { } kind && (index < 0 || index >= kind.Count))
            throw Error(indexAt, $"{what} has the index {index}, {Ms3dRules.CommentIndexRule(kind.Count, kind.One, kind.Many, "file")}");
        int lengthAt = c.Position;
        int length = c.I32(what);
        if (length < 0)
            throw Error(lengthAt, $"{what} has the length {length}, but a length cannot be negative");
        if (length > c.Remaining)
            throw Error(lengthAt, $"{what} has a length of {MessageText.Count(length, "byte", "bytes")}, but {MessageText.Count(c.Remaining, "byte remains", "bytes remain")}");
        return new Ms3dComment { Index = index, RawText = c.Take(length, what).ToArray() };
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 303-311 and 1233-1251
    private static void ReadVertexExtras(ref Cursor c, Ms3dModel model)
    {
        int at = c.Position;
        int subversion = c.I32("the vertex extra subversion");
        if (!Ms3dRules.IsVertexExtraSubversion(subversion))
            throw Error(at, $"the vertex extra subversion is {subversion}; only 0 to 3 are known");
        model.VertexExtraSubversion = subversion;
        if (subversion == 0)
            return;

        int size = Ms3dRules.VertexExtraSize(subversion);
        if ((long)model.Vertices.Count * size > c.Remaining)
            throw Error(
                c.Position,
                $"the file ends inside the vertex extras: {MessageText.Count(model.Vertices.Count, "vertex extra", "vertex extras")} of {size} bytes " +
                $"{(model.Vertices.Count == 1 ? "needs" : "each need")} {(long)model.Vertices.Count * size} bytes, but " +
                $"{MessageText.Count(c.Remaining, "byte remains", "bytes remain")}");
        model.VertexExtras.Capacity = model.Vertices.Count;
        for (int i = 0; i < model.Vertices.Count; i++)
        {
            int start = c.Position;
            var extra = new Ms3dVertexExtra
            {
                Bone1 = c.U8("a vertex extra"),
                Bone2 = c.U8("a vertex extra"),
                Bone3 = c.U8("a vertex extra"),
                Weight0 = c.U8("a vertex extra"),
                Weight1 = c.U8("a vertex extra"),
                Weight2 = c.U8("a vertex extra"),
            };
            if (subversion >= 2)
                extra.VertexId = c.U32("a vertex extra");
            if (subversion == 3)
                extra.TagValue = c.U32("a vertex extra");
            ReadOnlySpan<byte> bones = [extra.Bone1, extra.Bone2, extra.Bone3];
            for (int k = 0; k < 3; k++)
            {
                if (!Ms3dRules.IsJointIndex(bones[k], model.Joints.Count))
                    throw Error(
                        start + k,
                        $"vertex extra {i + 1} has the joint index {bones[k]} in Bone{k + 1}, {Ms3dRules.JointIndexRule(model.Joints.Count, "file")}");
            }

            model.VertexExtras.Add(extra);
        }
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 312-324
    private static void ReadJointExtras(ref Cursor c, Ms3dModel model)
    {
        int at = c.Position;
        int subversion = c.I32("the joint extra subversion");
        if (!Ms3dRules.IsJointExtraSubversion(subversion))
            throw Error(at, $"the joint extra subversion is {subversion}; only 0 and 1 are known");
        model.JointExtraSubversion = subversion;
        if (subversion == 0)
            return;

        model.JointColors.Capacity = model.Joints.Count;
        for (int i = 0; i < model.Joints.Count; i++)
            model.JointColors.Add(c.V3("the colour of a joint"));
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 325-329 and 1284-1289
    private static void ReadModelExtra(ref Cursor c, Ms3dModel model)
    {
        int at = c.Position;
        int subversion = c.I32("the model extra subversion");
        if (!Ms3dRules.IsModelExtraSubversion(subversion))
            throw Error(at, $"the model extra subversion is {subversion}; only 0 and 1 are known");
        model.ModelExtraSubversion = subversion;
        if (subversion == 0)
            return;

        model.ModelExtra = new Ms3dModelExtra
        {
            JointSize = c.F32("the joint size"),
            TransparencyMode = c.I32("the transparency mode"),
            AlphaRef = c.F32("the alpha reference"),
        };
    }

    private static void CheckStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
            throw new ArgumentException("The stream cannot be read.", nameof(stream));
    }

    private static MeshFileException Error(long offset, ref InvariantText message) =>
        new(MessageText.Format($"MS3D file cannot be read: {message.ToStringAndClear()} (offset {offset}).")) { Offset = offset };

    /// <summary>
    /// The name of a value of the file for a message: a constant text, or a kind with a number ("group comment 3").
    /// It becomes text only on the path of an error, so that a read of many items makes no text. It is
    /// <see cref="IFormattable"/> so that it can be a value of an <see cref="InvariantText"/>; its number is always
    /// in the invariant culture, whatever the provider.
    /// </summary>
    private readonly struct Label(string head, string? tail = null, int number = 0) : IFormattable
    {
        public static implicit operator Label(string text) => new(text);

        public override string ToString() =>
            number == 0 ? head + tail : MessageText.Format($"{head}{tail} {number}");

        public string ToString(string? format, IFormatProvider? formatProvider) => ToString();
    }

    /// <summary>Reads little-endian values from the data and refuses to read past its end.</summary>
    private ref struct Cursor(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public int Position { get; private set; }

        public readonly int Remaining => _data.Length - Position;

        public readonly bool AtEnd => Position == _data.Length;

        public ReadOnlySpan<byte> Take(int length, Label what)
        {
            if (Remaining < length)
                throw Error(Position, $"the file ends inside {what}");
            var span = _data.Slice(Position, length);
            Position += length;
            return span;
        }

        public byte U8(Label what) => Take(1, what)[0];

        public sbyte I8(Label what) => (sbyte)Take(1, what)[0];

        public ushort U16(Label what) => BinaryPrimitives.ReadUInt16LittleEndian(Take(2, what));

        public int I32(Label what) => BinaryPrimitives.ReadInt32LittleEndian(Take(4, what));

        public uint U32(Label what) => BinaryPrimitives.ReadUInt32LittleEndian(Take(4, what));

        public float F32(Label what)
        {
            int at = Position;
            float value = BinaryPrimitives.ReadSingleLittleEndian(Take(4, what));
            if (!Ms3dRules.IsFinite(value))
                throw Error(at, $"{what} is {value}, not a finite number");
            return value;
        }

        public Vector3 V3(Label what) => new(F32(what), F32(what), F32(what));

        public Vector4 V4(Label what) => new(F32(what), F32(what), F32(what), F32(what));

        /// <summary>Reads a 16-bit count and checks it with <see cref="CheckCount"/>.</summary>
        /// <param name="what">The kind of the items, for example "vertex".</param>
        /// <param name="minSize">The smallest size of an item in bytes.</param>
        public int Count16(Label what, int minSize)
        {
            int at = Position;
            if (Remaining < 2)
                throw Error(at, $"the file ends inside the {what} count");
            ushort count = BinaryPrimitives.ReadUInt16LittleEndian(_data.Slice(Position, 2));
            Position += 2;
            return CheckCount(count, minSize, what, at);
        }

        /// <summary>Reads a 32-bit count and checks it with <see cref="CheckCount"/>.</summary>
        /// <param name="what">The kind of the items, for example "group comment".</param>
        /// <param name="minSize">The smallest size of an item in bytes.</param>
        public int Count32(Label what, int minSize)
        {
            int at = Position;
            if (Remaining < 4)
                throw Error(at, $"the file ends inside the {what} count");
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(_data.Slice(Position, 4));
            Position += 4;
            return CheckCount(count, minSize, what, at);
        }

        /// <summary>
        /// Checks that a count fits in the bytes that remain, with the smallest size of an item, before a list is
        /// made for it.
        /// </summary>
        public readonly int CheckCount(long count, int minSize, Label what, int countAt)
        {
            // minSize is 2 or more, so the bytes that the count needs are never 1.
            if (count > Remaining / minSize)
                throw Error(
                    countAt,
                    $"the {what} count {count} needs at least {count * minSize} bytes, but {MessageText.Count(Remaining, "byte remains", "bytes remain")}");
            return (int)count;
        }
    }
}
