// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 343-423 (Write), with the writers of the nested
// types: Vertex lines 674-683, Face lines 748-772, Group lines 831-841, Material lines 883-907, Joint lines
// 995-1019 with Keyframe lines 933-939, Comment lines 1050-1055, VertexExtra lines 1260-1275 and ModelExtra
// lines 1298-1303.
//
// Planned differences from legacy:
// - Translation key frames. Legacy Joint.Write replaces the translation key frames with an array of nulls
//   before it writes them (line 1014), so it throws for a joint with one, and the model loses them. This writer
//   writes them.
// - Text. Legacy writes a name as chars through a UTF-8 writer, so a name with a char above U+007F writes more
//   than 32 bytes, and a comment with the number of chars as its length (lines 1053-1054). This writer writes
//   the fixed byte fields of the model and the number of bytes of a comment (Ms3dText).
// - Counts. Legacy writes the counts that it keeps next to the arrays. This writer writes the counts of the lists.
// - Checks. Legacy writes any state. This writer refuses, with MeshFileException and before it writes a byte,
//   every model that Ms3dReader would refuse or read back as another model (DECISIONS.md D-0025: a writer refuses
//   what its reader refuses). The rules are those of Ms3dRules; Ms3dReader gives the reason of each. The exception
//   is MeshFileException, as for ObjWriter and as the class says, with no offset.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// Writes an <see cref="Ms3dModel"/> as a MilkShape 3D (MS3D) binary file in the layout that TS4 MorphMaker reads.
/// </summary>
/// <remarks>
/// <para>A model that <see cref="Ms3dReader"/> would refuse or read back as another model is refused with
/// <see cref="MeshFileException"/> before any byte is written: for example a version other than 3 or 4, more
/// items than a count field holds, an index that names nothing, a float that is NaN or infinite, an optional
/// section after one that is absent, a subversion that the reader does not know, data that the subversion does
/// not store, and a number of vertex extras or joint colours other than the number of vertices or joints.</para>
/// <para>A model that was read and not changed gives back the same bytes. The stream is left open.</para>
/// </remarks>
public static class Ms3dWriter
{
    /// <summary>Writes the model as the bytes of a file.</summary>
    /// <param name="model">The model.</param>
    /// <returns>The file.</returns>
    /// <exception cref="MeshFileException">The model cannot be written as a file that reads back the same.</exception>
    public static byte[] Write(Ms3dModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        long size = Validate(model);
        if (size > Array.MaxLength)
            throw Error($"the file would have {size} bytes, more than an array can hold");
        var buffer = new byte[size];
        var w = new SpanWriter(buffer);
        WriteModel(ref w, model);
        return buffer;
    }

    /// <summary>Writes the model to a stream.</summary>
    /// <param name="model">The model.</param>
    /// <param name="stream">The stream, written from its current position. It is left open.</param>
    /// <exception cref="MeshFileException">The model cannot be written as a file that reads back the same.</exception>
    public static void Write(Ms3dModel model, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(model);
        CheckStream(stream);
        stream.Write(Write(model));
    }

