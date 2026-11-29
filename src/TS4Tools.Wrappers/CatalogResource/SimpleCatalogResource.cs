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
        {
            // A type with only a minimum has no upper bound, so the exception's maximum is uint.MaxValue and the
            // message names the minimum instead of claiming the minimum is the maximum.
            throw new UnsupportedResourceVersionException(GetType().Name, Version, MaxSupportedVersion ?? uint.MaxValue,
                $"{GetType().Name} version 0x{Version:X} is older than the lowest version with a verified layout (0x{min:X})");
        }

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
            throw new ResourceFormatException($"{GetType().Name} is truncated inside its catalog common block (resource is {data.Length} bytes).", ex);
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
        // Same gate as Parse: a version outside the verified range would be written with a layout it may not have
        // and then refused on the next load. Derived types never need to repeat this in SerializeTypeSpecific.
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
    /// Throws <see cref="ResourceFormatException"/> unless <paramref name="count"/> bytes remain at
    /// <paramref name="offset"/>. For types legacy never handled, which check their layout before reading it.
    /// </summary>
    protected void RequireBytes(ReadOnlySpan<byte> data, int offset, int count)
    {
        int available = Math.Max(0, data.Length - offset);
        if (available < count)
            throw new ResourceFormatException(
                $"{GetType().Name} is truncated: {count} bytes needed at offset {offset}, {available} available (resource is {data.Length} bytes).");
    }

    /// <summary>
    /// Throws <see cref="ResourceFormatException"/> unless the data ends at <paramref name="offset"/>. Types legacy
    /// never handled refuse extra bytes, because writing the resource back would silently drop them.
    /// </summary>
    protected void RequireEnd(ReadOnlySpan<byte> data, int offset)
    {
        if (offset != data.Length)
            throw new ResourceFormatException(
                $"{GetType().Name} has {data.Length - offset} byte(s) after the last field (resource is {data.Length} bytes); the layout is not the verified one.");
    }

    /// <summary>
    /// Checks, before any field is read, that the type-specific data is exactly <paramref name="bytesBeforeColors"/>
    /// fixed bytes, a <see cref="ColorList"/> (one count byte and four bytes per colour), and
    /// <paramref name="bytesAfterColors"/> fixed bytes that end the resource.
    /// </summary>
    protected void RequireColorListLayout(ReadOnlySpan<byte> data, int offset, int bytesBeforeColors, int bytesAfterColors)
    {
        RequireBytes(data, offset, bytesBeforeColors + 1);
        int colorCount = data[offset + bytesBeforeColors];
        int expected = bytesBeforeColors + 1 + (colorCount * 4) + bytesAfterColors;
        RequireBytes(data, offset, expected);
        RequireEnd(data, offset + expected);
    }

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
