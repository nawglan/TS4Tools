// Source: legacy s4pi has no wrapper for type 0x010FAF71. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 4 ("0x010FAF71  UNKN   .bnry"). The layout
// comes from a survey of every resource of the type in the game install (46 index entries in 22 packages, 44 of them
// non-empty, 16 distinct contents, versions 1, 2 and 3; every size equals the size that the header gives). The
// AgeGenderFlags type is the legacy one (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs).

using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// One column of a <see cref="ModifierVariantTableResource"/>: the sim variant that the column is for, and one instance
/// id per table row.
/// </summary>
/// <param name="AgeGender">The ages and genders of the column (0 for the unlabelled column, see the resource remarks).</param>
/// <param name="Species">The species of the column (version 2 and later; null in version 1).</param>
/// <param name="OccultTypes">The occult type of the column (version 3 only; null before).</param>
/// <param name="Instances">
/// One instance id per row. In a labelled column it is the instance of a sculpt (0x9D1AB874) or sim modifier
/// (0xC5F6763E) resource, or <see cref="ModifierVariantTableResource.NoInstance"/> when the row has no variant for the
/// column.
/// </param>
public sealed record ModifierVariantColumn(
    AgeGenderFlags AgeGender,
    uint? Species,
    uint? OccultTypes,
    IReadOnlyList<ulong> Instances);

/// <summary>
/// Table of sculpt and sim modifier variants (type 0x010FAF71, no legacy wrapper). Each row is one modifier. Each column
/// is one kind of sim (ages and genders, species, occult type) and gives the instance id of the variant of the
/// modifier for that kind of sim. The class name is descriptive: no Sims4Studio name is known.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 4 ("0x010FAF71  UNKN   .bnry"). The layout
/// comes from a survey of every resource of the type in the game install: 46 index entries in base game, EP01, EP04,
/// EP11, EP14 and GP12 packages (2 of them are 0-byte deletion entries in Delta/EP01), 16 distinct contents of 12 to
/// 10,032 bytes, versions 1, 2 and 3.</para>
/// <code>
/// uint32 version (1, 2 or 3), uint32 columnCount, uint32 rowCount
/// columnCount columns:
///   uint32 ageGender
///   uint32 species       (version 2 and later)
///   uint32 occultTypes   (version 3)
///   rowCount x uint64 instance
/// </code>
/// <para>Proven: the layout. In every resource the size is exactly
/// 12 + columnCount * (4 * version + 8 * rowCount), and no other split fits. The same instance in version 2 and in
/// version 3 (EP04 and Delta/EP04, EP11 and Delta/EP11) has the same columns and values; version 3 adds one uint32 per
/// column (and in some resources one more column).</para>
/// <para>Proven: the cells are resource instance ids. Most cells are instances of sculpt (0x9D1AB874) or sim
/// modifier (0xC5F6763E) resources in the same packs; 0xFFFFFFFFFFFFFFFF marks a row with no variant for the
/// column.</para>
/// <para>Proven: the first column word is an age and gender flag set (<see cref="AgeGenderFlags"/>, plus 0x80 for
/// infants, which the legacy enum predates). Every referenced sim modifier carries its own age and gender value
/// (its <c>Gender</c> field), and it always shares bits with the column value; for the 0x3002, 0x3080, 0x3004, 0x3078
/// and 0x307C columns it is equal in every case.</para>
/// <para>Inferred from which packs carry which values (not confirmed by an export): the second word is the species
/// (1 in base game and GP12, 2, 3 and 4 in EP04 Cats and Dogs, 5 in EP11 Cottage Living, 6 in EP14 Horse Ranch, the
/// numbering that CasPresetResource and SimHotspotControlResource read), and the third word is the occult type (32
/// only in GP12 Werewolves, 1 for humans and horses, 0 for cats and dogs).</para>
/// <para>Not known: version 3 tables have a column with all three words 0. Its cells are not instances of resources
/// in the game packages; in one table they are 0xFFFFFFFFFFFFFFFF in the same rows as another column. The wrapper
/// keeps it as a normal column.</para>
/// <para>The wrapper is read-only. It writes the table back from the parsed columns, which gives the original bytes
/// for every resource in the game install. Versions other than 1, 2 and 3 are refused, and so is data whose size is
/// not the size that the header gives. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class ModifierVariantTableResource : TypedResource
{
    /// <summary>Type ID for modifier variant tables.</summary>
    public const uint TypeId = 0x010FAF71;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 3;

    /// <summary>The lowest version found in game data.</summary>
    public const uint MinSupportedVersion = 1;

    /// <summary>The size of the header in bytes.</summary>
    public const int HeaderSize = 12;

    /// <summary>The cell value for a row that has no variant for the column.</summary>
    public const ulong NoInstance = ulong.MaxValue;

    private const string Name = "Modifier variant table";

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty { get; private set; } = true;

    /// <summary>Format version (1, 2 or 3); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The number of rows. Every column has this many instances.</summary>
    public uint RowCount { get; private set; }

    /// <summary>The columns in file order.</summary>
    public IReadOnlyList<ModifierVariantColumn> Columns { get; private set; } = [];

    /// <inheritdoc/>
    public ModifierVariantTableResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>The size of a column header in bytes for a version: 4 bytes per header word.</summary>
    public static int ColumnHeaderSize(uint version) => checked(4 * (int)version);

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the {HeaderSize} header bytes");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (version is < MinSupportedVersion or > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint columnCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint rowCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);

        int headerSize = ColumnHeaderSize(version);
        long available = data.Length - HeaderSize;
        if (rowCount > available / 8)
            throw new ResourceFormatException(
                $"{Name}: {rowCount} rows are declared, but only {available} bytes follow the header");
        long columnSize = headerSize + 8L * rowCount;
        if (columnCount > available / columnSize)
            throw new ResourceFormatException(
                $"{Name}: {columnCount} columns of {columnSize} bytes are declared, but only {available} bytes follow " +
                "the header");
        long expected = HeaderSize + columnCount * columnSize;
        if (expected != data.Length)
            throw new ResourceFormatException(
                $"{Name}: the header gives {expected} bytes ({columnCount} columns of {rowCount} rows, version " +
                $"{version}), but the data has {data.Length}");

        int rows = (int)rowCount;
        var columns = new ModifierVariantColumn[columnCount];
        int pos = HeaderSize;
        for (int c = 0; c < columns.Length; c++)
        {
            var ageGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            uint? species = version >= 2 ? BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]) : null;
            uint? occultTypes = version >= 3 ? BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]) : null;
            pos += headerSize;
            var instances = new ulong[rows];
            for (int r = 0; r < rows; r++, pos += 8)
                instances[r] = BinaryPrimitives.ReadUInt64LittleEndian(data[pos..]);
            columns[c] = new ModifierVariantColumn(ageGender, species, occultTypes, instances);
        }

        IsEmpty = false;
        Version = version;
        RowCount = rowCount;
        Columns = columns;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (IsEmpty)
            return ReadOnlyMemory<byte>.Empty;

        int headerSize = ColumnHeaderSize(Version);
        var buffer = new byte[checked(HeaderSize + Columns.Count * (headerSize + 8 * (int)RowCount))];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)Columns.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], RowCount);
        int pos = HeaderSize;
        foreach (var column in Columns)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], (uint)column.AgeGender);
            if (Version >= 2)
                BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 4)..], column.Species ?? 0);
            if (Version >= 3)
                BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 8)..], column.OccultTypes ?? 0);
            pos += headerSize;
            foreach (ulong instance in column.Instances)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], instance);
                pos += 8;
            }
        }

        return buffer;
    }
}