    /// <summary>Writes the model to a stream.</summary>
    /// <param name="model">The model.</param>
    /// <param name="stream">The stream, written from its current position. It is left open.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="MeshFileException">The model cannot be written as a file that reads back the same.</exception>
    public static async Task WriteAsync(Ms3dModel model, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        CheckStream(stream);
        await stream.WriteAsync(Write(model), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Refuses a model that the reader would refuse or read back as another model, and gives the size of its file.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <returns>The number of bytes of the file.</returns>
    /// <exception cref="MeshFileException">The model cannot be written.</exception>
    internal static long Validate(Ms3dModel model)
    {
        if (!Ms3dRules.IsVersion(model.Version))
            throw Error($"Version is {model.Version}; the reader takes 3 and 4");

        int vertexCount = CheckCount(model.Vertices.Count, Ms3dRules.MaxCount, nameof(Ms3dModel.Vertices));
        int triangleCount = CheckCount(model.Triangles.Count, Ms3dRules.MaxCount, nameof(Ms3dModel.Triangles));
        int groupCount = CheckCount(model.Groups.Count, Ms3dRules.MaxGroups, nameof(Ms3dModel.Groups));
        int materialCount = CheckCount(model.Materials.Count, Ms3dRules.MaxCount, nameof(Ms3dModel.Materials));
        int jointCount = CheckCount(model.Joints.Count, Ms3dRules.MaxCount, nameof(Ms3dModel.Joints));

        long size = Ms3dRules.HeaderSize + 2 + ((long)vertexCount * Ms3dRules.VertexSize)
            + 2 + ((long)triangleCount * Ms3dRules.TriangleSize) + 2 + 2
            + ((long)materialCount * Ms3dRules.MaterialSize) + Ms3dRules.AnimationSize + 2;

        for (int i = 0; i < vertexCount; i++)
        {
            var vertex = model.Vertices[i] ?? throw Error($"Vertices[{i}] is null");
            if (!Ms3dRules.IsFinite(vertex.Position))
                throw NotFinite($"Vertices[{i}].Position");
            if (!Ms3dRules.IsJointIndex(vertex.BoneId, jointCount))
                throw Error(
                    $"Vertices[{i}].BoneId is {vertex.BoneId}, {Ms3dRules.JointIndexRule(jointCount, "model")}");
        }

        for (int i = 0; i < triangleCount; i++)
        {
            var triangle = model.Triangles[i] ?? throw Error($"Triangles[{i}] is null");
            for (int k = 0; k < 3; k++)
            {
                if (triangle.VertexIndices[k] >= vertexCount)
                    throw Error(
                        $"Triangles[{i}].VertexIndices[{k}] is {triangle.VertexIndices[k]}, but the model has " +
                        $"{MessageText.Count(vertexCount, "vertex", "vertices")}");
                if (!Ms3dRules.IsFinite(triangle.Normals[k]))
                    throw NotFinite($"Triangles[{i}].Normals[{k}]");
                if (!Ms3dRules.IsFinite(triangle.TextureCoordinates[k]))
                    throw NotFinite($"Triangles[{i}].TextureCoordinates[{k}]");
            }

            if (triangle.GroupIndex >= groupCount)
                throw Error($"Triangles[{i}].GroupIndex is {triangle.GroupIndex}, but the model has {MessageText.Count(groupCount, "group", "groups")}");
        }

        for (int i = 0; i < groupCount; i++)
        {
            var group = model.Groups[i] ?? throw Error($"Groups[{i}] is null");
            // The property path is made only when the check fails.
            int indexCount = group.TriangleIndices.Count;
            if (indexCount > Ms3dRules.MaxCount)
                throw TooMany(indexCount, Ms3dRules.MaxCount, $"Groups[{i}].TriangleIndices");
            for (int k = 0; k < indexCount; k++)
            {
                if (group.TriangleIndices[k] >= triangleCount)
                    throw Error(
                        $"Groups[{i}].TriangleIndices[{k}] is {group.TriangleIndices[k]}, but the model has " +
                        $"{MessageText.Count(triangleCount, "triangle", "triangles")}");
            }

            if (!Ms3dRules.IsMaterialIndex(group.MaterialIndex, materialCount))
                throw Error(
                    $"Groups[{i}].MaterialIndex is {group.MaterialIndex}, {Ms3dRules.MaterialIndexRule(materialCount, "model")}");
            size += Ms3dRules.MinGroupSize + (2L * indexCount);
        }

        for (int i = 0; i < materialCount; i++)
        {
            var material = model.Materials[i] ?? throw Error($"Materials[{i}] is null");
            if (!Ms3dRules.IsFinite(material.Ambient))
                throw NotFinite($"Materials[{i}].Ambient");
            if (!Ms3dRules.IsFinite(material.Diffuse))
                throw NotFinite($"Materials[{i}].Diffuse");
            if (!Ms3dRules.IsFinite(material.Specular))
                throw NotFinite($"Materials[{i}].Specular");
            if (!Ms3dRules.IsFinite(material.Emissive))
                throw NotFinite($"Materials[{i}].Emissive");
            if (!Ms3dRules.IsFinite(material.Shininess))
                throw NotFinite($"Materials[{i}].Shininess");
            if (!Ms3dRules.IsFinite(material.Transparency))
                throw NotFinite($"Materials[{i}].Transparency");
        }

        if (!Ms3dRules.IsFinite(model.AnimationFps))
            throw NotFinite($"{nameof(Ms3dModel.AnimationFps)}");
        if (!Ms3dRules.IsFinite(model.CurrentTime))
            throw NotFinite($"{nameof(Ms3dModel.CurrentTime)}");

        for (int i = 0; i < jointCount; i++)
        {
            var joint = model.Joints[i] ?? throw Error($"Joints[{i}] is null");
            if (!Ms3dRules.IsFinite(joint.Rotation))
                throw NotFinite($"Joints[{i}].Rotation");
            if (!Ms3dRules.IsFinite(joint.Position))
                throw NotFinite($"Joints[{i}].Position");
            int rotations = CheckKeyframes(joint.RotationKeyframes, i, nameof(Ms3dJoint.RotationKeyframes));
            int translations = CheckKeyframes(joint.TranslationKeyframes, i, nameof(Ms3dJoint.TranslationKeyframes));
            size += Ms3dRules.MinJointSize + ((long)(rotations + translations) * Ms3dRules.KeyframeSize);
        }

        size += ValidateTail(model, vertexCount, groupCount, materialCount, jointCount);
        return size;
    }

    /// <summary>Checks the optional sections after the joints and gives their size.</summary>
    private static long ValidateTail(Ms3dModel model, int vertexCount, int groupCount, int materialCount, int jointCount)
    {
        // The reader reads the optional sections in a fixed order and stops at the end of the file, so a section
        // can only be present when every earlier one is.
        int?[] subversions =
            [model.CommentSubversion, model.VertexExtraSubversion, model.JointExtraSubversion, model.ModelExtraSubversion];
        string[] names =
        [
            nameof(Ms3dModel.CommentSubversion), nameof(Ms3dModel.VertexExtraSubversion),
            nameof(Ms3dModel.JointExtraSubversion), nameof(Ms3dModel.ModelExtraSubversion),
        ];
        for (int i = 1; i < subversions.Length; i++)
        {
            if (subversions[i] is not null && subversions[i - 1] is null)
                throw Error(
                    $"{names[i]} is set, but {names[i - 1]} is null: an optional section can only follow the " +
                    $"sections before it");
        }

        long size = 0;

        // Comments.
        if (model.CommentSubversion is { } commentSub && !Ms3dRules.IsCommentSubversion(commentSub))
            throw Error($"CommentSubversion is {commentSub}; the reader takes 0 and 1");
        if (model.CommentSubversion == 1)
        {
            size += 4 + 12 + 4;
            size += CheckComments(model.GroupComments, nameof(Ms3dModel.GroupComments), groupCount, "group", "groups");
            size += CheckComments(model.MaterialComments, nameof(Ms3dModel.MaterialComments), materialCount, "material", "materials");
            size += CheckComments(model.JointComments, nameof(Ms3dModel.JointComments), jointCount, "joint", "joints");
            if (model.ModelComment is { } modelComment)
                size += Ms3dRules.MinCommentSize + modelComment.RawText.Length;
        }
        else
        {
            if (model.CommentSubversion == 0)
                size += 4;
            if (model.GroupComments.Count + model.MaterialComments.Count + model.JointComments.Count > 0
                || model.ModelComment is not null)
                throw Error(
                    $"the model has comments, but CommentSubversion is {Show(model.CommentSubversion)}: comments " +
                    $"are stored only for subversion 1");
        }

        // Vertex extras.
        if (model.VertexExtraSubversion is { } extraSub && !Ms3dRules.IsVertexExtraSubversion(extraSub))
            throw Error($"VertexExtraSubversion is {extraSub}; the reader takes 0 to 3");
        if (model.VertexExtraSubversion is { } sub and > 0)
        {
            if (model.VertexExtras.Count != vertexCount)
                throw Error(
                    $"VertexExtras has {MessageText.Count(model.VertexExtras.Count, "extra", "extras")}, but the model has " +
                    $"{MessageText.Count(vertexCount, "vertex", "vertices")}; VertexExtraSubversion {sub} stores one for each vertex");
            for (int i = 0; i < vertexCount; i++)
                CheckVertexExtra(model.VertexExtras[i], i, sub, jointCount);
            size += 4 + ((long)vertexCount * Ms3dRules.VertexExtraSize(sub));
        }
        else
        {
            if (model.VertexExtraSubversion == 0)
                size += 4;
            if (model.VertexExtras.Count > 0)
                throw Error(
                    $"the model has vertex extras, but VertexExtraSubversion is {Show(model.VertexExtraSubversion)}: " +
                    $"they are stored only for subversion 1 to 3");
        }

        // Joint colours.
        if (model.JointExtraSubversion is { } jointSub && !Ms3dRules.IsJointExtraSubversion(jointSub))
            throw Error($"JointExtraSubversion is {jointSub}; the reader takes 0 and 1");
        if (model.JointExtraSubversion == 1)
        {
            if (model.JointColors.Count != jointCount)
                throw Error(
                    $"JointColors has {MessageText.Count(model.JointColors.Count, "colour", "colours")}, but the model has " +
                    $"{MessageText.Count(jointCount, "joint", "joints")}; JointExtraSubversion 1 stores one for each joint");
            for (int i = 0; i < jointCount; i++)
            {
                if (!Ms3dRules.IsFinite(model.JointColors[i]))
                    throw NotFinite($"JointColors[{i}]");
            }

            size += 4 + ((long)jointCount * Ms3dRules.JointColorSize);
        }
        else
        {
            if (model.JointExtraSubversion == 0)
                size += 4;
            if (model.JointColors.Count > 0)
                throw Error(
                    $"the model has joint colours, but JointExtraSubversion is {Show(model.JointExtraSubversion)}: " +
                    $"they are stored only for subversion 1");
        }

        // Model extra.
        if (model.ModelExtraSubversion is { } modelSub && !Ms3dRules.IsModelExtraSubversion(modelSub))
            throw Error($"ModelExtraSubversion is {modelSub}; the reader takes 0 and 1");
        if (model.ModelExtraSubversion == 1)
        {
            var extra = model.ModelExtra
                ?? throw Error($"ModelExtraSubversion is 1, but ModelExtra is null; subversion 1 stores it");
            if (!Ms3dRules.IsFinite(extra.JointSize))
                throw NotFinite($"ModelExtra.JointSize");
            if (!Ms3dRules.IsFinite(extra.AlphaRef))
                throw NotFinite($"ModelExtra.AlphaRef");
            size += 4 + Ms3dRules.ModelExtraSize;
        }
        else
        {
            if (model.ModelExtraSubversion == 0)
                size += 4;
            if (model.ModelExtra is not null)
                throw Error(
                    $"ModelExtra is set, but ModelExtraSubversion is {Show(model.ModelExtraSubversion)}: it is " +
                    $"stored only for subversion 1");
        }

        return size;
    }

    private static long CheckComments(List<Ms3dComment> comments, string name, int elementCount, string one, string many)
    {
        long size = 0;
        for (int i = 0; i < comments.Count; i++)
        {
            var comment = comments[i] ?? throw Error($"{name}[{i}] is null");
            if (comment.Index < 0 || comment.Index >= elementCount)
                throw Error($"{name}[{i}].Index is {comment.Index}, {Ms3dRules.CommentIndexRule(elementCount, one, many, "model")}");
            size += Ms3dRules.MinCommentSize + comment.RawText.Length;
        }

        return size;
    }

    private static void CheckVertexExtra(Ms3dVertexExtra? extra, int i, int subversion, int jointCount)
    {
        if (extra is null)
            throw Error($"VertexExtras[{i}] is null");
        ReadOnlySpan<byte> bones = [extra.Bone1, extra.Bone2, extra.Bone3];
        for (int k = 0; k < 3; k++)
        {
            if (!Ms3dRules.IsJointIndex(bones[k], jointCount))
                throw Error(
                    $"VertexExtras[{i}].Bone{k + 1} is {bones[k]}, {Ms3dRules.JointIndexRule(jointCount, "model")}");
        }

        if (subversion >= 2 && extra.VertexId is null)
            throw Error($"VertexExtras[{i}].VertexId is null, but VertexExtraSubversion {subversion} stores it");
        if (subversion < 2 && extra.VertexId is not null)
            throw Error($"VertexExtras[{i}].VertexId is set, but VertexExtraSubversion {subversion} does not store it");
        if (subversion == 3 && extra.TagValue is null)
            throw Error($"VertexExtras[{i}].TagValue is null, but VertexExtraSubversion 3 stores it");
        if (subversion < 3 && extra.TagValue is not null)
            throw Error($"VertexExtras[{i}].TagValue is set, but VertexExtraSubversion {subversion} does not store it");
    }

    /// <summary>Checks the key frames of a joint; the property path is made only when a check fails.</summary>
    private static int CheckKeyframes(List<Ms3dKeyframe> keyframes, int joint, string list)
    {
        int count = keyframes.Count;
        if (count > Ms3dRules.MaxCount)
            throw TooMany(count, Ms3dRules.MaxCount, $"Joints[{joint}].{list}");
        for (int k = 0; k < count; k++)
        {
            if (!Ms3dRules.IsFinite(keyframes[k].Time) || !Ms3dRules.IsFinite(keyframes[k].Value))
                throw NotFinite($"Joints[{joint}].{list}[{k}]");
        }

        return count;
    }

    /// <summary>Checks the count of a list of the model; <paramref name="name"/> is a constant name.</summary>
    private static int CheckCount(int count, int max, string name)
    {
        if (count > max)
            throw TooMany(count, max, $"{name}");
        return count;
    }

    // The count is above max, which is 256 or more, so it is never 1.
    private static MeshFileException TooMany(int count, int max, ref InvariantText name) =>
        Error($"{name.ToStringAndClear()} has {count} items; the file holds at most {max}");

    private static void WriteModel(ref SpanWriter w, Ms3dModel model)
    {
        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 345-346
        w.Bytes(Ms3dRules.Id);
        w.I32(model.Version);

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 347-351 and 674-683
        w.U16((ushort)model.Vertices.Count);
        foreach (var vertex in model.Vertices)
        {
            w.U8(vertex.Flags);
            w.V3(vertex.Position);
            w.U8(vertex.BoneId);
            w.U8(vertex.ReferenceCount);
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 352-356 and 748-772
        w.U16((ushort)model.Triangles.Count);
        foreach (var triangle in model.Triangles)
        {
            w.U16(triangle.Flags);
            foreach (ushort index in triangle.VertexIndices)
                w.U16(index);
            foreach (var normal in triangle.Normals)
                w.V3(normal);
            foreach (var uv in triangle.TextureCoordinates)
                w.F32(uv.X);
            foreach (var uv in triangle.TextureCoordinates)
                w.F32(uv.Y);
            w.U8(triangle.SmoothingGroup);
            w.U8(triangle.GroupIndex);
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 357-361 and 831-841
        w.U16((ushort)model.Groups.Count);
        foreach (var group in model.Groups)
        {
            w.U8(group.Flags);
            w.Bytes(group.RawName);
            w.U16((ushort)group.TriangleIndices.Count);
            foreach (ushort index in group.TriangleIndices)
                w.U16(index);
            w.U8((byte)group.MaterialIndex);
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 362-366 and 883-907
        w.U16((ushort)model.Materials.Count);
        foreach (var material in model.Materials)
        {
            w.Bytes(material.RawName);
            w.V4(material.Ambient);
            w.V4(material.Diffuse);
            w.V4(material.Specular);
            w.V4(material.Emissive);
            w.F32(material.Shininess);
            w.F32(material.Transparency);
            w.U8(material.Mode);
            w.Bytes(material.RawTexture);
            w.Bytes(material.RawAlphaMap);
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 367-369
        w.F32(model.AnimationFps);
        w.F32(model.CurrentTime);
        w.I32(model.TotalFrames);

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 370-374, 995-1019 and 933-939
        w.U16((ushort)model.Joints.Count);
        foreach (var joint in model.Joints)
        {
            w.U8(joint.Flags);
            w.Bytes(joint.RawName);
            w.Bytes(joint.RawParentName);
            w.V3(joint.Rotation);
            w.V3(joint.Position);
            w.U16((ushort)joint.RotationKeyframes.Count);
            w.U16((ushort)joint.TranslationKeyframes.Count);
            foreach (var keyframe in joint.RotationKeyframes)
                WriteKeyframe(ref w, keyframe);
            foreach (var keyframe in joint.TranslationKeyframes)
                WriteKeyframe(ref w, keyframe);
        }

        WriteTail(ref w, model);
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 375-422
    private static void WriteTail(ref SpanWriter w, Ms3dModel model)
    {
        if (model.CommentSubversion is not { } commentSub)
            return;
        w.I32(commentSub);
        if (commentSub == 1)
        {
            WriteComments(ref w, model.GroupComments);
            WriteComments(ref w, model.MaterialComments);
            WriteComments(ref w, model.JointComments);
            w.U32(model.ModelComment is null ? 0u : 1u);
            if (model.ModelComment is { } modelComment)
                WriteComment(ref w, modelComment);
        }

        if (model.VertexExtraSubversion is not { } extraSub)
            return;
        w.I32(extraSub);
        if (extraSub > 0)
        {
            // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1260-1275
            foreach (var extra in model.VertexExtras)
            {
                w.U8(extra.Bone1);
                w.U8(extra.Bone2);
                w.U8(extra.Bone3);
                w.U8(extra.Weight0);
                w.U8(extra.Weight1);
                w.U8(extra.Weight2);
                if (extraSub >= 2)
                    w.U32(extra.VertexId!.Value);
                if (extraSub == 3)
                    w.U32(extra.TagValue!.Value);
            }
        }

        if (model.JointExtraSubversion is not { } jointSub)
            return;
        w.I32(jointSub);
        if (jointSub == 1)
        {
            foreach (var color in model.JointColors)
                w.V3(color);
        }

        if (model.ModelExtraSubversion is not { } modelSub)
            return;
        w.I32(modelSub);
        if (modelSub == 1)
        {
            // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1298-1303
            var extra = model.ModelExtra!;
            w.F32(extra.JointSize);
            w.I32(extra.TransparencyMode);
            w.F32(extra.AlphaRef);
        }
    }

    private static void WriteComments(ref SpanWriter w, List<Ms3dComment> comments)
    {
        w.U32((uint)comments.Count);
        foreach (var comment in comments)
            WriteComment(ref w, comment);
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1050-1055
    private static void WriteComment(ref SpanWriter w, Ms3dComment comment)
    {
        w.I32(comment.Index);
        w.I32(comment.RawText.Length);
        w.Bytes(comment.RawText);
    }

    private static void WriteKeyframe(ref SpanWriter w, Ms3dKeyframe keyframe)
    {
        w.F32(keyframe.Time);
        w.V3(keyframe.Value);
    }

    private static string Show(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "null";

    private static MeshFileException NotFinite(ref InvariantText name) =>
        Error($"{name.ToStringAndClear()} has a value that is NaN or infinite");

    private static MeshFileException Error(ref InvariantText message) =>
        new(MessageText.Format($"MS3D model cannot be written: {message.ToStringAndClear()}."));

    private static void CheckStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
            throw new ArgumentException("The stream cannot be written.", nameof(stream));
    }

    /// <summary>Writes little-endian values into a buffer of the size that <see cref="Validate"/> gave.</summary>
    private ref struct SpanWriter(Span<byte> buffer)
    {
        private readonly Span<byte> _buffer = buffer;
        private int _position;

        public void U8(byte value) => _buffer[_position++] = value;

        public void U16(ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(_buffer[_position..], value);
            _position += 2;
        }

        public void I32(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(_buffer[_position..], value);
            _position += 4;
        }

        public void U32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer[_position..], value);
            _position += 4;
        }

        public void F32(float value)
        {
            BinaryPrimitives.WriteSingleLittleEndian(_buffer[_position..], value);
            _position += 4;
        }

        public void V3(Vector3 value)
        {
            F32(value.X);
            F32(value.Y);
            F32(value.Z);
        }

        public void V4(Vector4 value)
        {
            F32(value.X);
            F32(value.Y);
            F32(value.Z);
            F32(value.W);
        }

        public void Bytes(ReadOnlySpan<byte> value)
        {
            value.CopyTo(_buffer[_position..]);
            _position += value.Length;
        }
    }
}
