using MtnfModel = TS4Tools.Wrappers.MeshChunks.MtnfData;

namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// GEOM (Geometry) block - contains full vertex and face data for a mesh.
/// Supports versions 0x05, 0x0C, 0x0D, 0x0E and 0x0F.
/// Resource Type: 0x015A1849
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs
/// </summary>
/// <remarks>
/// Legacy (GEOM.cs lines 122-236) covers 0x05 and 0x0C only. Versions 0x0D-0x0F extend the 0x0C layout; the
/// deltas are derived from Sims 4 Studio field names plus byte analysis verified against the installed game
/// (game data of December 2026: every resource of each version parses to the TGI list exactly and re-serialises
/// identically: 6,919 at 0x0D, 58,832 at 0x0E, 111,658 at 0x0F; there are also 14,597 at 0x0C). TS4 MorphMaker
/// reads the same layouts (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1343-1381), and s4pi has no
/// reference for 0x0D-0x0F, so MorphMaker is the only reference for these versions:
/// <list type="bullet">
/// <item>0x0D: a vertex stitch list (<see cref="VertexStitches"/>) after <see cref="UnknownThings"/>.</item>
/// <item>0x0E: the trailing field of each <see cref="UnknownThings2"/> entry widens from 1 to 4 bytes.</item>
/// <item>0x0F: a geometry state list (<see cref="GeometryStates"/>) after <see cref="BoneHashes"/>.</item>
/// </list>
/// </remarks>
public sealed class GeomBlock : RcolBlock
{
    /// <summary>Resource type identifier for GEOM.</summary>
    public const uint TypeId = 0x015A1849;

    /// <summary>GEOM version 5 (older format with float weights).</summary>
    public const uint Version5 = 0x00000005;

    /// <summary>GEOM version 12 (newer format with byte weights).</summary>
    public const uint Version12 = 0x0000000C;

    /// <summary>GEOM version 13 (adds the vertex stitch list).</summary>
    public const uint Version13 = 0x0000000D;

    /// <summary>GEOM version 14 (widens the trailing field of slot ray intersection entries).</summary>
    public const uint Version14 = 0x0000000E;

    /// <summary>GEOM version 15 (adds the geometry state list).</summary>
    public const uint Version15 = 0x0000000F;

    /// <summary>Highest GEOM version this block reads and writes.</summary>
    public const uint MaxSupportedVersion = Version15;

    /// <inheritdoc/>
    public override string Tag => "GEOM";

    /// <inheritdoc/>
    public override uint ResourceType => TypeId;

    /// <inheritdoc/>
    public override bool IsKnownType => true;

    /// <summary>Format version (0x00000005 or 0x0000000C-0x0000000F).</summary>
    public uint Version { get; private set; } = Version12;

    /// <summary>Shader type. 0 means no shader/MTNF data.</summary>
    public uint Shader { get; private set; }

    /// <summary>Raw MTNF (material) data when Shader != 0, exactly as read.</summary>
    public byte[]? MtnfData { get; private set; }

    private MtnfModel? _mtnf;
    private bool _mtnfStructuredIsFaithful;

    // Version 0x0D+ only: the chunk was stored with TGI size 0 and no TGI list at all (not even the count). Legacy
    // (DependentList.cs line 692 and lines 714-727) reads such a list as empty and always writes the count back; for
    // the newer versions the absent list is preserved so that the game's resources round-trip byte-identically
    // (102 of the 177,409 0x0D-0x0F GEOMs in the game data of December 2026: 19 at 0x0D, 16 at 0x0E, 67 at 0x0F).
    private bool _tgiListOmitted;

    /// <summary>
    /// Structured MTNF (material) data when Shader != 0.
    /// Source: GEOM.cs lines 135-145, 1295-1310 (legacy parses MTNF with RCOLTag "GEOM").
    /// </summary>
    /// <remarks>
    /// The structured model is used when serializing only if it reproduces the original bytes when
    /// unmodified, or after the caller assigns a new instance; otherwise the raw bytes are written so
    /// that unrecognised shader layouts survive a round trip untouched. Texture references stay
    /// addressable through <see cref="TgiBlocks"/>.
    /// </remarks>
    public MtnfModel? Mtnf
    {
        get => _mtnf;
        set
        {
            _mtnf = value;
            _mtnfStructuredIsFaithful = value is not null;
        }
    }

