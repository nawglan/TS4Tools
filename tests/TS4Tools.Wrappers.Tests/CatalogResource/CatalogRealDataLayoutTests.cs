// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CBLKResource.cs lines 97-180
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CWALResource.cs lines 110-307
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 39, 115-145
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/ObjectDefinitionResource.cs lines 298-353
// Source: legacy_references/Sims4Tools/s4pi/Interfaces/DependentList.cs lines 124-127, 167-170
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/AbstractCatalogResource.cs lines 491-534,
//   CCOLResource.cs lines 162-210, CFENResource.cs lines 176-224, CSTRResource.cs, CFNDResource.cs and
//   CTPTResource.cs (baseline layouts). COBJ/CCOL 0x1A, aural properties 5, CFEN 0x0B/0x0C, CSTR 0x0B/0x0D,
//   CFND 0x07 and CTPT 0x03 are derived from S4S field names plus byte analysis verified against the installed game.

using AwesomeAssertions;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Regression tests for catalog layout bugs found by the real-data harness
/// (tests/TS4Tools.Wrappers.Tests/RealData). Each test rebuilds, with synthetic values, the byte layout
/// observed in real game packages; no game data is embedded.
/// </summary>
public class CatalogRealDataLayoutTests
{
    /// <summary>Version (uint32) followed by a default CatalogCommon block (version 0x0B).</summary>
    private static List<byte> Header(uint version)
    {
        var common = new CatalogCommon();
        var buffer = new byte[common.GetSerializedSize()];
        common.WriteTo(buffer);
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(buffer);
        return bytes;
    }

    private static void AddTgi(List<byte> bytes, ulong instance, uint type, uint group)
    {
        bytes.AddRange(BitConverter.GetBytes(instance));
        bytes.AddRange(BitConverter.GetBytes(type));
        bytes.AddRange(BitConverter.GetBytes(group));
    }

