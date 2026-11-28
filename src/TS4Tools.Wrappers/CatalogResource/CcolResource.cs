using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Color (CCOL) resource.
/// Used for defining color variations of objects.
/// Resource Type: 0x1D6DF1CF
/// Source: CCOLResource.cs lines 31-213 (layout with <see cref="Unknown02"/> = 5, resource versions up to 0x19).
/// The <see cref="Unknown02"/> = 6 and 7 layouts of resource version 0x1A are derived from S4S field names plus
/// byte analysis verified against the installed game (208 resources with 6, 2,772 with 7).
/// </summary>
public sealed class CcolResource : AbstractCatalogResource
{
    /// <summary>
    /// Resource type ID for CCOL resources.
    /// </summary>
    public const uint TypeId = 0x1D6DF1CF;

    #region Properties

    /// <summary>
    /// Highest <see cref="Unknown02"/> value whose layout is verified for resource version 0x1A.
    /// </summary>
    public const uint MaxSupportedUnknown02 = 7;

    /// <summary>
    /// Unknown field (S4S <c>U7</c>). Every legacy-era resource (version up to 0x19) has 5. In version 0x1A it acts
    /// as an inner layout version: 6 adds <see cref="Seasons1"/>/<see cref="Seasons2"/>, 7 also adds
    /// <see cref="Unknown03"/>.
    /// </summary>
    public uint Unknown02 { get; set; }

    /// <summary>
    /// References indicator. Controls which reference set is used.
    /// If 0: NullRefs (Gp4References)
    /// Otherwise: ModlRefs + FtptRefs (Gp9References each)
    /// </summary>
    public uint ReferencesIndicator { get; set; }

    /// <summary>
    /// MODL references (9 TGIs). Only used when ReferencesIndicator != 0.
    /// </summary>
    public Gp9References? ModlRefs { get; set; }

    /// <summary>
    /// FTPT references (9 TGIs). Only used when ReferencesIndicator != 0.
    /// </summary>
    public Gp9References? FtptRefs { get; set; }

    /// <summary>
    /// Null references (4 TGIs). Only used when ReferencesIndicator == 0.
    /// </summary>
    public Gp4References? NullRefs { get; set; }

    /// <summary>
    /// Unknown uint32 after <see cref="ReferencesIndicator"/> (resource version 0x1A with <see cref="Unknown02"/> &gt;= 7).
    /// S4S calls it <c>U9</c>; meaning unknown (values 0 and 1 observed).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (2,772 CCOL resources).
    /// </remarks>
    public uint Unknown03 { get; set; }

    /// <summary>
    /// S4S <c>Seasons1</c> (uint64) at the end of the resource (resource version 0x1A with <see cref="Unknown02"/> &gt;= 6).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. The 9 trailing bytes (Seasons1 + Seasons2) are verified to be present in all
    /// 2,980 version 0x1A CCOL resources of the installed game, but all are zero there, so the split into a uint64
    /// followed by a byte follows the S4S types and is not confirmed by data. Both values are preserved.
    /// </remarks>
    public ulong Seasons1 { get; set; }

    /// <summary>
    /// S4S <c>Seasons2</c> (byte) after <see cref="Seasons1"/> (resource version 0x1A with <see cref="Unknown02"/> &gt;= 6).
    /// </summary>
    public byte Seasons2 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new CCOL resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CcolResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CCOLResource.cs lines 162-178
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Unknown02 (uint)
        Unknown02 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Source: no legacy equivalent. In version 0x1A, Unknown02 6 and 7 select extended layouts derived from S4S
        // field names plus byte analysis (verified against all 2,980 version 0x1A CCOL resources in the game).
        if (Version >= 0x1A && Unknown02 > MaxSupportedUnknown02)
            throw new UnsupportedResourceVersionException(GetType().Name + " Unknown02 layout", Unknown02, MaxSupportedUnknown02);

        // ReferencesIndicator (uint)
        ReferencesIndicator = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown03 = 0;
        if (HasUnknown03)
        {
            Unknown03 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        if (ReferencesIndicator == 0)
        {
            // Gp4references (4 TGIs)
            NullRefs = Gp4References.Parse(data[offset..]);
            offset += Gp4References.SerializedSize;
            ModlRefs = null;
            FtptRefs = null;
        }
        else
        {
            // Gp9references + Gp9references (18 TGIs total)
            ModlRefs = Gp9References.Parse(data[offset..]);
            offset += Gp9References.SerializedSize;

            FtptRefs = Gp9References.Parse(data[offset..]);
            offset += Gp9References.SerializedSize;
            NullRefs = null;
        }

        Seasons1 = 0;
        Seasons2 = 0;
        if (HasSeasons)
        {
            Seasons1 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            Seasons2 = data[offset++];
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CCOLResource.cs lines 180-210
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Same gate as ParseTypeSpecific: an Unknown02 layout the parser refuses is not written.
        if (Version >= 0x1A && Unknown02 > MaxSupportedUnknown02)
            throw new InvalidOperationException($"{GetType().Name} Unknown02 layout {Unknown02} has no verified layout and cannot be written.");

        // Unknown02
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown02);
        offset += 4;

        // ReferencesIndicator
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], ReferencesIndicator);
        offset += 4;

        if (HasUnknown03)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown03);
            offset += 4;
        }

        if (ReferencesIndicator == 0)
        {
            // Write NullRefs
            if (NullRefs == null)
            {
                NullRefs = new Gp4References();
            }
            NullRefs.WriteTo(buffer[offset..]);
            offset += Gp4References.SerializedSize;
        }
        else
        {
            // Write ModlRefs + FtptRefs
            if (ModlRefs == null)
            {
                ModlRefs = new Gp9References();
            }
            ModlRefs.WriteTo(buffer[offset..]);
            offset += Gp9References.SerializedSize;

            if (FtptRefs == null)
            {
                FtptRefs = new Gp9References();
            }
            FtptRefs.WriteTo(buffer[offset..]);
            offset += Gp9References.SerializedSize;
        }

        if (HasSeasons)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], Seasons1);
            offset += 8;

            buffer[offset++] = Seasons2;
        }
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        // Unknown02 (4) + ReferencesIndicator (4) = 8
        size += 8;

        if (ReferencesIndicator == 0)
        {
            // Gp4references (64)
            size += Gp4References.SerializedSize;
        }
        else
        {
            // Gp9references * 2 (288)
            size += Gp9References.SerializedSize * 2;
        }

        if (HasUnknown03)
            size += 4;

        if (HasSeasons)
            size += 9; // Seasons1 (8) + Seasons2 (1)

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        base.InitializeDefaults();
        Unknown02 = 0;
        ReferencesIndicator = 0;
        NullRefs = new Gp4References();
        ModlRefs = null;
        FtptRefs = null;
        Unknown03 = 0;
        Seasons1 = 0;
        Seasons2 = 0;
    }

    // Extended layouts exist only in resource version 0x1A; older versions keep the legacy layout whatever Unknown02 holds.
    private bool HasSeasons => Version >= 0x1A && Unknown02 >= 6;

    private bool HasUnknown03 => Version >= 0x1A && Unknown02 >= 7;
}
