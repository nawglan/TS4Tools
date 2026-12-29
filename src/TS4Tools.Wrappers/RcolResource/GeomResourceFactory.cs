// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GeomResource.cs lines 25-75
// (GeometryResource and GeometryResourceHandler, registered for 0x015A1849)
// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1078-1085 (the RCOL header of a new GEOM)

using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for standalone GEOM resources (0x015A1849).
/// </summary>
/// <remarks>
/// RCOLResources.txt marks GEOM "N" ("lies! but the stand alone is not a GenericRCOL"): a standalone GEOM
/// is an RCOL container holding exactly one chunk, which legacy <c>GeometryResource</c> re-parses as a
/// GEOM block (GeomResource.cs lines 28-63). This factory does the same on top of
/// <see cref="RcolResource"/>.
/// </remarks>
[ResourceHandler(RcolConstants.Geom)]
public sealed class GeomResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
            return CreateEmpty(key);

        var resource = new RcolResource(key, data);

        // Source: GeomResource.cs lines 33-34
        if (resource.ChunkCount != 1)
            throw new ResourceFormatException($"Expected one chunk, found {resource.ChunkCount}.");

        // Source: GeomResource.cs lines 36-45 - the chunk is always re-read as a GEOM
        var chunk = resource.Chunks[0];
        if (chunk.Block is not GeomBlock)
        {
            resource.SetChunkSilently(0, chunk.TgiBlock, ReadAsGeomBlock(chunk.Block));
            resource.RememberLoadedForm();
        }

        return resource;
    }

    // Source: GeomResource.cs lines 36-45. The block that the RCOL reader made for the chunk, read as a GeomBlock. The
    // writer of RcolResource uses the same step to refuse a GEOM that this reader does not open.
    internal static GeomBlock ReadAsGeomBlock(IRcolBlock block) =>
        block as GeomBlock ?? new GeomBlock(block.Serialize().Span);

    /// <inheritdoc/>
    /// <remarks>
    /// Source: GeomResource.cs lines 48-62 (s4pi: RCOL version 0, no public chunks, no external resources and a single
    /// empty GEOM chunk keyed 0x015A1849:0:0); legacy_references/TS4MorphMaker/src/GEOM.cs lines 1078-1085 (a new
    /// GEOM: RCOL version 3, no public chunks, unused 0, no external resources, one chunk keyed 0:0:0).
    /// Planned difference from legacy: the new resource follows TS4 MorphMaker and the game, not s4pi. All 192,006
    /// non-empty GEOM resources of the game data (December 2026) store RCOL version 3 and the chunk key 0:0:0, and so
    /// does TS4 MorphMaker for a GEOM that it makes. The chunk type is the GEOM type in memory and is written as 0, as
    /// for a loaded GEOM that stores 0 (see <see cref="RcolResource"/>), so the new resource reads back with the same
    /// values.
    /// </remarks>
    public IResource CreateEmpty(ResourceKey key)
    {
        var resource = new RcolResource(key, ReadOnlyMemory<byte>.Empty);
        resource.SetHeaderSilently(3, 0, 0);
        resource.AddChunkSilently(new RcolTgiBlock(0, RcolConstants.Geom, 0), new GeomBlock(), storedTypeWasZero: true);
        return resource;
    }
}
