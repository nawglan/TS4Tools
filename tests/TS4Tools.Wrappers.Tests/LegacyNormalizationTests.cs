// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs lines 72-140
// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 141-171
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs lines 89-121

using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// The predictor of legacy's field normalisation, and proof that the wrappers write exactly what it predicts.
/// All inputs are hand-built bytes.
/// </summary>
public class LegacyNormalizationTests
{
    private const uint UnknownChunkType = 0x7FFFFFF1;

    // ---------------------------------------------------------------- builders

    private static byte[] Stbl(uint storedLength, params string[] values)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(StblResource.Magic);
        w.Write(StblResource.CurrentVersion);
        w.Write((byte)0);
        w.Write((ulong)values.Length);
        w.Write((ushort)0);
        w.Write(storedLength);
        uint hash = 1;
        foreach (var v in values)
        {
            var bytes = Encoding.UTF8.GetBytes(v);
            w.Write(hash++);
            w.Write((byte)0);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }
        return ms.ToArray();
    }

    private static byte[] GeomList(uint storedLength, int blocks, int publicKeys = 1)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(1u);          // context version
        w.Write(publicKeys);
        w.Write(0);           // external
        w.Write(0);           // delay load
        w.Write(1);           // object count
        for (int i = 0; i < publicKeys; i++)
        {
            w.Write(0x1111UL);
            w.Write(0x2222u);
            w.Write(0u);
        }
        w.Write((uint)(ms.Position + 8)); // object position
        w.Write(storedLength);
        w.Write(2u);          // object version
        w.Write(blocks);
        for (int i = 0; i < blocks; i++)
        {
            w.Write(1u);      // region
            w.Write(0.5f);    // layer
            w.Write(false);   // replacement
            w.Write(1);       // one TGI
            w.Write(0x3333UL);
            w.Write(0x4444u);
            w.Write(0u);
        }
        return ms.ToArray();
    }

    /// <summary>An RCOL whose chunks are stored one after the other with no padding.</summary>
    private static byte[] Rcol(int externals, params byte[][] chunks)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(3u);
        w.Write(1);
        w.Write(0u);
        w.Write(externals);
        w.Write(chunks.Length);
        for (int i = 0; i < chunks.Length; i++)
        {
            w.Write((ulong)(i + 1));
            w.Write(UnknownChunkType);
            w.Write(0u);
        }
        for (int i = 0; i < externals; i++)
        {
            w.Write(0x100UL + (ulong)i);
            w.Write(0x00B2D882u);
            w.Write(1u);
        }
        long position = ms.Position + (chunks.Length * 8);
        foreach (var c in chunks)
        {
            w.Write((uint)position);
            w.Write(c.Length);
            position += c.Length;
        }
        foreach (var c in chunks)
            w.Write(c);
        return ms.ToArray();
    }

    private static byte[] Filled(int length, byte value) => Enumerable.Repeat(value, length).ToArray();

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

    [Fact]
    public void Predict_NoRule_IsReturnedUnchanged()
    {
        var data = Filled(100, 9);
        LegacyNormalization.Predict(LegacyNormalizationFamily.None, data).Should().BeSameAs(data);
        LegacyNormalization.TryPredict(typeof(TextResourceFactory), data, out _).Should().BeFalse();
    }
}
