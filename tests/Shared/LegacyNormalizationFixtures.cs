// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs lines 72-140
// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 141-171
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs lines 89-121

using TS4Tools.Wrappers;

namespace TS4Tools.TestShared;

/// <summary>
/// Hand-built resources that store a value in a field the legacy writer always recomputes. One copy, linked into
/// the Wrappers tests (the predictor) and the CLI tests (the scan class), so both test the same bytes.
/// </summary>
internal static class LegacyNormalizationFixtures
{
    public const uint UnknownChunkType = 0x7FFFFFF1;

    public static byte[] Stbl(uint storedLength, params string[] values)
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

    public static byte[] GeomList(uint storedLength, int blocks, int publicKeys = 1)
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
    public static byte[] Rcol(int externals, params byte[][] chunks)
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

    public static byte[] Filled(int length, byte value) => Enumerable.Repeat(value, length).ToArray();

    /// <summary>The real TGI offset of <see cref="GeomV15"/>.</summary>
    public const uint GeomV15TgiOffset = 166;

    /// <summary>
    /// The TGI offset that TS4 MorphMaker writes for <see cref="GeomV15"/>
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1405-1414): 37 + 9 (one format) + 12 (one vertex) + 6
    /// (one face) + 8 + 63 (one slot ray) + 4 (no seam stitch) = 139. It is 27 bytes too small: 3 for the slot ray
    /// and 4 + 20 for the geometry state list.
    /// </summary>
    public const uint GeomV15MorphMakerTgiOffset = 139;

    /// <summary>
    /// The RCOL file that TS4 MorphMaker writes for <see cref="GeomV15"/>: the TGI offset of its formula, and a
    /// chunk length in the index that it computes from that offset (GEOM.cs lines 1415 and 1425), so the length is
    /// 27 bytes too small as well (155 in place of 182).
    /// </summary>
    public static byte[] GeomV15FileAsMorphMakerWritesIt()
    {
        byte[] file = Rcol(0, GeomV15(GeomV15MorphMakerTgiOffset));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x28), 155);
        return file;
    }

    /// <summary>
    /// A GEOM chunk of version 0x0F with one Position vertex, one face, one slot ray, one geometry state and an
    /// empty TGI list (182 bytes), with the given TGI offset.
    /// </summary>
    public static byte[] GeomV15(uint tgiOffset)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("GEOM"u8);
        w.Write(0x0Fu);
        w.Write(tgiOffset);
        w.Write(4u);           // TGI size: the count only
        w.Write(0u);           // no shader
        w.Write(0x11u);        // merge group
        w.Write(0x22u);        // sort order
        w.Write(1);            // vertex count
        w.Write(1);            // one format: Position, float3, 12 bytes
        w.Write(1u); w.Write(1u); w.Write((byte)12);
        w.Write(1f); w.Write(2f); w.Write(3f);
        w.Write(1); w.Write((byte)2);
        w.Write(3); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        w.Write(0);            // UV stitches
        w.Write(0);            // seam stitches
        w.Write(1);            // one slot ray of 66 bytes
        w.Write(0x100u);
        w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        for (int k = 0; k < 13; k++) w.Write(k * 0.5f);
        w.Write(0xA1B2C3D4u);
        w.Write(0);            // bone hashes
        w.Write(1);            // one geometry state
        w.Write(0x6B2AEA32u); w.Write(0); w.Write(0); w.Write(1); w.Write(1);
        w.Write(0);            // TGI count
        return ms.ToArray();
    }
}
