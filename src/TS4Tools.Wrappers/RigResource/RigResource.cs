// Source: legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs
// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 169-186, 310-334, 459-471

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// RIG resource containing skeleton bone hierarchies and IK chains.
/// Resource Type: 0x8EAF13DE
/// </summary>
/// <remarks>
/// Source: s4pi Wrappers/RigResource/RigResource.cs
/// Supports three formats:
/// - RawGranny: Passthrough for Granny2 binary data
/// - WrappedGranny: Treated as RawGranny (detected by magic 0x8EAF13DE)
/// - Clear: Native parsed format with bones and IK chains
/// <para>
/// Game data: all 19,206 non-empty rigs of the game are Clear format version 3.1. They have no skeleton name and
/// the IK chains are the short form (bone list, pole vector, slot offset, root).
/// </para>
/// <para>
/// s4pi and MorphMaker disagree about major version 4. s4pi (RigResource.cs lines 93-96, 365-390) reads a skeleton
/// name and, for each IK chain, 11 info nodes and a slot info index when the major version is 4 or more. MorphMaker
/// (RIG.cs lines 169-186, 459-471) never reads a skeleton name and always reads the short IK chain. All game data is
/// 3.1, so both readers agree on every rig that exists. No major version 4 rig is known, so no data decides between
/// them. As the project rule says, s4pi wins, and this class follows s4pi for major 4. Issue #396 tracks it.
/// </para>
/// </remarks>
public sealed class RigResource : TypedResource
{
    /// <summary>Resource type identifier.</summary>
    public const uint TypeId = 0x8EAF13DE;

    private const uint DefaultMajor = 3;
    private const uint DefaultMinor = 1;

    // Planned difference from legacy: s4pi (RigResource.cs lines 87-97, 207-218 and 365-390) reads every count and
    // name length with no limit. This class refuses a bone count above 10,000, an IK chain count above 1,000, an IK
    // chain bone count above 1,000 (IkChain.MaxBoneCount) and a name longer than 1,024 chars, so that a damaged
    // file cannot make the reader reserve memory for a count that no rig needs. No game rig comes near the limits.
    // The counts are also checked against the bytes that remain. The writer refuses the same states (see
    // ValidateClear), so that a save never gives a rig that cannot be opened again.
    private const int MaxBoneCount = 10000;
    private const int MaxIkChainCount = 1000;

    /// <summary>
    /// The longest skeleton or bone name that the reader accepts, in UTF-16 chars (the unit of the stored length,
    /// legacy RigResource.cs lines 94 and 213).
    /// </summary>
    internal const int MaxNameLength = 1024;

    // The chars of a name that a writer message shows.
    private const int NamePreviewLength = 32;

    private byte[] _rawGrannyData = [];

    /// <summary>
    /// The format of this rig resource.
    /// </summary>
    public RigFormat Format { get; private set; } = RigFormat.Clear;

    /// <summary>
    /// Major version. The game has only 3 (all 19,206 non-empty rigs are 3.1). The reader accepts 3 and 4.
    /// Only valid for Clear format.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: s4pi (RigResource.cs lines 41-42) starts a new rig at 4.2. This code starts it
    /// at 3.1, the one version that game files have. A 4.2 rig has a skeleton name and 11 info nodes in each IK
    /// chain, a layout that no game file has. Whether the game reads a rig of version 4.2 is not verified. To keep a
    /// skeleton name or the long IK chain fields, set Major to 4 (and Minor to 1 or 2). Below major 4 the writer
    /// refuses them when <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>),
    /// with <see cref="InvalidOperationException"/>. The setter does not refuse a version, so the order in which a
    /// caller sets the version and these fields does not matter (DECISIONS.md D-0025). The minor version gates no
    /// field.
    /// </remarks>
    public uint Major { get; set; } = DefaultMajor;

