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
/// The reader takes the Clear format for any version when the TS4 MorphMaker reading reads the data to the end, as
/// MorphMaker reads every RIG as the Clear format. It passes data through as raw Granny data only when the Clear
/// reading does not read it and s4pi does not take it as the Clear format either. s4pi takes the Clear format only for
/// version 3 or 4 with minor version 1 or 2. See <see cref="Parse"/>.
/// </para>
/// <para>
/// Game data: all 19,206 non-empty rigs of the game are Clear format version 3.1. They have no skeleton name and
/// the IK chains are the short form (bone list, pole vector, slot offset, root).
/// </para>
/// <para>
/// s4pi and MorphMaker disagree about major version 4. s4pi (RigResource.cs lines 93-96, 365-390) reads a skeleton
/// name and, for each IK chain, 11 info nodes and a slot info index when the major version is 4 or more (which, with
/// its format test, means version 4.1 or 4.2). MorphMaker
/// (RIG.cs lines 169-186, 459-471) never reads a skeleton name and always reads the short IK chain. All game data is
/// 3.1, so both readers agree on every rig that exists. No major version 4 rig is known, so no game data decides
/// between them. MorphMaker is the first reference for the formats that it reads (AGENTS.md, DECISIONS.md D-0024), so
/// the reader takes the MorphMaker layout when it reads the data to the end. It takes the s4pi layout only for data
/// that the MorphMaker layout does not read, so that a rig that s4pi wrote still opens. <see cref="Layout"/> keeps
/// the layout that was taken, so that the rig gives back its bytes. A rig that only the s4pi layout reads, with a
/// skeleton name that holds bytes that are not UTF-8, is the one exception: the name gets U+FFFD, as every RIG name
/// does, and the bytes of the name change on save. See <see cref="ParseClear"/>.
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

    // What the reader gave, for the forms that are kept only (DECISIONS.md D-0026): the version of a Clear rig (null
    // for a new rig and for raw Granny data), whether the reader took the extended layout, and whether it gave raw or
    // wrapped Granny data. A kept-only form is written only for a rig that was loaded with it.
    private (uint Major, uint Minor)? _loadedVersion;
    private bool _loadedExtended;
    private bool _loadedRaw;

    /// <summary>
    /// The format of this rig resource. The reader gives <see cref="RigFormat.Clear"/> for every rig that the Clear
    /// reading reads, of any version, and <see cref="RigFormat.RawGranny"/> or <see cref="RigFormat.WrappedGranny"/>
    /// only for data that the Clear reading does not read.
    /// </summary>
    /// <remarks>
    /// Every rig of the game is <see cref="RigFormat.Clear"/>, so raw Granny data is kept only: only a rig that the
    /// reader gave as <see cref="RigFormat.RawGranny"/> or <see cref="RigFormat.WrappedGranny"/> takes
    /// <see cref="SetRawGrannyData"/>, and no call makes a Clear rig raw (DECISIONS.md D-0026). On such a rig,
    /// <see cref="SetRawGrannyData"/> sets <see cref="RigFormat.RawGranny"/> for any data, and the writer refuses data
    /// that would not read back as raw Granny data (see the remarks of <see cref="SetRawGrannyData"/>).
    /// </remarks>
    public RigFormat Format { get; private set; } = RigFormat.Clear;

    /// <summary>
    /// Major version. The game has only 3 (all 19,206 non-empty rigs are 3.1). The reader takes any version with the
    /// compact layout, as TS4 MorphMaker does. The writer takes 3.1, and another version only for a rig that was loaded
    /// with exactly that <see cref="Major"/> and <see cref="Minor"/>. The extended layout of s4pi exists only for 4.1
    /// and 4.2. Only valid for Clear format.
    /// </summary>
    /// <remarks>
    /// <para>Planned difference from legacy: s4pi (RigResource.cs lines 41-42) starts a new rig at 4.2. This code starts
    /// it at 3.1, the one version that game files have. A 4.2 rig of the s4pi layout has a skeleton name and 11 info
    /// nodes in each IK chain, a layout that no game file has. Whether the game reads a rig of version 4.2 is not
    /// verified.</para>
    /// <para>Planned difference from legacy: s4pi (RigResource.cs lines 591-593) and the TS4Tools writer up to issue
    /// #396 write any version. TS4 MorphMaker writes no rig (legacy_references/TS4MorphMaker/src/RIG.cs reads rigs
    /// only), and every game rig is 3.1, so any other version is kept only: a rig that was loaded with it keeps it,
    /// gives back its bytes and can be edited and saved with it, or set to 3.1 and back. For any other rig (a new rig
    /// too) the writer refuses a version other than 3.1 when <see cref="TypedResource.Data"/> is read (for example by
    /// <c>package.ReplaceResource</c>), with <see cref="InvalidOperationException"/> (DECISIONS.md D-0026). So a
    /// skeleton name and the long IK chain fields, which only major 4 with <see cref="RigLayout.Extended"/> stores, can
    /// be kept only on a rig that was loaded with that layout. The setter does not refuse a version, so the order in
    /// which a caller sets the version and these fields does not matter (DECISIONS.md D-0025).</para>
    /// </remarks>
    public uint Major { get; set; } = DefaultMajor;

    /// <summary>
    /// Minor version. The game has only 1 (all 19,206 non-empty rigs are 3.1). The reader takes any value. The writer
    /// takes 3.1, and another version only for a rig that was loaded with it (see <see cref="Major"/>). The minor
    /// version gates no field. Only valid for Clear format.
    /// </summary>
    public uint Minor { get; set; } = DefaultMinor;

    /// <summary>
    /// The layout of a rig of version 4.1 or 4.2: <see cref="RigLayout.Extended"/> (skeleton name and long IK chains,
    /// as s4pi reads it) or <see cref="RigLayout.Compact"/> (neither, as TS4 MorphMaker reads it). Below major 4 the
    /// value changes nothing, because both layouts are the same there. Any other version has only the compact layout.
    /// </summary>
    /// <remarks>
    /// <para>The reader sets <see cref="RigLayout.Extended"/> only for a 4.1 or 4.2 rig that the compact layout does
    /// not read to the end of the data and that the extended layout reads (see <see cref="ParseClear"/>). Every other
    /// rig, and a new rig, has <see cref="RigLayout.Compact"/>, the layout of TS4 MorphMaker and of every game
    /// rig.</para>
    /// <para>Planned difference from legacy: s4pi (RigResource.cs lines 93-96, 365-390) and TS4Tools 0.7.0 write a
    /// major 4 rig in the extended layout only. No game rig has that layout, and TS4 MorphMaker writes no rig, so
    /// <see cref="RigLayout.Extended"/> is kept only (DECISIONS.md D-0026): at a version where it changes the bytes
    /// (major 4), the writer refuses it with <see cref="InvalidOperationException"/> unless the reader gave the rig
    /// that layout. A rig that was loaded with it keeps it and can be set to <see cref="RigLayout.Compact"/> and back.
    /// With <see cref="RigLayout.Compact"/> the writer refuses a <see cref="SkeletonName"/> that is not null or empty
    /// and an IK chain field of the long form that is not 0, as it does below major 4. The setter does not refuse a
    /// value, so the order of the edits does not matter (DECISIONS.md D-0025). The writer also refuses a value that is
    /// not a member of <see cref="RigLayout"/>, and extended data that the compact layout also reads (see
    /// <see cref="Serialize"/>).</para>
    /// </remarks>
    public RigLayout Layout { get; set; } = RigLayout.Compact;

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
    /// the way out: SkeletonName null, and for a rig that was loaded with <see cref="RigLayout.Extended"/> also the
    /// version and layout that store the name (DECISIONS.md D-0026). When the data holds it, the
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
    /// <remarks>
    /// Planned difference from legacy: s4pi (RigResource.cs lines 51-73) takes a rig as the Clear format only when the
    /// first two values are 3 or 4 and 1 or 2, and passes any other data through as raw Granny data. TS4 MorphMaker
    /// (RIG.cs lines 169-186) reads every RIG as the Clear format, with no test of the version. All 19,206 non-empty
    /// rigs of the game and all 639 rigs of the sample mods are version 3.1, and none of them is raw Granny data
    /// (survey of December 2026), so no game data decides. MorphMaker is the first reference for the formats that it
    /// reads (AGENTS.md, DECISIONS.md D-0024), so this reader takes the Clear format for any version when the
    /// MorphMaker reading (the compact layout, see <see cref="ParseClear"/>) reads the data to the end. It takes the
    /// s4pi reading only for data that the MorphMaker reading does not read: the extended layout for version 4.1 or
    /// 4.2, a parse error for a version that s4pi takes as Clear (3 or 4, and 1 or 2), and raw Granny data for any
    /// other version, so that such data still opens and keeps its bytes. The Clear reading checks every count and
    /// name length against the data and refuses a byte after the last IK chain, so raw Granny data takes the Clear
    /// format only when its bytes form a complete rig by chance. No raw rig is known in the game or the sample mods.
    /// </remarks>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Planned difference from legacy: s4pi reads two 4-byte values before it tests the format (RigResource.cs
        // lines 54-55), so it throws for data shorter than 8 bytes. This reader keeps such data as raw Granny data,
        // so that the resource opens and gives back its bytes. Data of 8 bytes or more goes to the format test below.
        if (data.Length < 8)
        {
            // Too short to determine format, treat as raw
            Format = RigFormat.RawGranny;
            _rawGrannyData = data.ToArray();
            _loadedRaw = true;
            return;
        }

        // Detect format based on first two DWORDs
        // Source: RigResource.cs lines 51-73
        uint dw1 = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint dw2 = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);

        if (S4piReadsClear(dw1, dw2))
        {
            // Clear format - native parsed. A rig that fits neither layout is a parse error, as in s4pi.
            Format = RigFormat.Clear;
            ParseClear(data);
            RememberLoadedClear();
            return;
        }

        // Planned difference from legacy (see the remarks): s4pi passes this data through as raw Granny data, and
        // MorphMaker reads it as the Clear format. The MorphMaker reading comes first.
        try
        {
            Format = RigFormat.Clear;
            ParseClear(data);
            RememberLoadedClear();
            return;
        }
        catch (ResourceFormatException)
        {
            ResetClear();
        }

        if (dw1 == TypeId && dw2 == 0x00000000)
        {
            // WrappedGranny format - treat as raw
            Format = RigFormat.WrappedGranny;
            ParseRawGranny(data);
        }
        else
        {
            // RawGranny format - passthrough
            Format = RigFormat.RawGranny;
            ParseRawGranny(data);
        }
        _loadedRaw = true;
    }

    // The forms of a Clear rig that the reader gave, which the writer takes even when they are kept only (D-0026).
    private void RememberLoadedClear()
    {
        _loadedVersion = (Major, Minor);
        _loadedExtended = Layout == RigLayout.Extended;
    }

    // s4pi takes a rig as the Clear format only for these versions (RigResource.cs lines 58-72).
    private static bool S4piReadsClear(uint major, uint minor) => major is 3 or 4 && minor is 1 or 2;

    // s4pi reads the skeleton name and the long IK chains for a Clear rig of major 4 or more (RigResource.cs lines
    // 93-96), and it reads a rig as Clear only for major 3 or 4 with minor 1 or 2. So the s4pi layout exists only for
    // version 4.1 and 4.2.
    private static bool S4piReadsExtended(uint major, uint minor) => major == 4 && minor is 1 or 2;

    // The state of a rig that is not read as the Clear format: the values of a new rig, with no bones.
    private void ResetClear()
    {
        Major = DefaultMajor;
        Minor = DefaultMinor;
        Layout = RigLayout.Compact;
        Bones.Clear();
        IkChains.Clear();
        SkeletonName = null;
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
    /// the game uses, and for every other version: version, minor version, bones, IK chains.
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
        // too (real game rigs are major 3 with a trailing IK chain count). MorphMaker (RIG.cs lines 169-186) reads
        // every version with the compact layout. s4pi has the extended layout only for 4.1 and 4.2 (see
        // S4piReadsExtended), so every other version, a major above 4 too, has the compact layout alone.
        Layout = RigLayout.Compact;
        int tail = reader.Position;
        if (!S4piReadsExtended(Major, Minor))
        {
            (SkeletonName, var chains) = ReadTail(data, tail, longFields: false);
            SetIkChains(chains);
            return;
        }

        // Planned difference from legacy: s4pi (RigResource.cs lines 93-96, 365-390) reads a 4.1 or 4.2 rig with the
        // skeleton name and the long IK chains. MorphMaker (RIG.cs lines 169-186, 459-471) reads it with neither. No
        // rig of major 4 is known, so no game data decides. MorphMaker is the first reference for the formats that it
        // reads (AGENTS.md, DECISIONS.md D-0024), so this code reads the MorphMaker layout first. It reads the s4pi
        // layout only when the data does not fit the MorphMaker one, so that a rig that s4pi wrote still opens. Each
        // reading checks every count and refuses a byte after the last chain, so a layout fits only when it reads the
        // data to the end. The compact layout has no text, so a compact reading that fits always gives back its
        // bytes.
        // The data can fit both. For example, after the bones: the name length 4, 4 NUL chars, the chain count 1, and
        // one long chain with no bones and 0 in every index except InfoNodeIndices[9], which is 2. MorphMaker reads the
        // same 19 ints as 4 short chains (the last one with 2 bones) that end at the same byte. Then MorphMaker wins.
        // s4pi and TS4Tools 0.7.0 read such a rig with other values, and the writer refuses to make one from the
        // extended layout (see Serialize).
        // The s4pi reading of a name gives U+FFFD for a byte that is not valid UTF-8 (LegacyChars.ReadUtf8Chars), so
        // it can reach the end of data that it does not give back: the writer stores EF BF BD for that char (the
        // U+FFFD case of every RIG name, see D-0025). Layout keeps the layout that was taken, so the writer writes
        // the same layout, and the rig gives back its bytes in every other case.
        try
        {
            (SkeletonName, var chains) = ReadTail(data, tail, longFields: false);
            SetIkChains(chains);
            return;
        }
        catch (ResourceFormatException compactError)
        {
            try
            {
                (SkeletonName, var chains) = ReadTail(data, tail, longFields: true);
                SetIkChains(chains);
                Layout = RigLayout.Extended;
            }
            catch (ResourceFormatException extendedError)
            {
                throw new ResourceFormatException(
                    $"RIG version {Major}.{Minor}: the {data.Length - tail} bytes after the {Bones.Count} bones (from offset 0x{tail:X}) fit neither layout of major 4, so the rig is damaged or has a layout that this reader does not know. " +
                    $"The compact layout of TS4 MorphMaker (no skeleton name, short IK chains) fails with \"{compactError.Message}\". " +
                    $"The extended layout of s4pi (skeleton name and long IK chains) fails with \"{extendedError.Message}\".",
                    compactError);
            }
        }
    }

    // Reads the part after the bones: the skeleton name (long fields only) and the IK chains, to the end of the data.
    // It changes no property, so a failed reading leaves nothing behind for the next one. A skeleton
    // name with a byte that is not valid UTF-8 gets U+FFFD, and the writer does not give back the bytes of such a name.
    private static (string? Name, List<IkChain> Chains) ReadTail(ReadOnlySpan<byte> data, int start, bool longFields)
    {
        var reader = new BoundedSpanReader(data, "RIG") { Position = start };

        string? name = null;
        if (longFields)
        {
            int nameLength = reader.ReadInt32();

            if (nameLength < 0 || nameLength > MaxNameLength)
                throw new ResourceFormatException($"Invalid RIG skeleton name length: {nameLength}");

            // Legacy RigResource.cs line 94: new String(r.ReadChars(r.ReadInt32())) - a char count, UTF-8 chars
            if (nameLength > 0)
            {
                int position = reader.Position;
                name = LegacyChars.ReadUtf8Chars(data, ref position, nameLength, "RIG skeleton name");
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
        return (name, chains);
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
            RigFormat.RawGranny or RigFormat.WrappedGranny => SerializeRaw(),
            RigFormat.Clear => SerializeClear(),
            _ => throw new InvalidOperationException($"Unknown RIG format: {Format}")
        };
    }

    /// <summary>
    /// Gives the raw Granny data, after a check that the reader reads it back as raw Granny data.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: the s4pi writer (RigResource.cs lines 107-111) writes the raw data as it is. The
    /// reader takes the Clear format for any data that the Clear reading reads to the end (see <see cref="Parse"/>),
    /// and for data that s4pi takes as Clear (version 3 or 4, and 1 or 2) it refuses data that neither layout reads.
    /// Empty data is a new Clear rig. Data that <see cref="SetRawGrannyData"/> set in such a form would read back as
    /// a Clear rig or not at all, so this writer refuses it with <see cref="InvalidOperationException"/>. Raw data that
    /// the reader gave always passes, so such a rig gives back its bytes. Raw and wrapped Granny data are the same
    /// pass-through, so data of one form that reads back as the other passes.
    /// </remarks>
    private ReadOnlyMemory<byte> SerializeRaw()
    {
        RigFormat readBack;
        try
        {
            readBack = new RigResource(Key, _rawGrannyData).Format;
        }
        catch (ResourceFormatException ex)
        {
            throw new InvalidOperationException(
                $"RIG raw Granny data of {_rawGrannyData.Length} bytes cannot be written: it starts with the Clear version {ClearVersionOf(_rawGrannyData)}, and the reader refuses it as a Clear rig ({ex.Message}). To store a Clear rig, correct the data and make a new RigResource from it (SetRawGrannyData always keeps the data as raw Granny data). To store raw Granny data, set data that the reader does not read as a Clear rig: data that starts with the version 3.1, 3.2, 4.1 or 4.2 is always read as one.",
                ex);
        }

        if (readBack == RigFormat.Clear)
            throw new InvalidOperationException(
                _rawGrannyData.Length == 0
                    ? "RIG raw Granny data is empty, and the reader reads empty data as a new Clear rig. Set raw data that is not empty."
                    : $"RIG raw Granny data of {_rawGrannyData.Length} bytes cannot be written: the reader reads it as a Clear rig, so it would read back with other values. To store it as a Clear rig, make a new RigResource from these bytes (SetRawGrannyData always keeps the data as raw Granny data). To store raw Granny data, set data that the reader does not read as a Clear rig.");
        return _rawGrannyData;
    }

    // The first two values of data that s4pi takes as the Clear format, for a message.
    private static string ClearVersionOf(byte[] data) =>
        $"{BinaryPrimitives.ReadUInt32LittleEndian(data)}.{BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4))}";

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

        // The reader takes the compact layout first (see ParseClear). Extended data that the compact layout also
        // reads would read back as other values, so the writer refuses it. Such data never comes from the reader: it
        // would have read the rig as compact.
        if (longFields && CompactLayoutReads(buffer, tail))
            throw new InvalidOperationException(
                $"RIG version {Major}.{Minor} with Layout Extended gives data that also fits the compact layout, and the reader takes the compact layout first, so the rig would read back with other values. Change the skeleton name or the IK chains, or set Layout to RigLayout.Compact (which stores no skeleton name and no long IK chain field).");

        return buffer;
    }

    private static bool CompactLayoutReads(ReadOnlySpan<byte> data, int start)
    {
        try
        {
            ReadTail(data, start, longFields: false);
            return true;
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
    /// state. A name or a count above the limits of the reader then gives a file that this reader refuses. This writer
    /// refuses such a state with <see cref="InvalidOperationException"/> and names the property to change. The writer
    /// takes any version for the compact layout, because the reader reads the compact layout of every version (see
    /// <see cref="Parse"/>). It refuses the extended layout for major 4 with a minor other than 1 or 2 and for a major
    /// above 4: the reader reads the extended layout only for 4.1 and 4.2, as s4pi does, so such a rig would read back
    /// with other values or as raw Granny data. Below major 4 the layout changes nothing.
    /// <para>Planned difference from legacy: neither s4pi nor TS4 MorphMaker (which writes no rig) refuses a version or
    /// a layout. This writer refuses a version other than 3.1 and the extended layout of major 4 unless the rig was
    /// loaded with exactly that form, because no game rig has them and TS4Tools does not write a form that neither the
    /// game nor TS4 MorphMaker makes (DECISIONS.md D-0026). Every game rig is 3.1 with the compact layout.</para>
    /// </remarks>
    private void ValidateClear()
    {
        if (Layout is not (RigLayout.Extended or RigLayout.Compact))
            throw new InvalidOperationException(
                // The way out names Extended only where the writer takes it: below major 4, where the layout changes no
                // byte, and for a rig that was loaded with the extended layout (DECISIONS.md D-0026).
                $"RIG Layout {(int)Layout} is not a member of RigLayout. Set Layout to {(Major < 4 || _loadedExtended ? "RigLayout.Extended or RigLayout.Compact" : "RigLayout.Compact")}.");
        // Planned difference from legacy (see the remarks): kept-only forms. DECISIONS.md D-0026.
        if ((Major, Minor) != (DefaultMajor, DefaultMinor) && (Major, Minor) != _loadedVersion)
            throw new InvalidOperationException(
                $"RIG: the version is {Major}.{Minor} (Major {Major}, Minor {Minor}). The game has rigs of version 3.1 only, and TS4 MorphMaker writes no rig. Version {Major}.{Minor} is written only for a rig that was loaded with it. Set Major to 3 and Minor to 1{LoadedVersionChoice()}.");
        if (HasLongFields && !_loadedExtended)
            throw new InvalidOperationException(
                $"RIG: Layout is Extended at version {Major}.{Minor}. The game has rigs of the compact layout only, and TS4 MorphMaker writes no rig (it reads every rig with the compact layout). The extended layout is written only for a rig that was loaded with it. Set Layout to RigLayout.Compact, which stores no skeleton name and no long IK chain field.");
        // A rig that was loaded with the extended layout has the version 4.1 or 4.2, so after the checks above this
        // holds. It stays as a guard of the reader rule: the reader takes the extended layout only for 4.1 and 4.2.
        if (HasLongFields && !S4piReadsExtended(Major, Minor))
            throw new InvalidOperationException(
                $"RIG version {Major}.{Minor} with Layout Extended cannot be written: the reader takes the extended layout of s4pi only for version 4.1 and 4.2, as s4pi does, and reads every other version with the compact layout of TS4 MorphMaker, so the rig would read back with other values. Set Layout to RigLayout.Compact.");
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
                $"{RigWithNoLongFields()} has no skeleton name, so the name \"{Preview(SkeletonName)}\" would be lost. {KeepLongFieldsOr("set SkeletonName to null")}.");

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
                    $"RIG IK chain {index}: InfoNodeIndices[{n}] is {chain.InfoNodeIndices[n]}, but {RigWithNoLongFields()} does not store the info nodes, so the value would be lost. {KeepLongFieldsOr($"set InfoNodeIndices[{n}] to 0")}.");
        }

        if (chain.SlotInfoIndex != 0)
            throw new InvalidOperationException(
                $"RIG IK chain {index}: SlotInfoIndex is {chain.SlotInfoIndex}, but {RigWithNoLongFields()} does not store it, so the value would be lost. {KeepLongFieldsOr("set SlotInfoIndex to 0")}.");
    }

    // Names a rig that stores no skeleton name and only short IK chains. Below major 4 the version says it. From
    // major 4 the layout says it (the writer writes the compact layout for every version).
    private string RigWithNoLongFields() =>
        Major >= 4 ? $"RIG version {Major}.{Minor} with Layout Compact" : $"RIG version {Major}.{Minor}";

    // The end of the version message: the kept-only version that the rig was loaded with is a choice too.
    private string LoadedVersionChoice() =>
        _loadedVersion is { } loaded && loaded != (DefaultMajor, DefaultMinor)
            ? $", or set them back to {loaded.Major} and {loaded.Minor}, the version that the rig was loaded with"
            : "";

    // The step that keeps the skeleton name and the long IK chain fields, or the other remedy. Only a rig that was
    // loaded with the extended layout (version 4.1 or 4.2) can store them (D-0026).
    private string KeepLongFieldsOr(string remedy)
    {
        if (_loadedVersion is not { } loaded || !_loadedExtended)
            return $"Only a rig that was loaded with Layout Extended stores it, so {remedy}";
        return (Major, Minor) == loaded
            ? $"Set Layout to RigLayout.Extended, or {remedy}"
            : $"Set Major to {loaded.Major}, Minor to {loaded.Minor} and Layout to RigLayout.Extended, or {remedy}";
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
        Layout = RigLayout.Compact;
        Bones.Clear();
        IkChains.Clear();
        SkeletonName = null;
        _rawGrannyData = [];
        _loadedVersion = null;
        _loadedExtended = false;
        _loadedRaw = false;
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
    /// Sets raw Granny2 data (changes format to RawGranny) of a rig that was loaded as raw or wrapped Granny data.
    /// </summary>
    /// <remarks>
    /// <para>Every game rig is a Clear rig, and TS4 MorphMaker writes no rig and reads every rig as the Clear format,
    /// so raw Granny data is kept only (DECISIONS.md D-0026): this method refuses, with
    /// <see cref="InvalidOperationException"/>, a rig that the reader did not give as <see cref="RigFormat.RawGranny"/>
    /// or <see cref="RigFormat.WrappedGranny"/>, a new rig too. Planned difference from legacy: the s4pi setter of
    /// <c>RawGranny</c> (RigResource.cs lines 572-587) parses any data again, so it can turn a Clear rig into raw
    /// Granny data.</para>
    /// <para>On a rig that was loaded as raw Granny data, the writer refuses data that the reader would not read back
    /// as raw Granny data, when <see cref="TypedResource.Data"/> is read (<see cref="InvalidOperationException"/>):
    /// empty data, data that the Clear reading reads to the end, and data with the version 3 or 4 and 1 or 2 that the
    /// Clear reading refuses. This method always keeps the data as raw Granny data, and no call makes the rig a Clear
    /// rig again. To store data that the Clear reading reads as a Clear rig, make a new <see cref="RigResource"/> from
    /// the bytes.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The rig was not loaded as raw or wrapped Granny data.</exception>
    public void SetRawGrannyData(ReadOnlySpan<byte> data)
    {
        // Planned difference from legacy (see the remarks). DECISIONS.md D-0026.
        if (!_loadedRaw)
            throw new InvalidOperationException(
                "RIG: SetRawGrannyData makes the rig raw Granny data. The game has Clear rigs only, and TS4 MorphMaker writes no rig and reads every rig as the Clear format. Raw Granny data is written only for a rig that was loaded as raw Granny data. Edit the bones and IK chains of this Clear rig, or make a new RigResource from the raw bytes.");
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
