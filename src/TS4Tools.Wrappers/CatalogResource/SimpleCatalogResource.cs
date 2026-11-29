using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Abstract base class for simple catalog resources that have only:
/// - Version (uint)
/// - CatalogCommon block
/// - Type-specific fields
///
/// This is distinct from AbstractCatalogResource which includes additional
/// aural materials, placement, and object behavior fields used by COBJ/CCOL.
/// Most catalog types (CFTR, CFLT, CFLR, CWAL, etc.) use this simpler pattern.
///
/// Source: CFTRResource.cs lines 115-145 (Parse/UnParse pattern)
/// </summary>
public abstract class SimpleCatalogResource : TypedResource
{
    /// <summary>
    /// Default version for new resources.
    /// </summary>
    public const uint DefaultVersion = 0x07;

    #region Properties

    /// <summary>
    /// Resource format version.
    /// </summary>
    public uint Version { get; set; } = DefaultVersion;

    /// <summary>
    /// Common catalog block shared by all catalog types.
    /// </summary>
    public CatalogCommon CommonBlock { get; set; } = new();

    #endregion

    /// <summary>
    /// Highest version whose layout is known, or null when legacy reads every version with one layout and real
    /// data confirms it. Derived types set this when newer game files append fields that legacy (and therefore
    /// this port) would silently drop on write, and types legacy never handled set it to the newest version
    /// verified against game data.
    /// </summary>
    protected virtual uint? MaxSupportedVersion => null;

    /// <summary>
    /// Lowest version whose layout is known, or null when every older version is read with the same layout (the
    /// legacy behaviour). Types legacy never handled set this to the oldest version verified against game data,
    /// because nothing documents what an older version looked like.
    /// </summary>
    protected virtual uint? MinSupportedVersion => null;

    /// <summary>
    /// Creates a new SimpleCatalogResource.
    /// </summary>
    protected SimpleCatalogResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected sealed override void Parse(ReadOnlySpan<byte> data)
    {
        int offset = 0;

        if (data.Length < 4)
            throw new ResourceFormatException($"{GetType().Name} is {data.Length} bytes, too short for its version field.");

        // Version
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        if (MaxSupportedVersion is uint max && Version > max)
            throw new UnsupportedResourceVersionException(GetType().Name, Version, max);

        // Checked before the common block is read, so an unknown version is reported as such instead of failing
        // somewhere inside a layout it may not have.
        if (MinSupportedVersion is uint min && Version < min)
            throw new UnsupportedResourceVersionException(GetType().Name, Version, MaxSupportedVersion ?? min);

        // Common block
        int commonBytes;
        try
        {
            CommonBlock = CatalogCommon.Parse(data[offset..], out commonBytes);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            // CatalogCommon reads without length checks, as legacy does: data that ends inside the block fails a
            // BinaryPrimitives read (ArgumentOutOfRange) or a single-byte index (IndexOutOfRange). Either way it is
            // a malformed resource, not a caller error.
            throw new ResourceFormatException($"{GetType().Name} is truncated inside its catalog common block.", ex);
        }
        catch (InvalidOperationException ex)
        {
            // CatalogCommon.Parse throws this only for tag or selling-point counts above its sanity limit, which is
            // malformed data; reported as such so it is not mistaken for the "cannot be written" InvalidOperation.
            throw new ResourceFormatException($"{GetType().Name} has an invalid catalog common block: {ex.Message}", ex);
        }

        offset += commonBytes;

        // Type-specific fields
        ParseTypeSpecific(data, ref offset);
    }

    /// <inheritdoc/>
    protected sealed override ReadOnlyMemory<byte> Serialize()
    {
        // Same gate as Parse: a version above the verified maximum would be written with the newest known layout
        // and then refused on the next load. (Types with unverified versions below their maximum refuse those in
        // SerializeTypeSpecific.)
        if ((MaxSupportedVersion is uint max && Version > max) || (MinSupportedVersion is uint min && Version < min))
            throw new InvalidOperationException($"{GetType().Name} version 0x{Version:X} has no known layout and cannot be written.");

        int size = CalculateSerializedSize();
        var buffer = new byte[size];
        int offset = 0;

        // Version
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Version);
        offset += 4;

        // Common block
        offset += CommonBlock.WriteTo(buffer.AsSpan(offset));

        // Type-specific fields
        SerializeTypeSpecific(buffer.AsSpan(), ref offset);

        return buffer;
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        Version = DefaultVersion;
        CommonBlock = new CatalogCommon();
        InitializeTypeSpecificDefaults();
    }

    /// <summary>
    /// Parses type-specific fields after the common block.
    /// Override this in derived classes to parse additional fields.
    /// </summary>
    /// <param name="data">The full data span.</param>
    /// <param name="offset">The current offset (after version + common block). Update this as you read.</param>
    protected abstract void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset);

    /// <summary>
    /// Serializes type-specific fields after the common block.
    /// Override this in derived classes to serialize additional fields.
    /// </summary>
    /// <param name="buffer">The full buffer span.</param>
    /// <param name="offset">The current offset (after version + common block). Update this as you write.</param>
    protected abstract void SerializeTypeSpecific(Span<byte> buffer, ref int offset);

    /// <summary>
    /// Gets the size in bytes of the type-specific fields when serialized.
    /// Override this in derived classes.
    /// </summary>
    protected abstract int GetTypeSpecificSerializedSize();

    /// <summary>
    /// Initializes type-specific defaults for a new empty resource.
    /// Override this in derived classes.
    /// </summary>
    protected virtual void InitializeTypeSpecificDefaults()
    {
        // Default implementation does nothing
    }

    private int CalculateSerializedSize()
    {
        int size = 0;

        // Version
        size += 4;

        // Common block
        size += CommonBlock.GetSerializedSize();

        // Type-specific fields
        size += GetTypeSpecificSerializedSize();

        return size;
    }
}