    /// <summary>
    /// Minor version. The game has only 1 (all 19,206 non-empty rigs are 3.1). The reader accepts 1 and 2.
    /// Only valid for Clear format.
    /// </summary>
    public uint Minor { get; set; } = DefaultMinor;

    /// <summary>
    /// List of bones in this skeleton.
    /// Only valid for Clear format.
    /// </summary>
    public List<RigBone> Bones { get; } = [];

    /// <summary>
    /// Skeleton name. The data holds it only when <see cref="Major"/> is 4 or more, so the property is null for a
    /// version 3 rig. The setter takes any value. Below major 4 the writer refuses a name that is not null or empty
    /// when <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>), with
    /// <see cref="InvalidOperationException"/>, because the name would be lost. The message names the property and
    /// both ways out: set Major to 4, or set SkeletonName to null. From major 4 the writer refuses a name of more than
    /// 1,024 UTF-16 chars and a name that holds half of a surrogate pair.
    /// </summary>
    public string? SkeletonName { get; set; }

    /// <summary>
    /// List of IK chains. Every rig has the list (the count is 0 when there are no chains). A chain has the 11 info
    /// nodes and the slot info index only when <see cref="Major"/> is 4 or more. Below major 4 the reader gives 0 for
    /// them, and the writer refuses a chain where one of them is not 0 when <see cref="TypedResource.Data"/> is read
    /// (<see cref="InvalidOperationException"/>, see <see cref="IkChain.InfoNodeIndices"/>).
    /// </summary>
    public List<IkChain> IkChains { get; } = [];

    /// <summary>
    /// Raw Granny2 data for RawGranny/WrappedGranny formats.
    /// </summary>
    public ReadOnlyMemory<byte> RawGrannyData => _rawGrannyData;

    /// <summary>
    /// Creates a new RIG resource by parsing data.
    /// </summary>
    public RigResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
        {
            // Too short to determine format, treat as raw
            Format = RigFormat.RawGranny;
            _rawGrannyData = data.ToArray();
            return;
        }