    /// <summary>Merge group identifier.</summary>
    public uint MergeGroup { get; private set; }

    /// <summary>Sort order value.</summary>
    public uint SortOrder { get; private set; }

    /// <summary>List of vertex formats defining the structure of each vertex.</summary>
    public GeomVertexFormatList? VertexFormats { get; private set; }

    /// <summary>List of vertices with their element data.</summary>
    public GeomVertexList? Vertices { get; private set; }

    /// <summary>List of triangle faces.</summary>
    public GeomFaceList? Faces { get; private set; }

    /// <summary>Skin index (version 0x05 only).</summary>
    public int SkinIndex { get; private set; }

    /// <summary>Unknown data list 1 (version 0x0C and later; "UvStitches" in Sims 4 Studio).</summary>
    public GeomUnknownThingList? UnknownThings { get; private set; }

    /// <summary>Vertex stitch list (version 0x0D and later; "VertexStitches" in Sims 4 Studio).</summary>
    public GeomVertexStitchList? VertexStitches { get; private set; }

    /// <summary>Unknown data list 2 (version 0x0C and later; "SlotRayIntersections" in Sims 4 Studio).</summary>
    public GeomUnknownThing2List? UnknownThings2 { get; private set; }

    /// <summary>List of bone hashes.</summary>
    public GeomBoneHashList? BoneHashes { get; private set; }

    /// <summary>Geometry state list (version 0x0F and later; "GeometryStates" in Sims 4 Studio).</summary>
    public GeomGeometryStateList? GeometryStates { get; private set; }

    /// <summary>TGI block list for external resource references.</summary>
    public List<RcolTgiBlock> TgiBlocks { get; } = [];

    /// <summary>Number of vertices in this geometry.</summary>
    public int VertexCount => Vertices?.Count ?? 0;

    /// <summary>Number of faces in this geometry.</summary>
    public int FaceCount => Faces?.Count ?? 0;

    /// <summary>
    /// Creates an empty GEOM block.
    /// </summary>
    public GeomBlock() : base()
    {
    }

    /// <summary>
    /// Creates a GEOM block from raw data.
    /// </summary>
    public GeomBlock(ReadOnlySpan<byte> data) : base(data)
    {
    }

    /// <summary>
    /// Parses the full GEOM block including vertices and faces.
    /// Source: GEOM.cs Parse method lines 122-177
    /// </summary>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        int pos = 0;

        // Validate tag
        string tag = ExtractTag(data);
        if (tag != Tag)
            throw new InvalidDataException($"Invalid GEOM tag: expected '{Tag}', got '{tag}'");
        pos += 4;

        GeomReadGuard.Require(data, pos, 4, "the GEOM version");

