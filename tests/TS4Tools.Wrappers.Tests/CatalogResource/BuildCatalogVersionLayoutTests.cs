// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CSPNResource.cs lines 122-159,
//   CRPTResource.cs lines 108-136, CRTRResource.cs lines 122-154, CBLKResource.cs lines 97-133,
//   CSTLResource.cs lines 136-199, CWALResource.cs lines 110-136 and 309-432, RoofStyleResource.cs lines 51-76,
//   A8F7B517CatalogResource.cs lines 48-66, ObjectCatalogResource.cs lines 56-79 and CatalogCommon.cs lines 342-389
//   (baseline layouts). CSPN 0x08, CRPT 0x06, CRTR 0x06, CBLK 0x07, CSTL 0x12/0x14, CWAL diffuse-only corner
//   groups, CRST 0x05 and CWNS catalog version 0x0B are derived from S4S field names plus byte analysis verified
//   against the installed game.

using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Synthetic-fixture tests for the newer build-mode catalog layouts (one per new version branch). Each fixture
/// rebuilds, with made-up values, the byte layout observed in the installed game; no game data is embedded.
/// </summary>
public class BuildCatalogVersionLayoutTests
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

    /// <summary>
    /// ObjectCatalogResource header with catalog version 0x0B: pack ID, pack flags, 9 reserved bytes and uint32 tags.
    /// </summary>
    private static List<byte> ObjectCatalogHeaderV11(uint version, params uint[] tags)
    {
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(BitConverter.GetBytes(0x0Bu)); // catalog version
        bytes.AddRange(BitConverter.GetBytes(0x11111111u)); // name hash
        bytes.AddRange(BitConverter.GetBytes(0x22222222u)); // description hash
        bytes.AddRange(BitConverter.GetBytes(25u)); // price
        bytes.AddRange(BitConverter.GetBytes(0x33333333u)); // unknown1
        bytes.AddRange(BitConverter.GetBytes(0x44444444u)); // unknown2
        bytes.AddRange(BitConverter.GetBytes(0x80u)); // unknown3
        bytes.Add(0); // style TGI count
        bytes.AddRange(BitConverter.GetBytes((ushort)7)); // pack ID
        bytes.Add(0x01); // pack flags
        bytes.AddRange(new byte[9]); // reserved
        bytes.AddRange(BitConverter.GetBytes(tags.Length));
        foreach (uint tag in tags)
            bytes.AddRange(BitConverter.GetBytes(tag));
        bytes.AddRange(BitConverter.GetBytes(0)); // selling point count
        bytes.AddRange(BitConverter.GetBytes(0UL)); // unknown5
        bytes.AddRange(BitConverter.GetBytes((ushort)0xFFFF)); // unknown6
        bytes.AddRange(BitConverter.GetBytes(0UL)); // unknown7
        return bytes;
    }

    private static void AddTgi(List<byte> bytes, ulong instance, uint type, uint group)
    {
        bytes.AddRange(BitConverter.GetBytes(instance));
        bytes.AddRange(BitConverter.GetBytes(type));
        bytes.AddRange(BitConverter.GetBytes(group));
    }

    private static void AddModlList(List<byte> bytes, ulong instance)
    {
        bytes.Add(1); // entry count (byte)
        bytes.AddRange(BitConverter.GetBytes((ushort)0x0202)); // label
        AddTgi(bytes, instance, 0x01661233, 0);
    }

    [Fact]
    public void Cspn_Version8_ReadsSeasonsAfterModelLists_RoundTripsByteIdentical()
    {
        var bytes = Header(0x08);
        for (int i = 0; i < 4; i++)
            AddModlList(bytes, 0x1000UL + (ulong)i);
        bytes.AddRange(BitConverter.GetBytes(0x3E19999A00000000UL)); // Seasons1
        bytes.Add(0x01); // Seasons2
        for (int i = 0; i < 7; i++)
            AddTgi(bytes, 0x2000UL + (ulong)i, 0x01661233, 0);
        bytes.AddRange(BitConverter.GetBytes(0x2893DBA2u)); // material variant
        bytes.AddRange(BitConverter.GetBytes(0x5E496UL)); // swatch grouping
        bytes.Add(1); // color count
        bytes.AddRange([0xB0, 0xB0, 0xB0, 0xFF]);

        var cspn = new CspnResource(new ResourceKey(CspnResource.TypeId, 0, 0), bytes.ToArray());

        cspn.Seasons1.Should().Be(0x3E19999A00000000UL);
        cspn.Seasons2.Should().Be(1);
        cspn.ModlEntryList04[0].Reference.Instance.Should().Be(0x1003);
        cspn.ReferenceList.Ref07.Instance.Should().Be(0x2006);
        cspn.MaterialVariant.Should().Be(0x2893DBA2);
        cspn.SwatchGrouping.Should().Be(0x5E496);
        cspn.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Cspn_Version7_HasNoSeasons()
    {
        var original = new CspnResource(new ResourceKey(CspnResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        original.Version = 0x07;
        original.Seasons1 = 0x1234;
        var parsed = new CspnResource(original.Key, original.Data.ToArray());

        parsed.Seasons1.Should().Be(0, "version 0x07 does not store the season fields");
        original.Version = 0x08;
        original.Data.Length.Should().Be(parsed.Data.Length + 9);
    }

    [Fact]
    public void Cspn_Version9_IsRefused()
    {
        var bytes = Header(0x09);
        var act = () => new CspnResource(new ResourceKey(CspnResource.TypeId, 0, 0), bytes.ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Crpt_Version6_ReadsTrailingSeasons_RoundTripsByteIdentical()
    {
        var bytes = Header(0x06);
        bytes.AddRange(BitConverter.GetBytes(1u)); // unk01
        AddTgi(bytes, 0x51F4A70CCEA1C7B9, 0x01D0E75D, 0); // MATD
        AddTgi(bytes, 0, 0, 0); // floor
        bytes.AddRange(BitConverter.GetBytes(0x55A87UL)); // swatch grouping
        bytes.Add(1);
        bytes.AddRange([0x27, 0x72, 0x40, 0xFF]);
        bytes.Add(0x05); // Seasons

        var crpt = new CrptResource(new ResourceKey(CrptResource.TypeId, 0, 0), bytes.ToArray());

        crpt.Seasons.Should().Be(5);
        crpt.MatdRef.Instance.Should().Be(0x51F4A70CCEA1C7B9);
        crpt.Colors[0].Should().Be(0xFF407227);
        crpt.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Crpt_Version7_IsRefused()
    {
        var act = () => new CrptResource(new ResourceKey(CrptResource.TypeId, 0, 0), Header(0x07).ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Crtr_Version6_HasSingleByteBeforeTrimRef_RoundTripsByteIdentical()
    {
        var bytes = Header(0x06);
        bytes.Add(0x07); // Unk01 (S4S B1)
        AddTgi(bytes, 0x122356BB7CDC0EFD, 0x76BCF80C, 0); // TRIM
        bytes.AddRange(BitConverter.GetBytes(0xF4BD1CE9u)); // material variant
        AddTgi(bytes, 0x122356BB7CDC0EFD, 0x01661233, 0); // MODL
        bytes.AddRange(BitConverter.GetBytes(0xCE0EE1539A7BAAC2UL)); // swatch grouping
        bytes.Add(1);
        bytes.AddRange([0x4B, 0x72, 0x98, 0xFF]);

        var crtr = new CrtrResource(new ResourceKey(CrtrResource.TypeId, 0, 0), bytes.ToArray());

        crtr.Unk01.Should().Be(7);
        crtr.Unk02.Should().Be(0);
        crtr.TrimRef.Type.Should().Be(0x76BCF80C);
        crtr.MaterialVariant.Should().Be(0xF4BD1CE9);
        crtr.ModlRef.Type.Should().Be(0x01661233);
        crtr.SwatchGrouping.Should().Be(0xCE0EE1539A7BAAC2);
        crtr.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Crtr_Version7_IsRefused()
    {
        var act = () => new CrtrResource(new ResourceKey(CrtrResource.TypeId, 0, 0), Header(0x07).ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Cblk_Version7_HasThreeBytesAndEntryList_RoundTripsByteIdentical()
    {
        var bytes = Header(0x07);
        bytes.AddRange([0x09, 0x00, 0x01]); // Unk01-03 (S4S B1-B3)
        bytes.AddRange(BitConverter.GetBytes(2)); // Int32 count
        bytes.AddRange([0x00, 0x02, 0x00, 0x02, 0x04, 0x00]);

        var cblk = new CblkResource(new ResourceKey(CblkResource.TypeId, 0, 0), bytes.ToArray());

        cblk.Unk01.Should().Be(9);
        cblk.Unk03.Should().Be(1);
        cblk.Entries!.Count.Should().Be(2);
        cblk.Entries[1].Should().Be(new CblkEntry(0x02, 0x04, 0x00));
        cblk.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Cblk_Version7_WithoutEntryList_RoundTripsByteIdentical()
    {
        var bytes = Header(0x07);
        bytes.AddRange([0x01, 0x00, 0x01]);

        var cblk = new CblkResource(new ResourceKey(CblkResource.TypeId, 0, 0), bytes.ToArray());

        cblk.Entries.Should().BeNull();
        cblk.Unk03.Should().Be(1);
        cblk.Data.ToArray().Should().Equal(bytes);
    }

    [Theory]
    [InlineData(0x06u)]
    [InlineData(0x08u)]
    public void Cblk_UnverifiedVersions_AreRefused(uint version)
    {
        var bytes = Header(version);
        bytes.AddRange([0x00, 0x00, 0x00]);
        var act = () => new CblkResource(new ResourceKey(CblkResource.TypeId, 0, 0), bytes.ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Cblk_UnverifiedVersion_IsNotWritten()
    {
        var bytes = Header(0x07);
        bytes.AddRange([0x00, 0x00, 0x00]);
        var cblk = new CblkResource(new ResourceKey(CblkResource.TypeId, 0, 0), bytes.ToArray());
        cblk.Version = 0x06;

        var act = () => cblk.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(0x12u, 30)]
    [InlineData(0x14u, 32)]
    public void Cstl_NewVersions_ReadLongerReferenceArray_RoundTripsByteIdentical(uint version, int refCount)
    {
        var bytes = Header(version);
        for (int i = 0; i < refCount; i++)
            AddTgi(bytes, 0x100UL + (ulong)i, 0xB4F762C9, 0);
        bytes.Add(1); // UnkList1 count (byte)
        bytes.AddRange(BitConverter.GetBytes(0xAABBCCDDu));
        bytes.AddRange(BitConverter.GetBytes(1u)); // X1
        bytes.AddRange(BitConverter.GetBytes(1u)); // X2
        bytes.AddRange(BitConverter.GetBytes(1u)); // X3
        bytes.AddRange(BitConverter.GetBytes(0u)); // X4
        bytes.Add(2); // B1
        bytes.AddRange(BitConverter.GetBytes(0x123456789UL)); // Icon

        var cstl = new CstlResource(new ResourceKey(CstlResource.TypeId, 0, 0), bytes.ToArray());

        cstl.CstlRefs.Should().HaveCount(refCount);
        cstl.CstlRefs[refCount - 1].Instance.Should().Be(0x100UL + (ulong)(refCount - 1));
        cstl.Unk01.Should().Be(1);
        cstl.Unk05.Should().Be(2);
        cstl.UnkIID01.Should().Be(0x123456789UL);
        cstl.Data.ToArray().Should().Equal(bytes);
    }

    [Theory]
    [InlineData(0x0Fu)]
    [InlineData(0x13u)]
    [InlineData(0x15u)]
    public void Cstl_UnverifiedVersions_AreRefused(uint version)
    {
        var bytes = Header(version);
        bytes.AddRange(new byte[32 * 16 + 1 + 16 + 1 + 8]);
        var act = () => new CstlResource(new ResourceKey(CstlResource.TypeId, 0, 0), bytes.ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    /// <summary>
    /// Corner texture groups without flag bit 0x80 (S4S BumpSpec) store only the diffuse map (17 bytes instead of
    /// 49); legacy read three references for every group and misaligned the rest of the resource.
    /// </summary>
    [Fact]
    public void Cwal_DiffuseOnlyCornerGroups_RoundTripByteIdentical()
    {
        var bytes = Header(0x07);
        bytes.AddRange(BitConverter.GetBytes(1)); // MATD list count
        bytes.Add(0x03); // MainWallHeight.ShortWall
        AddTgi(bytes, 0xD4D202754FD43A27, 0x01D0E75D, 0);
        bytes.AddRange(BitConverter.GetBytes(2)); // image group count
        bytes.Add(0x43); // BothSides | short wall, no bump/specular
        AddTgi(bytes, 0x5E4AF12D5AE3BB17, 0x00B2D882, 0);
        bytes.Add(0x94); // bump/specular bit set, medium wall
        AddTgi(bytes, 0xAAAA, 0x00B2D882, 0);
        AddTgi(bytes, 0xBBBB, 0x00B2D882, 0);
        AddTgi(bytes, 0xCCCC, 0x00B2D882, 0);
        bytes.AddRange(BitConverter.GetBytes(0x302u)); // cornering factor
        bytes.Add(1);
        bytes.AddRange([0x33, 0x33, 0x33, 0xFF]);
        bytes.AddRange(BitConverter.GetBytes(0x29AB8UL)); // swatch grouping

        var cwal = new CwalResource(new ResourceKey(CwalResource.TypeId, 0, 0), bytes.ToArray());

        cwal.CornerTextures.Count.Should().Be(2);
        cwal.CornerTextures[0].HasBumpSpecularMaps.Should().BeFalse();
        cwal.CornerTextures[0].DiffuseMap.Instance.Should().Be(0x5E4AF12D5AE3BB17);
        cwal.CornerTextures[0].BumpMap.Should().Be(TgiReference.Empty);
        cwal.CornerTextures[1].HasBumpSpecularMaps.Should().BeTrue();
        cwal.CornerTextures[1].SpecularMap.Instance.Should().Be(0xCCCC);
        cwal.CorneringFactor.Should().Be(0x302);
        cwal.SwatchGrouping.Should().Be(0x29AB8);
        cwal.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Cwal_DiffuseOnlyGroupWithBumpMap_RefusesToWrite()
    {
        var cwal = new CwalResource(new ResourceKey(CwalResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        cwal.CornerTextures.Add((CornerWallHeight)0x43, TgiReference.Empty, new TgiReference(1, 2, 3), TgiReference.Empty);

        var act = () => cwal.Data.ToArray();
        act.Should().Throw<InvalidOperationException>();
    }

    // Flag bits as S4S names them: 0x93 is RightSide + BumpSpec and 0xA3 is LeftSide + BumpSpec at wall height 3.
    [Theory]
    [InlineData(0x93, true, false, false, true, 3)]
    [InlineData(0xA4, false, true, false, true, 4)]
    [InlineData(0xC5, false, false, true, true, 5)]
    [InlineData(0x43, false, false, true, false, 3)]
    public void Cwal_CornerFlagByte_DecodesSidesAndHeight(
        byte flags, bool right, bool left, bool both, bool bumpSpec, int height)
    {
        var entry = new WallImgGroupEntry((CornerWallHeight)flags, TgiReference.Empty, TgiReference.Empty, TgiReference.Empty);

        entry.IsRightSide.Should().Be(right);
        entry.IsLeftSide.Should().Be(left);
        entry.IsBothSides.Should().Be(both);
        entry.HasBumpSpecularMaps.Should().Be(bumpSpec);
        entry.WallHeight.Should().Be(height);
    }

    [Fact]
    public void Cwal_Version9_IsRefused()
    {
        var act = () => new CwalResource(new ResourceKey(CwalResource.TypeId, 0, 0), Header(0x09).ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void RoofStyle_Version5_UsesVersionedHeaderAndTrailingUnknown3_RoundTripsByteIdentical()
    {
        var bytes = ObjectCatalogHeaderV11(0x05, 0x0000021E, 0x00000045);
        bytes.AddRange(BitConverter.GetBytes(7u)); // Unknown1 (S4S U1)
        AddTgi(bytes, 0x1C09, 0xF1EDBD86, 0); // PatternKey
        AddTgi(bytes, 0x1DEB, 0xB0311D0F, 0); // TrimKey1
        AddTgi(bytes, 0x1DEB, 0xB0311D0F, 0); // TrimKey2
        AddTgi(bytes, 0, 0, 0); // RoofToolKey
        bytes.AddRange(BitConverter.GetBytes(1u)); // Unknown2 (S4S U2)
        bytes.AddRange(BitConverter.GetBytes(5u)); // Unknown3 (S4S U3)

        var crst = new RoofStyleResource(new ResourceKey(RoofStyleResource.TypeId, 0, 0), bytes.ToArray());

        crst.CatalogUnknown4.Should().Be(7, "the pack ID");
        crst.CatalogPackFlags.Should().Be(1);
        crst.CatalogWideTagList.Should().Equal(0x0000021Eu, 0x00000045u);
        crst.Unknown1.Should().Be(7);
        crst.CrmtTgiReference.Instance.Should().Be(0x1C09);
        crst.CrtrTgiReference2.Type.Should().Be(0xB0311D0F);
        crst.Unknown2.Should().Be(1);
        crst.Unknown3.Should().Be(5);
        crst.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void RoofStyle_Version4_HasNoUnknown3()
    {
        var original = new RoofStyleResource(new ResourceKey(RoofStyleResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        original.Version = 4;
        original.Unknown3 = 9;
        var parsed = new RoofStyleResource(original.Key, original.Data.ToArray());

        parsed.Unknown3.Should().Be(0, "version 0x04 does not store Unknown3");
    }

    [Fact]
    public void RoofStyle_Version6_IsRefused()
    {
        var bytes = ObjectCatalogHeaderV11(0x06);
        bytes.AddRange(new byte[76]);
        var act = () => new RoofStyleResource(new ResourceKey(RoofStyleResource.TypeId, 0, 0), bytes.ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void A8f7b517_CatalogVersion11_UsesVersionedHeader_RoundTripsByteIdentical()
    {
        var bytes = ObjectCatalogHeaderV11(0x01, 0x000000A0);
        AddTgi(bytes, 0x8F89, 0x319E4F1D, 0); // WindowKey1
        AddTgi(bytes, 0x8F8A, 0x319E4F1D, 0); // WindowKey2
        AddTgi(bytes, 0x8F8B, 0x319E4F1D, 0); // WindowKey3

        var cwns = new A8f7b517CatalogResource(new ResourceKey(A8f7b517CatalogResource.TypeId, 0, 0), bytes.ToArray());

        cwns.CatalogWideTagList.Should().Equal(0x000000A0u);
        cwns.UsesWideTags.Should().BeTrue();
        cwns.GetCatalogTags().Should().Equal(0x000000A0u);
        cwns.CatalogPackFlags.Should().Be(1);
        cwns.CobjTgiReference1.Instance.Should().Be(0x8F89);
        cwns.CobjTgiReference3.Instance.Should().Be(0x8F8B);
        cwns.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void A8f7b517_Version2_IsRefused()
    {
        var bytes = ObjectCatalogHeaderV11(0x02);
        bytes.AddRange(new byte[48]);
        var act = () => new A8f7b517CatalogResource(new ResourceKey(A8f7b517CatalogResource.TypeId, 0, 0), bytes.ToArray());
        act.Should().Throw<UnsupportedResourceVersionException>();
    }


    [Fact]
    public void Cstl_UnverifiedVersion_IsNotWritten()
    {
        var cstl = new CstlResource(new ResourceKey(CstlResource.TypeId, 0, 0), default) { Version = 0x0F };

        FluentActions.Invoking(() => cstl.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Fact]
    public void Crtr_Version6_WithUnk02Set_IsNotWritten()
    {
        // Version 0x06 stores a single flags byte; Unk02 would be dropped.
        var crtr = new CrtrResource(new ResourceKey(CrtrResource.TypeId, 0, 0), default) { Version = 0x06, Unk02 = 1 };

        FluentActions.Invoking(() => crtr.Data).Should().Throw<InvalidOperationException>().WithMessage("*Unk02*");
    }

    [Fact]
    public void WallImgGroupEntry_ParseWithoutLength_MatchesParseWithLength()
    {
        var entry = new WallImgGroupEntry((CornerWallHeight)0xC3, new TgiReference(1, 2, 3), new TgiReference(4, 5, 6), new TgiReference(7, 8, 9));
        var buffer = new byte[WallImgGroupEntry.SerializedSize];
        entry.WriteTo(buffer);

        WallImgGroupEntry.Parse(buffer).Should().Be(WallImgGroupEntry.Parse(buffer, out int bytesRead));
        WallImgGroupEntry.Parse(buffer).Should().Be(entry);
        bytesRead.Should().Be(WallImgGroupEntry.SerializedSize);
    }
}