    /// <summary>
    /// CBLKEntryList is a DependentList without a ReadCount override, so its count is an Int32; it was read
    /// as one byte, leaving 3 bytes of every real CBLK behind on write.
    /// </summary>
    [Fact]
    public void Cblk_EntryListHasInt32Count_RoundTripsByteIdentical()
    {
        var bytes = Header(0x05);
        bytes.AddRange([0x00, 0x01]); // unk01, unk02
        bytes.AddRange(BitConverter.GetBytes(2)); // Int32 count
        bytes.AddRange([0x01, 0x00, 0x03, 0x02, 0x03, 0x00]);

        var cblk = new CblkResource(new ResourceKey(CblkResource.TypeId, 0, 0), bytes.ToArray());

        cblk.Entries!.Count.Should().Be(2);
        cblk.Entries[1].Should().Be(new CblkEntry(0x02, 0x03, 0x00));
        cblk.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// WallMATDEntryList and WallImgGroupList also use the DependentList Int32 count; reading one byte
    /// misaligned every real CWAL and truncated its colors and trailing instance on write.
    /// </summary>
    [Fact]
    public void Cwal_ListsHaveInt32Counts_RoundTripsByteIdentical()
    {
        var bytes = Header(0x08);
        bytes.AddRange(BitConverter.GetBytes(1)); // MATD list count
        bytes.Add(0x02); // MainWallHeight label
        AddTgi(bytes, 0x1122334455667788, 0x01D0E75D, 0);
        bytes.AddRange(BitConverter.GetBytes(1)); // image group count
        bytes.Add(0xC3); // CornerWallHeight.ShortWall (bit 0x80: bump + specular references follow)
        AddTgi(bytes, 0xAAAA, 0x00B2D882, 0);
        AddTgi(bytes, 0xBBBB, 0x00B2D882, 0);
        AddTgi(bytes, 0xCCCC, 0x00B2D882, 0);
        bytes.AddRange(BitConverter.GetBytes(0x5DE7D001u)); // unk01
        bytes.Add(1); // color count (byte)
        bytes.AddRange([0xC2, 0xC2, 0xC2, 0xFF]);
        bytes.AddRange(BitConverter.GetBytes(0x0000000000014706UL)); // unkIID01

        var cwal = new CwalResource(new ResourceKey(0xD5F0F921, 0, 0), bytes.ToArray());

        cwal.MaterialList.Count.Should().Be(1);
        cwal.CornerTextures.Count.Should().Be(1);
        cwal.Colors.Count.Should().Be(1);
        cwal.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// Legacy declares and writes CFTR unk01 as a UInt32; every real CFTR stores 4 bytes there, so writing a
    /// single byte dropped 3 bytes from each.
    /// </summary>
    [Fact]
    public void Cftr_Unk01IsUInt32_RoundTripsByteIdentical()
    {
        var bytes = Header(0x07);
        AddTgi(bytes, 0x4A82991DCA359DD9, 0x76BCF80C, 0); // trimRef
        bytes.AddRange(BitConverter.GetBytes(0xF4BD1CE9u)); // materialVariant
        AddTgi(bytes, 0x4A82991DCA359DD9, 0x01661233, 0); // modlRef
        bytes.AddRange(BitConverter.GetBytes(0x19D9279A48FC7836UL)); // swatchGrouping
        bytes.Add(1);
        bytes.AddRange([0x98, 0x93, 0x89, 0xFF]);
        bytes.AddRange(BitConverter.GetBytes(1u)); // unk01

        var cftr = new CftrResource(new ResourceKey(0xE7ADA79D, 0, 0), bytes.ToArray());

        cftr.Unk01.Should().Be(1u);
        cftr.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// Each swapped-ITG entry of an OBJD TGI property is 16 bytes (ReadTGIBlock); the size calculation used
    /// 20, so every real OBJD grew by 4 zero bytes per reference.
    /// </summary>
    [Fact]
    public void ObjectDefinition_TgiListEntriesAre16Bytes_RoundTripsByteIdentical()
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes((ushort)2)); // version
        bytes.AddRange(BitConverter.GetBytes(26u)); // table position
        bytes.AddRange(BitConverter.GetBytes(4)); // one entry (count * 4)
        bytes.AddRange(BitConverter.GetBytes(0xEE95BBC5947E2D32UL)); // swapped instance
        bytes.AddRange(BitConverter.GetBytes(0x8EAF13DEu));
        bytes.AddRange(BitConverter.GetBytes(0u));
        bytes.AddRange(BitConverter.GetBytes((ushort)1)); // property count
        bytes.AddRange(BitConverter.GetBytes((uint)ObjectDefinitionPropertyId.Rig));
        bytes.AddRange(BitConverter.GetBytes(6u));

        var objd = new ObjectDefinitionResource(new ResourceKey(0xC0DB5AE7, 0, 0), bytes.ToArray());

        objd.Rig.Should().ContainSingle();
        objd.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// Real game OBJDs carry property IDs legacy does not know (e.g. 0x6ED6C8E9). Legacy skips their
    /// data (<c>default: break</c>, ObjectDefinitionResource.cs lines 180-181, 278-279) and so drops it on
    /// save; the port keeps it verbatim (extent = up to the next property's data).
    /// </summary>
    [Fact]
    public void ObjectDefinition_UnknownPropertyIds_KeepTheirData()
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes((ushort)2)); // version
        bytes.AddRange(BitConverter.GetBytes(19u)); // table position
        bytes.AddRange(BitConverter.GetBytes(0x0102030405060708UL)); // TuningId @ 6
        bytes.AddRange(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD, 0xEE }); // unknown property @ 14
        bytes.AddRange(BitConverter.GetBytes((ushort)2)); // property count
        bytes.AddRange(BitConverter.GetBytes((uint)ObjectDefinitionPropertyId.TuningId));
        bytes.AddRange(BitConverter.GetBytes(6u));
        bytes.AddRange(BitConverter.GetBytes(0x6ED6C8E9u));
        bytes.AddRange(BitConverter.GetBytes(14u));

        var objd = new ObjectDefinitionResource(new ResourceKey(0xC0DB5AE7, 0, 0), bytes.ToArray());

        objd.TuningId.Should().Be(0x0102030405060708UL);
        objd.UnknownProperties[(ObjectDefinitionPropertyId)0x6ED6C8E9].Should().Equal(0xAA, 0xBB, 0xCC, 0xDD, 0xEE);
        objd.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// Versions newer than the verified layouts (game data goes up to CFEN 0x0C, CFND 0x07, CSTR 0x0D,
    /// CTPT 0x03) are refused instead of being parsed with an old layout and rewritten without their new fields.
    /// CSTR 0x0C does not occur in the game, so its layout is unverified and it is refused too.
    /// </summary>
    [Fact]
    public void SimpleCatalog_VersionNewerThanVerified_ThrowsUnsupported()
    {
        static byte[] WithVersion(SimpleCatalogResource r, uint version)
        {
            // Unsupported versions cannot be serialized, so stamp the version onto the default layout's bytes.
            byte[] bytes = r.Data.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, version);
            return bytes;
        }

