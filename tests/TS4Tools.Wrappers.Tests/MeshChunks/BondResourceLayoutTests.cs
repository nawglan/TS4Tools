using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MeshChunks;

/// <summary>
/// The header layout of a BOND resource (type 0x0355E0A6): the ContexData layout of TS4 MorphMaker
/// (legacy_references/TS4MorphMaker/src/BOND.cs lines 66-119) first, the RCOL layout of s4pi
/// (GenericRCOLResource.cs lines 75-98) only for data that the first one does not read.
/// </summary>
public class BondResourceLayoutTests
{
    private static readonly ResourceKey BondKey = new(0x0355E0A6, 0, 0x0123456789ABCDEF);

    // Bytes are written by hand from the two readers, never by the class under test.
    private static byte[] Bytes(params object[] values)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        foreach (var v in values)
        {
            switch (v)
            {
                case uint u: w.Write(u); break;
                case int i: w.Write(i); break;
                case ulong l: w.Write(l); break;
                case float f: w.Write(f); break;
                case byte[] b: w.Write(b); break;
                default: throw new ArgumentException(v.GetType().Name);
            }
        }
        return ms.ToArray();
    }

    // One ITG key.
    private static byte[] Key(ulong instance, uint type, uint group) => Bytes(instance, type, group);

    // A BOND body (version 1) with one adjustment, 52 bytes.
    private static byte[] OneAdjustmentBody() => Bytes(
        1u, 1, 0xF46C89F8u, 0.1f, 0.2f, 0.3f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);

    [Fact]
    public void GameShape_ReadsAsContextData_AndGivesBackItsBytes()
    {
        // The counts of all 2,036 game BONDs: 3, 1, 0, 0, 1, and the own key as the public key.
        var data = Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        resource.Version.Should().Be(3u);
        resource.PublicChunksCount.Should().Be(1);
        resource.Unused.Should().Be(0u);
        resource.ExternalResources.Should().BeEmpty();
        var chunk = resource.Chunks.Should().ContainSingle().Subject;
        chunk.TgiBlock.Should().Be(new RcolTgiBlock(0x0123456789ABCDEF, 0x0355E0A6, 0));
        chunk.Block.Should().BeOfType<BondBlock>().Which.Adjustments.Should().ContainSingle()
            .Which.SlotNameHash.Should().Be(0xF46C89F8u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void GameShape_WithAStoredLengthShortBy4_WritesTheRealLength()
    {
        // 24 BONDs of the sample mods store the object length 4 bytes short. Both readers ignore it; the writer
        // writes the real length (the legacy-normalized RCOL chunk index).
        var data = Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 48u, OneAdjustmentBody());
        var expected = Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        resource.Data.ToArray().Should().Equal(expected);
    }

    // One external key (0x1111) and one delay-load key (0x2222), as in ExternalKey_ReadsAsMorphMakerReadsIt.
    private static RcolResource WithAnExternalAndADelayLoadKey() => new(BondKey,
        Bytes(3u, 1u, 1u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), Key(0x1111, 0xAAAAAAAA, 1),
            Key(0x2222, 0xBBBBBBBB, 2), 0x4Cu, 52u, OneAdjustmentBody()));

    [Fact]
    public void StoredObjectLength_OfABondWithAnExternalKey_IsAFieldThatTheWriterComputesAgain()
    {
        // The object length is 48 and not 52, as some mods store it. The scan rule must find the object entry after
        // both key lists (0x44), not where the RCOL layout has its index for one external key.
        var original = Bytes(3u, 1u, 1u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), Key(0x1111, 0xAAAAAAAA, 1),
            Key(0x2222, 0xBBBBBBBB, 2), 0x4Cu, 48u, OneAdjustmentBody());
        var expected = (byte[])original.Clone();
        expected[0x48] = 52;

        LegacyNormalization.TryPredict(typeof(RcolResourceFactory), original, out var normalized, out var field)
            .Should().BeTrue();

        normalized.Should().Equal(expected);
        field.Should().Be("RCOL chunk index");
        new RcolResource(BondKey, original).Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void ExternalKey_Removed_LeavesTheDelayLoadKeyADelayLoadKey()
    {
        var resource = WithAnExternalAndADelayLoadKey();

        resource.RemoveExternalResourceAt(0);

        resource.Unused.Should().Be(0u);
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 0u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x2222, 0xBBBBBBBB, 2), 0x3Cu, 52u, OneAdjustmentBody()));
    }

    [Fact]
    public void DelayLoadKey_Removed_LeavesTheExternalKeyCount()
    {
        var resource = WithAnExternalAndADelayLoadKey();

        resource.RemoveExternalResourceAt(1);

        resource.Unused.Should().Be(1u);
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 1u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x1111, 0xAAAAAAAA, 1), 0x3Cu, 52u, OneAdjustmentBody()));
    }

    [Fact]
    public void KeyInsertedBeforeAnExternalKey_IsAnExternalKey_AndAnAddedKeyIsADelayLoadKey()
    {
        var resource = WithAnExternalAndADelayLoadKey();

        resource.InsertExternalResource(0, new RcolTgiBlock(0x3333, 0xCCCCCCCC, 3));
        resource.AddExternalResource(new RcolTgiBlock(0x4444, 0xDDDDDDDD, 4));

        resource.Unused.Should().Be(2u);
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 2u, 2u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x3333, 0xCCCCCCCC, 3), Key(0x1111, 0xAAAAAAAA, 1), Key(0x2222, 0xBBBBBBBB, 2),
            Key(0x4444, 0xDDDDDDDD, 4), 0x6Cu, 52u, OneAdjustmentBody()));
    }

    [Fact]
    public void KeyAddedToAGameBond_IsADelayLoadKey()
    {
        // The most common edit: Unused is 0 and the list is empty, so the key goes to index Unused.
        var resource = new RcolResource(BondKey,
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody()));

        resource.AddExternalResource(new RcolTgiBlock(0x4444, 0xDDDDDDDD, 4));

        resource.Unused.Should().Be(0u);
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 0u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x4444, 0xDDDDDDDD, 4), 0x3Cu, 52u, OneAdjustmentBody()));
    }

    [Fact]
    public void KeyInsertedAtIndexUnused_IsADelayLoadKey()
    {
        var resource = WithAnExternalAndADelayLoadKey();

        resource.InsertExternalResource(1, new RcolTgiBlock(0x4444, 0xDDDDDDDD, 4));

        resource.Unused.Should().Be(1u);
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 1u, 2u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x1111, 0xAAAAAAAA, 1), Key(0x4444, 0xDDDDDDDD, 4), Key(0x2222, 0xBBBBBBBB, 2), 0x5Cu, 52u,
            OneAdjustmentBody()));
    }

    [Fact]
    public void ExternalKey_ReadsAsMorphMakerReadsIt()
    {
        // MorphMaker: 1 public key, 1 external key, 1 delay-load key, then the object. The s4pi reading takes the
        // third count as an unused number and reads the external key bytes as the index and the body.
        var external = Key(0x1111, 0xAAAAAAAA, 1);
        var delayLoad = Key(0x2222, 0xBBBBBBBB, 2);
        var data = Bytes(3u, 1u, 1u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), external, delayLoad,
            0x4Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        resource.Unused.Should().Be(1u);
        resource.ExternalResources.Should().Equal(
            new RcolTgiBlock(0x1111, 0xAAAAAAAA, 1), new RcolTgiBlock(0x2222, 0xBBBBBBBB, 2));
        resource.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<BondBlock>()
            .Which.Adjustments.Should().ContainSingle();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void PublicKeyOfTypeZero_IsStillReadAsABond()
    {
        // MorphMaker reads the body as a BOND whatever the public key (a new MorphMaker BOND has the key 0:0:0,
        // BOND.cs line 92). The s4pi reading gives a raw chunk for a key of type 0.
        var data = Bytes(3u, 1u, 0u, 0u, 1u, Key(0, 0, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        resource.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<BondBlock>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void NoPublicChunk_FallsBackToTheRcolLayout()
    {
        // MorphMaker writes one public key; with 0 the ContexData reading does not read it, s4pi does.
        var data = Bytes(3u, 0u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.PublicChunksCount.Should().Be(0);
        resource.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<BondBlock>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void UnusedThatTheContextDataLayoutCannotRead_FallsBackToTheRcolLayout()
    {
        // The third count 5 would be 5 external keys (80 bytes) that the data does not hold.
        var data = Bytes(3u, 1u, 5u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(BondKey, data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Unused.Should().Be(5u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void DataThatFitsNeitherLayout_IsRefusedWithBothReasons()
    {
        var data = Bytes(3u, 0u, 0u, 0u, 5u);

        var act = () => new RcolResource(BondKey, data);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage("BOND data fits neither header layout.*0 public keys and 5 objects*RCOL data too short*");
    }

    [Fact]
    public void OtherTypes_AreReadWithTheRcolLayoutOnly()
    {
        // The same bytes as a game BOND, under the TREE type (no block class): read and written as s4pi does.
        var data = Bytes(3u, 1u, 0u, 0u, 1u, Key(1, 0x021D7E8C, 0), 0x2Cu, 52u, OneAdjustmentBody());

        var resource = new RcolResource(new ResourceKey(0x021D7E8C, 0, 1), data);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<UnknownRcolBlock>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void NewBond_IsCompleteAsMorphMakerMakesIt_WithItsOwnKey()
    {
        var resource = (RcolResource)new RcolResourceFactory().CreateEmpty(BondKey);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        resource.Data.ToArray().Should().Equal(Bytes(
            3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u,
            1u, 0)); // body version 1, no adjustment
    }

    [Fact]
    public void NewRcolOfAnotherType_StillHasNoChunk()
    {
        var resource = new RcolResource(new ResourceKey(0x01661233, 0, 1), ReadOnlyMemory<byte>.Empty);

        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Chunks.Should().BeEmpty();
        resource.Data.Length.Should().Be(0);
    }

    [Fact]
    public void ContextDataWriter_RefusesWhatTheLayoutCannotHold()
    {
        RcolResource New() => new(BondKey, ReadOnlyMemory<byte>.Empty);

        var twoChunks = New();
        twoChunks.AddChunk(new RcolTgiBlock(2, BondBlock.TypeId, 0), new BondBlock());
        ((Action)(() => _ = twoChunks.Data)).Should().Throw<InvalidOperationException>().WithMessage("*exactly one chunk*");

        var noPublic = New();
        noPublic.PublicChunksCount = 0;
        ((Action)(() => _ = noPublic.Data)).Should().Throw<InvalidOperationException>().WithMessage("*PublicChunksCount*");

        var unused = New();
        unused.Unused = 1;
        ((Action)(() => _ = unused.Data)).Should().Throw<InvalidOperationException>().WithMessage("*Unused*");

        var rawChunk = New();
        rawChunk.ReplaceChunk(0, rawChunk.Chunks[0].TgiBlock, new UnknownRcolBlock(BondBlock.TypeId, new byte[8]));
        ((Action)(() => _ = rawChunk.Data)).Should().Throw<InvalidOperationException>().WithMessage("*BondBlock*");

        var otherType = new RcolResource(new ResourceKey(0x01661233, 0, 1), ReadOnlyMemory<byte>.Empty);
        otherType.HeaderLayout = RcolHeaderLayout.ContextData;
        ((Action)(() => _ = otherType.Data)).Should().Throw<InvalidOperationException>().WithMessage("*only for a BOND*");
    }

    [Fact]
    public void ContextDataWriter_OffersTheRcolLayout_OnlyForABondLoadedWithIt()
    {
        // The Rcol layout of a BOND is kept only (DECISIONS.md D-0026), so a message names it as a way out only for a
        // BOND that was loaded with it.
        RcolResource New() => new(BondKey, ReadOnlyMemory<byte>.Empty);

        var twoChunks = New();
        twoChunks.AddChunk(new RcolTgiBlock(2, BondBlock.TypeId, 0), new BondBlock());
        ((Action)(() => _ = twoChunks.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData holds exactly one chunk, and this resource has 2. Add or remove chunks so that one remains.");

        var twoPublic = New();
        twoPublic.PublicChunksCount = 2;
        ((Action)(() => _ = twoPublic.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData stores one public key (the key of its chunk), and PublicChunksCount is 2. Set PublicChunksCount to 1.");

        var rawChunk = New();
        rawChunk.ReplaceChunk(0, rawChunk.Chunks[0].TgiBlock, new UnknownRcolBlock(BondBlock.TypeId, new byte[8]));
        ((Action)(() => _ = rawChunk.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData reads its chunk as a BondBlock, and the chunk is a UnknownRcolBlock. Replace the chunk with a BondBlock.");

        var undefined = New();
        undefined.HeaderLayout = (RcolHeaderLayout)7;
        ((Action)(() => _ = undefined.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "RCOL HeaderLayout 7 is not a member of RcolHeaderLayout. Set HeaderLayout to RcolHeaderLayout.ContextData.");

        RcolResource LoadedRcol()
        {
            var resource = new RcolResource(BondKey, RcolLayoutBytes());
            resource.HeaderLayout = RcolHeaderLayout.ContextData;
            resource.Unused = 0;
            return resource;
        }

        var loadedTwoChunks = LoadedRcol();
        loadedTwoChunks.AddChunk(new RcolTgiBlock(2, BondBlock.TypeId, 0), new BondBlock());
        ((Action)(() => _ = loadedTwoChunks.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData holds exactly one chunk, and this resource has 2. Add or remove chunks so that one remains, or set HeaderLayout to RcolHeaderLayout.Rcol.");

        var loadedTwoPublic = LoadedRcol();
        loadedTwoPublic.PublicChunksCount = 2;
        ((Action)(() => _ = loadedTwoPublic.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData stores one public key (the key of its chunk), and PublicChunksCount is 2. Set PublicChunksCount to 1, or set HeaderLayout to RcolHeaderLayout.Rcol.");

        var loadedRawChunk = LoadedRcol();
        loadedRawChunk.ReplaceChunk(0, loadedRawChunk.Chunks[0].TgiBlock, new UnknownRcolBlock(BondBlock.TypeId, new byte[8]));
        ((Action)(() => _ = loadedRawChunk.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "BOND with HeaderLayout ContextData reads its chunk as a BondBlock, and the chunk is a UnknownRcolBlock. Replace the chunk with a BondBlock, or set HeaderLayout to RcolHeaderLayout.Rcol.");

        var loadedUndefined = LoadedRcol();
        loadedUndefined.HeaderLayout = (RcolHeaderLayout)7;
        ((Action)(() => _ = loadedUndefined.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "RCOL HeaderLayout 7 is not a member of RcolHeaderLayout. Set HeaderLayout to RcolHeaderLayout.Rcol or RcolHeaderLayout.ContextData.");

        var otherType = new RcolResource(new ResourceKey(0x01661233, 0, 1), ReadOnlyMemory<byte>.Empty);
        otherType.HeaderLayout = (RcolHeaderLayout)7;
        ((Action)(() => _ = otherType.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "RCOL HeaderLayout 7 is not a member of RcolHeaderLayout. Set HeaderLayout to RcolHeaderLayout.Rcol.");
    }

    // A BOND in the RCOL layout with Unused 5 and a body with no adjustment (version 1, count 0). The ContexData layout
    // does not read it (5 external keys that the data does not hold), so it is loaded with the RCOL layout, the one
    // state in which a BOND writes that layout (DECISIONS.md D-0026).
    private static byte[] RcolLayoutBytes() =>
        Bytes(3u, 1u, 5u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, 1u, 0);

    // A BOND in the RCOL layout with Unused 11 and four adjustments. The ContexData layout reads 11 keys more, so its
    // body starts 176 bytes later in the s4pi body: at the Z and W of the quaternion of the fourth adjustment.
    private static RcolResource RcolLayoutWithUnused11(int adjustments, float fourthZ)
    {
        var resource = new RcolResource(BondKey, RcolLayoutBytes());
        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Unused = 11;
        var block = (BondBlock)resource.Chunks[0].Block;
        for (int i = 0; i < adjustments; i++)
            block.Adjustments.Add(new SlotAdjustment { SlotNameHash = (uint)(i + 1) });
        if (adjustments >= 4)
            block.Adjustments[3].Quaternion = new MeshVector4(0, 0, fourthZ, 0);
        return resource;
    }

    [Fact]
    public void RcolLayoutWriter_RefusesDataThatTheContextDataLayoutReadsWithOtherValues()
    {
        // Z holds the bits of 1 (the body version) and W 0 (no adjustment): the ContexData layout reads that to the end.
        var resource = RcolLayoutWithUnused11(4, BitConverter.Int32BitsToSingle(1));

        ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("BOND with HeaderLayout Rcol gives data that the ContexData layout*");
    }

    [Fact]
    public void RcolLayoutWriter_WritesDataThatOnlyTheRcolLayoutReads_AndItReadsBackTheSame()
    {
        var resource = RcolLayoutWithUnused11(3, 0f);

        var data = resource.Data.ToArray();

        data.AsSpan(0, 20).ToArray().Should().Equal(Bytes(3u, 1u, 11u, 0u, 1u));
        var back = new RcolResource(BondKey, data);
        back.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        back.Unused.Should().Be(11u);
        back.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RcolLayoutWriter_AcceptsDataThatBothLayoutsReadWithTheSameValues()
    {
        var resource = new RcolResource(BondKey, RcolLayoutBytes());
        resource.Unused = 0;

        var data = resource.Data.ToArray();

        data.Should().Equal(Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, 1u, 0));
        new RcolResource(BondKey, data).HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
    }

    // Kept-only forms of a BOND (DECISIONS.md D-0026). All 2,036 game BOND have the ContexData layout, RCOL version 3
    // and body version 1, and TS4 MorphMaker makes the same (BOND.cs lines 30, 35 and 96-105).

    [Fact]
    public void RcolLayout_KeptOnly_LoadedLayout_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack()
    {
        var data = RcolLayoutBytes();
        var resource = new RcolResource(BondKey, data);
        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Data.ToArray().Should().Equal(data);

        resource.HeaderLayout = RcolHeaderLayout.ContextData;
        resource.HeaderLayout = RcolHeaderLayout.Rcol;
        resource.Data.ToArray().Should().Equal(data);

        ((BondBlock)resource.Chunks[0].Block).Adjustments.Add(new SlotAdjustment { SlotNameHash = 0xF46C89F8 });
        resource.MarkChanged();
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 5u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu,
            52u, 1u, 1, 0xF46C89F8u, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f));
    }

    [Fact]
    public void RcolLayout_KeptOnly_LoadedLayout_CanChangeToContextData()
    {
        var resource = new RcolResource(BondKey, RcolLayoutBytes());

        resource.HeaderLayout = RcolHeaderLayout.ContextData;
        resource.Unused = 0;

        resource.Data.ToArray().Should().Equal(
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, 1u, 0));
    }

    [Fact]
    public void RcolLayout_KeptOnly_IsRefusedForANewBond_AndForABondLoadedWithContextData()
    {
        var fresh = new RcolResource(BondKey, ReadOnlyMemory<byte>.Empty);
        var game = new RcolResource(BondKey,
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody()));
        game.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);

        foreach (var resource in new[] { fresh, game })
        {
            resource.HeaderLayout = RcolHeaderLayout.Rcol;

            ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>().WithMessage(
                "BOND: HeaderLayout is Rcol. All BOND resources of the game have the ContextData layout, and TS4 MorphMaker makes that layout. The Rcol layout of s4pi is written only for a BOND that was loaded with it. Set HeaderLayout to RcolHeaderLayout.ContextData.");
        }
    }

    [Fact]
    public void ContextDataLayout_IsWrittenForEveryBond()
    {
        var fresh = new RcolResource(BondKey, ReadOnlyMemory<byte>.Empty);
        fresh.HeaderLayout = RcolHeaderLayout.Rcol;
        fresh.HeaderLayout = RcolHeaderLayout.ContextData;

        fresh.Data.ToArray().Should().Equal(
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, 1u, 0));
    }

    [Fact]
    public void RcolLayout_OfAnotherRcolType_IsWrittenAsBefore()
    {
        // A new RCOL of another type has the Rcol layout and no chunk; an edit writes it.
        var resource = new RcolResource(new ResourceKey(0x021D7E8C, 0, 1), ReadOnlyMemory<byte>.Empty);

        resource.Version = 7;

        resource.Data.ToArray().Should().Equal(Bytes(7u, 0, 0u, 0, 0));
    }

    [Fact]
    public void RcolVersion_KeptOnly_LoadedVersion_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack()
    {
        var data = Bytes(4u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());
        var resource = new RcolResource(BondKey, data);
        resource.Version.Should().Be(4u);
        resource.Data.ToArray().Should().Equal(data);

        resource.Version = 3;
        resource.Version = 4;
        resource.Data.ToArray().Should().Equal(data);

        resource.AddExternalResource(new RcolTgiBlock(0x4444, 0xDDDDDDDD, 4));
        resource.Data.ToArray().Should().Equal(Bytes(4u, 1u, 0u, 1u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            Key(0x4444, 0xDDDDDDDD, 4), 0x3Cu, 52u, OneAdjustmentBody()));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(4u)]
    public void RcolVersion_KeptOnly_IsRefusedForANewBond_AndForABondLoadedWithVersion3(uint version)
    {
        var fresh = new RcolResource(BondKey, ReadOnlyMemory<byte>.Empty);
        var game = new RcolResource(BondKey,
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody()));

        foreach (var resource in new[] { fresh, game })
        {
            resource.Version = version;

            ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>().WithMessage(
                $"BOND: Version is {version}. All BOND resources of the game have RCOL version 3, and TS4 MorphMaker makes version 3. Version {version} is written only for a BOND that was loaded with it. Set Version to 3.");
        }
    }

    [Fact]
    public void RcolVersion_Three_IsWrittenForEveryBond()
    {
        var resource = new RcolResource(BondKey,
            Bytes(4u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody()));

        resource.Version = 3;

        resource.Data.ToArray().Should().Equal(
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody()));
    }

    // A body of version 4 (the version of a new s4pi block, SlotAdjust.cs line 34) with no adjustment.
    private static byte[] Version4Body() => Bytes(4u, 0);

    [Fact]
    public void BodyVersion_KeptOnly_LoadedVersion_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack()
    {
        var data = Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, Version4Body());
        var resource = new RcolResource(BondKey, data);
        var block = (BondBlock)resource.Chunks[0].Block;
        block.Version.Should().Be(4u);
        resource.Data.ToArray().Should().Equal(data);

        block.Version = 1;
        block.Version = 4;
        resource.MarkChanged();
        resource.Data.ToArray().Should().Equal(data);

        block.Adjustments.Add(new SlotAdjustment { SlotNameHash = 0xF46C89F8 });
        resource.MarkChanged();
        resource.Data.ToArray().Should().Equal(Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0),
            0x2Cu, 52u, 4u, 1, 0xF46C89F8u, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f));
        new BondBlock(Version4Body()).Serialize().ToArray().Should().Equal(Version4Body());
    }

    private static string BodyVersionMessage(uint version) =>
        $"BondBlock: Version is {version}. All BOND resources of the game have body version 1, and TS4 MorphMaker makes version 1. Version {version} is written only for a BOND that was loaded with it. Set Version to 1.";

    // A game BOND (ContexData layout, body version 1, one adjustment).
    private static byte[] GameBondBytes() =>
        Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 52u, OneAdjustmentBody());

    // A BOND loaded with the kept-only body version 4 (ContexData layout, no adjustment).
    private static byte[] Version4BondBytes() =>
        Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, Version4Body());

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(4u)]
    public void BodyVersion_KeptOnly_IsRefusedForANewBond_AndForABondLoadedWithVersion1(uint version)
    {
        var fresh = new RcolResource(BondKey, ReadOnlyMemory<byte>.Empty);
        ((BondBlock)fresh.Chunks[0].Block).Version = version;
        fresh.MarkChanged();
        ((Action)(() => _ = fresh.Data)).Should().Throw<InvalidOperationException>().WithMessage(BodyVersionMessage(version));

        var game = new RcolResource(BondKey, GameBondBytes());
        ((BondBlock)game.Chunks[0].Block).Version = version;
        game.MarkChanged();
        ((Action)(() => _ = game.Data)).Should().Throw<InvalidOperationException>().WithMessage(BodyVersionMessage(version));
    }

    [Fact]
    public void BodyVersion_KeptOnly_BlockOfABondLoadedWithVersion4_IsRefusedInANewBond_AndInABondLoadedWithVersion1()
    {
        // The mark "loaded with" belongs to the resource, not to the block (DECISIONS.md D-0026): a block that
        // ReplaceChunk moves into another BOND does not carry its kept-only version there.
        var loaded = new RcolResource(BondKey, Version4BondBytes());
        var block = (BondBlock)loaded.Chunks[0].Block;
        block.Version.Should().Be(4u);

        var fresh = new RcolResource(BondKey, ReadOnlyMemory<byte>.Empty);
        var game = new RcolResource(BondKey, GameBondBytes());
        foreach (var resource in new[] { fresh, game })
        {
            resource.ReplaceChunk(0, resource.Chunks[0].TgiBlock, block);

            ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>().WithMessage(BodyVersionMessage(4));
        }
    }

    [Fact]
    public void BodyVersion_KeptOnly_NewBlockOfTheVersionThatTheBondWasLoadedWith_IsWritten()
    {
        var data = Version4BondBytes();
        var resource = new RcolResource(BondKey, data);

        resource.ReplaceChunk(0, resource.Chunks[0].TgiBlock, new BondBlock { Version = 4 });

        var written = resource.Data.ToArray();
        written.Should().Equal(data);
        ((BondBlock)new RcolResource(BondKey, written).Chunks[0].Block).Version.Should().Be(4u);

        resource.ReplaceChunk(0, resource.Chunks[0].TgiBlock, new BondBlock { Version = 5 });
        ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>().WithMessage(BodyVersionMessage(5));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(4u)]
    [InlineData(5u)]
    public void BondBlock_AloneWritesAnyVersion(uint version)
    {
        // A block does not know its resource, so only the writer of the BOND resource refuses a kept-only version.
        new BondBlock { Version = version }.Serialize().ToArray().Should().Equal(Bytes(version, 0));
        new BondBlock(Version4Body()) { Version = version }.Serialize().ToArray().Should().Equal(Bytes(version, 0));
    }

    [Fact]
    public void BodyVersion_One_IsWrittenForABondLoadedWithAnotherVersion()
    {
        var resource = new RcolResource(BondKey, Version4BondBytes());
        ((BondBlock)resource.Chunks[0].Block).Version = 1;
        resource.MarkChanged();

        resource.Data.ToArray().Should().Equal(
            Bytes(3u, 1u, 0u, 0u, 1u, Key(0x0123456789ABCDEF, 0x0355E0A6, 0), 0x2Cu, 8u, 1u, 0));
    }

    // A BOND of the Rcol layout can hold more than one chunk. The writer takes each body version that a chunk had at
    // load, in any chunk, and no other kept-only version.
    [Fact]
    public void BodyVersion_KeptOnly_RcolLayoutWithTwoChunks_TakesEachVersionThatAChunkHadAtLoad()
    {
        // Two public chunks, so the ContexData layout does not read it. The bodies have version 2 and 5.
        var data = Bytes(3u, 2, 0u, 0, 2, Key(1, 0x0355E0A6, 0), Key(2, 0x0355E0A6, 0), 68u, 8, 76u, 8, 2u, 0, 5u, 0);
        var resource = new RcolResource(BondKey, data);
        resource.HeaderLayout.Should().Be(RcolHeaderLayout.Rcol);
        resource.Data.ToArray().Should().Equal(data);

        ((BondBlock)resource.Chunks[0].Block).Version = 5; // the version of the other chunk
        resource.MarkChanged();
        resource.Data.ToArray().Should().Equal(
            Bytes(3u, 2, 0u, 0, 2, Key(1, 0x0355E0A6, 0), Key(2, 0x0355E0A6, 0), 68u, 8, 76u, 8, 5u, 0, 5u, 0));

        ((BondBlock)resource.Chunks[0].Block).Version = 7;
        resource.MarkChanged();
        ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>().WithMessage(BodyVersionMessage(7));
    }

    [Fact]
    public void NewSlotAdjustment_HasEveryValueZero_AsMorphMakerBoneAdjust()
    {
        // MorphMaker BoneAdjust() (BOND.cs line 174) and the s4pi Adjustment constructor (SlotAdjust.cs line 108) set
        // no value. TS4Tools 0.7.0 gave scale 1 and quaternion (0, 0, 0, 1).
        var adjustment = new SlotAdjustment();
        var block = new BondBlock();
        block.Adjustments.Add(adjustment);

        block.Serialize().ToArray().Should().Equal(Bytes(1u, 1, 0u, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f));
    }

    [Fact]
    public void BondBlockWriter_RefusesWhatItsReaderRefuses()
    {
        var tooMany = new BondBlock();
        for (int i = 0; i < 10001; i++)
            tooMany.Adjustments.Add(new SlotAdjustment());
        ((Action)(() => tooMany.Serialize())).Should().Throw<InvalidOperationException>().WithMessage("*10001 adjustments*");

        var withNull = new BondBlock();
        withNull.Adjustments.Add(null!);
        ((Action)(() => withNull.Serialize())).Should().Throw<InvalidOperationException>().WithMessage("*Adjustments[0] is null*");
    }
}