        // Read version
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        // Source: GEOM.cs lines 128-130 - legacy accepts only 0x05 and 0x0C and throws otherwise. Game files
        // also use 0x0D-0x0F (layouts described on the class); anything newer is refused as unsupported.
        if (Version > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException("GEOM", Version, MaxSupportedVersion);
        if (Version != Version5 && Version < Version12)
            throw new InvalidDataException(
                $"Invalid GEOM version: expected 0x{Version5:X8} or 0x{Version12:X8}-0x{MaxSupportedVersion:X8}, got 0x{Version:X8}");

        // Read TGI offset and size, then the shader type that is read without a further check below
        // Source: GEOM.cs line 132: long tgiPosn = r.ReadUInt32() + s.Position;
        GeomReadGuard.Require(data, pos, 12, "the GEOM header");
        uint tgiOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        int tgiPositionBase = pos; // Position after reading offset
        uint tgiSize = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        int tgiAbsolutePos = (int)(tgiPositionBase + tgiOffset);

        // Read shader type
        // Source: GEOM.cs lines 135-145
        Shader = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        if (Shader != 0)
        {
            GeomReadGuard.Require(data, pos, 4, "the MTNF size");
            uint mtnfSize = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;
            if (mtnfSize > (uint)(data.Length - pos))
                throw new InvalidDataException(
                    $"GEOM MTNF chunk size invalid: 0x{mtnfSize:X8} bytes declared, {data.Length - pos} available");
            MtnfData = data.Slice(pos, (int)mtnfSize).ToArray();
            pos += (int)mtnfSize;

            // Source: GEOM.cs lines 138-144 - MTNF parsed from the chunk
            _mtnf = MtnfModel.TryParse(MtnfData, out var parsed, geomIndexedTextures: true) ? parsed : null;
            _mtnfStructuredIsFaithful = _mtnf is not null && _mtnf.Serialize().AsSpan().SequenceEqual(MtnfData);
        }
        else
        {
            MtnfData = null;
            _mtnf = null;
            _mtnfStructuredIsFaithful = false;
        }

        // Read merge group, sort order and vertex count
        // Source: GEOM.cs lines 147-148
        GeomReadGuard.Require(data, pos, 12, "the merge group, sort order and vertex count");
        MergeGroup = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        SortOrder = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        // Read vertex count
        // Source: GEOM.cs line 150
        int numVertices = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
        pos += 4;

        // Read vertex formats
        // Source: GEOM.cs line 151
        VertexFormats = GeomVertexFormatList.Read(data, ref pos, Version);

        // Read vertex data
        // Source: GEOM.cs line 152
        // The count comes from the data: a vertex takes the sum of its element sizes, so a count larger than the
        // remaining data allows is invalid. With no formats a vertex reads nothing; bound the count by the data
        // length anyway so a huge count cannot spin allocating empty vertices. The check throws InvalidDataException,
        // as every other count check of the GEOM block does.
        GeomReadGuard.CheckCount(numVertices, data.Length - pos, Math.Max(1, VertexFormats.CalculateVertexSize()), "vertex");
        Vertices = GeomVertexList.Read(data, ref pos, numVertices, VertexFormats);

        // Read face point sizes validation
        // Source: GEOM.cs lines 154-160
        GeomReadGuard.Require(data, pos, 5, "the face point size");
        int numFacePointSizes = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
        pos += 4;

        if (numFacePointSizes != 1)
            throw new InvalidDataException(
                $"Invalid GEOM numFacePointSizes: expected 1, got {numFacePointSizes}");

        byte facePointSize = data[pos++];
        if (facePointSize != 2)
            throw new InvalidDataException(
                $"Invalid GEOM facePointSize: expected 2, got {facePointSize}");

        // Read faces
        // Source: GEOM.cs line 162
        Faces = GeomFaceList.Read(data, ref pos);

        // Read version-specific data
        // Source: GEOM.cs lines 163-171
        if (Version == Version5)
        {
            GeomReadGuard.Require(data, pos, 4, "the skin index");
            SkinIndex = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
            pos += 4;
            UnknownThings = null;
            VertexStitches = null;
            UnknownThings2 = null;
        }
        else // Version12 and later
        {
            SkinIndex = 0;
            UnknownThings = GeomUnknownThingList.Read(data, ref pos);

            // 0x0D+: vertex stitch list (no legacy equivalent; see the class remarks)
            VertexStitches = Version >= Version13 ? GeomVertexStitchList.Read(data, ref pos) : null;

            // 0x0E+ widens the entries' trailing field (see GeomUnknownThing2)
            UnknownThings2 = GeomUnknownThing2List.Read(data, ref pos, Version);
        }

        // Read bone hashes
        // Source: GEOM.cs line 172
        BoneHashes = GeomBoneHashList.Read(data, ref pos);

        // 0x0F+: geometry state list before the TGI list (no legacy equivalent; see the class remarks).
        // TS4 MorphMaker also accepts a stream that ends right after the bone hashes
        // (legacy_references/TS4MorphMaker/src/GEOM.cs line 1371). No game GEOM has that form and the writer of
        // MorphMaker never makes it, so this code does not read it.
        GeometryStates = Version >= Version15 ? GeomGeometryStateList.Read(data, ref pos) : null;

        // Read TGI blocks
        // Source: GEOM.cs line 174; DependentList.cs lines 677-685 - the list must start where the
        // body ends.
        // This check refuses a version 14 or 15 GEOM that TS4 MorphMaker exported with slot rays or geometry
        // states. MorphMaker computes the TGI offset with 63 bytes for each slot ray in every version
        // (legacy_references/TS4MorphMaker/src/GEOM.cs lines 194-197 and 1405-1414), but a slot ray has 66 bytes
        // from version 14, and for version 15 it leaves out the geometry state list (4 + 20 x count bytes). Its
        // own reader ignores the offset. s4pi checks the offset, so this code does too (s4pi wins over
        // MorphMaker). Whether the game reads the offset is not verified. Issue #398 tracks it.
        if (pos != tgiAbsolutePos)
            throw new InvalidDataException($"GEOM TGI list position 0x{tgiAbsolutePos:X8}, actual 0x{pos:X8}");
        int end = ParseTgiBlocks(data, tgiAbsolutePos, tgiSize);
        _tgiListOmitted = tgiSize == 0 && Version >= Version13;

        // Planned difference from legacy: s4pi (GEOM.cs line 174, DependentList.cs lines 677-700) reads the TGI list
        // and stops. It does not check that the chunk ends there, so bytes after the list are read past, and the
        // writer (GEOM.cs lines 179-236) rebuilds the chunk without them. This reader refuses such bytes, as the
        // SMOD, RIG, NameMap, sculpt and DMAP readers refuse bytes after their last field, so that a save drops no
        // byte without notice. The RCOL container gives the block its exact chunk bytes: the padding that the RCOL
        // writer adds goes before a chunk (RcolResource, GenericRCOLResource.cs line 129), and a single chunk takes
        // the rest of the resource. No GEOM of the game data (192,006) or of the sample mods has such bytes (a scan
        // of December 2026 reads all of them with this check).
        GeomReadGuard.ExpectEnd(data, end, "the TGI list");
    }

