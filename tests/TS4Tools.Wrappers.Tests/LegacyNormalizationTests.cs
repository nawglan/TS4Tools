// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs lines 72-140
// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 141-171
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs lines 89-121

using AwesomeAssertions;
using Xunit;
using static TS4Tools.TestShared.LegacyNormalizationFixtures;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// The predictor of legacy's field normalisation, and proof that the wrappers write exactly what it predicts.
/// All inputs are hand-built bytes.
/// </summary>
public class LegacyNormalizationTests
{
    // ---------------------------------------------------------------- builders (the rest are in
    // tests/Shared/LegacyNormalizationFixtures.cs)

    private static byte[] WithUInt32(byte[] data, int at, uint value)
    {
        var copy = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(at), value);
        return copy;
    }

    private static byte[] WithUInt64(byte[] data, int at, ulong value)
    {
        var copy = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(copy.AsSpan(at), value);
        return copy;
    }

    // ---------------------------------------------------------------- family mapping

    [Fact]
    public void FamilyOf_MapsFactories()
    {
        LegacyNormalization.FamilyOf(typeof(RcolResourceFactory)).Should().Be(LegacyNormalizationFamily.Rcol);
        LegacyNormalization.FamilyOf(typeof(StblResourceFactory)).Should().Be(LegacyNormalizationFamily.Stbl);
        LegacyNormalization.FamilyOf(typeof(GeomListResourceFactory)).Should().Be(LegacyNormalizationFamily.GeomList);
        LegacyNormalization.FamilyOf(typeof(TextResourceFactory)).Should().Be(LegacyNormalizationFamily.None);
    }

    // ---------------------------------------------------------------- STBL

    [Fact]
    public void Stbl_WrongLength_IsRewrittenToSumOfLengthsPlusOne()
    {
        var original = Stbl(172, "Hello", "World!", "");
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Stbl, original);

        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(0x11)).Should().Be(5 + 1 + 6 + 1 + 0 + 1);
        predicted.AsSpan(0, 0x11).SequenceEqual(original.AsSpan(0, 0x11)).Should().BeTrue();
        predicted.AsSpan(0x15).SequenceEqual(original.AsSpan(0x15)).Should().BeTrue();
    }

    [Fact]
    public void Stbl_CorrectLength_IsReturnedUnchanged()
    {
        var original = Stbl(5 + 1 + 6 + 1, "Hello", "World!");
        LegacyNormalization.Predict(LegacyNormalizationFamily.Stbl, original).Should().BeSameAs(original);
    }

    [Fact]
    public void Stbl_WrapperWritesThePrediction()
    {
        var original = Stbl(172, "Hello", "World!", "");
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Stbl, original);
        predicted.Should().NotEqual(original);

        using var resource = new StblResource(new ResourceKey(0x220557DA, 0, 1), original);
        resource.Data.ToArray().Should().Equal(predicted);
    }

    [Fact]
    public void Stbl_Garbage_IsReturnedUnchanged()
    {
        var good = Stbl(0, "Hello", "World!");
        foreach (var bad in new[]
        {
            Array.Empty<byte>(), good[..10], good[..^2], [.. good, 0], Filled(40, 0xFF),
            WithUInt64(good, 7, ulong.MaxValue), WithUInt64(good, 7, 1000),
        })
        {
            LegacyNormalization.Predict(LegacyNormalizationFamily.Stbl, bad).Should().BeSameAs(bad);
        }
    }

    // ---------------------------------------------------------------- GEOM list (RMAP)

    [Fact]
    public void GeomList_WrongObjectLength_IsRewritten()
    {
        var original = GeomList(239, blocks: 2);
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.GeomList, original);

        int keysEnd = 20 + 16;
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(keysEnd)).Should().Be((uint)keysEnd + 8);
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(keysEnd + 4)).Should().Be((uint)(original.Length - keysEnd - 8));
        predicted.Length.Should().Be(original.Length);
    }

    [Fact]
    public void GeomList_CorrectFields_AreReturnedUnchanged()
    {
        var wrong = GeomList(0, blocks: 2);
        var fixedUp = LegacyNormalization.Predict(LegacyNormalizationFamily.GeomList, wrong);
        LegacyNormalization.Predict(LegacyNormalizationFamily.GeomList, fixedUp).Should().BeSameAs(fixedUp);
    }

    [Fact]
    public void GeomList_WrapperWritesThePrediction()
    {
        var original = GeomList(239, blocks: 2);
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.GeomList, original);
        predicted.Should().NotEqual(original);

        var resource = new GeomListResource(new ResourceKey(0xAC16FBEC, 0, 1), original);
        resource.IsValid.Should().BeTrue();
        resource.Data.ToArray().Should().Equal(predicted);
    }

    [Fact]
    public void GeomList_Garbage_IsReturnedUnchanged()
    {
        var good = GeomList(0, blocks: 2);
        foreach (var bad in new[]
        {
            Array.Empty<byte>(), good[..15], good[..^1], [.. good, 0], Filled(60, 0xFF),
            WithUInt32(good, 4, uint.MaxValue),                  // key count out of range
            WithUInt32(good, 20 + 16 + 12, 0x7FFFFFFF),          // block count out of range
            WithUInt32(good, 20 + 16 + 12 + 4 + 9, 0x7FFFFFFF),  // TGI count out of range
        })
        {
            LegacyNormalization.Predict(LegacyNormalizationFamily.GeomList, bad).Should().BeSameAs(bad);
        }
    }

    // ---------------------------------------------------------------- RCOL, one chunk

    [Fact]
    public void Rcol_SingleChunkShortLength_IsRewrittenToRestOfStream()
    {
        var original = Rcol(0, Filled(52, 7));
        BinaryPrimitives.WriteInt32LittleEndian(original.AsSpan(0x28), 48);

        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original);

        BinaryPrimitives.ReadInt32LittleEndian(predicted.AsSpan(0x28)).Should().Be(52);
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(0x24)).Should().Be(0x2C);
        predicted.Length.Should().Be(original.Length);
    }

    [Fact]
    public void Rcol_SingleChunkWithExternals_UsesPositionAfterTheIndex()
    {
        var original = Rcol(2, Filled(10, 7));
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(0x14 + 16 + 32), 0);
        BinaryPrimitives.WriteInt32LittleEndian(original.AsSpan(0x14 + 16 + 32 + 4), 3);

        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original);

        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(0x14 + 16 + 32)).Should().Be(0x2C + 32);
        BinaryPrimitives.ReadInt32LittleEndian(predicted.AsSpan(0x14 + 16 + 32 + 4)).Should().Be(10);
    }

    [Fact]
    public void Rcol_ConformingInput_IsReturnedUnchanged()
    {
        var single = Rcol(1, Filled(52, 7));
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, single).Should().BeSameAs(single);

        var aligned = Rcol(0, Filled(8, 1), Filled(12, 2));
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, aligned).Should().BeSameAs(aligned);
    }

    [Fact]
    public void Rcol_SingleChunk_WrapperWritesThePrediction()
    {
        var original = Rcol(0, Filled(52, 7));
        BinaryPrimitives.WriteInt32LittleEndian(original.AsSpan(0x28), 48);
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original);
        predicted.Should().NotEqual(original);

        var resource = new RcolResource(new ResourceKey(0x0355E0A6, 0, 0), original);
        resource.Data.ToArray().Should().Equal(predicted);
    }

    // ---------------------------------------------------------------- RCOL, several chunks

    [Fact]
    public void Rcol_UnalignedChunk_NextChunkIsMovedToTheNextWord()
    {
        var original = Rcol(0, Filled(6, 1), Filled(8, 2));
        const int indexAt = 0x14 + 32;
        BinaryPrimitives.ReadUInt32LittleEndian(original.AsSpan(indexAt + 8)).Should().Be(74); // packed right after 68 + 6

        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original);

        predicted.Length.Should().Be(original.Length + 2);
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(indexAt)).Should().Be(68);
        BinaryPrimitives.ReadInt32LittleEndian(predicted.AsSpan(indexAt + 4)).Should().Be(6);
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(indexAt + 8)).Should().Be(76);
        BinaryPrimitives.ReadInt32LittleEndian(predicted.AsSpan(indexAt + 12)).Should().Be(8);
        predicted.AsSpan(74, 2).ToArray().Should().Equal(new byte[] { 0, 0 });
        predicted.AsSpan(76, 8).ToArray().Should().Equal(Filled(8, 2));
    }

    [Fact]
    public void Rcol_LastChunkIsNotPadded()
    {
        var original = Rcol(0, Filled(8, 1), Filled(5, 2));
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original).Should().BeSameAs(original);
    }

    [Fact]
    public void Rcol_UnalignedChunk_WrapperWritesThePrediction()
    {
        var original = Rcol(0, Filled(6, 1), Filled(8, 2), Filled(3, 3));
        var predicted = LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original);
        predicted.Should().NotEqual(original);

        var resource = new RcolResource(new ResourceKey(0x01D10F34, 0, 0), original);
        resource.Chunks.Should().HaveCount(3);
        resource.Data.ToArray().Should().Equal(predicted);
    }

    [Fact]
    public void Rcol_ChunksOutOfOrderOrOverlapping_AreReturnedUnchanged()
    {
        const int indexAt = 0x14 + 32;
        var overlap = Rcol(0, Filled(6, 1), Filled(8, 2));
        BinaryPrimitives.WriteUInt32LittleEndian(overlap.AsSpan(indexAt + 8), 72);
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, overlap).Should().BeSameAs(overlap);

        var swapped = Rcol(0, Filled(6, 1), Filled(8, 2));
        BinaryPrimitives.WriteUInt32LittleEndian(swapped.AsSpan(indexAt), 76);
        BinaryPrimitives.WriteUInt32LittleEndian(swapped.AsSpan(indexAt + 8), 68);
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, swapped).Should().BeSameAs(swapped);

        var trailing = Rcol(0, Filled(6, 1), Filled(8, 2));
        BinaryPrimitives.WriteInt32LittleEndian(trailing.AsSpan(indexAt + 12), 5);
        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, trailing).Should().BeSameAs(trailing);
    }

    [Fact]
    public void Rcol_Garbage_IsReturnedUnchanged()
    {
        var good = Rcol(0, Filled(6, 1), Filled(8, 2));
        foreach (var bad in new[]
        {
            Array.Empty<byte>(), good[..0x13], good[..60], good[..^1],
            WithUInt32(good, 0x10, uint.MaxValue), WithUInt32(good, 0x10, 0), WithUInt32(good, 0x0C, 0x7FFFFFFF),
            WithUInt32(good, 0x14 + 32 + 4, 0xFFFFFFFF), WithUInt32(good, 0x14 + 32 + 8, uint.MaxValue),
        })
        {
            LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, bad).Should().BeSameAs(bad);
        }
    }

    // ---------------------------------------------------------------- GEOM TGI offset (TS4 MorphMaker)

    private static readonly ResourceKey GeomKey = new(0x015A1849, 0, 1);

    [Fact]
    public void Geom_MorphMakerTgiOffset_IsRewrittenAndTheWrapperWritesThePrediction()
    {
        var original = Rcol(0, GeomV15(GeomV15MorphMakerTgiOffset));

        LegacyNormalization.TryPredict(typeof(GeomResourceFactory), original, out var predicted, out var field)
            .Should().BeTrue();

        field!.Should().Be("GEOM TGI offset");
        predicted!.Should().NotBeNull();
        // The chunk starts at 0x2C, its TGI offset field at 0x2C + 8
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(0x2C + 8)).Should().Be(166);
        predicted.Length.Should().Be(original.Length);
        int differences = predicted.Zip(original).Count(p => p.First != p.Second);
        differences.Should().Be(1, "only the low byte of the offset changes from 139 to 166");

        using var resource = new GeomResourceFactory().Create(GeomKey, original);
        resource.Data.ToArray().Should().Equal(predicted);
    }

    [Fact]
    public void Geom_MorphMakerChunkLengthAndTgiOffset_AreBothRewritten()
    {
        // TS4 MorphMaker computes the chunk length of the RCOL index from the same too small offset
        // (legacy_references/TS4MorphMaker/src/GEOM.cs line 1415), so it is 27 bytes too small as well
        var original = Rcol(0, GeomV15(GeomV15MorphMakerTgiOffset));
        BinaryPrimitives.WriteInt32LittleEndian(original.AsSpan(0x28), 182 - 27);

        LegacyNormalization.TryPredict(typeof(GeomResourceFactory), original, out var predicted, out var field)
            .Should().BeTrue();

        field!.Should().Be("RCOL chunk index, GEOM TGI offset");
        predicted!.Should().NotBeNull();
        BinaryPrimitives.ReadInt32LittleEndian(predicted.AsSpan(0x28)).Should().Be(182);
        BinaryPrimitives.ReadUInt32LittleEndian(predicted.AsSpan(0x2C + 8)).Should().Be(166);
        using var resource = new GeomResourceFactory().Create(GeomKey, original);
        resource.Data.ToArray().Should().Equal(predicted);
    }

    [Fact]
    public void Geom_RealTgiOffset_IsReturnedUnchanged()
    {
        var original = Rcol(0, GeomV15(GeomV15TgiOffset));

        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original).Should().BeSameAs(original);
        using var resource = new GeomResourceFactory().Create(GeomKey, original);
        resource.Data.ToArray().Should().Equal(original);
    }

    [Theory]
    [InlineData(0x0Cu)]
    [InlineData(0x0Du)]
    public void Geom_OtherVersion_OffsetIsNotRewritten(uint version)
    {
        // The reader accepts no wrong offset of these versions, so the rule does not touch them
        var original = Rcol(0, GeomV15(GeomV15MorphMakerTgiOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(0x2C + 4), version);

        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original).Should().BeSameAs(original);
    }

    [Fact]
    public void Geom_TgiSizeLargerThanTheChunk_IsReturnedUnchanged()
    {
        var original = Rcol(0, GeomV15(GeomV15MorphMakerTgiOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(original.AsSpan(0x2C + 12), 182 - 15);

        LegacyNormalization.Predict(LegacyNormalizationFamily.Rcol, original).Should().BeSameAs(original);
    }

    [Fact]
    public void Predict_NoRule_IsReturnedUnchanged()
    {
        var data = Filled(100, 9);
        LegacyNormalization.Predict(LegacyNormalizationFamily.None, data).Should().BeSameAs(data);
        LegacyNormalization.TryPredict(typeof(TextResourceFactory), data, out _, out _).Should().BeFalse();
    }
}