        // Detect format based on first two DWORDs
        // Source: RigResource.cs lines 51-73
        uint dw1 = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint dw2 = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);

        if (dw1 == TypeId && dw2 == 0x00000000)
        {
            // WrappedGranny format - treat as raw
            Format = RigFormat.WrappedGranny;
            ParseRawGranny(data);
        }
        else if ((dw1 == 3 || dw1 == 4) && (dw2 == 1 || dw2 == 2))
        {
            // Clear format - native parsed
            Format = RigFormat.Clear;
            ParseClear(data);
        }
        else
        {
            // RawGranny format - passthrough
            Format = RigFormat.RawGranny;
            ParseRawGranny(data);
        }
    }

    /// <summary>
    /// Parses raw Granny2 data (passthrough).
    /// Source: RigResource.cs lines 76-80
    /// </summary>
    private void ParseRawGranny(ReadOnlySpan<byte> data)
    {
        _rawGrannyData = data.ToArray();
    }

    /// <summary>
    /// Parses Clear format with bones and IK chains.
    /// Source: RigResource.cs lines 87-97
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 169-186 reads the same layout for the version 3.1 that
    /// the game uses: version, minor version, bones, IK chains.
    /// Planned difference from legacy: s4pi (RigResource.cs lines 87-97) and MorphMaker (RIG.cs lines 169-186) read
    /// with a BinaryReader and have no check of a count against the bytes that remain. A truncated rig or a count
    /// that is too large gives <see cref="ResourceFormatException"/> here, so a damaged file cannot throw an index
    /// error or reserve memory for a count that the data cannot hold. s4pi does not check for bytes after the last IK
    /// chain either. This code refuses them, because <see cref="Serialize"/> would drop them without a word. The game
    /// data (19,206 non-empty rigs) and the sample mods hold no rig with such bytes.
    /// </remarks>
    private void ParseClear(ReadOnlySpan<byte> data)
    {
        var reader = new BoundedSpanReader(data, "RIG");

        Major = reader.ReadUInt32();
        Minor = reader.ReadUInt32();

        // Read bone list (count-prefixed). Each bone needs at least RigBone.MinSerializedSize bytes.
        int boneCount = reader.ReadInt32();
        CountGuard.Check(boneCount, reader.Remaining, RigBone.MinSerializedSize, "RIG bone");
        if (boneCount > MaxBoneCount)
            throw new ResourceFormatException($"Invalid RIG bone count: {boneCount}");

        Bones.Clear();
        for (int i = 0; i < boneCount; i++)
        {
            int position = reader.Position;
            Bones.Add(RigBone.Read(data, ref position));
            reader.Position = position;
        }

        // Read skeleton name (version 4+ in legacy)
        // Note: Legacy has isTS4 flag affecting this, we assume TS4
        SkeletonName = null;
        if (Major >= 4)
        {
            int nameLength = reader.ReadInt32();

            if (nameLength < 0 || nameLength > MaxNameLength)
                throw new ResourceFormatException($"Invalid RIG skeleton name length: {nameLength}");

            // Legacy RigResource.cs line 94: new String(r.ReadChars(r.ReadInt32())) - a char count, UTF-8 chars
            if (nameLength > 0)
            {
                int position = reader.Position;
                SkeletonName = LegacyChars.ReadUtf8Chars(data, ref position, nameLength, "RIG skeleton name");
                reader.Position = position;
            }
        }

        // Read IK chains. Source: RigResource.cs lines 33, 95-96 - legacy reads them when
        // (major >= 4 || isTS4), and isTS4 is always true, so major-3 TS4 rigs carry an IK chain
        // list too (real game rigs are major 3 with a trailing IK chain count).
        int ikCount = reader.ReadInt32();
        CountGuard.Check(ikCount, reader.Remaining, IkChain.GetMinSerializedSize(Major), "RIG IK chain");
        if (ikCount > MaxIkChainCount)
            throw new ResourceFormatException($"Invalid RIG IK chain count: {ikCount}");

        IkChains.Clear();
        for (int i = 0; i < ikCount; i++)
        {
            int position = reader.Position;
            IkChains.Add(IkChain.Read(data, ref position, Major));
            reader.Position = position;
        }

        reader.ExpectEnd();
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        return Format switch
        {
            RigFormat.RawGranny => _rawGrannyData,
            RigFormat.WrappedGranny => _rawGrannyData,
            RigFormat.Clear => SerializeClear(),
            _ => throw new InvalidOperationException($"Unknown RIG format: {Format}")
        };
    }

    /// <summary>
    /// Serializes Clear format.
    /// Source: RigResource.cs lines 128-152
    /// </summary>
    private byte[] SerializeClear()
    {
        ValidateClear();

        // Calculate total size
        int size = 8; // Major + Minor
        size += 4; // Bone count
        foreach (var bone in Bones)
        {
            size += bone.GetSerializedSize();
        }

        // Skeleton name (version 4+)
        int skeletonNameBytes = 0;
        if (Major >= 4)
        {
            size += 4; // Name length
            skeletonNameBytes = Encoding.UTF8.GetByteCount(SkeletonName ?? "");
            size += skeletonNameBytes;
        }

        // IK chains (every TS4 rig; see Parse)
        {
            size += 4; // IK chain count
            foreach (var chain in IkChains)
            {
                size += chain.GetSerializedSize(Major);
            }
        }

        byte[] buffer = new byte[size];
        int position = 0;

        // Write version
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(position), Major);
        position += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(position), Minor);
        position += 4;

        // Write bones
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(position), Bones.Count);
        position += 4;

        foreach (var bone in Bones)
        {
            bone.Write(buffer.AsSpan(), ref position);
        }

        // Write skeleton name (version 4+)
        if (Major >= 4)
        {
            // Legacy RigResource.cs lines 142-143: char count, then the chars as UTF-8
            byte[] nameBytes = Encoding.UTF8.GetBytes(SkeletonName ?? "");
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(position), (SkeletonName ?? "").Length);
            position += 4;

            if (nameBytes.Length > 0)
            {
                nameBytes.CopyTo(buffer.AsSpan(position));
                position += nameBytes.Length;
            }
        }

        // Write IK chains. Source: RigResource.cs lines 145-149 (major >= 4 || isTS4, isTS4 = true)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(position), IkChains.Count);
            position += 4;

            foreach (var chain in IkChains)
            {
                chain.Write(buffer.AsSpan(), ref position, Major);
            }
        }

        return buffer;
    }

    /// <summary>
    /// Refuses every state that <see cref="ParseClear"/> refuses or reads as another format or another value, so that
    /// a save never gives a rig that cannot be opened again or that lost a value.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: the s4pi writer (RigResource.cs lines 128-152, 220-236 and 392-418) writes any
    /// state. A name or a count above the limits of the reader, or a version that the reader does not take as the
    /// Clear format (RigResource.cs lines 58-72: major 3 or 4, minor 1 or 2), then gives a file that this reader
    /// refuses or reads as raw Granny data. This writer refuses such a state with
    /// <see cref="InvalidOperationException"/> and names the property to change.
    /// </remarks>
    private void ValidateClear()
    {
        if (Major is not (3 or 4) || Minor is not (1 or 2))
            throw new InvalidOperationException(
                $"RIG version {Major}.{Minor} cannot be written: the reader takes a rig as the Clear format only for Major 3 or 4 and Minor 1 or 2. Set Major and Minor.");
        if (Bones.Count > MaxBoneCount)
            throw new InvalidOperationException(
                $"RIG has {Bones.Count} bones but the reader accepts at most {MaxBoneCount}. Remove bones.");
        for (int i = 0; i < Bones.Count; i++)
        {
            var bone = Bones[i] ?? throw new InvalidOperationException($"RIG bone {i} is null. Remove it or set a bone.");
            CheckName(bone.Name, $"bone {i} name");
        }

        if (Major >= 4)
            CheckName(SkeletonName, "skeleton name");
        else if (!string.IsNullOrEmpty(SkeletonName))
            throw new InvalidOperationException(
                $"RIG version {Major}.{Minor} has no skeleton name, so the name \"{Preview(SkeletonName)}\" would be lost. Set Major to 4 (and Minor to 1 or 2), or set SkeletonName to null.");

        if (IkChains.Count > MaxIkChainCount)
            throw new InvalidOperationException(
                $"RIG has {IkChains.Count} IK chains but the reader accepts at most {MaxIkChainCount}. Remove IK chains.");
        for (int i = 0; i < IkChains.Count; i++)
        {
            var chain = IkChains[i] ?? throw new InvalidOperationException($"RIG IK chain {i} is null. Remove it or set a chain.");
            if (chain.Bones.Count > IkChain.MaxBoneCount)
                throw new InvalidOperationException(
                    $"RIG IK chain {i} has {chain.Bones.Count} bones but the reader accepts at most {IkChain.MaxBoneCount}. Remove bones from the chain.");
            if (Major < 4)
                CheckShortChain(chain, i);
        }
    }

    // Planned difference from legacy: below major 4 the s4pi writer (RigResource.cs lines 139-144 for the skeleton
    // name, lines 392-418 for the IK chain) leaves out the skeleton name, the 11 info nodes and the slot info index
    // without notice. The reader (lines 93-94 and 365-390) then gives null and 0 for them. s4pi refuses a set of the
    // skeleton name below major 4 (line 597), but not a set of the IK chain fields (lines 489-513). The default
    // version of a new rig is 3.1 here (4.2 in s4pi), so a caller that sets these values on a new rig would lose them
    // on save. This writer refuses such a value with InvalidOperationException. The values that the reader gives for major 3
    // (null or an empty name, 0 for each index) pass, so a game rig (3.1) saves with no edit. The refusal comes here
    // and not in a setter, because these were plain properties in 0.7.0 (DECISIONS.md D-0025 gives the reason).
    private void CheckShortChain(IkChain chain, int index)
    {
        for (int n = 0; n < IkChain.InfoNodeCount; n++)
        {
            if (chain.InfoNodeIndices[n] != 0)
                throw new InvalidOperationException(
                    $"RIG IK chain {index}: InfoNodeIndices[{n}] is {chain.InfoNodeIndices[n]}, but RIG version {Major}.{Minor} does not store the info nodes, so the value would be lost. Set Major to 4 (and Minor to 1 or 2), or set InfoNodeIndices[{n}] to 0.");
        }

        if (chain.SlotInfoIndex != 0)
            throw new InvalidOperationException(
                $"RIG IK chain {index}: SlotInfoIndex is {chain.SlotInfoIndex}, but RIG version {Major}.{Minor} does not store it, so the value would be lost. Set Major to 4 (and Minor to 1 or 2), or set SlotInfoIndex to 0.");
    }

    // The preview does not end in the first half of a surrogate pair.
    private static string Preview(string name)
    {
        if (name.Length <= NamePreviewLength)
            return name;
        int end = char.IsHighSurrogate(name[NamePreviewLength - 1]) ? NamePreviewLength - 1 : NamePreviewLength;
        return name[..end] + "...";
    }

    // Refuses a name that the reader refuses (more than MaxNameLength UTF-16 chars) and a name that UTF-8 cannot store
    // (a lone surrogate: s4pi refuses it too, with EncoderFallbackException. See LegacyChars.CheckNoLoneSurrogate for the
    // planned difference from legacy, which is the exception type and message).
    private static void CheckName(string? name, string what)
    {
        if (name is null)
            return;
        if (name.Length > MaxNameLength)
            throw new InvalidOperationException(
                $"RIG {what} \"{Preview(name)}\" has {name.Length} UTF-16 chars but the reader accepts at most {MaxNameLength}. Shorten the name to at most {MaxNameLength} UTF-16 chars, and do not cut a surrogate pair in two.");
        LegacyChars.CheckNoLoneSurrogate(name, $"RIG {what}");
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        Format = RigFormat.Clear;
        Major = DefaultMajor;
        Minor = DefaultMinor;
        Bones.Clear();
        IkChains.Clear();
        SkeletonName = null;
        _rawGrannyData = [];
    }

    /// <summary>
    /// Adds a bone to the skeleton.
    /// Only valid for Clear format.
    /// </summary>
    public void AddBone(RigBone bone)
    {
        if (Format != RigFormat.Clear)
            throw new InvalidOperationException("Cannot modify bones in RawGranny format");

        Bones.Add(bone);
        OnChanged();
    }

    /// <summary>
    /// Adds an IK chain to the skeleton.
    /// Only valid for Clear format. Source: RigResource.cs line 599 - legacy only rejects IK chain
    /// access when major &lt; 4 and !isTS4, which never happens for TS4 rigs.
    /// </summary>
    public void AddIkChain(IkChain chain)
    {
        if (Format != RigFormat.Clear)
            throw new InvalidOperationException("Cannot modify IK chains in RawGranny format");

        IkChains.Add(chain);
        OnChanged();
    }

    /// <summary>
    /// Sets raw Granny2 data (changes format to RawGranny).
    /// </summary>
    public void SetRawGrannyData(ReadOnlySpan<byte> data)
    {
        Format = RigFormat.RawGranny;
        _rawGrannyData = data.ToArray();
        Bones.Clear();
        IkChains.Clear();
        SkeletonName = null;
        OnChanged();
    }

    /// <summary>
    /// Finds a bone by name.
    /// </summary>
    public RigBone? FindBone(string name) =>
        Bones.FirstOrDefault(b => b.Name == name);

    /// <summary>
    /// Finds a bone by hash.
    /// </summary>
    public RigBone? FindBone(uint hash) =>
        Bones.FirstOrDefault(b => b.Hash == hash);
}