    /// <summary>
    /// Parses the TGI block list from the specified position.
    /// Source: GEOM.cs line 174 - <c>new TGIBlockList(OnRCOLChanged, s, tgiPosn, tgiSize)</c>, i.e.
    /// s4pi/Interfaces/DependentList.cs lines 673-700 (TGIBlockList.Parse): when the size is non-zero the
    /// list is read as an int32 count followed by that many 16-byte TGIBlocks in the default "TGI" order
    /// (s4pi/Interfaces/TGIBlock.cs line 37); the size covers the count field too.
    /// </summary>
    /// <returns>The position after the list: <paramref name="tgiPos"/> when the size is 0.</returns>
    private int ParseTgiBlocks(ReadOnlySpan<byte> data, int tgiPos, uint tgiSize)
    {
        TgiBlocks.Clear();

        if (tgiSize == 0)
            return tgiPos;

        if (tgiPos < 0 || tgiPos > data.Length - 4)
            throw new InvalidDataException($"GEOM TGI list position 0x{tgiPos:X} outside the block ({data.Length} bytes)");

        int count = BinaryPrimitives.ReadInt32LittleEndian(data[tgiPos..]);
        tgiPos += 4;
        GeomReadGuard.CheckCount(count, data.Length - tgiPos, RcolTgiBlock.Size, "TGI");

        for (int i = 0; i < count; i++)
        {
            TgiBlocks.Add(RcolTgiBlock.ReadTgiOrder(data[tgiPos..]));
            tgiPos += RcolTgiBlock.Size;
        }

        // Source: DependentList.cs lines 690-698 - the stored size must match what was read
        if (tgiSize != 4 + (uint)count * RcolTgiBlock.Size)
            throw new InvalidDataException($"GEOM TGI list size 0x{tgiSize:X8} does not match {count} entries");
        return tgiPos;
    }