        var cfen = WithVersion(new CfenResource(new ResourceKey(0x0418FE2A, 0, 0), default), 0x0D);
        var cfnd = WithVersion(new CfndResource(new ResourceKey(0x2FAE983E, 0, 0), default), 0x08);
        var cstrC = WithVersion(new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), default), 0x0C);
        var cstrE = WithVersion(new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), default), 0x0E);
        var ctpt = WithVersion(new CtptResource(new ResourceKey(0xEBCBB16C, 0, 0), default), 0x04);

        FluentActions.Invoking(() => new CfenResource(new ResourceKey(0x0418FE2A, 0, 0), cfen)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CfndResource(new ResourceKey(0x2FAE983E, 0, 0), cfnd)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), cstrC)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), cstrE)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CtptResource(new ResourceKey(0xEBCBB16C, 0, 0), ctpt)).Should().Throw<UnsupportedResourceVersionException>();
    }

    /// <summary>New resources use the legacy default version, which the version guard accepts.</summary>
    [Fact]
    public void SimpleCatalog_NewResources_UseLegacyDefaultVersionAndRoundTrip()
    {
        var cfen = new CfenResource(new ResourceKey(0x0418FE2A, 0, 0), default);
        var cfnd = new CfndResource(new ResourceKey(0x2FAE983E, 0, 0), default);
        var cstr = new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), default);

        cfen.Version.Should().Be(0x0Au);
        cfnd.Version.Should().Be(0x06u);
        cstr.Version.Should().Be(0x0Au);
        new CfndResource(cfnd.Key, cfnd.Data).Data.ToArray().Should().Equal(cfnd.Data.ToArray());
    }

    /// <summary>
    /// COBJ/CCOL versions newer than the verified 0x1A, aural properties versions newer than 5 and CCOL 0x1A
    /// Unknown02 layouts newer than 7 are refused.
    /// </summary>
    [Fact]
    public void AbstractCatalog_NewerVersions_ThrowUnsupported()
    {
        // Unsupported versions cannot be serialized, so each unsupported value is stamped onto supported bytes at
        // the offset where two supported variants first differ (the field's low byte).
        static byte[] Stamp(byte[] bytes, byte[] variant, byte value)
        {
            int at = 0;
            while (bytes[at] == variant[at]) at++;
            byte[] stamped = [.. bytes];
            stamped[at] = value;
            return stamped;
        }

        var key = new ResourceKey(0x319E4F1D, 0, 0);
        var ok = new CobjResource(key, default) { Version = 0x1A, AuralPropertiesVersion = 5 }.Data.ToArray();
        var v1B = Stamp(ok, new CobjResource(key, default) { Version = 0x19, AuralPropertiesVersion = 5 }.Data.ToArray(), 0x1B);
        var aural6 = Stamp(ok, new CobjResource(key, default) { Version = 0x1A, AuralPropertiesVersion = 4 }.Data.ToArray(), 6);
        var ccolKey = new ResourceKey(CcolResource.TypeId, 0, 0);
        var ccol7 = new CcolResource(ccolKey, default) { Version = 0x1A, AuralPropertiesVersion = 5, Unknown02 = 7 }.Data.ToArray();
        var ccol8 = Stamp(ccol7, new CcolResource(ccolKey, default) { Version = 0x1A, AuralPropertiesVersion = 5, Unknown02 = 6 }.Data.ToArray(), 8);

        FluentActions.Invoking(() => new CobjResource(key, v1B)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CobjResource(key, aural6)).Should().Throw<UnsupportedResourceVersionException>();
        FluentActions.Invoking(() => new CcolResource(ccolKey, ccol8)).Should().Throw<UnsupportedResourceVersionException>();
        new CobjResource(key, ok).Data.ToArray().Should().Equal(ok);
    }

    /// <summary>A version (or sub-layout version) the parser refuses is not written either.</summary>
    [Fact]
    public void AbstractCatalog_NewerVersions_AreNotWritten()
    {
        var key = new ResourceKey(0x319E4F1D, 0, 0);
        var ccolKey = new ResourceKey(CcolResource.TypeId, 0, 0);

        FluentActions.Invoking(() => new CobjResource(key, default) { Version = 0x1B }.Data)
            .Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
        FluentActions.Invoking(() => new CobjResource(key, default) { Version = 0x1A, AuralPropertiesVersion = 6 }.Data)
            .Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
        FluentActions.Invoking(() => new CcolResource(ccolKey, default) { Version = 0x1A, AuralPropertiesVersion = 5, Unknown02 = 8 }.Data)
            .Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    /// <summary>Simple catalog types refuse to write a version above their maximum or an unverified gap version.</summary>
    [Fact]
    public void SimpleCatalog_UnsupportedVersions_AreNotWritten()
    {
        SimpleCatalogResource[] resources =
        [
            new CfenResource(new ResourceKey(0x0418FE2A, 0, 0), default) { Version = 0x0D },
            new CfndResource(new ResourceKey(0x2FAE983E, 0, 0), default) { Version = 0x08 },
            new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), default) { Version = 0x0C },
            new CstrResource(new ResourceKey(0x9A20CD1C, 0, 0), default) { Version = 0x0E },
            new CtptResource(new ResourceKey(0xEBCBB16C, 0, 0), default) { Version = 0x04 },
        ];

        foreach (var resource in resources)
            FluentActions.Invoking(() => resource.Data).Should().Throw<InvalidOperationException>(
                $"{resource.GetType().Name} version 0x{resource.Version:X} is refused on read").WithMessage("*cannot be written*");
    }

    /// <summary>Object catalog types refuse to write a version (or aural version) their parser refuses.</summary>
    [Fact]
    public void ObjectCatalog_UnsupportedVersions_AreNotWritten()
    {
        ObjectCatalogResource[] resources =
        [
            new A8f7b517CatalogResource(new ResourceKey(A8f7b517CatalogResource.TypeId, 0, 0), default) { Version = 0x02 },
            new RoofStyleResource(new ResourceKey(RoofStyleResource.TypeId, 0, 0), default) { Version = 0x06 },
            new C48c28979CatalogResource(new ResourceKey(C48c28979CatalogResource.TypeId, 0, 0), default) { Version = 0x1B, Unknown5 = 5 },
            new C48c28979CatalogResource(new ResourceKey(C48c28979CatalogResource.TypeId, 0, 0), default) { Version = 0x1A, Unknown5 = 0 },
            new C48c28979CatalogResource(new ResourceKey(C48c28979CatalogResource.TypeId, 0, 0), default) { Version = 0x1A, Unknown5 = 3 },
            new C48c28979CatalogResource(new ResourceKey(C48c28979CatalogResource.TypeId, 0, 0), default) { Version = 0x1A, Unknown5 = 6 },
        ];

        foreach (var resource in resources)
            FluentActions.Invoking(() => resource.Data).Should().Throw<InvalidOperationException>(
                $"{resource.GetType().Name} version 0x{resource.Version:X} is refused on read").WithMessage("*cannot be written*");

        // A supported state still writes.
        var clct = new C48c28979CatalogResource(new ResourceKey(C48c28979CatalogResource.TypeId, 0, 0), default) { Version = 0x1A, Unknown5 = 5 };
        FluentActions.Invoking(() => clct.Data).Should().NotThrow();
    }

    /// <summary>
    /// Bytes from the aural materials block up to and including FenceHeight/IsStackable/CanItemDepreciate
    /// (AbstractCatalogResource.cs lines 497-528), with the version-dependent aural properties tail supplied
    /// by the caller.
    /// </summary>
    private static void AddAbstractCatalogBody(List<byte> bytes, uint auralVersion, Action<List<byte>> auralTail)
    {
        bytes.AddRange(BitConverter.GetBytes(1u)); // aural materials version
        bytes.AddRange(BitConverter.GetBytes(0x9375C65Eu));
        bytes.AddRange(BitConverter.GetBytes(0x9375C65Eu));
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u));
        bytes.AddRange(BitConverter.GetBytes(auralVersion));
        bytes.AddRange(BitConverter.GetBytes(0x5B722B60u)); // aural quality
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u)); // aural ambient object
        auralTail(bytes);
        bytes.AddRange(BitConverter.GetBytes(0u)); // unused0
        bytes.AddRange(BitConverter.GetBytes(0x40u)); // unused1
        bytes.AddRange(BitConverter.GetBytes(0x10u)); // unused2
        bytes.AddRange(BitConverter.GetBytes(0u)); // placement high
        bytes.AddRange(BitConverter.GetBytes(0x400u)); // placement low
        bytes.AddRange(BitConverter.GetBytes(0x1C54BCCA49505CE2UL)); // slot type set
        bytes.Add(0); // slot deco size
        bytes.AddRange(BitConverter.GetBytes(0x7496AUL)); // catalog group
        bytes.Add(0); // state usage
        bytes.Add(1); // color count
        bytes.AddRange([0x5E, 0xD4, 0xF0, 0xFF]);
        bytes.AddRange(BitConverter.GetBytes(1u)); // fence height
        bytes.Add(1); // stackable
        bytes.Add(1); // can depreciate
    }

    /// <summary>
    /// Legacy reads aural properties version 4 "unknown01" as one byte (AbstractCatalogResource.cs lines
    /// 512-515); it is the count of a uint32 list. Game EP03 COBJs have count 2 followed by two hashes, which
    /// legacy misread (and this port used to throw on).
    /// </summary>
    [Fact]
    public void Cobj_AuralVersion4_ListCountFollowedByHashes_RoundTripsByteIdentical()
    {
        var bytes = Header(0x19);
        AddAbstractCatalogBody(bytes, 4, b =>
        {
            b.Add(2);
            b.AddRange(BitConverter.GetBytes(0x811C9DC5u));
            b.AddRange(BitConverter.GetBytes(0x12345678u));
        });
        AddTgi(bytes, 0x9484, 0x319E4F1D, 0); // fallback object

        var cobj = new CobjResource(new ResourceKey(CobjResource.TypeId, 0, 0), bytes.ToArray());

        cobj.AuralPropertiesU1.Should().Equal(0x811C9DC5u, 0x12345678u);
        cobj.AuralPropertiesU2.Should().Be(0);
        cobj.FallbackObjectKey.Should().Be(new TgiReference(0x9484, 0x319E4F1D, 0));
        cobj.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// COBJ version 0x1A with aural properties version 5 (layout derived from S4S field names and verified
    /// against the installed game): aural v5 adds a byte after the uint32 list, 0x1A adds ProxyObjectKey after
    /// FallbackObjectKey.
    /// </summary>
    [Fact]
    public void Cobj_Version1A_AuralVersion5_RoundTripsByteIdentical()
    {
        var bytes = Header(0x1A);
        AddAbstractCatalogBody(bytes, 5, b =>
        {
            b.Add(1);
            b.AddRange(BitConverter.GetBytes(0x2183F1C5u));
            b.Add(1); // U2
        });
        AddTgi(bytes, 0x9484, 0x319E4F1D, 0); // fallback object
        AddTgi(bytes, 0xABCDEF, 0x319E4F1D, 0x80000000); // proxy object

        var cobj = new CobjResource(new ResourceKey(CobjResource.TypeId, 0, 0), bytes.ToArray());

        cobj.Version.Should().Be(0x1Au);
        cobj.AuralPropertiesVersion.Should().Be(5u);
        cobj.AuralPropertiesU1.Should().Equal(0x2183F1C5u);
        cobj.AuralPropertiesU2.Should().Be(1);
        cobj.Unused1.Should().Be(0x40u);
        cobj.BuyCategory.Should().Be(BuyCategory.Plumbing);
        cobj.PlacementFlagsLow.Should().Be(0x400u);
        cobj.Placement.Should().Be(PlacementFlags.RequiresSlot);
        cobj.CatalogGroup.Should().Be(0x7496AUL);
        cobj.FallbackObjectKey.Should().Be(new TgiReference(0x9484, 0x319E4F1D, 0));
        cobj.ProxyObjectKey.Should().Be(new TgiReference(0xABCDEF, 0x319E4F1D, 0x80000000));
        cobj.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>A truncated aural properties list is rejected instead of reading past the data.</summary>
    [Fact]
    public void Cobj_AuralListCountBeyondData_ThrowsFormatException()
    {
        var bytes = Header(0x19);
        AddAbstractCatalogBody(bytes, 4, b => b.Add(200));
        AddTgi(bytes, 0, 0, 0);

        FluentActions.Invoking(() => new CobjResource(new ResourceKey(CobjResource.TypeId, 0, 0), bytes.ToArray()))
            .Should().Throw<ResourceFormatException>();
    }

    private static List<byte> CcolV1A(uint unknown02, Action<List<byte>> afterIndicator, bool withSeasons)
    {
        var bytes = Header(0x1A);
        AddAbstractCatalogBody(bytes, 5, b => { b.Add(0); b.Add(0); });
        AddTgi(bytes, 0, 0, 0); // fallback object
        AddTgi(bytes, 0, 0, 0); // proxy object
        bytes.AddRange(BitConverter.GetBytes(unknown02));
        bytes.AddRange(BitConverter.GetBytes(1u)); // references indicator -> MODL + FTPT refs
        afterIndicator(bytes);
        for (int i = 0; i < 9; i++)
            AddTgi(bytes, 0x2E078CC8EF5F9800UL + (ulong)i, 0x01661233, 0);
        for (int i = 0; i < 9; i++)
            AddTgi(bytes, 0x74A5D99391929900UL + (ulong)i, 0xD382BF57, 0);
        if (withSeasons)
        {
            bytes.AddRange(BitConverter.GetBytes(0x0102030405060708UL)); // Seasons1
            bytes.Add(0x09); // Seasons2
        }

        return bytes;
    }

    /// <summary>
    /// CCOL version 0x1A with Unknown02 = 6: the legacy reference block is followed by 9 bytes (S4S Seasons1 /
    /// Seasons2); verified against 208 game resources.
    /// </summary>
    [Fact]
    public void Ccol_Version1A_Unknown02Is6_HasSeasons_RoundTripsByteIdentical()
    {
        var bytes = CcolV1A(6, _ => { }, withSeasons: true);

        var ccol = new CcolResource(new ResourceKey(CcolResource.TypeId, 0, 0), bytes.ToArray());

        ccol.Unknown02.Should().Be(6u);
        ccol.Unknown03.Should().Be(0u);
        ccol.ModlRefs.Should().NotBeNull();
        ccol.FtptRefs.Should().NotBeNull();
        ccol.Seasons1.Should().Be(0x0102030405060708UL);
        ccol.Seasons2.Should().Be(0x09);
        ccol.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// CCOL version 0x1A with Unknown02 = 7 additionally stores a uint32 (S4S U9) after ReferencesIndicator;
    /// verified against 2,772 game resources.
    /// </summary>
    [Fact]
    public void Ccol_Version1A_Unknown02Is7_HasUnknown03AndSeasons_RoundTripsByteIdentical()
    {
        var bytes = CcolV1A(7, b => b.AddRange(BitConverter.GetBytes(1u)), withSeasons: true);

        var ccol = new CcolResource(new ResourceKey(CcolResource.TypeId, 0, 0), bytes.ToArray());

        ccol.Unknown02.Should().Be(7u);
        ccol.Unknown03.Should().Be(1u);
        ccol.Seasons1.Should().Be(0x0102030405060708UL);
        ccol.Seasons2.Should().Be(0x09);
        ccol.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>Resource versions up to 0x19 keep the legacy CCOL layout whatever Unknown02 holds.</summary>
    [Fact]
    public void Ccol_Version19_IgnoresUnknown02ForLayout()
    {
        var key = new ResourceKey(CcolResource.TypeId, 0, 0);
        var original = new CcolResource(key, default)
        {
            Version = 0x19,
            Unknown02 = 7,
            Unknown03 = 0xDEAD,
            Seasons1 = 5,
        };
        var bytes = original.Data.ToArray();

        var parsed = new CcolResource(key, bytes);

        parsed.Unknown03.Should().Be(0u);
        parsed.Seasons1.Should().Be(0UL);
        // Legacy layout: base + Unknown02 + indicator + 4 null TGIs, no extra fields.
        bytes.Length.Should().Be(new CcolResource(key, default) { Version = 0x19 }.Data.Length);
    }

    private static List<byte> CfenBody(uint version, bool seasons, bool trailingByte)
    {
        var bytes = Header(version);
        for (int list = 0; list < 4; list++)
        {
            bytes.Add(1); // MODL entry count
            bytes.AddRange(BitConverter.GetBytes((ushort)0x0202));
            AddTgi(bytes, 0x317057608E6AD100UL + (ulong)list, 0x01661233, 0);
        }

        if (seasons)
        {
            bytes.AddRange(BitConverter.GetBytes(1.05f)); // Seasons1
            bytes.AddRange(BitConverter.GetBytes(0.04f)); // Seasons2
            bytes.Add(1); // Seasons3
        }

        for (int i = 0; i < 7; i++)
            AddTgi(bytes, 0x971B57C99F5FF7B5UL + (ulong)i, 0x01661233, 0); // GP7 refs
        bytes.Add(0); // unk01
        bytes.AddRange(BitConverter.GetBytes(0u)); // unk02
        bytes.AddRange(BitConverter.GetBytes(0xF4BD1CE9u)); // material variant
        bytes.AddRange(BitConverter.GetBytes(0x99E4900BFFB12983UL)); // swatch grouping
        AddTgi(bytes, 0x971B57C99F5FF7B5UL, 0xD3044521, 0); // slot
        bytes.AddRange(BitConverter.GetBytes((ushort)1));
        bytes.AddRange(BitConverter.GetBytes(0x7B8AD8E6u));
        bytes.AddRange(BitConverter.GetBytes((ushort)0));
        bytes.AddRange(BitConverter.GetBytes((ushort)1));
        bytes.AddRange(BitConverter.GetBytes(0xC570C2B3u));
        bytes.Add(1); // color count
        bytes.AddRange([0x2E, 0xBA, 0xE2, 0xFF]);
        bytes.AddRange(BitConverter.GetBytes(1u)); // unk04
        if (trailingByte)
            bytes.Add(0x5A); // unk05 (S4S B2)
        return bytes;
    }

    /// <summary>CFEN 0x0B appends one byte (S4S B2) after Unk04; verified against 268 game resources.</summary>
    [Fact]
    public void Cfen_Version0B_TrailingByte_RoundTripsByteIdentical()
    {
        var bytes = CfenBody(0x0B, seasons: false, trailingByte: true);

        var cfen = new CfenResource(new ResourceKey(CfenResource.TypeId, 0, 0), bytes.ToArray());

        cfen.Unk04.Should().Be(1u);
        cfen.Unk05.Should().Be(0x5A);
        cfen.Seasons1.Should().Be(0f);
        cfen.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// CFEN 0x0C also inserts float, float, byte (S4S Seasons1-3) after the fourth MODL entry list; verified
    /// against 4,580 game resources.
    /// </summary>
    [Fact]
    public void Cfen_Version0C_Seasons_RoundTripsByteIdentical()
    {
        var bytes = CfenBody(0x0C, seasons: true, trailingByte: true);

        var cfen = new CfenResource(new ResourceKey(CfenResource.TypeId, 0, 0), bytes.ToArray());

        cfen.Seasons1.Should().Be(1.05f);
        cfen.Seasons2.Should().Be(0.04f);
        cfen.Seasons3.Should().Be(1);
        cfen.MaterialVariant.Should().Be(0xF4BD1CE9u);
        cfen.Slot.Type.Should().Be(0xD3044521u);
        cfen.Unk05.Should().Be(0x5A);
        cfen.Data.ToArray().Should().Equal(bytes);
    }

    private static List<byte> CstrBody(uint version)
    {
        var bytes = Header(version);
        bytes.AddRange(BitConverter.GetBytes(1u)); // hash indicator
        bytes.AddRange(BitConverter.GetBytes(0x48896D1Cu));
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u));
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u));
        for (int i = 0; i < 6; i++)
            AddTgi(bytes, 0x0219195EC7BF1800UL + (ulong)i, 0x01661233, 0);
        bytes.AddRange([1, 1, 1]); // unk01-03
        bytes.AddRange(BitConverter.GetBytes(0xF4BD1CE9u)); // material variant
        bytes.AddRange(BitConverter.GetBytes(0x5D029UL)); // swatch grouping
        bytes.Add(1); // color count
        bytes.AddRange([0x7A, 0xA6, 0xBB, 0xFF]);
        bytes.Add(0); // unk05
        if (version >= 0x0B)
        {
            AddTgi(bytes, 0x73DE1, 0x1C1CF1F7, 0); // railing key
            bytes.Add(2); // unk06 (S4S B5)
        }

        return bytes;
    }

    /// <summary>CSTR 0x0B appends RailingKey and a byte (S4S B5); verified against 1,170 game resources.</summary>
    [Fact]
    public void Cstr_Version0B_RailingKey_RoundTripsByteIdentical()
    {
        var bytes = CstrBody(0x0B);

        var cstr = new CstrResource(new ResourceKey(CstrResource.TypeId, 0, 0), bytes.ToArray());

        cstr.RailingKey.Should().Be(new TgiReference(0x73DE1, 0x1C1CF1F7, 0));
        cstr.Unk06.Should().Be(2);
        cstr.AdditionalModels.Count.Should().Be(0);
        cstr.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// CSTR 0x0D also appends a byte (S4S B6) and a byte-counted TGI list (S4S AdditionalModels); verified
    /// against 108 game resources.
    /// </summary>
    [Fact]
    public void Cstr_Version0D_AdditionalModels_RoundTripsByteIdentical()
    {
        var bytes = CstrBody(0x0D);
        bytes.Add(3); // unk07 (S4S B6)
        bytes.Add(2); // additional model count
        AddTgi(bytes, 0x17F146E8A7515418, 0x01661233, 0);
        AddTgi(bytes, 0x5527C44E2C6BD84F, 0x01661233, 0);

        var cstr = new CstrResource(new ResourceKey(CstrResource.TypeId, 0, 0), bytes.ToArray());

        cstr.Unk07.Should().Be(3);
        cstr.AdditionalModels.Count.Should().Be(2);
        cstr.AdditionalModels[1].Should().Be(new TgiReference(0x5527C44E2C6BD84F, 0x01661233, 0));
        cstr.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>A CSTR additional model count beyond the data is rejected.</summary>
    [Fact]
    public void Cstr_AdditionalModelCountBeyondData_ThrowsFormatException()
    {
        var bytes = CstrBody(0x0D);
        bytes.Add(1);
        bytes.Add(5); // claims 5 TGIs, none present

        FluentActions.Invoking(() => new CstrResource(new ResourceKey(CstrResource.TypeId, 0, 0), bytes.ToArray()))
            .Should().Throw<ResourceFormatException>();
    }

    /// <summary>CFND 0x07 appends a third MODL reference after the colors; verified against 1,232 game resources.</summary>
    [Fact]
    public void Cfnd_Version07_ModlRef3_RoundTripsByteIdentical()
    {
        var bytes = Header(0x07);
        bytes.AddRange([0, 0]); // unk01, unk02
        AddTgi(bytes, 0, 0, 0); // modlRef1
        bytes.AddRange(BitConverter.GetBytes(0xF4BD1CE9u)); // material variant
        bytes.AddRange(BitConverter.GetBytes(0x5E207UL)); // swatch grouping
        bytes.AddRange(BitConverter.GetBytes(0f));
        bytes.AddRange(BitConverter.GetBytes(0f));
        AddTgi(bytes, 0x7BF24EF2C74D600A, 0x76BCF80C, 0); // trim
        AddTgi(bytes, 0x7BF24EF2C74D600A, 0x01661233, 0); // modlRef2
        bytes.Add(1); // color count
        bytes.AddRange([0x7A, 0xA6, 0xBB, 0xFF]);
        AddTgi(bytes, 0x8C40CE8003A202B9, 0x01661233, 0); // modlRef3

        var cfnd = new CfndResource(new ResourceKey(CfndResource.TypeId, 0, 0), bytes.ToArray());

        cfnd.ModlRef2.Should().Be(new TgiReference(0x7BF24EF2C74D600A, 0x01661233, 0));
        cfnd.ModlRef3.Should().Be(new TgiReference(0x8C40CE8003A202B9, 0x01661233, 0));
        cfnd.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>CTPT 0x03 appends one byte (S4S Seasons); verified against 286 game resources.</summary>
    [Fact]
    public void Ctpt_Version03_Seasons_RoundTripsByteIdentical()
    {
        var bytes = Header(0x03);
        bytes.AddRange(BitConverter.GetBytes(1u)); // hash indicator
        bytes.AddRange(BitConverter.GetBytes(0x82DEC1EAu));
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u));
        bytes.AddRange(BitConverter.GetBytes(0x811C9DC5u));
        bytes.AddRange(BitConverter.GetBytes(1u)); // material count
        AddTgi(bytes, 0x562B943C2678A96F, 0x01D0E75D, 0);
        bytes.Add(1); // seasons

        var ctpt = new CtptResource(new ResourceKey(CtptResource.TypeId, 0, 0), bytes.ToArray());

        ctpt.MaterialList.Count.Should().Be(1);
        ctpt.Seasons.Should().Be(1);
        ctpt.Data.ToArray().Should().Equal(bytes);
    }
}
