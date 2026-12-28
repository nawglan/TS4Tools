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
/// 3.1, so both readers agree on every rig that exists. No major version 4 rig is known, so no game data decides
/// between them. Each file decides for itself: the reader takes the layout that reads the data exactly to the end,
/// the s4pi layout first, and <see cref="Layout"/> keeps it, so that the rig gives back its bytes. A rig that only
/// the s4pi layout reads, with a skeleton name that holds bytes that are not UTF-8, is the one exception: the name
/// gets U+FFFD, as every RIG name does, and the bytes of the name change on save. See <see cref="ParseClear"/>.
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
    /// at 3.1, the one version that game files have. A 4.2 rig of the s4pi layout has a skeleton name and 11 info
    /// nodes in each IK chain, a layout that no game file has. Whether the game reads a rig of version 4.2 is not
    /// verified. To keep a skeleton name or the long IK chain fields, set Major to 4 (and Minor to 1 or 2), with
    /// <see cref="Layout"/> <see cref="RigLayout.Extended"/> (the default). Below major 4 the writer refuses them when <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>),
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
    /// The layout of a rig of <see cref="Major"/> 4: <see cref="RigLayout.Extended"/> (skeleton name and long IK chains,
    /// as s4pi reads it) or <see cref="RigLayout.Compact"/> (neither, as TS4 MorphMaker reads it). Below major 4 the
    /// value changes nothing, because both layouts are the same there.
    /// </summary>
    /// <remarks>
    /// The reader sets <see cref="RigLayout.Compact"/> only for a major 4 rig that the compact layout reads to the end
    /// of the data and that the extended layout does not read exactly: the extended reading fails, or it gives a
    /// skeleton name with bytes that are not UTF-8 (see <see cref="ParseClear"/>). Every other rig, and a new rig, has <see cref="RigLayout.Extended"/>, so a rig that a caller
    /// raises to major 4 gets the layout of 0.7.0. Set the value to choose the layout of a major 4 rig that you write.
    /// With <see cref="RigLayout.Compact"/> the writer refuses a <see cref="SkeletonName"/> that is not null or empty
    /// and an IK chain field of the long form that is not 0, as it does below major 4. The setter does not refuse a
    /// value, so the order of the edits does not matter (DECISIONS.md D-0025). The writer refuses a value that is not
    /// a member of <see cref="RigLayout"/>.
    /// </remarks>
    public RigLayout Layout { get; set; } = RigLayout.Extended;

    /// <summary>
    /// List of bones in this skeleton.
    /// Only valid for Clear format.
    /// </summary>
    public List<RigBone> Bones { get; } = [];

    /// <summary>
    /// Skeleton name. The data holds it only when <see cref="Major"/> is 4 or more and <see cref="Layout"/> is
    /// <see cref="RigLayout.Extended"/>, so the property is null for a version 3 rig. The setter takes any value. When
    /// the data does not hold it, the writer refuses a name that is not null or empty when
    /// <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>), with
    /// <see cref="InvalidOperationException"/>, because the name would be lost. The message names the property and
    /// both ways out: the version or layout that stores the name, or SkeletonName null. When the data holds it, the
    /// writer refuses a name of more than 1,024 UTF-16 chars and a name that holds half of a surrogate pair.
    /// </summary>
    public string? SkeletonName { get; set; }

    /// <summary>
    /// List of IK chains. Every rig has the list (the count is 0 when there are no chains). A chain has the 11 info
    /// nodes and the slot info index only when <see cref="Major"/> is 4 or more and <see cref="Layout"/> is
    /// <see cref="RigLayout.Extended"/>. In any other case the reader gives 0 for them, and the writer refuses a chain where one of them is not 0 when <see cref="TypedResource.Data"/> is read
    /// (<see cref="InvalidOperationException"/>, see <see cref="IkChain.InfoNodeIndices"/>).
    /// </summary>
    public List<IkChain> IkChains { get; } = [];

    // True when the data holds the skeleton name and the long IK chains.
    private bool HasLongFields => Major >= 4 && Layout == RigLayout.Extended;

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

        // Below major 4 both references read the same layout. Source: RigResource.cs lines 33, 93-96 - legacy reads the
        // IK chains when (major >= 4 || isTS4), and isTS4 is always true, so major-3 TS4 rigs carry an IK chain list
        // too (real game rigs are major 3 with a trailing IK chain count).
        Layout = RigLayout.Extended;
        int tail = reader.Position;
        if (Major < 4)
        {
            (SkeletonName, var chains, _) = ReadTail(data, tail, longFields: false);
            SetIkChains(chains);
            return;
        }

        // Planned difference from legacy: s4pi (RigResource.cs lines 93-96, 365-390) reads a major 4 rig with the
        // skeleton name and the long IK chains. MorphMaker (RIG.cs lines 169-186, 459-471) reads it with neither. No
        // rig of major 4 is known, so no game data decides. This code lets the file decide: it reads the s4pi layout
        // first, and the MorphMaker layout when the data does not fit the s4pi one. Each reading checks every count
        // and refuses a byte after the last chain, so a layout fits only when it reads the data exactly to the end.
        // The data can fit both. For example, after the bones: the name length 4, 4 NUL chars, the chain count 1, and
        // one long chain with no bones and 0 in every index except InfoNodeIndices[9], which is 2. MorphMaker reads the
        // same 19 ints as 4 short chains (the last one with 2 bones) that end at the same byte. Then s4pi wins, as the
        // project rule says for a disagreement that game data does not decide.
        // One more rule keeps the bytes of a MorphMaker rig. The s4pi reading of a name gives U+FFFD for a byte that
        // is not valid UTF-8 (LegacyChars.ReadUtf8Chars), so it can reach the end of data that it does not give back:
        // the writer stores EF BF BD for that char. Such a reading is not exact. The order is therefore: the s4pi
        // layout when it reads the data exactly, then the MorphMaker layout, then the s4pi layout with a name that
        // holds bytes that are not UTF-8 (the U+FFFD case of every RIG name, see D-0025). Layout keeps the layout that
        // was taken, so the writer writes the same layout, and the rig gives back its bytes in the first two cases.
        (string? Name, List<IkChain> Chains, bool Exact)? extended = null;
        ResourceFormatException? extendedError = null;
        try
        {
            extended = ReadTail(data, tail, longFields: true);
        }
        catch (ResourceFormatException error)
        {
            extendedError = error;
        }

        if (extended is { Exact: true } exact)
        {
            SkeletonName = exact.Name;
            SetIkChains(exact.Chains);
            return;
        }

        try
        {
            (SkeletonName, var chains, _) = ReadTail(data, tail, longFields: false);
            SetIkChains(chains);
            Layout = RigLayout.Compact;
        }
        catch (ResourceFormatException compactError)
        {
            if (extended is { } lossy)
            {
                SkeletonName = lossy.Name;
                SetIkChains(lossy.Chains);
                return;
            }

            throw new ResourceFormatException(
                $"RIG version {Major}.{Minor}: the {data.Length - tail} bytes after the {Bones.Count} bones (from offset 0x{tail:X}) fit neither layout of major 4, so the rig is damaged or has a layout that this reader does not know. " +
                $"The extended layout of s4pi (skeleton name and long IK chains) fails with \"{extendedError!.Message}\". " +
                $"The compact layout of TS4 MorphMaker (no skeleton name, short IK chains) fails with \"{compactError.Message}\".",
                extendedError);
        }
    }

    // Reads the part after the bones: the skeleton name (long fields only) and the IK chains, to the end of the data.
    // It changes no property, so a failed reading leaves nothing behind for the next one. Exact is false when the
    // skeleton name holds a byte that is not valid UTF-8: the name then has U+FFFD, and the writer does not give back
    // the bytes of the name.
    private static (string? Name, List<IkChain> Chains, bool Exact) ReadTail(ReadOnlySpan<byte> data, int start, bool longFields)
    {
        var reader = new BoundedSpanReader(data, "RIG") { Position = start };

        string? name = null;
        bool exact = true;
        if (longFields)
        {
            int nameLength = reader.ReadInt32();

            if (nameLength < 0 || nameLength > MaxNameLength)
                throw new ResourceFormatException($"Invalid RIG skeleton name length: {nameLength}");

            // Legacy RigResource.cs line 94: new String(r.ReadChars(r.ReadInt32())) - a char count, UTF-8 chars
            if (nameLength > 0)
            {
                int position = reader.Position;
                int nameStart = position;
                name = LegacyChars.ReadUtf8Chars(data, ref position, nameLength, "RIG skeleton name");
                exact = data[nameStart..position].SequenceEqual(Encoding.UTF8.GetBytes(name));
                reader.Position = position;
            }
        }

        int ikCount = reader.ReadInt32();
        CountGuard.Check(ikCount, reader.Remaining, IkChain.GetMinSerializedSize(longFields), "RIG IK chain");
        if (ikCount > MaxIkChainCount)
            throw new ResourceFormatException($"Invalid RIG IK chain count: {ikCount}");

        var chains = new List<IkChain>(ikCount);
        for (int i = 0; i < ikCount; i++)
        {
            int position = reader.Position;
            chains.Add(IkChain.Read(data, ref position, longFields));
            reader.Position = position;
        }

        reader.ExpectEnd();
        return (name, chains, exact);
    }

    private void SetIkChains(List<IkChain> chains)
    {
        IkChains.Clear();
        IkChains.AddRange(chains);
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

        // Skeleton name (major 4, extended layout)
        bool longFields = HasLongFields;
        int skeletonNameBytes = 0;
        if (longFields)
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
                size += chain.GetSerializedSize(longFields);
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

        int tail = position;

        // Write skeleton name (major 4, extended layout)
        if (longFields)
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
                chain.Write(buffer.AsSpan(), ref position, longFields);
            }
        }

        // The reader takes the extended layout first when it reads the data exactly (see ParseClear). Compact data that
        // the extended layout also reads exactly would read back as other values, so the writer refuses it. Such data
        // never comes from the reader: it would have read the rig as extended.
        if (Major >= 4 && Layout == RigLayout.Compact && ExtendedLayoutReadsExactly(buffer, tail))
            throw new InvalidOperationException(
                $"RIG version {Major}.{Minor} with Layout Compact gives data that also fits the extended layout, and the reader takes the extended layout first, so the rig would read back with other values. Set Layout to RigLayout.Extended, or change the IK chains.");

        return buffer;
    }

    private static bool ExtendedLayoutReadsExactly(ReadOnlySpan<byte> data, int start)
    {
        try
        {
            return ReadTail(data, start, longFields: true).Exact;
        }
        catch (ResourceFormatException)
        {
            return false;
        }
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
        if (Layout is not (RigLayout.Extended or RigLayout.Compact))
            throw new InvalidOperationException(
                $"RIG Layout {(int)Layout} is not a member of RigLayout. Set Layout to RigLayout.Extended or RigLayout.Compact.");
        if (Bones.Count > MaxBoneCount)
            throw new InvalidOperationException(
                $"RIG has {Bones.Count} bones but the reader accepts at most {MaxBoneCount}. Remove bones.");
        for (int i = 0; i < Bones.Count; i++)
        {
            var bone = Bones[i] ?? throw new InvalidOperationException($"RIG bone {i} is null. Remove it or set a bone.");
            CheckName(bone.Name, $"bone {i} name");
        }

        if (HasLongFields)
            CheckName(SkeletonName, "skeleton name");
        else if (!string.IsNullOrEmpty(SkeletonName))
            throw new InvalidOperationException(
                $"{RigWithNoLongFields()} has no skeleton name, so the name \"{Preview(SkeletonName)}\" would be lost. {KeepLongFields()}, or set SkeletonName to null.");

        if (IkChains.Count > MaxIkChainCount)
            throw new InvalidOperationException(
                $"RIG has {IkChains.Count} IK chains but the reader accepts at most {MaxIkChainCount}. Remove IK chains.");
        for (int i = 0; i < IkChains.Count; i++)
        {
            var chain = IkChains[i] ?? throw new InvalidOperationException($"RIG IK chain {i} is null. Remove it or set a chain.");
            if (chain.Bones.Count > IkChain.MaxBoneCount)
                throw new InvalidOperationException(
                    $"RIG IK chain {i} has {chain.Bones.Count} bones but the reader accepts at most {IkChain.MaxBoneCount}. Remove bones from the chain.");
            if (!HasLongFields)
                CheckShortChain(chain, i);
        }
    }

    // Planned difference from legacy: below major 4 the s4pi writer (RigResource.cs lines 139-144 for the skeleton
    // name, lines 392-418 for the IK chain) leaves out the skeleton name, the 11 info nodes and the slot info index
    // without notice. The reader (lines 93-94 and 365-390) then gives null and 0 for them. s4pi refuses a set of the
    // skeleton name below major 4 (line 597), but not a set of the IK chain fields (lines 489-513). The default
    // version of a new rig is 3.1 here (4.2 in s4pi), so a caller that sets these values on a new rig would lose them
    // on save. This writer refuses such a value with InvalidOperationException. The values that the reader gives for
    // major 3 (null or an empty name, 0 for each index) pass, so a game rig (3.1) saves with no edit. The compact
    // layout of major 4 (the MorphMaker layout, which s4pi does not write) stores these fields no more than major 3
    // does, so the writer refuses them there too, and the reader gives the same null and 0. The refusal comes here
    // and not in a setter, because these were plain properties in 0.7.0 (DECISIONS.md D-0025 gives the reason).
    private void CheckShortChain(IkChain chain, int index)
    {
        for (int n = 0; n < IkChain.InfoNodeCount; n++)
        {
            if (chain.InfoNodeIndices[n] != 0)
                throw new InvalidOperationException(
                    $"RIG IK chain {index}: InfoNodeIndices[{n}] is {chain.InfoNodeIndices[n]}, but {RigWithNoLongFields()} does not store the info nodes, so the value would be lost. {KeepLongFields()}, or set InfoNodeIndices[{n}] to 0.");
        }

        if (chain.SlotInfoIndex != 0)
            throw new InvalidOperationException(
                $"RIG IK chain {index}: SlotInfoIndex is {chain.SlotInfoIndex}, but {RigWithNoLongFields()} does not store it, so the value would be lost. {KeepLongFields()}, or set SlotInfoIndex to 0.");
    }

    // Names a rig that stores no skeleton name and only short IK chains. Below major 4 the version says it. At major 4
    // the layout says it.
    private string RigWithNoLongFields() =>
        Major >= 4 ? $"RIG version {Major}.{Minor} with Layout Compact" : $"RIG version {Major}.{Minor}";

    // The step that keeps the skeleton name and the long IK chain fields.
    private string KeepLongFields() => (Major >= 4, Layout == RigLayout.Extended) switch
    {
        (true, _) => "Set Layout to RigLayout.Extended",
        (false, true) => "Set Major to 4 (and Minor to 1 or 2)",
        (false, false) => "Set Major to 4 (and Minor to 1 or 2) and Layout to RigLayout.Extended",
    };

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
        Layout = RigLayout.Extended;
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