    /// <summary>
    /// Serializes the GEOM block back to bytes.
    /// Source: GEOM.cs UnParse method lines 179-236
    /// </summary>
    public override ReadOnlyMemory<byte> Serialize()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Write tag
        writer.Write((byte)'G');
        writer.Write((byte)'E');
        writer.Write((byte)'O');
        writer.Write((byte)'M');

        // Write version
        writer.Write(Version);

        // Reserve space for TGI offset and size
        long tgiOffsetPos = ms.Position;
        writer.Write(0u); // TGI offset placeholder
        writer.Write(0u); // TGI size placeholder

        // Write shader type and MTNF data
        // Source: GEOM.cs lines 191-198
        writer.Write(Shader);
        if (Shader != 0)
        {
            byte[] mtnfBytes = _mtnf is not null && _mtnfStructuredIsFaithful
                ? _mtnf.Serialize()
                : MtnfData ?? [];
            writer.Write(mtnfBytes.Length);
            writer.Write(mtnfBytes);
        }

        // Write merge group and sort order
        writer.Write(MergeGroup);
        writer.Write(SortOrder);

        // Write vertex count
        int vertexCount = Vertices?.Count ?? 0;
        writer.Write(vertexCount);

        // Write vertex formats
        // Source: GEOM.cs lines 205-206
        if (VertexFormats == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            VertexFormats.Write(writer);
        }

        // Write vertex data
        // Source: GEOM.cs lines 207-208
        Vertices?.Write(writer);

        // Write face point size validation values
        // Source: GEOM.cs lines 209-210
        writer.Write(1); // numFacePointSizes
        writer.Write((byte)2); // facePointSize

        // Write faces
        // Source: GEOM.cs lines 211-212
        if (Faces == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            Faces.Write(writer);
        }

        // Write version-specific data
        // Source: GEOM.cs lines 213-223
        if (Version == Version5)
        {
            writer.Write(SkinIndex);
        }
        else // Version12 and later
        {
            if (UnknownThings == null)
            {
                writer.Write(0); // count = 0
            }
            else
            {
                UnknownThings.Write(writer);
            }

            // 0x0D+: vertex stitch list (see the class remarks)
            if (Version >= Version13)
            {
                if (VertexStitches == null)
                    writer.Write(0); // count = 0
                else
                    VertexStitches.Write(writer);
            }

            if (UnknownThings2 == null)
            {
                writer.Write(0); // count = 0
            }
            else
            {
                UnknownThings2.Write(writer, Version);
            }
        }

        // Write bone hashes
        // Source: GEOM.cs lines 224-225
        if (BoneHashes == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            BoneHashes.Write(writer);
        }

        // 0x0F+: geometry state list (see the class remarks)
        if (Version >= Version15)
        {
            if (GeometryStates == null)
                writer.Write(0); // count = 0
            else
                GeometryStates.Write(writer);
        }

        // Record TGI position
        long tgiStartPos = ms.Position;

        // Write TGI blocks: count + entries in TGI order
        // Source: GEOM.cs line 233; DependentList.cs lines 710-723 (TGIBlockList.UnParse(s, ptgiO))
        // Version 0x0D+ chunks read without a TGI list are written without one while the list stays empty
        // (see _tgiListOmitted)
        if (!(_tgiListOmitted && TgiBlocks.Count == 0 && Version >= Version13))
        {
            writer.Write(TgiBlocks.Count);
            var tgiBuffer = new byte[RcolTgiBlock.Size];
            foreach (var tgi in TgiBlocks)
            {
                tgi.WriteTgiOrder(tgiBuffer);
                writer.Write(tgiBuffer);
            }
        }

        // Patch TGI offset and size
        // Offset is relative to position after reading the offset value; size includes the count
        uint tgiOffset = (uint)(tgiStartPos - (tgiOffsetPos + 4));
        uint tgiSize = (uint)(ms.Position - tgiStartPos);

        ms.Position = tgiOffsetPos;
        writer.Write(tgiOffset);
        writer.Write(tgiSize);

        return ms.ToArray();
    }
}
