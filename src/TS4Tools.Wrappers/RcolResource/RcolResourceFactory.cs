namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating RcolResource instances.
/// Registers for all standalone RCOL resource types (<see cref="RcolConstants.StandaloneTypes"/>).
/// Source: RCOLResources.txt from legacy s4pi (types marked with Y for standalone), plus game RCOL types with no
/// RCOLResources.txt row that were verified on the game install (see the comment above their claims).
/// GEOM (0x015A1849) is handled by <see cref="GeomResourceFactory"/>; the Jazz types are not standalone RCOLs.
/// </summary>
[ResourceHandler(RcolConstants.Modl)]        // 0x01661233 - MODL
[ResourceHandler(RcolConstants.Matd)]        // 0x01D0E75D - MATD
[ResourceHandler(RcolConstants.Mlod)]        // 0x01D10F34 - MLOD
[ResourceHandler(RcolConstants.Mtst)]        // 0x02019972 - MTST
[ResourceHandler(RcolConstants.Tree)]        // 0x021D7E8C - TREE
[ResourceHandler(RcolConstants.SlotAdjusts)] // 0x0355E0A6 - Slot Adjusts
[ResourceHandler(RcolConstants.Lite)]        // 0x03B4C61D - LITE
[ResourceHandler(RcolConstants.Anim)]        // 0x63A33EA7 - ANIM
[ResourceHandler(RcolConstants.Vpxy)]        // 0x736884F1 - VPXY
[ResourceHandler(RcolConstants.Rslt)]        // 0xD3044521 - RSLT
[ResourceHandler(RcolConstants.Ftpt)]        // 0xD382BF57 - FTPT
// Game types with no legacy RCOLResources.txt row. Legacy has no wrapper for these ids; tags come from
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt (0x9D1AB874 is not listed there either), and for
// 0x033B2B66 (legacy UNKN) and 0x9D1AB874 from the TS4Tools lists of TS4Tools.Core (KDTR and SCLP). They are
// claimed because every non-empty resource of each type in the game install (`ts4tools scan --roundtrip`) is a
// one-chunk GenericRCOL that re-serialises byte-identically. Resource counts: docs/unsupported-resources.md.
// FTPT chunks are parsed by FtptBlock (legacy s4piRCOLChunks/FTPT.cs); the other chunks stay raw (UnknownRcolBlock).
[ResourceHandler(RcolConstants.Ftpt4F726BBE)]     // 0x4F726BBE - FTPT
[ResourceHandler(RcolConstants.FtptB734E44F)]     // 0xB734E44F - FTPT
[ResourceHandler(RcolConstants.Wmap)]             // 0x1CC04273 - WMAP
[ResourceHandler(RcolConstants.Rndp)]             // 0x9917EACD - RNDP
[ResourceHandler(RcolConstants.Untagged033B2B66)] // 0x033B2B66 - untagged chunk, tag KDTR
[ResourceHandler(RcolConstants.Untagged9D1AB874)] // 0x9D1AB874 - untagged chunk, unknown to legacy, tag SCLP
public sealed class RcolResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new RcolResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new RcolResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
