# TS4Tools agent guide

How to read and edit Sims 4 `.package` (DBPF) files with the TS4Tools libraries. Written for AI coding agents and humans.
Every C# block marked "Sample N" is copied from `tests/TS4Tools.Core.Tests/DocSamplesTests.cs`, which compiles and runs
against in-memory packages, so these samples match the current API. If you change a sample here, change the test too.
Samples omit the `using` lines. Add the namespaces listed in "Namespaces" below. Samples 24 to 26 (the morph builders)
are the exception: they are whole scripts with their `using` lines, and their code is in
`tests/TS4Tools.Morphs.Tests/DocSamplesTests.cs`, where a test compares it with the text of this guide.

Legacy behavior is the default: the code under `legacy_references/Sims4Tools/` (s4pi/s4pe) is the starting point. The
current game decides what is correct, and the libraries differ from legacy where that is a material benefit to the
product (see "Development philosophy" in [AGENTS.md](../AGENTS.md)).

## 1. Project layout and what to reference

| Assembly | Contains | Reference it when |
|---|---|---|
| `TS4Tools.Interfaces` | `IPackage`, `IMutablePackage`, `IResource`, `IResourceIndexEntry`, `ResourceKey`, `IResourceFactory`, `[ResourceHandler]`, exceptions, `PackageLimits` | writing plugins; pulled in transitively by Core |
| `TS4Tools.Core` | `DbpfPackage`, `ResourceHandlerRegistry`, `TypedResource`, `ExtList`, `LibrarySettings`, compression, `FileTable/` | always (this is the package engine) |
| `TS4Tools.Wrappers` | typed wrappers: STBL, NameMap, Text, SimData, CASP, catalog (COBJ, ...), RCOL/GEOM, images (DDS/DST/RLE/LRLE), world data (`WorldResource/`), `Hashing/FNV*` | when you need parsed resources or hashes |
| `TS4Tools.Compatibility` | legacy s4pi API shim (`WrapperDealer`, `s4pi.*` namespaces) | only to run old plugins |
| `TS4Tools.Blender` | the exchange file, the Blender runner and the Python script of `ts4tools blender` | never from your own code: it serves the command (see "Animations in Blender") |
| `TS4Tools.Morphs` | OBJ and MS3D mesh files, export of a GEOM to them, import for the morph builders, the vertex-ID tool, the builders of the deformer map, the blend geometry and the bone delta, the rig lookup | you make CAS morphs (see "Mesh files (OBJ and MS3D)" and "Morph builders") |
| `TS4Tools.UI` | Avalonia app | never from library code |

Minimum for scripts and tools: reference `TS4Tools.Core` and `TS4Tools.Wrappers` (project references from a checkout; the release workflow also pushes NuGet packages of Interfaces, Core, Wrappers, Compatibility and Morphs to GitHub Packages on each `v*` tag, but nothing is published to nuget.org).
`TS4Tools.Core` cannot reference `TS4Tools.Wrappers`; the registry finds wrappers at run time (section 5).

### Namespaces

```csharp
using TS4Tools.Extensions;                    // ExtList
using TS4Tools.FileTable;                     // GameFileTable, GameFolders, RK, SpecificResource
using TS4Tools.Package;                       // DbpfPackage
using TS4Tools.Resources;                     // ResourceHandlerRegistry, TypedResource, DefaultResource
using TS4Tools.Wrappers;                      // StblResource, NameMapResource, TextResource, SimDataResource, ImageResource, DdsImage, RcolResource, UnsupportedResourceVersionException,
                                              // PythonPickleResource, TrayItemResource, HouseholdBinaryResource, ProtobufWireReader, BlueprintResource, BlueprintImageResource, CombinedTuningResource
                                              // MtxCatalogResource, AgeGenderMapResource, AgeGenderMapSet
                                              // LotDescriptionResource, WorldDescriptionResource, RegionDescriptionResource, HouseholdDescriptionResource,
                                              // PeltBrushResource, CasColorPaletteResource, SyncPointSchemaResource,
                                              // PeltLayerResource, PeltPresetResource, SimPresetResource, TimelineEventsResource,
                                              // PathResource, ColorTimelineDataResource, AudioConfigurationResource,
                                              // SoundHeaderResource, SoundStreamResource, TexturePreviewTableResource,
                                              // ThumbnailIndexResource, MagalogResource,
                                              // EffectsResource, EffectsLibraryResource, EffectsIndexResource
using TS4Tools.Wrappers.CasPartResource;      // CasPartResource and friends (namespace has the same name as the class),
                                              // CasPresetResource, SimHotspotControlResource, SculptResource
using TS4Tools.Wrappers.CatalogResource;      // CobjResource, CatalogTagRegistry, ...
using TS4Tools.Wrappers.Hashing;              // FnvHash, FNV32, FNV64, FNV24, FNV64CLIP
using TS4Tools.Wrappers.MediaResource;        // FontResource, CursorResource, VideoResource, ScaleformResource
using TS4Tools.Morphs.Meshes;                 // ObjReader, ObjWriter, Ms3dReader, Ms3dWriter, MorphMeshImporter, GeomMeshExporter, GeomVertexIds
using TS4Tools.Morphs.Deformers;              // DeformerMapBuilder, DeformerMapBuildOptions, DeformerMapBuildResult, DeformerMapSize
using TS4Tools.Morphs.BlendGeometry;          // BlendGeometryBuilder, BlendGeometryBuildOptions
using TS4Tools.Morphs.BoneDeltas;             // BoneDeltaBuilder, BoneEdit, BoneAngleUnit, BoneSpace
using TS4Tools.Morphs.Building;               // MorphBuildProgress, MorphBuildStage, MorphBuildException
using TS4Tools.Morphs.Rigs;                   // MorphRigs
// TS4Tools (root namespace, no using needed inside it): ResourceKey, IPackage, IResource, exceptions
```

Repo rule: do not add `using System.*` to `.cs` files. Add a `<Using Include="System.Text" />` item to the `.csproj` instead.
(The samples use `System.Text.Encoding` fully qualified in a test project that does not have that global using.)

## 2. Opening packages

`DbpfPackage` is the only `IMutablePackage` implementation. Always dispose it (`await using`). It owns the backing stream unless `leaveOpen: true`.

**Sample 1: open from a stream, header, find, read raw bytes**

```csharp
// Sample 1: open (stream), header, find, read raw bytes
await using var package = await DbpfPackage.OpenAsync(stream, leaveOpen: true);
Console.WriteLine($"v{package.MajorVersion}.{package.MinorVersion} resources={package.ResourceCount}");

var key = new ResourceKey(StblType, 0, 0x1);
IResourceIndexEntry? entry = package.Find(key);                 // by key
entry = package.Find(StblType, 0, 0x1);                          // by t/g/i
var allStbl = package.FindAll(e => e.Key.ResourceType == StblType).ToList();
ReadOnlyMemory<byte> bytes = await package.GetResourceDataAsync(entry!); // decompressed
```

**Sample 2: open from disk, read-only vs read-write**

```csharp
// Sample 2: open from disk
await using (var ro = await DbpfPackage.OpenAsync(path))                 // read-only (default)
{
    // ro.AddResource(...) would throw InvalidOperationException
    ro.IsReadOnly.Should().BeTrue();
}
await using (var rw = await DbpfPackage.OpenAsync(path, readWrite: true))
{
    rw.IsReadOnly.Should().BeFalse();
}
```

- `OpenAsync(path)` opens read-only; mutating calls throw `InvalidOperationException("Package is read-only.")`. Use `readWrite: true` to edit or save in place. Files are opened with `FileShare.ReadWrite`, like legacy.
- `OpenAsync(Stream, leaveOpen)` is read-only only when `stream.CanWrite` is false.
- `DbpfPackage.CreateNew()` makes an empty package (major version 2, the only supported major). It has no `FilePath`, so use `SaveAsAsync` or `SaveToStreamAsync`.
- Header properties (all read-only): `MajorVersion`, `MinorVersion`, `UserVersionMajor/Minor`, `CreationTime`, `UpdatedTime`, `Unused1..Unused5`, `HeaderIndexCount/Size/Position`, `IndexType`, `ResourceCount`, `FilePath`, `IsDirty`, `IsReadOnly`.
- `package.Resources` is the index (`IReadOnlyList<IResourceIndexEntry>`) in file order. It includes entries marked deleted, and `ResourceCount` counts them too; all `Find`/`FindAll` overloads skip deleted entries.
- A bad file throws `PackageFormatException` (bad magic, version, counts or offsets). Counts and sizes are bounded by `PackageLimits` (500,000 resources, 100 MB per resource).

## 3. Finding resources

- `package.Find(ResourceKey)` and `package.Find(type, group, instance)`: first non-deleted exact match, or `null`.
- `package.Find(Func<IResourceIndexEntry,bool>)`: first non-deleted entry matching a predicate. `FindAll(predicate)` returns all of them (lazily).
- To see deleted entries, iterate `package.Resources` instead.
- `ResourceKey` is `readonly record struct (uint ResourceType, uint ResourceGroup, ulong Instance)`: value equality, `IComparable`, `with` expressions work.
- Group and instance are NOT interchangeable with game ids: `RK.AreEquivalent` (in `TS4Tools.FileTable`) ignores the high 5 group bits and applies the 0x736884F1 instance mask the way legacy FileTable does. Plain `==` is exact.

**Sample 3: ResourceKey formats**

```csharp
// Sample 3: ResourceKey formatting and parsing
var key = new ResourceKey(0x220557DA, 0x00000000, 0x00000000DEADBEEF);
string modern = key.ToString();                // "T:0x220557DA G:0x00000000 I:0x00000000DEADBEEF"
ResourceKey a = ResourceKey.Parse(modern);
ResourceKey b = ResourceKey.Parse("0x220557DA-0x00000000-0x00000000DEADBEEF");  // legacy s4pe form
ResourceKey c = ResourceKey.Parse("220557DA:00000000:DEADBEEF");                // legacy, no 0x
ResourceKey d = ResourceKey.Parse("key:220557DA:00000000:DEADBEEF");
bool ok = ResourceKey.TryParse("garbage", out _);                               // false, never throws
```

`ResourceKey.ToString()` gives `T:0x........ G:0x........ I:0x................`. `Parse`/`TryParse` accept that form plus the legacy forms `0xT-0xG-0xI`, `T:G:I` and `key:T:G:I` (hex, case-insensitive). `RK.Format(key)` produces the `0xT-0xG-0xI` form that s4pe shows.

## 4. Reading raw data

`GetResourceDataAsync(entry)` returns the decompressed bytes (verified against the index size when `LibrarySettings.Checking` is true). Some mods store a zlib stream that is exactly as long as its data, so the index shows equal sizes with label `0x5A42`. The reader inflates such an entry when its bytes are one complete zlib stream of exactly `MemorySize` bytes. Legacy s4pi returns the raw bytes there; the game reads the inflated data (issue 149). `IsCompressed` still compares only the sizes, so it is false for these entries. A compressed entry is always returned as `MemorySize` bytes. If its zlib stream ends with fewer bytes, the rest are zeros, as in legacy s4pi. A wrong Adler-32 checksum at the end of the stream is ignored, because the game reads such resources (issue 149). The data from such a stream looks like clean data. To learn that the reader repaired it, call `GetResourceDataWithRepairAsync(entry)`: it is also on `IPackage`, and it returns the same `Data` and a `Repair` value (`Kinds`, a `ResourceRepairKinds` flags value; `ChecksumIgnored`, `PaddedBytes`, `IsRepaired`, `Describe()`). `ChecksumIgnored` means that the checksum could not be confirmed: it was wrong, missing or cut short. `ts4tools scan` reports these reads as `repaired-read`, `unpack` and `extract` print a warning (`unpack` names at most 20 resources and lists all of them in `<outdir>/repaired-reads.txt`, which `pack` does not read), `compare` prints a `note:` line for each package that holds the damaged stream, and the app shows a line in the resource info pane. The legacy compatibility layer (`s4pi.Package`) has no place for this value and returns the repaired data without a notice. Deflate data that cannot be decoded, or that stops before its last block, still throws `PackageFormatException`. Resources you replaced or added return the in-memory bytes. Clean data is read from the stream on demand and not cached, so call it once and keep the result. Entries must come from the same package (anything else throws `ArgumentException`).

## 5. Typed wrappers

`GetResourceAsync(entry)` runs the bytes through the registry (`package.ResourceHandlers`, default `ResourceHandlerRegistry.Shared`) and returns the registered wrapper, or a `DefaultResource` (raw bytes) for unknown types.

- `ResourceHandlerRegistry.Shared` is created lazily by `CreateDefault()`: it loads `TS4Tools.Wrappers` by name (it must be deployed next to your app and referenced) and scans loaded assemblies. If your tool never touches a Wrappers type before the first `GetResourceAsync`, the assembly may not be loaded; the by-name load handles that, but a trimmed or single-file publish may not.
- To be explicit, build a registry yourself: `new ResourceHandlerRegistry()` then `DiscoverHandlers(typeof(StblResourceFactory).Assembly)`. Assign it to `package.ResourceHandlers` (per package) or `ResourceHandlerRegistry.Shared` (process-wide).
- `GetResourceAsync(entry, alwaysDefault: true)` skips wrappers and returns the raw `DefaultResource`.
- `registry.CreateResource(key, data, alwaysDefault)`, `CreateNewResource(key)` (empty resource of that type), `GetWrapperType(type)`, `GetFactory(type)`, `RegisteredTypes`, `TypeMap`.
- Precedence when several factories claim a type: explicit `Register` calls, then higher `ResourceHandlerAttribute.Priority`, then attribute over type-list claims, then type name. `DisableWrapper`/`SetDisabledWrappers` turn off a wrapper and fall back to the next claim, then the default.
- Plugins: `registry.LoadWrappersFromFolder(folder)` returns a list of `WrapperLoadError`; factories are classes implementing `IResourceFactory` and tagged `[ResourceHandler(0xTYPE)]`.
- The name that a resource holds in its own data, with no wrapper: `ResourceNameReader.ReadName(type, data)` gives the `n` attribute of the root of a tuning file, the clip name of a clip or a clip header, or the `name` of the `ASM` root of a state machine (XML or binary), else null. It never throws for damaged data. `ResourceNameReader.SourceOf(type)` tells which kind of name a type holds (`ResourceNameSource.None` for the others). The application shows these names in its Name column when the name map has none.

**Sample 4: typed read and edit of a STBL**

```csharp
// Sample 4: typed access with an explicit registry, edit STBL, write back
package.ResourceHandlers = WrapperRegistry();   // or leave unset to use ResourceHandlerRegistry.Shared
var entry = package.Find(new ResourceKey(StblType, 0, 0x1))!;

var stbl = (StblResource)await package.GetResourceAsync(entry);
stbl[FnvHash.Fnv32("Hello")] = "Hello, edited";             // modify (indexer adds when missing)
stbl.Add(FnvHash.Fnv32("Goodbye"), "Goodbye");              // add (does NOT check duplicates)
stbl.Remove(FnvHash.Fnv32("Nope"));                         // false when absent
package.ReplaceResource(entry, stbl);                       // marks the package dirty
```

**Sample 5: bypass wrappers, ask the registry**

```csharp
// Sample 5: bypass wrappers
IResource raw = await package.GetResourceAsync(entry, alwaysDefault: true);   // DefaultResource, bytes only
var registry = ResourceHandlerRegistry.CreateDefault();                         // Wrappers found automatically
Type wrapper = registry.GetWrapperType(StblType);                               // StblResourceFactory
IResource fresh = registry.CreateNewResource(new ResourceKey(StblType, 0, 0x42)); // empty STBL
```

### Editing rules for typed resources

1. A wrapper is a snapshot. Mutating it does nothing to the package until you call `package.ReplaceResource(entry, resource)` (or `AddResource(key, resource)` for a new entry). Both copy `resource.Data` at that moment.
2. `resource.Data` re-serializes. Wrappers keep unknown bytes where they can, but a wrapper that does not round-trip a file byte-for-byte will rewrite it. Use `scan --roundtrip` (section 14) to find such types. Some wrappers return the bytes that they kept from the load until an edit (`TextResource`, and `RcolResource` for a resource with no chunk). `scan --roundtrip` also runs the writer of such a wrapper with no edit, and compares that result with the file.
3. Dirty tracking: `package.IsDirty` becomes true on any add, replace, delete, re-key or `SetCompression`.

Resource-specific notes:

- **STBL** (`0x220557DA`, `StblResource`): `Entries`, `Count`, indexer `stbl[hash]` (get throws `KeyNotFoundException`; set replaces the value or adds), `TryGetValue`, `ContainsKey`, `Remove`, `Clear`, `Add(hash, value, flags)`. `Add` does not check for duplicate hashes. Key hash is `FnvHash.Fnv32(keyString)`. Only STBL version 5 parses. Anything else throws `ResourceFormatException`.
- **NameMap** (`0x0166038C`, `NameMapResource`): an `IDictionary<ulong,string>` (instance hash to name). `nmap.Add(FnvHash.Fnv64(name), name)`. The reader refuses bytes after the last entry (`ResourceFormatException`). It reads any version with the layout of version 1 and keeps it in `Version`, as TS4 MorphMaker does (all game and sample mod name maps are version 1). A hash that the data holds more than once is kept, as MorphMaker keeps it: `Entries` lists every entry in file order, and the writer writes them all, so the map saves with the same bytes. The dictionary view (`Count`, `Keys`, `Values`, the indexer, `TryGetValue`, the enumerator) shows the first entry of each hash. A set through the indexer changes that first entry, `Add` of a hash that the map holds throws `ArgumentException`, and `Remove` removes every entry with the hash. The writer refuses (`InvalidOperationException`) a null name and a name that holds half of a surrogate pair, because UTF-8 cannot store that char. The message names the hash.
- **Text** (`TextResource`, many types including tuning XML `0x03B33DDF`, `.xml`/`.txt`-like types listed in `TextResources.txt`, and the game tuning types that list lacks, in `TS4ToolsTextResources.txt`): `Text` (string), `HasBom`, `IsXml`, `LineCount`, `CanSetText`. Original bytes are kept verbatim until you assign `Text`, so untouched binary-ish text types are safe. `CanSetText` is false when the stored bytes are not text: they hold a sequence that is not valid in their encoding (UTF-8, or UTF-16 or UTF-32 when the data starts with that byte-order mark). `Text` then shows a replacement character for each such sequence, and the setters of `Text` and `HasBom` throw `InvalidOperationException` for a new value, because a write of that text damages the resource. A state machine (`0x02D5DF13`) in the binary form is of this kind (section "asm"): the delta builds and the later packs of the game hold that form. To give such a resource new content, replace it: `package.ReplaceResource(entry, new TextResource(entry.Key, bytes))`. An assigned text is written as UTF-8, also when the file was UTF-16.
- **SimData** (`SimDataResource`): parsed `Schemas` and `Tables`; read and write fields through `SimDataTable.GetUInt32/GetFloat/...` and `SetUInt32/SetFloat/...` with a `SimDataField` from `table.Schema.Fields`. `SimDataField.Type` is the type of the game (`SimDataFieldType`: `Boolean` 1 byte, `Int32`, `Single`, `Float3` 12 bytes, `ResourceKey` 16 bytes, ...), and `DataSize` is its size. A typed getter or setter reads or writes the whole cell, or throws: `GetBoolean`/`SetBoolean` need a column of 1 byte, `GetInt16`/`SetInt16` 2, `GetUInt32`/`SetUInt32` and `GetFloat`/`SetFloat` 4, `GetUInt64`/`SetUInt64` 8. For any type, `GetFieldBytes` gives the `DataSize` bytes of a cell (no bytes when there is no such cell), and `SetFieldBytes` takes exactly `DataSize` bytes. A column of the type `String`, `HashedString`, `Object`, `Vector` or `Variant` holds an offset into the data: do not edit it. The model is the bytes of the file: a setter writes the cell in place, so `Data` is the loaded bytes with the cells that you set, and no other byte changes. `Data` is a copy. `SimDataResource.RawData` and `SimDataTable.RawData` are not copies, so they can show a later cell edit: use `Data` or `ToArray()` for bytes that must not change. The structures, the tables and the names cannot change. A resource made with no data writes a header with no table.
- **CASP** (`CasPartResource`, `0x034AEECB`): plain properties (`Name`, `BodyType`, `AgeGender`, `SwatchColors`, `LodBlocks`, ...). Other CAS types (`SkinToneResource`, `SimOutfitResource`, `StyleLookResource`, `GeomListResource`, ...) live in the same namespace.
- **Catalog** (`CobjResource` and ~20 siblings, all deriving `AbstractCatalogResource`): `CommonBlock` has `Price`, `NameHash`, `DescriptionHash`, `Tags`, `PackId`, ... `CatalogTagRegistry.FetchTag(id)`/`GetTagName(id)`/`AllTags()` map tag ids to names. On COBJ and CCOL, `Placement` (enum `PlacementFlags`) and `BuyCategory` (enum `BuyCategory`) read and write the bits of `PlacementFlagsLow` and `Unused1` with the game's names.
- **Catalog tag names** (`CatalogTagRegistry`): the table `src/TS4Tools.Wrappers/CatalogResource/Common/CatalogTagData.cs` maps each tag value and each category value to its name. `scripts/catalog_tag_table.py` makes it from the game: the SimData `545AC67A:006CA304:D89CB9186B79ACB7` in `Data/Simulation/SimulationPreload.package` holds the enums `Tag` and `TagCategory` of the game. The name of the game always wins. The script keeps the entries that the game no longer lists (their lines end with `// legacy only`), because older CAS presets and catalog resources still hold those values, for example `0x301F` `Occult_Alien`. After a game patch, do these steps: build the tool with `dotnet build src/TS4Tools.Cli -c Release`, run `python3 scripts/catalog_tag_table.py --game-dir "<game folder>"`, run `TS4TOOLS_GAME_DIR="<game folder>" dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~CatalogTag"`, and commit the file. The test `CatalogTagRealDataTests` fails when the table lacks a tag of the game or has another name for a value. It finds the game through `TS4TOOLS_GAME_DIR` and is skipped when it does not find the game, so a skipped test means that the table was not checked. The script runs the newest build of the checkout before a `ts4tools` on `PATH`, and it writes the path of the tool that it runs. It stops when the table that it replaces does not exist (it keeps the legacy-only entries of that table, see `--existing`) and when it has no game version for the header (`--game-version`). `--help` of the script gives every option.
- **RCOL / GEOM / model chunks** (`RcolResource`): chunk list with `IRcolBlock`s; unknown block types are kept as `UnknownRcolBlock` bytes. The sculpt type `0x9D1AB874` is not an `RcolResource`: `SculptResource` reads it (see below). A BOND resource (`0x0355E0A6`, bone delta) is an `RcolResource` with one `BondBlock`. Its header is read in the ContexData layout of TS4 MorphMaker first, and in the RCOL layout of s4pi only when the first does not read the data to the end. `HeaderLayout` (`RcolHeaderLayout.ContextData` or `Rcol`) keeps the layout that was read. In the ContexData layout `Unused` is the number of external keys at the start of `ExternalResources`, and the keys after them are the delay-load keys. `InsertExternalResource` and `RemoveExternalResourceAt` keep `Unused` right: a key inserted before the last external key is an external key, and a key inserted at or after index `Unused` (also with `AddExternalResource`) is a delay-load key. For an external key after the last one, insert it at index `Unused` and then add one to `Unused`. Every BOND of the game has that layout, with one public key (its own key) and no other key. A new BOND has that layout, its own key and a `BondBlock` of version 1 with no adjustment, and a new `SlotAdjustment` has every value 0, as in MorphMaker. The writer refuses a state that would read back with other values: the class remarks of `HeaderLayout` list each case. It also refuses, when `Data` is read, three forms that the BOND was not loaded with: the `Rcol` layout, an RCOL `Version` other than 3 and a `BondBlock.Version` other than 1 that no chunk of the BOND had at load (`BondBlock.Serialize` alone writes any version). For a GEOM it refuses an RCOL `Version` other than 3 and a `GeomBlock.FaceIndexSize` of 1 or 4 that the GEOM was not loaded with, another number of chunks than one, a chunk that is not a `GeomBlock` unless the GEOM was loaded with such a chunk, and a chunk key of the type of another registered block when the reader does not open the chunk under that type (the reader of a GEOM reads its chunk by the type of the key and then as a `GeomBlock`). The mark "loaded with" belongs to the resource: a block that `ReplaceChunk`, `AddChunk` or `InsertChunk` moves from another resource does not carry it. See "Forms that neither the game nor TS4 MorphMaker makes" below.
- **Images**: `ImageResource` covers DDS, DST (shuffled DDS, type `0x00B2D882`) and PNG; `ToDds()` gives a standard DDS, `ImportToDst(dds)` converts a DDS in, `GetDecodedPixels()` returns RGBA32. `DdsImage` (`Load`, `CreateSolid`, `FromRgba32`, `ToRgba32`, `SaveToDds`, `Resize`) edits pixels. `RleResource` (`0x3453CF95`, `0xBA856C78`): `ToDds()`, `ImportToRle(dds)`. There is no PNG encoder in the libraries; hand `ToRgba32()` to one of your own. `LrleResource` (`0x2BC04EDF`, tag `LRLE`) round-trips its compressed mips (`Mips`, `Palette`, `Version`; change `Version` only while `Mips` is empty). `DecodeMipRgba(level)` returns `MipWidth(level) * MipHeight(level) * 4` bytes of straight R,G,B,A in raster order, like `ToRgba32()`; the layout (4x4 blocks, stored B,G,R,A) is confirmed against Sims4Studio PNG exports (Sample 21). A mip whose data ends exactly one pixel short (some mods) decodes with that last pixel 0,0,0,0; anything shorter, and an empty mip, throws `ResourceFormatException`. A mip with a side that is not a multiple of 4 (including a stored width or height of 0) throws `NotSupportedException`: no game or mod resource has one, so the block layout there is not confirmed; such a resource still parses and round-trips. `Palette` entries are stored B,G,R,A (read as a uint32: `0xAARRGGBB`). `ImportRgba(rgba, width, height)` encodes straight RGBA (raster order, as `DecodeMipRgba(0)` returns) and replaces `Width`, `Height`, `Palette` and `Mips`. It stores a pixel with alpha 0 as 00 00 00 00, whatever its color was, in mip 0 and in each lower mip (a lower-mip pixel whose filtered alpha is 0 too). It always writes version V002 with a full mip chain, and raises `Changed` once. Every mip side must be a multiple of 4, or it throws `ArgumentException` and changes nothing (Sample 22). The lower mips come from an alpha-weighted 2x2 box filter, so they are not identical to the game's own mips. The factory for `0x2BC04EDF` returns an `RleResource` instead when the data starts with `DXT5` (mods store RLE2 textures under that type).
- **Media** (namespace `TS4Tools.Wrappers.MediaResource`): read-only inspection of whole-file media containers; the original bytes are kept and written back unchanged, and a zero-length resource stays empty (`IsEmpty`). `FontResource` (`0x276CA4B9` _TTF, `0x25796DCA` _OTF): sfnt table directory (`SfntVersion`, `IsCff`, `Tables`, `FindTable(tag)`); also accepts Apple `true` and `ttcf` collections (`IsCollection`, `FontOffsets`, `Tables` empty), from the specification only, no game sample has them. `CursorResource` (`0x26978421` _CUR): `Format`, `Images`, `RiffChunks`. `VideoResource` (`0x376840D7` _AVI, EA video): `Blocks`, `Codec`, `Width`, `Height`, `FrameCount`, frame rate. `ScaleformResource` (`0x62ECC59A` _GFX): `Version`, `FileLength`, frame rectangle, `FrameRate`, `FrameCount`; a `CFX` (zlib-compressed, specification only) sets `IsCompressed`, keeps `FileLength` as the uncompressed length and leaves the frame properties 0. Nothing is decompressed or decoded.
- **Pickle container** (namespace `TS4Tools.Wrappers`): `PythonPickleResource` covers the types `0x1C99B344`, `0xE2249422` and `0x346CB93E`. It is read-only and keeps the original bytes. It exposes `FormatVersion`, `PickleProtocol`, `PayloadLength`, `OpcodeCount`, `GlobalNames` and `IsEmpty`. The wrapper walks the opcodes and never builds an object, so it cannot run code. It refuses a bad `version#NNNN` header, an unknown opcode, an argument past the data, and a stream that does not start with PROTO and end with STOP. A zero-length resource stays empty.
- **TRAY and HHBN** (namespace `TS4Tools.Wrappers`): `TrayItemResource` (`0x2A8A5E22`) and `HouseholdBinaryResource` (`0xB3C438F0`) are read-only and keep the original bytes. Both expose `Message` (the protobuf bytes), `MessageLength` and `Fields`. The message schemas are the game's own: `TrayMetadata` in `Exchange.proto` and `FamilyData` with `AccountFamilyData` in `Sims.proto` (the game's `protocolbuffers` modules). `TrayItemResource` also has `U1`, `Id`, `Type` (`ExchangeItemType`: `Household`, `Blueprint`, `Room`, `Part`, ...), `Name`, `Description`, `CreatorId`, `CreatorName`, `Favorites`, `Downloads`, `ItemTimestamp`, `ModifierId`, `ModifierName`, `VerifyCode`, `CustomImageCount` and `MannequinCount`. `HouseholdBinaryResource` also has `Version`, `AccountId`, `FamilyId`, `FamilyName`, `Money`, `Dirty`, `ResponseCode`, `FamilyZoneId`, `LastPlayedIdx`, `LastPlayedSimId`, `LastPlayedSimTime` and `HomeZoneId`. Nested messages (the tray item's `SpecificData`, the household's sims) are reachable only through `Fields`. Each wrapper refuses a header that does not fit the data and a message that is not well-formed protobuf. A zero-length resource stays empty. `ProtobufWireReader.ReadFields(message)` lists the top-level fields of any message as `ProtobufField` values (`Number`, `WireType`, `Value`, `Offset`, `Length`). `Offset` is relative to the span you pass in. `field.Slice(message)` returns the value bytes. To read an embedded message, pass the slice of a length-delimited field to `ReadFields` again. The reader throws `ResourceFormatException` for a bad field number, a group or reserved wire type, a bad varint, or a value that runs past the message.
- **MTX catalog** (namespace `TS4Tools.Wrappers`): `MtxCatalogResource` (`0x6DFF1A66`, `MTXC` `.bnry`, not XML, although legacy names it `UNKN` `.xml`; Sims4Studio `MTXCatalogResource`) is read-only and keeps the original bytes. `Layout` is `Empty`, `Catalog` (a protobuf store catalog: `Timestamp` and `Products`, each an `MtxCatalogProduct` with `Id`, `OfferId` such as `SIMS4.OFF.SOLP.0x...7BB6`, `Instances` (`Type`, `Group`, `Instance`), `Name`, `Countries` (`CountryCode`, `Prices` with `Price`, `Currency`, `CurrencyType`, `PriceType`, `StartDate`, `EndDate`), `IsBundle`, `ContainmentType` (`Loose`/`Tight`), `Children`, `ChildProductIds`, `BundlePriority` (an int32), `KeyNameHash`, `KeyDescriptionHash`, `KeyUpsellDescriptionHash`, `ThumbnailResourceInstanceIdHash`, `HiddenInCatalog`, `IsPurchasable`, `CelebrationPriority`, `LocalizedImages`, `ShowVariants`, `KeyImage`, `ProductType` (`Cas` 0, `Bb` 1, `Gameplay` 2, `GenericMtx` 3, `InvalidMtx` 4; null when the field is absent, as in the whole Data/Client catalog), `ProductInfoUrl`, `IsAvailable`, `ShowInPackDetail`, `PackId` and the raw `Fields`) or `Opaque` (byte `0x01` and a `Payload` of whole 256-byte blocks that is not decoded; the blocks behave like 2048-bit RSA blocks, because the first byte of a block is never above `0x9E`). The names and field numbers are those of the game's `MTXCatalog.proto` (`Catalog`, `Product`, `Country`, `Price`); two Sims4Studio exports agree with every value. A field the bytes do not hold is null (an empty list for a list), never the proto default; the property docs give each default (for example `IsAvailable` true and `PackId` -1). It refuses an opaque payload that is not a nonzero multiple of 256 bytes, malformed protobuf, known fields with the wrong wire type and more than 1,048,576 `Children` or `ChildProductIds` (packed and unpacked entries are both read). `ContainmentType`, `ProductType`, `BundlePriority` and `PackId` are int32, and the other 32-bit fields are uint32. Their varint is truncated to the low 32 bits, as the protobuf specification says. A zero-length resource stays empty.
- **Blueprint** (namespace `TS4Tools.Wrappers`): `BlueprintResource` (`0x3924DE26`) is read-only and keeps the original bytes. It decompresses the Snappy body into `DecompressedData`. It exposes `LotId` (a `uint32`, null when the message has no lot id), `ObjectsFields`, `ObjectFallbacks` (`ObjectFallback`: `Guid`, `FallbackGuid`), the embedded architecture bundle (`ArchitectureOffset`, `ArchitectureVersion`, `ArchitectureU1`, `ArchitectureU2`), `Records` and the header values. The objects message is the game's `LotTemplate.proto` `LotObjectList`, the architecture bundle its `LotTemplate.architecture`, and a fallback pair its `FileSerialization.proto` `ObjectFallbackData` (`guid`, `fallback_guid`). The offsets in `ObjectsFields` are relative to the start of the objects message, which is at `ObjectsOffset`. `Records` lists the embedded resource keys with their offset and length in `DecompressedData`. The wrapper does not decode the records or the lot objects. It refuses a bad layout, a bad Snappy stream, or data left over at the end, with `ResourceFormatException`. A zero-length resource stays empty.
- **Blueprint image** (namespace `TS4Tools.Wrappers`): `BlueprintImageResource` (`0xD33C281E`, _BPI) is read-only and keeps the original bytes. It is the picture of a library lot or room. `Picture` is the decoded JFIF JPEG (with `HasEmbeddedAlpha` and `AlphaPngData` for its ALFA PNG), `Trailer` the 0 or 8 unknown bytes after it, and `PayloadLength` and `Unknown1` to `Unknown4` the header values. `TransformPayload` applies the XOR obfuscation (it decodes and encodes). It refuses a bad length or a payload that is not a JPEG with `ResourceFormatException`. A zero-length resource stays empty.
- **Combined tuning** (namespace `TS4Tools.Wrappers`): `CombinedTuningResource` (`0x62E94D38`) is read-only and keeps the original bytes. The game stores this type in two forms: `<combined>` XML text, and a `DATA` container that packs the same XML tree. `IsXml` says which form the resource has. `ToXml()` returns the XML text for both forms, and `WriteXml(writer)` streams it, which is better for the large resources (over 40 MB of text). `Text` is set only for the text form. For the `DATA` form the wrapper exposes `Version`, `TableCount`, `SchemaCount`, `ElementCount` and `StringCount`. It refuses a `DATA` container that is not version `0x101` or does not hold the three `PackedXml` schemas, and text whose root element is not `<combined>` (a BOM, white space and an XML declaration can come before it). The wrapper checks only the container when it reads a `DATA` resource. `ToXml()` and `WriteXml()` check the packed tree while they walk it, so they can throw `ResourceFormatException` for a resource that `scan` reports as ok: for a malformed tree, a tree deeper than `MaxDepth` (512), or XML longer than `MaxXmlChars` (128 million characters; each empty text node also counts as 32 characters, so a tree that repeats them can reach the limit with less text). When `WriteXml` throws, the text written before the exception stays in the writer. The decoded XML is byte-identical to the Sims4Studio export of the same resource (checked on `62E94D38:00000000:F1352E740C4710BA`).
- **Lot, world, region and household descriptions** (namespace `TS4Tools.Wrappers`): seven read-only wrappers that keep the original bytes: `LotDescriptionResource` (`0x01942E2C`), `WorldDescriptionResource` (`0xA680EA4B`), `RegionDescriptionResource` (`0xD65DAFF9`), `HouseholdDescriptionResource` (`0x729F6C4F`), `PeltBrushResource` (`0x9D7E7558`), `CasColorPaletteResource` (`0xA7815676`) and `SyncPointSchemaResource` (`0x2D277213`). Each wrapper exposes its fields as read-only properties with the names that Sims4Studio shows. A field that Sims4Studio labels only `U1`, `B1`, `F1` or `L1` is `UnknownN` or `UnknownList`. All but the sync point schema have a `Version`. When the version of a resource does not have a field, the property is `null` (an empty list for a list). The ids link the resources: a household description names its lot (`LotDescription`), a lot names its world (`WorldDescriptionInstanceId`), a world names its region (`RegionDescriptionInstanceId`), and a region lists its household descriptions (`HouseholdDescriptions`). The name and description keys are string table keys. The texts are in the STBL resources, not in these resources. `HouseholdDescriptionResource` reads `RentalLeaseLength`, `RentalUnitNumber`, `RentalActivePlex` and `RentalUnitSize` from the last 19 bytes of version 18, and `RentalData` gives those bytes. Nine of the bytes are 0 in all game data and their layout is not known. When a resource has other values there, `RentalLeaseLength` and `RentalUnitNumber` are `null` and `RentalData` still gives the bytes. `Reserved` gives the 32 bytes after the two lot hashes, which are also 0 in all game data. `CasColorPaletteResource.Colors` holds pairs of colors as `0xAARRGGBB`, and `Tags` holds `CaspFlag` values (`Category` and `Value`; namespace `TS4Tools.Wrappers.CasPartResource`). `SyncPointSchemaResource.Points` holds `Target`, `Value` and `Timecode`. The wrappers that read more than one version have a `SupportedVersions` list and a `MaxSupportedVersion`. A version below the maximum that is not in the list has no verified layout. Each wrapper refuses a version that is not in game data with `UnsupportedResourceVersionException`. It refuses truncated data, a count that does not fit the data, and data left over at the end with `ResourceFormatException`. A zero-length resource stays empty.
- **Fields that only some versions hold** (`CasPresetResource`, `SimHotspotControlResource`, `SimPresetResource`, `SculptResource`, and `SubRegion` of `SimModifierResource`): these wrappers follow one set of rules, so that an edit never loses a value without notice and the data that they write always reads again.
  1. `Version` refuses (`ArgumentOutOfRangeException`) a version that the wrapper has no layout for. It also refuses a kept-only version for a resource that was not loaded with it: `CasPresetResource` takes 8 to 11, and `SimModifierResource` takes a version other than 112 and 144, only then (see "Forms that neither the game nor TS4 MorphMaker makes"). The reader of `SimModifierResource` takes any version.
  2. A higher version gives each field that it adds a default (each entry below names it). A lower version refuses (`InvalidOperationException`) while a field that it does not hold is not at that default, or while a list holds items that it cannot hold. The message names the field and its value, or the list. Set the field to its default, or remove the items, and set `Version` again. A lower version and then the old version again give back the same bytes.
  3. A setter or a list method refuses at once (`InvalidOperationException`) a value that the current version cannot hold. The message names the step that works: the `Version` to set first, and for a tag value or a region of a CAS preset entry also the value that the current version holds. Only a value that is wrong for another reason gives an argument exception: an index outside the list (`ArgumentOutOfRangeException`), or null for a field that the version holds (`ArgumentNullException`).
  4. Reading `Data` refuses (`InvalidOperationException`) only what a setter cannot see: an item of a list that a property grid changed in place, for `SculptResource` a changed `ContextData.Version`, and for `SimModifierResource` a `ContextData.Version` other than 3 that the SMOD was not loaded with. The message names the way out: change the value back, or set `Version`.
  5. A float compares by its bits in a setter and in a list `Set` method, so that a set of -0 over 0, or of another NaN, is saved.

  `SimModifierResource.SubRegion` exists from version 144 (`SubRegionVersion`). A new SMOD has version 144, as TS4 MorphMaker makes it, so it takes a `SubRegion` at once. A set of `Version` below 144 refuses while `SubRegion` is not `None`. A new SMOD also has the ContexData of MorphMaker (version 3, one object entry) with its own key as the one public key, as every game SMOD has, the region `Eyes` and no BGEO key. The writer refuses a ContexData version other than 3 that the SMOD was not loaded with, and `Version` takes 112 and 144, and another version only for an SMOD that was loaded with it. `SimModifierResource.LinkTag` is derived from `ContextData.DelayLoadKeys`, as TS4 MorphMaker writes it: `BlendGeometryLinkTag` (0x30000001) when the list holds a key, else 0. Add or remove the BGEO key to change it. Its setter takes only the current or the derived value. A file whose stored link tag is not the derived value (no game or sample mod SMOD has one) keeps that value while the delay-load keys are present or absent as in the file, so that the unedited resource gives back its bytes.

- **Fields that only some versions hold, in rigs, deformer maps and GEOM** (`RigResource`, `DeformerMapResource` in the namespace `TS4Tools.Wrappers.CasPartResource`, and the slot ray `GeomUnknownThing2` of a GEOM): these wrappers do not follow rules 1 to 3 above. Their setters take any value, also a value that the current version does not store, so the order in which you set the version and the fields does not matter. The writer refuses such a value when `Data` is read, for example by `package.ReplaceResource`, with `InvalidOperationException`. The message names the property and the value. For a rig and a deformer map it also names the way out: set the property to the value that the reader gives for the current version, or set a version that stores the field and that the writer takes, when there is one. For a rig that was not loaded with `RigLayout.Extended` there is none, and the message says so. The fields, with that value: below rig `Major` 4, and for every rig with `Layout` `RigLayout.Compact` (the default), `SkeletonName` (null or empty) and `InfoNodeIndices` and `SlotInfoIndex` of each `IkChain` (0). Only a rig that was loaded with `Layout` `RigLayout.Extended` (version 4.1 or 4.2) can keep them, because the writer takes a version other than 3.1 and `Extended` only for a rig that was loaded with them. The writer refuses `Extended` for major 4 with a minor other than 1 or 2 and for a major above 4, because the reader reads that layout only for 4.1 and 4.2, as s4pi does. Below major 4 the layout changes nothing. A rig of any version is read as the Clear format when the TS4 MorphMaker layout (`Compact`) reads its data to the end, as MorphMaker reads every rig. A 4.1 or 4.2 rig that it does not read is read in the s4pi layout (`Extended`), and data of another version that it does not read stays raw Granny data (`RigFormat.RawGranny` or `RigFormat.WrappedGranny`) with its bytes, as s4pi passes it through. Data with the version 3 or 4 and the minor version 1 or 2 that no layout reads gives `ResourceFormatException`, as in s4pi. `Layout` keeps the layout, so the rig saves with the same bytes. The writer refuses `Extended` data that the `Compact` layout also reads. A rig that only the s4pi layout reads, with a skeleton name with bytes that are not UTF-8, gets U+FFFD in the name, as every RIG name does. `SetRawGrannyData` throws `InvalidOperationException` for a rig that the reader did not give as raw or wrapped Granny data, a new rig too. On a rig that was loaded as raw Granny data, the writer refuses raw Granny data that would read back as a Clear rig or not at all: empty data, data that the Clear reading reads, and data with the version 3 or 4 and 1 or 2. Below deformer map `Version` 6, `Species` (`Invalid`). Below `Version` 7, `SkintightMinVal` and `SkintightDelta` (0, and -0 is refused). A new deformer map has `Version` 7 and the range -0.75 and 1.5, so code that makes one and sets version 5 sets those two to 0 too (the writer takes no version of 0 to 4 or 6 for a new map). Below `Version` 9, `B1` (3), `B2` and `B3` (0). For the slot ray, `Unknown18` from GEOM version 0x0E and `Unknown18Wide` before it (0): the message says that the version does not store the field, that the version cannot be changed, and that the way out is to set the field to 0 (the other field is a different kind of value: a one-byte index or a 32-bit bone hash, so the message offers no move). A resource that was read holds these values, so it saves with no edit. The RIG writer also refuses a bone or skeleton name of more than 1,024 UTF-16 chars, or with half of a surrogate pair (UTF-8 cannot store that char). `DECISIONS.md` D-0025 gives the reason for the refusal at write time.
- **GEOM and deformer maps that TS4 MorphMaker saved**: MorphMaker writes a TGI offset that is too small into a GEOM of version 0x0E with slot rays and into every GEOM of version 0x0F. `GeomBlock` accepts exactly that value and sets `StoredTgiOffsetIsMorphMakerValue`. MorphMaker also writes the chunk length in the RCOL index too small by the same amount. A save writes the real offset and the real chunk length, and nothing else changes. Every other wrong offset is refused, with a message that names the offset that the reader expects. A GEOM can have 1-, 2- or 4-byte face indices, as MorphMaker reads them: `GeomBlock.FaceIndexSize` holds the size, each index of a `GeomFace` is a `uint`, and a save keeps the size. The setter takes 2, and 1 or 4 only for a block that was loaded with that size, and the writer of the resource takes 1 or 4 only in a GEOM that was loaded with that size. The writer refuses an index that the size does not store. For 1-byte indices, set `FaceIndexSize` to 2. For 2-byte indices, only a block that was loaded with 4-byte indices, in a GEOM that was loaded with them, stores a larger index: set `FaceIndexSize` back to 4 there. Do not add such a face to another block, and do not put a block that holds one into a GEOM that was not loaded with 4-byte indices, because a face cannot be removed. Every game GEOM has 2-byte indices, and in tests the game tore a mesh with 4-byte indices and stopped responding on a mesh with 1-byte indices. A version 0x0F GEOM that ends after the bone hashes (TGI size 0) reads with no geometry state and no TGI entry and saves with the same bytes. A new GEOM resource (`CreateEmpty`) has RCOL version 3 and the chunk key 0:0:0, as the game and MorphMaker store it. In a deformer map before version 7, a scan line with the flag 2 and the stored size 3 is an empty line (`ScanLine.IsEmpty`), as MorphMaker writes it, and it saves with the same bytes. The writer stores an empty line before version 7 only for a map that was loaded before version 7 with an empty line. s4pi and TS4Tools 0.7.0 cannot read a map with such a line. A scan line with a flag of 3 or more and the stored size 4 is a line with no data that keeps its flag in `ScanLine.OtherFlag`, as MorphMaker reads and writes it (version 8 and the versions before 7 store it, and versions 7 and 9 refuse such a flag). The writer refuses an `OtherFlag` of 3 or more that no line of the loaded map had, so a new map holds no such line. With the size of a compressed line, both flags give a compressed line, as s4pi reads it, and a save stores the flag 1. Deformer map versions 6 (the species, no ranges) and 8 (the layout of version 7) are read with the version checks of the MorphMaker reader, and written only for a map that was loaded with that version: no game or mod map of these versions was found to confirm them, and the game crashed on maps of version 8 in a test. Before version 7 the file holds no ranges: `SkintightMinVal` and the other stored ranges are 0, and `EffectiveSkintightMinVal`, `EffectiveSkintightDelta`, `EffectiveRobeMinVal` and `EffectiveRobeDelta` give the ranges that MorphMaker decodes the pixels with (-0.2 and 0.4 for a shape map, -0.75 and 1.5 for a normals map; from version 7 the ranges of the file). A pixel p other than 0x80 gives the delta p * delta / 255 + min. `DECISIONS.md` D-0024 gives the reasons.
- **Forms that neither the game nor TS4 MorphMaker makes** (kept-only forms): a property that selects the form of the written file (a version, a layout, the width of a field, a flag that changes which fields are stored) takes a value only when game data has it or when TS4 MorphMaker gives it to a resource that it makes. Every other value is kept only: a resource that was loaded with it opens, gives back its bytes, can be edited and saved with that value, and can be changed to an allowed value and back. A new resource, or one that was loaded with another value, cannot be set to it. The kept-only values: `GeomBlock.FaceIndexSize` 1 and 4; an RCOL `Version` other than 3 for a GEOM or a BOND; `RcolHeaderLayout.Rcol` for a BOND; a `BondBlock.Version` other than 1; deformer map `Version` 0 to 4, 6 and 8; a `HasRobeChannel` or line `RobeChannel` of 3 or more; an `OtherFlag` line; an empty line before deformer map version 7; `SimModifierResource.Version` other than 112 and 144, and its `ContextData.Version` other than 3; `CasPresetResource.Version` 8 to 11; `SimOutfitResource.Version` 0x00 to 0x11 and 0x13; a rig version other than 3.1, `RigLayout.Extended` at major 4 or above, and raw Granny data (`SetRawGrannyData`). Where the setter checked its values before (`FaceIndexSize`, `SimModifierResource.Version`, `CasPresetResource.Version`), it throws `ArgumentOutOfRangeException`. For `FaceIndexSize` the writer of the GEOM also throws `InvalidOperationException` when the GEOM was not loaded with the size of its block. `SetRawGrannyData` throws `InvalidOperationException` when you call it. The others keep an open setter, and the writer throws `InvalidOperationException` when `Data` is read, for example by `package.ReplaceResource`. The message names the value, the values of the game, the value that MorphMaker makes and the value to set, for example: `DMAP: Version is 8. The game has maps of version 5, 7 and 9, and TS4 MorphMaker makes version 7. Version 8 is written only for a map that was loaded with it (the game crashed on such maps in a test). Set Version to 5, 7 or 9.` `DECISIONS.md` D-0026 gives the reason: in tests the game crashed on deformer maps of version 8, tore a mesh with 4-byte face indices and stopped responding on a mesh with 1-byte face indices.
- **CAS presets and sim hotspot controls** (namespace `TS4Tools.Wrappers.CasPartResource`): `CasPresetResource` (`0xEAA32ADD`, CPRE) and `SimHotspotControlResource` (`0x8B18FF6E`, HOTC) can be edited. Each builds its data from its properties at each read of `Data`, so an edit is saved. All 7,115 game presets and every game and mod hotspot control give back their bytes. The names come from Sims4Studio and TS4 MorphMaker. Preset (versions 7 to 12): the game has versions 7 and 12. Versions 8 to 11 are read with the version checks of the reader of TS4 MorphMaker alone, and no game or mod resource confirms their layout. They are kept only: a preset that was loaded with one of them is written with it, and `Version` does not take them for any other preset. Other versions are refused. `CasPresetResource` exposes `Version`, `AgeGenderFlags`, `BodyFrameGender` (version 11 and later), `Species` (version 8 and later), `Region`, `SubRegion` (version 9 and later, a `SimSubRegion?`, which was `BodySubType`), `Archetype` (the flags enum `Archetypes`, which was a number), `DisplayIndex`, `PresetNameKey`, `PresetDescKey`, `Sculpts` (sculpt instance ids), `Modifiers` (sim modifier instance ids, each with a `Weight`), `IsPhysiqueSet` with `HeavyValue`, `FitValue`, `LeanValue` and `BonyValue`, `IsPartSet` (version 12) with `CasPartInstance` and `PartBodyType`, `ChanceForRandom` and `Tags` (`CaspFlag`). Sims4Studio spells `IsPhysiqueSet` as `IsPhisyiqueSet`. A property that a version lacks is null, and its setter refuses a value in that version (`InvalidOperationException`) and refuses null in a version that holds it (`ArgumentNullException`). Before version 9, each sculpt and modifier has a `Region`. From version 9 it is null. Before version 10, a tag value must fit in 16 bits. `AddSculpt`, `SetSculpt`, `AddModifier`, `SetModifier`, `AddTag` and `SetTag` refuse an entry that does not fit the version (`InvalidOperationException`). Change the lists with `AddSculpt`, `SetSculpt`, `RemoveSculpt`, `ClearSculpts`, `ReplaceSculptInstance`, `AddModifier`, `SetModifier`, `RemoveModifier`, `ClearModifiers`, `ReplaceModifierInstance`, `AddTag`, `SetTag`, `RemoveTag` and `ClearTags`. The two `Replace` methods never change an instance of 0 and return the number of changes. A resource of length 0 is valid (`IsEmpty` is true while `Version` is 0) and stays empty until you set `Version`. The first set gives a new MorphMaker preset: every value 0, `Species` `Human`, and 0x811C9DC5 (the FNV-32 hash of an empty string) for both keys. A later set keeps the values, gives a field that the new version adds its default (`BodyFrameGender` 0, `Species` `Human`, `SubRegion` `None`, `IsPartSet` false) and makes a field that it lacks null. A lower version refuses (`InvalidOperationException`) while one of those fields is not at its default, and below version 10 while a tag value does not fit in 16 bits. Versions 7 and 8 hold a region for each sculpt and modifier: a set from version 9 or later to 7 or 8 gives each entry the preset's `Region` (TS4 MorphMaker gives a new entry that region too). A set from 7 or 8 to 9 or later drops those regions, and refuses while an entry has a region other than the preset's `Region`: give it that region first with `SetSculpt` or `SetModifier`. `Version` itself refuses (`ArgumentOutOfRangeException`) a version that is not supported, and a version from 8 to 11 that the preset was not loaded with. Each other setter and list method refuses an empty resource. Reading `Data` throws `InvalidOperationException` when a list item that was changed in place does not fit the version. Hotspot control (versions 11, 14 and 15): `SimHotspotControlResource` exposes `Version`, `AgeGenderFlags`, `Species` and `SubRegion` and `RestrictToGender` (from version 14), `OccultTypes` (`OccultType` flags, version 15 only), `Level` (`HotspotLevel`), `ColorId`, `Cursor` (`HotspotCursor`), `Region` (the same `SimRegion` as the preset: TS4 MorphMaker names it, and Sims4Studio does not show it), `CasHotSpotAtlasKey` (an image `0x00B2D882`), `Unknown6` and `Items`. `RestrictToGender` is a `HotspotGenderRestriction`. Each `SimHotspotControlItem` has `ViewAngles` (`HotspotViewAngles` flags), `Flip`, `Unknown3`, `Unknown4` and four sim modifier ids, `ModifierInstanceId1` to `ModifierInstanceId4`. Change the items with `AddItem`, `SetItem`, `RemoveItem`, `ClearItems` and `ReplaceModifierInstance`. At most `MaxItemCount` (255) items fit. `Version` takes 11, 14 or 15. A field that a higher version adds gets a default: `Species` `Human` (every version 14 and 15 hotspot of the game holds a species, none holds 0), `SubRegion`, `RestrictToGender` and `OccultTypes` 0. A lower version refuses (`InvalidOperationException`) while a field that it does not hold is not at that default. `SetItem` compares the two floats of an item by their bits. A resource of length 0 stays empty until you set `Version`, and each other setter and item method refuses it. The setters of the versioned properties refuse as the ones of the preset do. `Region` is a `SimRegion`, `Species` a `Species` and `PartBodyType` a `BodyType`, all three with the game's names and values (`cas/cas_enums`, `sims/sim_info_types` and `sims/outfits/outfit_enums` in `Data/Simulation/Gameplay/simulation.zip`; namespace `TS4Tools.Wrappers.CasPartResource`). For example `Region` 0 is `Eyes`, 28 `Body` and 32 `Fur`, `Species` 2 is `Dog` (Sims4Studio shows "LargeDog") and `PartBodyType` 59 is `FurBody`. `SimSubRegion` is the ear or tail variant of a pet region: `None`, `EarsUp`, `EarsDown`, `TailLong`, `TailRing`, `TailScrew`, `TailStub`. Its names come from TS4 MorphMaker, and the game data confirms only that 1 and 2 go with ears and 3 to 6 with tails. `Archetypes` has the names of TS4 MorphMaker (`Caucasian`, `African`, `Asian`, `MiddleEastern`, `NativeAmerican`). Sims4Studio shows "NONE" 0, "CAUCASIAN" 1 and "ASIAN" 4, and the game scripts do not define the field.
- **Pelt layers and pelt presets** (namespace `TS4Tools.Wrappers`): `PeltLayerResource` (`0x26AF8338`, versions 5, 6 and 8) and `PeltPresetResource` (`0xC4DFAE6D`, version 6) are read-only and keep the original bytes. `PeltLayerResource` has `SortOrder`, `LayerUsage` (0 is "Pattern"), `LinkedPeltLayer`, `NameKey`, `GameplayLockedDescriptionKey`, `TextureKey` (an RLE image) and `ThumbnailKey` (a DST image). `PeltPresetResource` has `AgeGenderFlags`, `SortOrder`, `SecondaryDisplayIndex`, `PrototypeId`, `AllowForRandom` and `PeltLayers`, a list of `PeltLayer` (`LayerId`, the pelt layer instance, as the game's `Outfits.proto` `PeltLayerData.layer_id` names it, and a `0xAARRGGBB` color). The name and description keys are string table keys.
- **Sculpt** (namespace `TS4Tools.Wrappers.CasPartResource`): `SculptResource` (`0x9D1AB874`, SCLP, TS4 MorphMaker `Sculpt`) names the blend geometry, the deformer maps, the bone delta and the texture maps of one CAS shape. It can be edited and builds its data from its properties at each read of `Data`. All 3,542 sculpts of the game give back their bytes. `Version` is 176 (`FullVersion`) or 96 (`ShortVersion`). The properties are `ContextData`, `AgeGender`, `Region`, `SubRegion` (a `SimSubRegion`), `LinkTag`, `TextureKey`, `SpecularKey`, `BumpMapKey`, `Unknown`, `DeformerMapShapeKey`, `DeformerMapNormalKey`, `BoneDeltaKey` and `BoneEntries`. `BoneEntries` is a read-only list of `SimModifierBoneEntry` (a bone hash and a multiplier), the type of SMOD. Change it with `AddBoneEntry`, `SetBoneEntry`, `RemoveBoneEntry` and `ClearBoneEntries`, as for the SMOD. A version 176 sculpt in game data has 0 or 2 entries. `Version` takes 96 or 176 only. Version 96 has no `SubRegion`, `SpecularKey`, `BumpMapKey`, `BoneDeltaKey` or bone entries: they read as `None`, `SculptResource.NoSpecularKey`, `SculptResource.NoBumpMapKey`, the key 0:0:0 and no entries, a setter refuses another value on version 96, and a set to 96 refuses while one of them has another value. A set to 176 gives them those values. `NoSpecularKey` is the key with type `0xBA856C78` and `NoBumpMapKey` the key with type `0x00B2D882`, both with group 0 and instance 0: every one of the 931 distinct version 176 sculpts of the game holds the typed key, 888 of them with instance 0 (the game's form of "no texture"), and none holds 0:0:0. A new sculpt holds these values too (the specular and bump map keys of TS4 MorphMaker), so a set to 96 needs no other step. The writer refuses a ContexData version other than 3 (set `ContextData.Version` back to 3). The reader refuses a body version other than 96 or 176, a ContexData version other than 3, a ContexData with more or fewer than one object entry, an entry that does not cover the body, and bytes after the body. The writer computes the object entry again, so an edit of `ContextData.ObjectData` does not survive. `LinkTag` has no setter: it is derived from `ContextData.DelayLoadKeys` as for the SMOD (0x30000001 with a BGEO key, else 0, as TS4 MorphMaker writes it and every game sculpt holds it), and a file with another stored value keeps it while the delay-load keys are present or absent as in the file. A new sculpt has the version 176, the region `Eyes` and its own key as the one public key. Before 0.8.0 this type was an `RcolResource` with one raw chunk. TS4 MorphMaker reads one layout for both versions and leaves the bone entries unread, so the game data decides: the class remarks name each difference.
- **Sim presets** (namespace `TS4Tools.Wrappers`): `SimPresetResource` (`0x105205BA`, SPRE, versions 1, 2 and 5) can be edited. It builds its data from its properties at each read of `Data`, so an edit is saved. All 2,964 game presets with data give back their bytes, and 44 more are empty (a scan of December 2026). It exposes `Version`, `AgeGenderFlags`, `Species` (a `Species`), `CasPresetFlag` (1 only on presets with no colors and no variant thumbnail in game data), `SortOrder`, `Unknown2`, `PrototypeId`, `SwatchColors` (`0xAARRGGBB`), `VariantThumbnailInstance`, `SimInfoFileInstanceId` (a sim outfit instance) and `Tags` (`CaspFlag`). These five properties exist from version 5 only: `CasPresetFlag`, `Unknown2`, `PrototypeId` and `VariantThumbnailInstance` are null before it, and `SwatchColors` is empty. Version 1 has no tags, and version 2 stores a tag value in 16 bits. A resource of length 0 is valid and stays empty until you set `Version`. Setting `Version` on an empty resource starts a preset with every value 0. Setting it on a preset that has data turns fields that the new version adds to 0 and fields that it lacks to null. `Version` takes 1, 2 or 5. A set to 1 or 2 refuses (`InvalidOperationException`) while one of the four version 5 fields is not 0, while `SwatchColors` is not empty, and while the tags do not fit the version. Every other setter and list method refuses an empty resource (`InvalidOperationException`). A property that only version 5 holds refuses null in version 5 (`ArgumentNullException`) and refuses a value in an older version (`InvalidOperationException`). Change the lists with `AddSwatchColor`, `SetSwatchColor`, `RemoveSwatchColorAt`, `ClearSwatchColors` (at most `MaxSwatchColors`, 255), and `AddTag`, `SetTag`, `RemoveTag`, `ClearTags`. Reading `Data` throws `InvalidOperationException` when a list item that was changed in place does not fit the version.
- **Timeline events, paths and color timeline data** (namespace `TS4Tools.Wrappers`): read-only wrappers that keep the original bytes. `TimelineEventsResource` (`0x06AC244F`, versions 4, 5 and 6) has the instance id of the clip it belongs to. It exposes `EventData` (`Type`, `Unknown1`, `Unknown2` and a raw `Payload`; `TypeName` gives the name that Sims4Studio shows for the type, for example "Parent" or "MuteLocomotionSoundEvent", and `TimelineEvent` has a constant for each of the 18 types, for example `ParentType`; each of the 14 types with a payload also has one typed property that holds the payload fields (`Unknown3` to `Unknown7`, or `Floats`) and is `null` for an event of another type: `Parent`, `Unparent`, `Sound`, `Script`, `MuteLocomotionSound`, `UnmuteLocomotionSound`, `EnableLocomotionVfx`, `DisableLocomotionVfx`, `DisableTerrainAlignmentFrameRange`, `ClientLocationCapture`, `ClientLocationRestore`, `TimelineScript`, `OverrideIkFrameRange` and `OverrideReferenceMotionFrameRange`) and `SyncPointSchemaOverrides` (`BaseSyncPointSchema`, which is the instance id of a sync point schema, and `Overrides`). It refuses an event type that is not in game data. `PathResource` (`0x3A1E944E`, versions 1 and 2) has `Items`, each with a position and a rotation quaternion. `ColorTimelineDataResource` (`0xFD57A8D7`, version 16) is one color timeline with the legacy curve names (`WorldColorTimelineResource.cs`), plus `UnknownList` (a curve) and the floats `Unknown1` and `Unknown2`.
- **Audio configurations** (namespace `TS4Tools.Wrappers`): `AudioConfigurationResource` (`0xFD04E3BE`, PRPX, versions 1 to 7) is read-only and keeps the original bytes. It exposes `ParentKey` (the instance of the configuration that it inherits from), `Samples` (instances of the `0x01A527DB` and `0x01EEF63A` audio resources), `GlobalConditions`, `IMusic` (Sims4Studio `iMusic`), the mood lists (`MoodPitchChange`, `MoodFreqPeriods`, `MoodFreqOffsets`, `MoodAttenuations`, `MoodPlays`), `VuMeterFacialOverlayModsOffset`, `VuMeterFacialOverlayModsScale`, `Gain`, `Attenuation`, `AggregateGain`, `PolyphonyDiffersFromBase1` to `3`, `Properties`, `SamplesWeights`, `UnknownList1`, `Seasons`, `Weather`, `Temperatures` and `UnknownList2` to `UnknownList5` (Sims4Studio shows `Seasons` to `UnknownList5` as `L1` to `L7`, and does not show `UnknownList1`). An `AudioConfigEntry` has a `Key`, a `Name` when the key is one of the known names, a `DataType` and one of `FloatValue`, `IntegerValue`, `Text` or `Curve` (`Data` gives the value as an object). `AudioConfigDataType` names the data types by how they are stored; Sims4Studio calls them Float, UInt32, UInt64, Boolean, String and Curve. A curve point has `InputValue`, `OutputValue`, `PreviousInputValue`, `PreviousOutputValue` and `DeltaRatio`. A list that a version does not have is empty.
- **Rules that nine wrappers share** (`CasPresetResource`, `SimHotspotControlResource`, `PeltLayerResource`, `PeltPresetResource`, `SimPresetResource`, `TimelineEventsResource`, `PathResource`, `ColorTimelineDataResource` and `AudioConfigurationResource`): the class and property names are the ones that Sims4Studio shows (from Sims4Studio exports of 24 resources, 2 to 4 of each type). A field that Sims4Studio labels only `U1`, `B1`, `F1` or `L1` is `UnknownN` or `UnknownListN`, and a value whose meaning is not known is also `UnknownN`. The remarks of each class say which names a value in an export confirms and which come only from the order of the fields. A field that a version does not have is `null`. Each wrapper refuses a version that is not in game data with `UnsupportedResourceVersionException`. It refuses truncated data, a count that does not fit the data, and data left over at the end with `ResourceFormatException`. A zero-length resource stays empty. `CasPresetResource`, `SimHotspotControlResource` and `SimPresetResource` differ in four points. They can be edited: they build their data from their properties, so they do not keep the original bytes, and a zero-length resource stays empty only until `Version` is set ("Fields that only some versions hold" gives their rules). A field that Sims4Studio does not name, or labels only `U1` and so on, has a name from TS4 MorphMaker when MorphMaker names it (for example `Level`, `ColorId`, `Cursor`, `ViewAngles`, `Flip` and `CasPresetFlag`), and is `UnknownN` otherwise. `CasPresetResource` also reads versions 8 to 11, which no game data has: their layout comes from the version checks of the TS4 MorphMaker reader. It writes them only for a preset that was loaded with that version. `SimPresetResource.SwatchColors` is empty, not null, before version 5.
- **Sound headers and streams** (namespace `TS4Tools.Wrappers`): `SoundHeaderResource` (`0x01A527DB`, SNR, version 0) and `SoundStreamResource` (`0x01EEF63A`, SNS) are read-only and keep the original bytes; they do not decode audio. The header exposes `Version`, `Codec` (`SoundCodec.EaLayer3V1` = 4 or `EaLayer3V2` = 5; another value is a number), `ChannelConfig`, `ChannelCount` (config + 1), `SampleRate`, `StreamType` (`Ram` or `Stream`), `IsLooped`, `SampleCount`, `LoopStartSample`, `LoopStartOffset` (null when absent), `Duration` and `Blocks`. A `Stream` header has no blocks: its audio is in the `SoundStreamResource` with the same instance. A `SoundBlock` has `Offset`, `Flags`, `Size`, `SampleCount` and `Payload` (a slice of the original bytes, not a copy). `SoundStreamResource` exposes `Blocks` and `TotalSampleCount`. Types 2 and 3, versions other than 0, bad block sizes and trailing bytes are refused; empty data stays empty.
- **Magalog** (namespace `TS4Tools.Wrappers`): `MagalogResource` (`0xB91E18DB`, versions 8, 9, 10, 11, 13, 14 and 15; wall versions 29, 31, 32, 33, 35 and 36) is read-only and keeps the original bytes. It is the pre-built group of placed objects that `ObjectCatalogSetResource.MagalogRef` points at. The names are the ones Sims4Studio shows (from its exports of 21 resources that cover every version and wall version); a field that Sims4Studio labels only `U1`, `B1`, `F1` or `S1` is `UnknownN`. It exposes `Version`, `ItemType` (`MagalogItemType.Room` = 0 or `ObjectSet` = 2; null in versions 8 to 10, which are always rooms), `Unknown1` (Sims4Studio `F1`, the float of versions 14 and 15), `ResourceKeys` (Sims4Studio `KeyList`), `LotId` (a `uint32`), `LotObjects` (`MagalogLotObject`, the game's `LotTemplate.proto` `LotObject`: `Id`, `QuatPos` with `Translation` and `Orientation`, `ObjectDefGuid`, `Level` (an int32), `ParentId`, `SlotHash`, `SlotIndex`, `ObjectStateIdx`, `ParentType`, `ParentLocation`, `LightColor`, `Scale`, `LightDimmerValue`, `ObjectDefGuid64`, `GeoStateId`, `MaterialStateId`, `BuildbuyUseFlags`, `ModelOverrideKey`, `TextureId`, `Attributes`, `MaterialVariant`, `TextureEffect`, `Multicolor`), `RugObjectIdList` (versions 13 to 15), `ObjectFallbacks` (`ObjectFallback`: `Guid`, `FallbackGuid`; versions 9 to 15) and `RoomData` (null for an `ObjectSet`). `MagalogRoomData` has `Walls`, `Keys`, `Floor1` to `Floor3`, and `Floor4` and `Ceiling` (version 15 only, otherwise null). A `MagalogWall` has `Version`, `BlockId`, `FloorLevel`, `Unknown1` to `Unknown7` (the ones a wall version lacks are null), `WallSegments` (`MagalogWallSegment`: `X`, `Y`, `WallCovering`, `Wall`, `Fence`, `Spandrel`, `Foundation`, `FloorTrim`, `WallTrim`, `PlatformTrim` (null in wall versions 29, 32 and 33) and `Unknown1` to `Unknown4`), `UnknownBytes` (16 bytes that Sims4Studio does not show, all 0 in game data) and `BuildItemDefinitions`. A `MagalogFloor` has `Points` (`MagalogFloorPoint`), `FloorKey` and `FloorItemDefinitions`; both definition lists hold `MagalogItemDefinition` (`Key`, `Unknown1`, `Unknown2`). The lot object names and field numbers come from `LotTemplate.proto`. For the room data, the remarks of each record say which names an export confirms by value and which come only from the order of its fields. The wrapper refuses a version or wall version that is not listed with `UnsupportedResourceVersionException`. It refuses with `ResourceFormatException` a length or count that runs past the data, an `ItemType` other than 0 or 2, a wall with a number of segment lists other than 1, a marker word that is not 1 or an end word that is not 0, data left over at the end, and more than 65,535 entries in any list. A zero-length resource stays empty.
- **Texture preview tables and thumbnail indexes** (namespace `TS4Tools.Wrappers`): read-only wrappers that keep the original bytes; their layouts come from a survey of every game resource of each type. `TexturePreviewTableResource` (`0xC71CA490`, version 1, one per pack) has `Previews`, one `TexturePreview` per DDS/DST texture of the pack: `Instance` (`TextureKey` gives the `0x00B2D882` key), `Width`, `Height`, `MipCount`, `Format` (`TexturePreviewFormat.Bc1`, `Bc2`, `Bc3`, `A8R8G8B8` or `None` = 159, no preview), `MipIndex`, `LevelCount`, `BlobOffset`, `PreviewWidth`/`PreviewHeight` (the first mip level whose larger side is 16 or less) and `Preview`, that level's bytes as a slice of the original data (BC blocks are not DST-shuffled). The preview size comes from width, height and format, not from `MipIndex`; records may share a preview, and an unknown format is refused. `ThumbnailIndexResource` (`0xB93A9915`, versions 6, 7 and 8, one per thumbnails package; Sims4Studio `ThumbnailCacheResource`) has `Records`, each a `ThumbnailIndexRecord` with the names that Sims4Studio shows: `Type` (`ThumbnailIndexType`: `CatalogObject` is Sims4Studio `OBJECT`, then `SimCasPreset`, `SimCasPart`, `SimCompleteHead`, `SimFeaturedOutfit`, `Floor`, `Wall`, `LotPreview` and `WorldmapLot`; the types that the export does not show keep a number, for example `Kind39`), `Size` (`ThumbnailIndexSize.Small` to `ExtraLarge`; 4 and 5 are numbers), `VersionType`, `ResourceId`, `Index`, `IsPresent`, `ParameterHeader` (null without a parameter block), `Parameters` (raw bytes, a slice of the original data) and `Key` (the thumbnail key). `Flags`, `ModelIndex` and `GeoState` read the parameters of a `CatalogObject`, and `ThumbnailId` and `Gender` those of a `SimCasPart`; they are null for other types. The parameter length comes from `ThumbnailIndexResource.ParameterLength(type, header)`, a table of the 13 pairs in game data; an unknown type, an unknown pair and a nonzero trailer byte are refused.
- **Visual effects (Swarm)** (namespace `TS4Tools.Wrappers`): read-only wrappers that keep the original bytes. `EffectsResource` (`0x1B192049`, `.swb2`, one leading format byte 2) and `EffectsLibraryResource` (`0xEA5118B0`, `_SWB`, the merged 63.9 MB library) share `SwarmContainerResource` (Swarm version 2). It exposes `Effects` (`SwarmEffectName`: `Index`, `Iid`, `Name`, by index), `IdTable` and `NameTable` (file order), `Sections`, `VisualEffects` (version 16: settings and `Blocks`, each with `ComponentType`, `ComponentIndex`, transform and LOD settings) and one list per populated family: `Particles` (v27), `Metaparticles` (v4), `Decals` (v2), `Sequences` (v1), `Sounds` (v10), `Shakes` (v1), `Games` (v1), `Distributes` (v1), `Ribbons` (v3) and `Sprites` (v5). `GetComponent(block)` returns the item a block references, `TryGetEffect(iid or name)` finds an effect, and `ComputeEffectIid(name)` is FNV-1 64 of the name (the id of every effect in the game). The resource is validated when it is created, but the lists are `SwarmItemList<T>`, which parse an item each time it is read, so the library costs its bytes plus one offset per item (about 150 ms to open). The older 5.8 MB library in `ClientFullBuild0.package` (same key, replaced by the `ClientDeltaBuild0` copy) uses older section versions (particle 7, metaparticle 1, sound 2, ribbon 2, visual effect 3, no sprite section): `Layout` is `SwarmLayout.Older`, and the fields those versions lack are `null` (a version 3 block instead has `EmitScaleBegin` to `AlphaScaleEnd`). Only `EffectsLibraryResource` accepts that layout, and only when all its sections use it; `SwarmItemList<T>.Version` gives the version of a list. Field names follow the Sims 3 s3pi EffectResource wrapper and Gibbed.Sims4; other fields are `UnknownN` in file order. Refused: another format byte, Swarm, section or visual effect version, items in the always-empty camera, model, screen, fast particle and auxiliary sections, unknown or out-of-order sections, lists over 4,096, strings over 512 bytes, sections over 65,536 items, a block that references outside its section, bad id or name tables, truncated data and trailing bytes. `EffectsIndexResource` (`0x1B19204A`, `.swh2`, version 2; Sims4Studio `VisualEffectsInstanceMapResource`) has `FileCount`, `Items` (`EffectHash`, `EffectResource`: the instance of the `EffectsResource` that holds the effect), `Unknown1` to `Unknown5` (Sims4Studio S1, U1 to U4) and `TryGetEffectResource(effectHash, out instance)`. A zero-length resource of any of the three types stays empty.
- **Age/gender maps** (namespace `TS4Tools.Wrappers`): `AgeGenderMapResource` (`0x010FAF71`, versions 1, 2 and 3, read-only; the names are the Sims4Studio ones, confirmed by its exports of nine resources) is a table whose rows are sculpts or sim modifiers and whose sets (columns) are kinds of sim. It has `Version`, `SetLength` (the row count) and `Sets`; an `AgeGenderMapSet` has `AgeGenderFlags` (`AgeGenderFlags`, 0x80 is `Infant`), `Species` (a `Species`: 0 Invalid, 1 Human, 2 Dog (Sims4Studio "LargeDog"), 3 Cat, 4 SmallDog, 5 Fox, 6 Horse; version 2 and later, else null), `OccultFlags` (`OccultType` flags: 0x1 Human, 0x2 Alien, 0x4 Vampire, 0x8 Mermaid, 0x10 Witch (Sims4Studio "Spellcaster"), 0x20 Werewolf, 0x40 Fairy; version 3, else null) and `Instances`, one per row: the instance of the sculpt (`0x9D1AB874`) or sim modifier (`0xC5F6763E`) variant for that kind of sim, or `NoInstance` (0xFFFFFFFFFFFFFFFF). Sims4Studio shows a default for a word that a version does not store; the wrapper gives null. Version 3 tables also have a set with all three words 0 (age/gender 0, species None, occult flags 0). Every species and occult value in game data is confirmed by an export, and every value, including the occult bits that no table holds, matches the game's own Python enums (`OccultType`, `Age`, `Gender` and `SpeciesExtended` in `Data/Simulation/Gameplay/simulation.zip`). Another version, and data whose size is not 12 + sets * (4 * version + 8 * rows), are refused (a table with 0 sets is 12 bytes whatever its row count); a zero-length resource stays empty.
- **World data** (namespace `TS4Tools.Wrappers.WorldResource`): `WorldManifestResource` (WMRF), `CameraManifestResource` (CMRF), `WaterManifestResource` (H2OM), `WaterMaskResource` (WMSK), `QueryableWorldMaskResource` (QWMK), `QueryableWorldMaskManifestResource` (QWMM), `WorldRoadPolysResource` (WRPR), `CutoutPolyResource` (`0x07576A17`, tag `CUTP`) and `LdnbResource` (`0x3EAAA87C`, tag `LDNB`). The four characters in parentheses are the magic at the start of the data and the tag of the type, except `CUTP`: CutoutPoly data starts with its type ID `0x07576A17` and not with a magic, so `CUTP` is a TS4Tools name. Fields whose meaning is unknown are `UnknownN`/`ListN`; they round-trip but are not interpreted.

**Sample 6: create NameMap and Text resources, then edit**

```csharp
// Sample 6: create NameMap and text resources from scratch
var nmapKey = new ResourceKey(NameMapType, 0, 0x1);
var nmap = new NameMapResource(nmapKey, ReadOnlyMemory<byte>.Empty);
nmap.Add(FnvHash.Fnv64("my_object"), "my_object");          // instance hash -> readable name
package.AddResource(nmapKey, nmap);

var textKey = new ResourceKey(TuningType, 0, FnvHash.Fnv64("my_object"));
var text = new TextResource(textKey, ReadOnlyMemory<byte>.Empty) { Text = "<I c=\"x\" i=\"y\" m=\"z\" n=\"my_object\" s=\"1\"/>" };
var entry = package.AddResource(textKey, text)!;
text.Text = text.Text.Replace("\"1\"", "\"2\"", StringComparison.Ordinal);
package.ReplaceResource(entry, text);
```

**Sample 18: catalog object and tags**

```csharp
// Sample 18: catalog objects and tag names
var cobj = new CobjResource(new ResourceKey(CobjResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
cobj.CommonBlock.Price = 250;
cobj.CommonBlock.NameHash = FnvHash.Fnv32("my_object_name");
ReadOnlyMemory<byte> bytes = cobj.Data;
var reparsed = new CobjResource(cobj.Key, bytes);
CatalogTag tag = CatalogTagRegistry.FetchTag(0x0001);   // unknown ids give Value == "unknown"
```

**Samples 19 and 20 (compile-checked only, they need real data): SimData field, CASP properties**

```csharp
// Sample 19: SimData field edit (call ReplaceResource afterwards)
var table = simData.Tables[0];
var field = table.Schema!.Fields.First(f => f.Name == "Price");
uint price = table.GetUInt32(0, field);
table.SetUInt32(0, field, price + 1);

// Sample 20: CASP is read through plain properties
string name = casp.Name;
_ = (name, casp.BodyType, casp.AgeGender, rcol);
```

**Sample 23: SimData to S4S XML and back**

```csharp
// Sample 23: SimData binary <-> the XML of Sims 4 Studio
bool exact = false;
byte[] binary = simDataBytes;                        // the data of a SimData resource
if (SimDataXml.TryToExactXml(binary, out byte[]? xml))
{
    // The XML gives back exactly these bytes, so it is safe to hand out for editing.
    byte[] again = SimDataXml.FromXml(xml);          // throws ResourceFormatException for XML that cannot be converted
    exact = again.AsSpan().SequenceEqual(binary);    // true
}
else
{
    // No exact XML form, XML too large (see "unpack"), or not SimData: keep the binary data.
}
```

## 6. Adding, compressing, deleting

- `AddResource(key, byte[]/ReadOnlyMemory<byte>, rejectDuplicates = true)` returns the new entry, or `null` when `rejectDuplicates` and a non-deleted entry with the key exists. `AddResource(key, IResource)` stores `resource.Data`. `AddResource(key)` adds an empty resource.
- New resources are stored RAW (uncompressed) unless you call `SetCompression(entry, 0x5A42)` (zlib). Compression is applied at save time and only used when it makes the data smaller. `SetCompression(entry, 0)` forces raw. Replacing data keeps the entry's existing compression type.
- `DeleteResource(entry)` only marks the entry deleted; `entry.IsDeleted` becomes true and `Find` skips it. You can undelete before saving through `((IMutableResourceIndexEntry)entry).IsDeleted = false`. Deleted entries are dropped when saved.
- `IMutableResourceIndexEntry.Key` is settable, which is how you re-key (rename) a resource. `entry.CompressionType` is settable too.
- `package.SortResources("Instance")` sorts the index (changes save order only; does not set `IsDirty`).

**Sample 7: add, compress, duplicates, delete**

```csharp
// Sample 7: add (raw by default), compress, duplicates, delete
IResourceIndexEntry entry = package.AddResource(key, data)!;                   // stored RAW
package.SetCompression(entry, 0x5A42);                                          // zlib; compressed on save if smaller
IResourceIndexEntry? dup = package.AddResource(key, data);                      // null: duplicate rejected
IResourceIndexEntry dup2 = package.AddResource(key, data, rejectDuplicates: false)!; // allowed
int n = package.FindAll(e => e.Key == key).Count();                             // 2 (Find returns the first)
package.DeleteResource(dup2);                                                   // reversible until saved
bool deleted = dup2.IsDeleted;                                                  // true; Find() now skips it
((IMutableResourceIndexEntry)dup2).IsDeleted = false;                           // undelete
package.DeleteResource(dup2);
```

Duplicate keys: legacy and the game tolerate them, `AddResource(..., rejectDuplicates: false)` creates them, `Find` returns the first, `FindAll` returns all. `unpack` numbers them (`.1`, `.2`, ...).

## 7. Saving

| Call | Writes to | `IsDirty` afterwards |
|---|---|---|
| `SaveAsync()` | back to the file it was opened from (needs `readWrite: true` and a file path) via a temp file, then copies over the original and re-reads the index | `false` |
| `SaveAsAsync(path)` | a new file (overwritten if it exists), via a temp file next to it that is then moved into place | unchanged (still dirty, still backed by the original) |
| `SaveToStreamAsync(stream)` | any stream, never the package's own backing stream | unchanged |

- Untouched resources are copied verbatim from the source stream (same stored bytes, same compression), so saving does not re-compress or change data you did not edit.
- Saving a clean package still rewrites the file; check `IsDirty` first if you want to avoid that.
- `SaveAsync` on a stream-opened or new package throws `InvalidOperationException`.
- `SaveAsAsync` throws `UnauthorizedAccessException` and writes nothing if the folder of `path` does not allow new files. An existing file at `path` is then unchanged. `ts4tools pack` reports the same error.
- `SaveAsync` throws `PackageSaveDamagedException` (an `IOException`) if the copy over the original file fails. The file may then be damaged. `RecoveryPath` names the temporary file that holds the complete saved package, and `PackagePath` names the package file. Each later save of that package, and each later read that needs the file, throws a `PackageSaveDamagedException` with the same paths and no inner exception. Dispose the package and recover from the file of `RecoveryPath`.
- Each save call has an overload that takes an `IProgress<PackageSaveProgress>` (for example `SaveAsync(progress)`). It reports `PackageSavePhase.WritingResources` (resources written; deleted entries not counted), and for an in-place save then `PackageSavePhase.ReplacingFile` (bytes copied over the original). Each phase starts at 0, and a phase that completes ends with `Completed == Total`. A phase that stops before it completes (a write error, a cancel, a receiver that throws) sends no last report, and a receiver that throws in `ReplacingFile` gets no more reports. A save can also fail after a phase reported `Completed == Total`, because the index is written and the file is moved into place or copied after the last report of the resources. So a report never says that the save ended or that it worked: the end of the save is the end of the call, and only a call that returns with no exception is a save that worked. After the last `ReplacingFile` report, an in-place save still cuts the file to its new length, flushes it, and reads the header and the index back. An exception does not always mean that the file is as it was before: an in-place save that fails while it writes over the file throws `PackageSaveDamagedException`. The file can be damaged then, and `RecoveryPath` names the file that holds the complete saved package. Reports in between are limited to about 1000 per phase. The bytes written are the same with or without progress.

**Sample 8: save in place, save as, save to stream**

```csharp
// Sample 8: save in place / save as / save to stream
await using (var package = await DbpfPackage.OpenAsync(path, readWrite: true))
{
    var entry = package.Find(new ResourceKey(TuningType, 0, 0x2))!;
    package.ReplaceResource(entry, "<I n=\"changed\"/>"u8.ToArray());
    package.IsDirty.Should().BeTrue();

    await package.SaveAsAsync(copy);        // writes a new file; package stays dirty, original untouched
    package.IsDirty.Should().BeTrue();

    await package.SaveAsync();              // temp-file save back to `path`; IsDirty -> false
    package.IsDirty.Should().BeFalse();

    using var ms = new MemoryStream();
    await package.SaveToStreamAsync(ms);    // never changes IsDirty
}
```

## 8. Hashing

The Sims 4 uses FNV-1 (multiply, then xor; not FNV-1a) over the lower-cased ASCII text. Source of truth: legacy `FNVHash.cs`.

- `FnvHash.Fnv32(string)`, `Fnv64(string)`, `Fnv24(string)`, `Fnv32Lower`, `Fnv64Lower`; plus byte-span overloads `Fnv32(ReadOnlySpan<byte>)` and `Fnv64(ReadOnlySpan<byte>)` that hash the bytes exactly as given (no lower-casing).
- The classes `FNV32`, `FNV64`, `FNV24`, `FNV64CLIP` (`GetHash(string)`, plus `HashAlgorithm` use) are the faithful ports. `FNV64CLIP.GetHash` is the CLIP instance id of s4pe (the top bit of the hash cleared, and the age/species prefix folded into the top bits). The game does not use it: see the next line.
- Clip instance ids: the game stores a clip under `FnvHash.Fnv64Lower(name)`, and a state machine finds it by that value (`AsmDocument.ClipInstancesOf`). The packages of a game install hold 51,722 different clips (instances that have data in some package). 51,714 of them have that instance: all but the eight `_secondaryMotion_additiveClip_*` clips of the base game. `FNV64CLIP.GetHash` gives the instance of 13,883 of them only. The button "CLIP IID" of the application and `ts4tools blender` use the game's rule.
- String-table key: `FnvHash.Fnv32("my_key")` is the 32-bit `keyHash` in a STBL.
- Most new resources use `FnvHash.Fnv64(name)` as the instance id. For tuning other than interactions, buffs and the aspirations of a Sim, use `FnvHash.Fnv32(name)`, because the game keeps the ids of some tuning types in 32 bits (see "hash" in section 14).
- STBL instance ids: by convention the top byte is the locale (`0x00` English) and the lower 56 bits are the hash of a name. The libraries do not enforce this; match what the base game uses for the locale you target.
- Without C#: `ts4tools hash <text>` prints these hashes (see "hash" in section 14).

**Sample 9: hashing**

```csharp
// Sample 9: hashing (FNV-1, input lower-cased)
uint stringKey = FnvHash.Fnv32("Mod:My_String");          // STBL key hash
ulong instance = FnvHash.Fnv64("my_object_tuning");       // tuning/CAS instance (64-bit)
uint viaClass = FNV32.GetHash("MY_OBJECT");               // same as FNV32 of "my_object"
ulong clip = FnvHash.Fnv64Lower("c_idle_x");              // CLIP instance, as the game stores a clip
ulong legacyClip = FNV64CLIP.GetHash("c_idle_x");         // the s4pe scheme; another value, not the game's
uint h24 = FnvHash.Fnv24("abc");
// STBL instance convention: top byte = locale (0x00 = English), low 56 bits = hash of a name
ulong stblInstance = (0x00UL << 56) | (FnvHash.Fnv64("my_stbl") & 0x00FFFFFFFFFFFFFF);
```

## 9. Type tags and extensions

`ExtList.GetTag(type)` gives the short tag (`STBL`), `GetExtension(type)` the extension (`.stbl`), unknown types give `UNKN`/`.bnry`, `IsKnown(type)` tells them apart, `KnownTypes` lists everything. The data comes from three files in `src/TS4Tools.Core/Extensions/`:

- `Extensions.txt` is the verbatim legacy list.
- `TS4ToolsExtensionCorrections.txt` replaces the tag and extension of some legacy entries, in their place in the list. Legacy gives `UNKN`, or a wrong tag, to types that the wrappers parse: for example `0x78C8BCE4` is `WMRF` (the magic of its data) and not the legacy `WRMF`, and `0x6DFF1A66` is `MTXC .bnry` and not `UNKN .xml`.
- `TS4ToolsExtensions.txt` adds the types that legacy does not name: `0x2BC04EDF LRLE .lrle`, `_XML .xml` for the game tuning types and for five more XML types, `JSON .json` for the JSON type `0x6BF15BBE` of mods, and the binary types that the wrappers parse. An entry there for a type that the legacy list names is ignored.

The legacy entries keep their legacy tags, except the 13 corrected ones. The tags of the two TS4Tools files have four characters and follow this rule. A tag is the magic of the data where the data starts with a magic: a fixed identifier of four ASCII letters or digits, for example `WMRF` or `H2OM`. A text header, such as the `version#NNNN` of the pickle data, is not a magic. Else it is the tag of a legacy wrapper list (`ImageResources.txt`, `RCOLResources.txt`), or the legacy tag that names the format of the data in other types of the same wrapper (`_XML` for XML text, `THUM` for thumbnails), or the class name in TS4 MorphMaker where that name has four characters (`SPRE`, `CPRE`, `HOTC`). Other tags are TS4Tools names, and are not names of the game or of another tool. Most are made from the Sims 4 Studio, game Python or TS4 MorphMaker name of the type (`SCLP` from the MorphMaker class `Sculpt`). The catalog tags have the form of the legacy catalog tags (`C` and three letters), `SWB2` and `SWH2` come from the file extensions `.swb2` and `.swh2` that the wrappers of the two types name, and `JSON` names the format of the data. A legacy tag that names one type is not copied to another type of the same wrapper: the pickle type `0x1C99B344` keeps the legacy `ANCH`, and the two other pickle types are `ACCH` and `TDCH`. The comment above each group of `TS4ToolsExtensions.txt` gives the source of its tags. A tag need not be unique: `0x12952634` and `0x3EAAA87C` are both `LDNB`. A test requires a tag for each type that a wrapper of `TS4Tools.Wrappers` claims, so a new wrapper must add a line to one of the two TS4Tools files.

The s4pi compatibility layer's `ExtList` sees the legacy list only, so for `0x2BC04EDF` the GUI's "Export to file" name ends in `%%+LRLE.lrle` while a recompiled s4pi plugin's `TGIN` name still ends in `%%+UNKN.bnry`, and for `0x78C8BCE4` a plugin still sees `WRMF`.

**Sample 10: ExtList**

```csharp
// Sample 10: tags and extensions
string tag = ExtList.GetTag(0x220557DA);          // "STBL"
string ext = ExtList.GetExtension(0x220557DA);    // ".stbl"
string unknown = ExtList.GetExtension(0xDEADBEEF);// ".bnry"
bool known = ExtList.IsKnown(0xDEADBEEF);        // false
string lrle = ExtList.GetTag(0x2BC04EDF);         // "LRLE" (a TS4Tools addition; legacy has no entry)
string wmrf = ExtList.GetTag(0x78C8BCE4);         // "WMRF" (a TS4Tools correction; legacy has "WRMF")
```

## 10. Limits, safety and errors

- NEVER write to the game install folder (`.../The Sims 4/Data`, `GameVersion`, etc.). Open game packages read-only; edit copies (`SaveAsAsync` to a scratch folder) and only then place them in the Mods folder. Prefer `SaveAsAsync` over in-place `SaveAsync` for anything you did not create.
- Validate input before trusting it. Counts, offsets and sizes are checked against `PackageLimits`; apply the same discipline to your own file parsing (AGENTS.md "Security for .package parsing").
- `LibrarySettings.Checking` (default true, matches legacy) enables header and decompressed-size checks. Leave it on; the bounds checks do not depend on it.
- Wrappers throw `ResourceFormatException` for data they cannot parse. `UnsupportedResourceVersionException` (derives from it, in `TS4Tools.Wrappers`) means the resource is a version newer than legacy knows (for example a newer CASP). Legacy would silently misparse and corrupt such files on save, so the port refuses. Catch it and fall back to raw bytes (and copy the bytes untouched if you only need to move the resource).
- Wrappers: CASP family throws `UnsupportedResourceVersionException`; STBL throws plain `ResourceFormatException` for versions other than 5.
- `ResourceNotFoundException(key)` exists for callers that want a typed not-found error; `Find` itself returns `null`.

**Sample 11: library settings**

```csharp
// Sample 11: library-wide switch; defaults (true) match legacy
LibrarySettings.Checking = true;
```

**Sample 12: safe typed read with raw fallback**

```csharp
// Sample 12: wrappers may refuse data they cannot round-trip; fall back to raw bytes
static async Task<ReadOnlyMemory<byte>> SafeBytesAsync(DbpfPackage package, IResourceIndexEntry entry)
{
    try
    {
        var resource = await package.GetResourceAsync(entry);
        return resource.Data;
    }
    catch (UnsupportedResourceVersionException)   // newer than the legacy layout (e.g. CASP)
    {
        return await package.GetResourceDataAsync(entry);   // untouched raw bytes
    }
    catch (ResourceFormatException)               // malformed or unsupported content
    {
        return await package.GetResourceDataAsync(entry);
    }
}
```

## 11. Thread safety

- `DbpfPackage` serializes reads of the backing stream with an internal lock, so concurrent `GetResourceDataAsync` calls on one package are safe (the CLI's `scan --parallel` still parallelizes across separate packages, one `DbpfPackage` per file).
- Mutations (`Add/Replace/Delete/SetCompression`, `Save*`, entry property sets) are not synchronized. Use one writer at a time.
- Wrapper objects (`StblResource`, ...) are not thread safe. `ResourceHandlerRegistry` is thread-safe for lookups and registration. `ResourceHandlerRegistry.Shared` and `LibrarySettings` are process-wide statics.
- Do not open the same file read-write from two processes.

## 12. Recipes

**Sample 13 and 14: copy resources between packages, merge STBLs**

```csharp
// Sample 13: copy resources between packages (decompressed bytes in, compressed again on request)
foreach (var entry in src.FindAll(e => e.Key.ResourceType == TuningType).ToList())
{
    var data = await src.GetResourceDataAsync(entry);
    var added = dst.AddResource(entry.Key, data, rejectDuplicates: true);
    if (added is not null) dst.SetCompression(added, 0x5A42);
}

// Sample 14: merge STBLs (first definition of a key hash wins)
var merged = new StblResource(new ResourceKey(StblType, 0, 0x99), ReadOnlyMemory<byte>.Empty);
foreach (var entry in src.FindAll(e => e.Key.ResourceType == StblType).ToList())
{
    var stbl = new StblResource(entry.Key, await src.GetResourceDataAsync(entry));
    foreach (var s in stbl.Entries)
        if (!merged.ContainsKey(s.KeyHash))
            merged.Add(s.KeyHash, s.Value, s.Flags);
}
dst.AddResource(merged.Key, merged);
```

**Sample 15: bulk re-key (rename) resources**

```csharp
// Sample 15: bulk-rename (re-key) resources: IMutableResourceIndexEntry.Key is settable
foreach (var entry in package.FindAll(e => e.Key.ResourceType == 1).ToList())
{
    var mutable = (IMutableResourceIndexEntry)entry;
    mutable.Key = entry.Key with { Instance = entry.Key.Instance + 0x1000 };
}
```

To rename by name rather than by arithmetic: compute the new instance with `FnvHash.Fnv64(newName)`, set `Key`, and update the NameMap entry (`nmap.Remove(old)` then `nmap.Add(new, newName)`).

**Sample 16: extract all images as DDS**

```csharp
// Sample 16: extract every DDS/DST image as a standard .dds file
Directory.CreateDirectory(outDir);
foreach (var entry in package.FindAll(e => e.Key.ResourceType == 0x00B2D882).ToList())
{
    var image = (ImageResource)await package.GetResourceAsync(entry);
    byte[]? dds = image.ToDds();                 // DST is un-shuffled into plain DDS
    if (dds is null) continue;
    await File.WriteAllBytesAsync(Path.Combine(outDir, $"{entry.Key.Instance:X16}.dds"), dds);
    // For pixels: DdsImage.Load(dds).ToRgba32() gives R,G,B,A bytes to hand to any PNG encoder.
}
```

**Sample 21: decode LRLE textures to RGBA**

```csharp
// Sample 21: decode every LRLE texture's largest mip to RGBA
foreach (var entry in package.FindAll(e => e.Key.ResourceType == LrleResource.TypeId).ToList())
{
    if (await package.GetResourceAsync(entry) is not LrleResource lrle || lrle.Mips.Count == 0)
        continue;                                // DXT5/RLE2 data under this type comes back as RleResource
    byte[] rgba = lrle.DecodeMipRgba(0);         // Width x Height x 4 bytes: R,G,B,A, rows top to bottom
    Console.WriteLine($"{entry.Key} {lrle.Width}x{lrle.Height}, {lrle.Mips.Count} mips, {rgba.Length} bytes");
}
```

**Sample 22: import pixels into an LRLE texture**

```csharp
// Sample 22: encode RGBA pixels as an LRLE texture (always V002, full mip chain)
var texture = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 2), ReadOnlyMemory<byte>.Empty);
byte[] pixels = new byte[8 * 8 * 4];             // R,G,B,A, rows top to bottom
for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 0x10; pixels[i + 1] = 0x20; pixels[i + 2] = 0x30; pixels[i + 3] = 0xFF; }
texture.ImportRgba(pixels, 8, 8);                // sides must give mips that are multiples of 4
package.AddResource(texture.Key, texture);
```

**Sample 17: find which package contains a key (file table)**

```csharp
// Sample 17: which package contains a key? (point CustomContentPath at any folder, e.g. a Mods dir)
await using var table = new GameFileTable(new GameFolders())
{
    CustomContentPath = dir,
    CustomContentEnabled = true,
};
SpecificResource? hit = await table.FindAsync(new ResourceKey(TuningType, 0, 0x77), FileTableKind.GameContent);
Console.WriteLine(hit?.PathPackage.Path);       // the .package that holds it
ReadOnlyMemory<byte>? data = hit is null ? null : await hit.GetDataAsync();
```

`GameFileTable` searches `Current`, then custom content (`CustomContentPath` recursively, if `CustomContentEnabled`), then installed game content (`FileTableEnabled`; install locations come from `GameFolders`/the registry/`GameFolders.xml`). Pass `FileTableKind.DDSImages` or `Thumbnails` for the other lists. Lookup uses `RK` equivalence, so group version bits are ignored. The table opens packages read-only, lazily, and `DisposeAsync` closes them.

## 13. Gotchas that trip agents

- `AddResource(key, [1, 2])` does not compile: `ReadOnlyMemory<byte>` cannot be built from a collection expression. Pass a `byte[]` (`new byte[] { 1, 2 }`).
- `GetResourceAsync` returns `IResource`; cast to the wrapper (`(StblResource)`), or pattern-match, and expect `DefaultResource` when the wrapper is not registered (for instance, when `TS4Tools.Wrappers` was never loaded into your process).
- `ReplaceResource(entry, wrapper)` is mandatory after editing a wrapper; the package never looks at wrappers on save.
- `FindAll` is lazy over a list you are about to mutate. Call `.ToList()` before adding or deleting inside the loop.
- All `Find`/`FindAll` overloads skip deleted entries; `Resources` and `ResourceCount` do not.
- `SaveAsAsync` leaves the package dirty and bound to the original file. Reopen the new file if you want to keep working on it.
- The namespace `TS4Tools.Wrappers.CasPartResource` has the same name as its main class `CasPartResource`: add a `using` for the namespace (the class is not in `TS4Tools.Wrappers` itself). The catalog types are in `TS4Tools.Wrappers.CatalogResource`.
- Group/instance values are unsigned; `ResourceKey` hex strings in manifests are 8/8/16 digits.

## 14. Headless CLI (`ts4tools`)

The CLI lives in `src/TS4Tools.Cli` (assembly `ts4tools`). See `ts4tools --help` / `ts4tools <command> --help` for the authoritative option list; if they disagree with this section, the help output wins. `AGENTS.md` has a quick-start.

Run it with `dotnet run --project src/TS4Tools.Cli -- <command> ...`, or build it (`dotnet build src/TS4Tools.Cli -c Release`) and call `src/TS4Tools.Cli/bin/Release/net10.0/ts4tools`. Without a checkout, use the self-contained `ts4tools` (`ts4tools.exe` on Windows) of a release: in each release after v0.6.1, the archive `ts4tools-cli-<rid>.zip`/`.tar.gz` holds only that file and the licence files, and the full archive (`TS4Tools-<rid>.zip`/`.tar.gz`) holds the same file next to the GUI executable. The `ts4tools` file needs no installed .NET runtime (releases up to v0.6.1 have only the full archive, and releases v0.1.3 and earlier contain only the GUI). Running from source on Linux needs Microsoft's .NET build rather than a distribution package; see "Build and test" in `AGENTS.md`. Commands:

```
ts4tools info    <package> [--json]
ts4tools list    <package> [--type 0xTTTTTTTT[,..]] [--json]
ts4tools unpack  <package> <outdir> [--type 0xTTTTTTTT[,..]] [--force] [--parallel N] [--use-s4s-filenames]
ts4tools pack    <dir> <package> [--source <package>] [--force] [--no-compress-new]
ts4tools compare <a.package> <b.package> [--parallel N]
ts4tools scan    <path>... [--json <file>] [--markdown <file>] [--roundtrip] [--parallel N] [--types 0xT,0xT] [--all] [--quiet]
ts4tools extract <package> <key> [<file>] [--use-s4s-filenames]
ts4tools replace <package> <key> <file> [--output <package>] [--force]
ts4tools hash    <text>... [--json | --algorithm fnv24|fnv32|fnv64 [--high-bit] [--decimal]]
ts4tools asm     <action> <path>... [--clips <path>[,..]] [--asm <name|key>] [--json] [--dry-run] [--force] [--no-tuning]
ts4tools simdata check <path>... [--json] [--all]
ts4tools simdata update <path>... [--output <new.package>] [--dry-run] [--partial] [--key <key>[,<key>..]] [--force] [--json]
ts4tools blender check
ts4tools blender export [<package>] <clip> <out.blend> [--rig <name|key>] [--rigs <path>[,..]] [--force]
ts4tools blender export-rig <rig> <out.blend> [--rigs <path>[,..]] [--force]
ts4tools blender import <in.blend> <package> <clip> --output <new.package> [--base <path>[,..]] [--name <clip name>] [--action <name>] [--armature <object>] [--keep-ik] [--force]
ts4tools morph export-mesh <package> <out.obj|out.ms3d> <group>... [--names <name>[,..]] [--uv-set <n>] [--no-vertex-ids] [--rig <name|key>] [--rigs <path>[,..]] [--force]
ts4tools morph add-ids <package> <key>... --output <new.package> [--start <n>] [--force]
ts4tools morph bgeo <base mesh> <morph mesh> (--name <name> | --key <key>) --output <new.package> [--package <package>] [--mirror] [--ignore-normals] [--force]
ts4tools morph dmap <base.obj> <morph.obj> (--name <name> | --shape-key <key> --normals-key <key>) --output <new.package> [--package <package>] [--robe-base <obj> --robe-morph <obj>] [--species <s>] [--age-gender <f>[,..]] [--physique <p>] [--size draft|final] [--ignore-normals] [--no-robe-copy-of-skin] [--no-compress] [--force]
ts4tools morph bonedelta <edits.json> (--name <name> | --key <key>) --output <new.package> [--package <package>] [--unit degrees|radians] [--space local|global] [--rig <name|key>] [--rigs <path>[,..]] [--force]
```

`<key>` accepts every `ResourceKey.Parse` form (for example `0x220557DA-0x00000000-0x00000000DEADBEEF`). It also
accepts an unpack file name and a Sims 4 Studio file name (see "unpack layout" below). Put an S4S
name in single quotes, because bash gives `!` a special meaning.

Exit codes: 0 ok, 1 failure, 2 usage error. For a script or a service that starts the tool: if the standard output is
closed or cannot be written, a command that did its work still ends with exit code 1, because its output is lost. If
the error output is closed too, no message arrives. So start the tool with the standard output sent to a file or to
`/dev/null`.

### unpack layout

`ts4tools unpack in.package out/` writes:

- `out/manifest.json`
- `out/resources/<TTTTTTTT>_<GGGGGGGG>_<IIIIIIIIIIIIIIII>[.<n>]<ext>`: decompressed bytes. Type, group, instance are zero-padded upper-case hex. `<ext>` comes from `ExtList` (unknown types get `.bnry`). `pack` takes file names from the manifest and keys from the name, not the extension, so a directory unpacked before an extension changed still packs (LRLE was `.bnry` before it got `.lrle`, four thumbnail types were `.bnry` before they got `.png`, eight image types of earlier games were `.bnry` before they got `.png` or `.jpg`, and `0x6DFF1A66` was `.xml` before it got `.bnry`). `.<n>` appears only for duplicate keys.

With `--use-s4s-filenames`, tuning and SimData files get the names of the Sims 4 Studio (S4S) export instead:

- `out/resources/<TTTTTTTT>!<GGGGGGGG>!<IIIIIIIIIIIIIIII>[.<n>][.<name>].<factory>.xml`

`<name>` is the first `n="..."` or `name="..."` attribute in the first 4 KiB of the resource. Each character that a file
name cannot hold (`\ / : * ? " < > |` and controls) is written as `%XX`. A resource without such an attribute has no
`<name>` part. A long name is cut, so that the file name has 255 UTF-8 bytes at most. `<factory>` is the S4S name of the
resource type (for example `BuffTuning`), from a fixed table of the types that S4S exports. A type that is not in the
table keeps the `_` form above.

SimData files take `<name>` from the first table name that is not empty, and `<factory>` is `SimData`. `unpack` writes
the file as S4S XML (`.SimData.xml`) when that XML gives back exactly the same bytes and is not too large: at most 32 bytes for each byte of binary data plus 64 KiB, and never more than 8 MiB (the largest XML of a game SimData has 3.2 MB). `unpack` converts a SimData
larger than 16 KiB only one at a time, to limit its memory. Otherwise the file keeps the binary data and the name `.SimData.data`. `unpack` writes `<dir>/binary-simdata.txt` with one line for each such file, `resources/<file name>: <reason>`. The reason is the message of the converter (for example a version that it does not know, the size limit, or rows that no value points at), or `the XML does not give back the same bytes`. A `note:` line on stderr gives the count and names the list, and `pack` does not read the list. `extract --use-s4s-filenames` gives the reason in its `note:` line. Empty SimData (entries that mark a
deleted resource) also stays as it is and is not in that count.

The manifest holds the names that `unpack` wrote (`file`), so `pack` gives back the original package.

Manifest (formatVersion 1; version 2 when it lists a converted SimData file, see "pack behavior"):

```json
{
  "formatVersion": 1,
  "source": "in.package",
  "header": { "magic": "DBPF", "major": 2, "minor": 1, "userVersionMajor": 0, "userVersionMinor": 0,
              "unused1": 0, "creationTime": 0, "updatedTime": 0, "unused2": 0,
              "indexCount": 1, "indexRecordPositionLow": 0, "indexSize": 32, "unused3": 0, "unused4": 3,
              "indexPosition": 96, "unused5": "<56 hex digits>", "indexType": "0x00000007" },
  "resources": [
    { "type": "0x220557DA", "group": "0x00000000", "instance": "0x00000000DEADBEEF",
      "file": "resources/220557DA_00000000_00000000DEADBEEF.stbl",
      "compressionType": "0x5A42", "unknown2": 1, "memSize": 1234,
      "sha256": "<lowercase hex of the decompressed bytes>" }
  ]
}
```

`type`, `group` and `instance` are hex strings. Resources are listed in index order. `compressionType` is the index label as a hex string (`0x0000` raw, `0x5A42` ZLIB, `0xFFFF` RefPack, `0xFFE0` deletion record). `unused5` is the 28 header bytes at offset 68 as 56 hex digits. The index fields (`indexCount`, `indexSize`, `indexPosition`, `indexType`, `indexRecordPositionLow`) are informational; `pack` recomputes them.

#### unpack --type

`ts4tools unpack in.package out/ --type 0x03B33DDF,0x545AC67A` writes only the files of those types. The type list
has the syntax of `list --type`. A value that is not a hex type is a usage error (exit code 2), and a previous unpack
in `out/` stays as it was. A type with no resource in the package gives a `note:` line on stderr, and the command
still succeeds. The files have the names of a full unpack, also the `.<n>` suffix of a duplicate key. With
`--use-s4s-filenames`, `binary-simdata.txt` and `repaired-reads.txt` list only the files that were written.

The manifest still lists every resource of the package in index order. It has `formatVersion` 3, a `filter` object,
and two fields on each resource that was not written:

```json
{
  "formatVersion": 3,
  "source": "in.package",
  "filter": {
    "types": [ "0x03B33DDF" ],
    "sourcePath": "in.package",
    "sourceFullPath": "/home/me/mods/in.package",
    "sourceSize": 123456,
    "sourceSha256": "<lowercase hex of the whole package file>"
  },
  "header": { "...": "as above" },
  "resources": [
    { "type": "0x220557DA", "group": "0x00000000", "instance": "0x00000000DEADBEEF",
      "unpacked": false, "sourceIndex": 0,
      "compressionType": "0x5A42", "unknown2": 1, "memSize": 1234 },
    { "type": "0x03B33DDF", "group": "0x00000000", "instance": "0x0000000000002027",
      "file": "resources/03B33DDF_00000000_0000000000002027.xml",
      "compressionType": "0x5A42", "unknown2": 1, "memSize": 88, "sha256": "<...>" }
  ]
}
```

- `sourcePath` is the path as the command line gave it. `sourceFullPath` is its absolute path. `pack` reads the
  package at `sourceFullPath`.
- A resource that was not written has `"unpacked": false`, its place in the index of the source (`sourceIndex`, from
  0), and no `file` or `sha256`.
- An older `ts4tools` refuses a manifest of version 3. Without that refusal it would drop each resource that was not
  written as a missing file.
  For the same reason, `pack` refuses a manifest of version 1 or 2 that has a `filter`, or a resource with
  `unpacked` or `sourceIndex`.
- `unpack --type` hashes and reads the package through one handle. If the length or the write time of the package
  changes during the unpack, it stops with an error and writes no `manifest.json`. The folder then holds files of a
  package that changed, so run `unpack` again with `--force`. `unpack --type` and the `pack` of its folder refuse a
  package whose length and write time cannot be read, because they could not see such a change.
- `pack` refuses a manifest whose fields do not fit together: a resource with `"unpacked": false` and a `file`,
  `form` or `sha256`, a `sourceIndex` on any other resource, one `sourceIndex` on two resources, a resource of a
  version 3 manifest that was unpacked and has no `file`, and a `sourceIndex` at which the source package holds
  another key. The error names the manifest and the resource.
- `sourceFullPath` is the absolute path of the source package, and `sourcePath` can be one too. Such a path can show
  your profile folder and your account name (for example `/home/<name>/...` or `C:\Users\<name>\...`). Look at
  `manifest.json` before you share an unpack folder of `unpack --type`.

### pack behavior

- Resources are written in manifest order. Edited files are picked up. The header is restored from the manifest.
- Files in `resources/` that are not in the manifest are added; the key comes from the file name (the `_` form or
  a Sims 4 Studio name `<T>!<G>!<I>[.<n>][.<name>][.<factory>].<ext>`), and they are compressed by default (`--no-compress-new` stores them raw).
- Files in subfolders of `resources/` are not read. An S4S export has one folder for each type, so copy the files out of these folders.
- Two added files with the same key and the same `.<n>` (for example `x.xml` and its copy `x.xml.bak`) are both added, with a warning.
- A SimData file (type `0x545AC67A`) that holds XML text is converted to the binary form that the game reads. This is done for a file that is new or edited, and for a manifest entry with `"form": "simdata-xml"` (a file that `unpack` converted). The file of such an entry must hold SimData XML, or binary SimData (it starts with `DATA`), which is stored as it is; anything else, an empty file included, stops the `pack` with an error that names the file. `pack` writes a `note:` line with the count. XML that cannot be converted stops the `pack` before it writes a package, and the error names the file and the line. The XML must have the structure that S4S writes: a root `<SimData>` with one `<Instances>` and one `<Schemas>`, schemas of `<Schema>`, `<Columns>` and `<Column>` elements, at least one column in each schema, only the attributes that S4S writes for each element at its place (no `xmlns` or `xml:` attributes), text only in `<T>` elements, names of a schema, a column or an instance of at most 4,096 UTF-8 bytes, decimals that fit in a float (a word with no digit that .NET reads as infinity or NaN, such as `Infinity`, `-infinity` or `NaN`, is valid), values nested at most 64 levels, and at most 4,000,000 elements, comments and other nodes. An unedited file that the package held as XML text already has no `form` and is stored as it is.
- A manifest that lists a converted file has `formatVersion` 2, and the entry has `"form": "simdata-xml"`. An older tool refuses such a manifest. Without a converted file the manifest stays version 1.
- The XML that S4S exports has rounded decimals, so a package built from an S4S export can differ from the game in the last digits. The XML of `unpack` keeps every digit.
- Manifest entries whose file is missing are dropped, with a warning.
- A manifest of `unpack --type` (see above): `pack` copies each resource with `"unpacked": false` from the source
  package as it is. The copy has the same stored bytes, the same compression label (also RefPack `0xFFFF`), the same
  Unknown2 and the same place in the order. It reads each chunk from the source package when it writes it to the
  output, and keeps one chunk at a time in memory: a pack that copied all 105,457 resources of the 754 MB
  `ClientFullBuild0.package` peaked at 236 MB.
- Before it reads a resource file, `pack` checks that the package at `sourceFullPath` exists and has the size and the
  SHA-256 of the manifest. If not, it stops with an error that names the file and `--source`, and it writes nothing.
  The hash and the copies read the file through one handle, and other programs cannot open it for writing while it is
  open on Windows. Linux and macOS do not stop them, so `pack` compares the length and the write time of the source
  again after it wrote the temporary file and before that file becomes the output. If they changed, or a chunk cannot
  be read (the file was cut or cannot be read), `pack` stops with an error that names the source, and it leaves no
  output and no temporary file.
- `pack --source <package>` reads the source from another place. That file must have the same size and SHA-256.
  `--source` with a manifest that needs no source is an error. An output that is the source package is refused.
- `pack` does not open a `sourceFullPath` that is a network or device path: one that starts with two separators, or
  a separator and `?` (`\\server\share\...`, `//server/share/...`, `\\?\...`, `\\.\...`, `\??\UNC\...`). An unpack folder can come from
  another person, and on Windows such a path makes the tool contact a server that the manifest chose, which can send
  your credentials. It also refuses a path that is not absolute on the system that packs. In both cases give the
  package with `--source`. So a package that was unpacked from a network share needs `--source` at `pack`. This check
  is on the text of the path and is the same on every system. A path that you give with `--source` is not restricted.
- A resource that was not unpacked is copied with its stored stream as it is, also a damaged zlib stream. `unpack`
  does not read it, so it gives no warning for it and `repaired-reads.txt` does not list it, and `pack` does not
  repair it.
- A resource that was not unpacked has no file, so you cannot drop it by deleting a file. To drop it, unpack its type
  too and delete its file.
- A file in `resources/` with the name that a full unpack gives a resource that was not unpacked takes the place of
  the copy: you extracted it, edited it and put it back. It counts as edited, keeps the place, the compression label
  and Unknown2 of the entry, and is compressed as an edited file with that label is (a RefPack label becomes ZLIB, as
  for every edited file). `pack` writes a `replaced:` line on stderr. The `.n` suffix picks the resource, as in the
  names of a full unpack: no suffix (or `.0`) is the first resource with the key in index order, `.1` the second, and
  so on. A suffix beyond the resources with the key adds the file as a duplicate, with a warning: that is how you add
  a wanted duplicate. When two files pick one resource (for example `x.bnry` and `x.bnry.bak`), the first in name
  order takes the place and the other is added as a duplicate, with a warning. Files of other keys are added as
  usual.
- `unpack --type` and a `pack` that copies read the source through one handle that does not share writing. So no
  other program may have the package open for writing (Windows refuses the open, and the error says to close that
  program or to copy the package and use the copy). A plain unpack opens the package so that others can still write
  it, and does not need this.
- A resource with no data place in the index (chunk offset `0xFFFFFFFF`) packs as an empty resource with the label of
  the manifest, as in a full unpack and pack.
- The output line counts the copies: `(... 0 dropped, 53895 copied from the source package)`.
- Packing an unchanged directory yields a package identical resource-for-resource to the original (`ts4tools compare` proves it), with one exception: RefPack (`0xFFFF`) resources are re-encoded as ZLIB (`0x5A42`) because, like legacy, TS4Tools has no RefPack compressor; `pack` warns and `compare` reports the label change. A ZLIB entry with equal sizes (see `GetResourceDataAsync` above) can also come back labelled `0x0000`, because the writer keeps zlib data only when it is smaller; `compare` reports that label change and the data is the same.
- An existing output package is refused unless `--force`; output goes to a temp file first. Manifest paths that escape the directory are rejected. File names may also use the legacy `S4_` export prefix.
- `--force` (on `unpack` and `pack`) allows overwriting existing output.

### scan

Classifies every resource in each package (or every `*.package` under a directory):

| class | meaning |
|---|---|
| `ok` | wrapper parsed it (and, with `--roundtrip`, re-serialized identical bytes). It does not say that the resource can be edited: a text resource whose bytes are not text is `ok`, and its setters refuse an edit (`TextResource.CanSetText`) |
| `unwrapped` | no wrapper registered for the type (raw only) |
| `unsupported-version` | `UnsupportedResourceVersionException` (newer than legacy) |
| `parse-error` | wrapper threw while parsing |
| `roundtrip-mismatch` | with `--roundtrip`, wrapper output differs from input. For a wrapper that returns its stored bytes until an edit (`TextResource`, and `RcolResource` for a resource with no chunk), the scan also runs the writer with no edit and compares its output. The detail then says "out of the writer" (or "writer threw"): the file is not damaged, but an edit of the resource changes more bytes than the edit. A text file in UTF-16 gives this result, because the writer writes UTF-8 |
| `empty` | zero-length resource (e.g. a `0xFFE0` deletion record); not a problem |
| `legacy-normalized` | with `--roundtrip`, the output differs only in a field that the legacy writer always recomputes (RCOL chunk index, STBL string data length, RMAP object length, the GEOM TGI offset that TS4 MorphMaker writes too small) and in nothing else; the file stores another value. The legacy writer is the one of s4pi, or the one of TS4 MorphMaker for the chunk index of a BOND in its header layout. Not a problem, not counted as `ok` |
| `repaired-read` | the stored zlib stream had a wrong checksum or was shorter than the index size (the missing bytes are zeros), and the wrapper handled the repaired data. The file is damaged. Replacing the resource, changing its compression label (`SetCompression`), or `unpack` then `pack`, stores the repaired data with a correct checksum; a save that does not touch the entry keeps the damaged stream. Not a problem for the exit code, not counted as `ok`. A resource with a problem keeps its class and gets the note in its detail. Types without a wrapper are not read, so they are not checked |

Exit code is 1 when any resource is `unwrapped`, `unsupported-version`, `parse-error` or `roundtrip-mismatch`, or a package fails to open (`empty`, `legacy-normalized` and `repaired-read` do not count). `--json f` and `--markdown f` write reports. The JSON report has `hasProblems` and `problemResources` at the top level and `problemResources` for each type; read these, and do not work out the problem classes from the class names, because a later version can add a class. `hasProblems` is the exit code: it is true when `problemResources` is above zero or `failedPackages` is not empty, so a gate on `problemResources` alone misses a package that failed to open. The detail of a `legacy-normalized` sample names the field (for example `STBL string data length`). `--parallel N` sets package-level parallelism, `--types 0x..` restricts types.
The console output and the reports of `scan` do not show the user profile folder: it is shown as `~` (on Windows `%USERPROFILE%`, which Explorer and `cmd` expand), and a Documents folder outside the profile as `{Documents}`. On Windows the short form of the profile folder (`C:\Users\JOHNSM~1` for `C:\Users\John Smith`) is hidden too. On every system the path that the profile folder leads to through a symbolic link or a junction is hidden too, with the same token: with `/home` a link to `/var/home` (Fedora Silverblue), `/var/home/<name>` shows as `~`, and on macOS a folder below `/var` also hides its `/private/var` form. The path that the Documents folder leads to is hidden in the same way: it shows as `{Documents}` when it is outside the profile, so with `~/Documents` a link to `/data/docs`, `/data/docs/x` shows as `{Documents}/x`. The tool does not read the file system for a folder whose path text is a network or device path (one that starts with two separators, or a separator and `?`). It does read a folder on a mounted share with a plain path, and a link that leads to a share, so a share that does not answer can delay the start of a command. When the tool cannot read a link (for example no permission), the path behind it is not hidden, and no warning says so. A combining mark after a folder name is part of the name, so `/home/jose` is not hidden in `/home/jose` followed by U+0301 (the folder `josé` of another account, in decomposed form). These forms stay as they are, because the tool compares text and knows only the profile of the user that runs it: a path through another link to the profile (`/tmp/alias/<name>` with `/tmp/alias` a link to `/home`, outside `scan`), another Unicode form (NFC or NFD) of a name on macOS, a percent-encoded file URI, a path in the escaped form of a JSON file (`\\` for `\`, `\u00E9` for a letter outside ASCII: the error of `pack` for a `manifest.json` that is not valid JSON can quote such a path from the file), a relative path, the account name as a folder name outside the profile and Documents folders (`D:\<name>\Mods`), the folder of another account, and the macOS form `/System/Volumes/Data/Users/<name>`. Look at a line before you paste it. A message shows each scanned path as the name that `roots` in the report has. Every line that a command writes to stderr (errors, warnings and progress) does the same, so you can paste it into an issue. The other output on stdout shows paths as they are, because scripts read it. No line that a command writes to stderr holds a raw control character (category Cc, for example CR, LF, TAB or ESC), a format character (category Cf, for example U+202E or U+200B) other than U+200C and U+200D, U+2028, U+2029 or a lone surrogate. A name, a path or a value from a file or the command line shows such a character as an escape: `\r`, `\n`, `\t`, `\uXXXX`, or `\UXXXXXXXX` above U+FFFF. So a name cannot start a false line or drive a terminal. The lines that can hold such a text are the `error:`, `warning:` and `note:` lines of every command, the `added:` and `replaced:` lines of `pack`, the tuning line of a refused `asm` edit, the lines of Blender's output that `blender` shows after an error, the `Extracted` line that `extract` writes to stderr when its file is standard output, and the `Wrote` line that `simdata update` writes to stderr. The other lines on stderr (for example the help that `ts4tools` with no argument writes, the line `Run 'ts4tools --help' for usage.`, the progress line of `scan` and the summary lines of `simdata`) hold only text of the tool and numbers. A backslash, U+200C and U+200D in a name stay as they are in most lines. A message that quotes or checks a value can show them in escaped form (`\\`, `\u200C`, `\u200D`). Two examples: `error: package not found: a\b`, and `error: --size must be draft or final: 'a\\b'`. The form is not part of the contract, so a script must not take a name from a line of stderr: it reads stdout, the `--json` output or the file system. When the tool cannot build its full list of folders to hide, it writes one `warning:` line on stderr at the start of the run, also with `scan --quiet`. The line says if that run hides only the plain form of the profile folder, or no folder. No known input causes this state, and the line asks you to report it. A profile folder that is a file system root (for example `HOME=/`) has nothing to hide, and it gives no warning when the tool can build its list. A tool of your own that uses `PathRedactor.Default` gets no sign of this state. `TS4Tools.Privacy.PathRedactor` (in `TS4Tools.Core`) does this replacement for your own tools: `PathRedactor.Default.Redact(text)` or `PathRedactor.Default.RedactMessage(exception)` gives the text without the profile folder of the user that runs the tool. The application uses it for its error text, and for a path in a status line or dialog that reports a failure. When two `scan` roots have the same name (`scan /a/Mods /b/Mods`), the second one gets the name `Mods#2`, a third one `Mods#3`, and so on, in command-line order. For a root name that ends in `.package`, the number goes before the extension: `scan /a/x.package /b/x.package` gives `x.package` and `x#2.package`. The token that the report uses for a hidden folder stands only for that folder: `~` on Linux and macOS, `%USERPROFILE%` on Windows, and `{Documents}` for a Documents folder outside the profile. A root that is a hidden folder gets its token in any command-line order, and a real folder whose name is the token gets a number: `scan /tmp/~` gives the root name `~#2`. This name is in `roots`, at the start of the package paths and in the messages. The report lists packages in the ordinal order of their paths, so the packages of `Mods#2` come before the packages of `Mods`. The JSON report has `rootDetails` right after `roots`: one object per root, in the same order, for example `{ "name": "Mods#2", "pathArguments": [2], "generatedName": true }`. `pathArguments` holds the positions of the paths that name this root. A position is 1-based among the path arguments, and options do not count. `generatedName` is true when `scan` added a number to the name. When a root has a generated name, the Markdown report states the numbering rule in one sentence. A root that is given two times is scanned once and listed once. Its `pathArguments` holds both positions, and `scan` writes one line on stderr for the path that it does not keep, also with `--quiet` and before the scan starts: `warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time` (`the same file` when the root is a package file). The line holds no typed path. `scan` decides from the file system if two arguments name one folder or file. `Mods` and `./Mods`, a symbolic link and its target, two letter cases on a file system that ignores case, and a Windows short name of an existing folder and its long name are one root. Two folders that differ only in letter case on a case-sensitive file system are two roots. The root keeps the first spelling that is a hidden folder, else the first spelling above a hidden folder, else the first spelling. So `scan /tmp/home-link ~` names the root `~`, and `scan /tmp/alias /home` (where `/tmp/alias` is a link to `/home`) keeps `/home`, so a package in the profile folder has a path that starts with `~/`. A root that is a symbolic link keeps its own name in `roots`, in the package paths and in the messages. The exception is a link to a hidden folder, which takes the folder's token. With `/tmp/p` a link to `/home/al`, `scan /tmp/p` names the root `~`. A hidden folder below a root that is a symbolic link shows as its token too: with `/tmp/alias` a link to `/home`, `scan /tmp/alias` gives `~/Mods/x.package`. Limits: a hard link to a package file counts as another file. When `scan` cannot list the parent folder of a root, it does not match another letter case of the root's name. When one root is below another root, a package goes to the deepest root that holds it, in any command-line order. So `scan /a /a/Mods` shows `/a/Mods/x.package` as `Mods/x.package`, in its package path and in its messages. A package file given as a root is the deepest root of that file: `scan /a /a/x.package` shows it as `x.package`.
`scripts/scan-unsupported.sh [gameDir]` runs a scan over the game install (read-only) and writes `docs/unsupported-resources.md`.

#### Game folders

`scan`, `scripts/scan-unsupported.sh` and the real-data tests (`TS4TOOLS_GAME_DIR`) take the folder that holds
`Data/` and `Delta/`. The layout below that folder is the same on Linux and macOS: `Data/Client/*.package`,
`Data/Simulation/*.package` and `Delta/<pack>/*.package`. The packs are in a different place on each system.

| Install | Base game folder | Packs |
|---|---|---|
| Linux, Steam | `<SteamLibrary>/steamapps/common/The Sims 4` | Subfolders of the base game folder: `EP01/`, `GP01/`, `SP01/`, `FP01/`, ... |
| macOS, EA app | `/Applications/EA Games/The Sims 4.app/Contents` | A separate folder: `/Applications/EA Games/The Sims 4 Packs/<pack>/` |

On Linux one scan of the base game folder covers the packs. On macOS, pass both folders:
`ts4tools scan "/Applications/EA Games/The Sims 4.app/Contents" "/Applications/EA Games/The Sims 4 Packs" --roundtrip`.
The real-data tests find the packs folder themselves: when `TS4TOOLS_GAME_DIR` is `<dir>/The Sims 4.app/Contents`,
they also read `<dir>/The Sims 4 Packs`. Set `TS4TOOLS_PACKS_DIR` for a packs folder in another place.
The macOS paths come from an install of game version 1.130 (2026-12-01): 2,618 packages in the base game folder and
2,598 in the packs folder.

The same key can be in more than one package of a game folder. The game reads the packages in the order of its
priority files, `Data/Client/Resource.cfg` and the `ResourceClient.cfg` of each pack: `ClipHeader.package` (priority
-15), then `ClientDeltaBuild*.package` (-20), then `ClientFullBuild*.package` (-30). The copy in the first package
wins. A delta build holds the current copy of a resource whose old copy is still in the full build.
`ts4tools blender` reads the packages of a folder in this order; within one priority it takes the ordinal order of the
path. The walk reports a folder that cannot be read, without a stop. It follows a link to a folder and reads each real
folder one time, so a link that leads back to a parent folder does not repeat the packages. This order is right for
clips, clip headers and rigs only, which is what `ts4tools blender` reads. The other packages have priorities of their
own in `Resource.cfg` (for example `thumbnails2.package` -30 and `thumbnails.package` -40), and the tool does not use
those. The rule is `GamePackages` in `TS4Tools.Core` (`src/TS4Tools.Core/FileTable/GamePackages.cs`). It is internal: the
command-line tool and `TS4Tools.Morphs` (`MorphRigs.FindAsync`) use it, and it is no library API.

### asm

`ts4tools asm` reads and edits animation state machines (resource type `0x02D5DF13`, tag `JAZZ`). A state machine tells
the game which clips to play: it has actors, parameters, states, connections between the states and, in each state, the
controllers that play a clip. `ts4tools asm --help` lists the actions, the options and the rules.

The resource has two forms, and `asm` reads both into the same model:

- XML text with an `ASM` root. The full builds of the base game, EP01, GP01 and SP01 and most mods use it.
- A binary form: the `DATA` container of SimData with a packed XML document (the structures `PackedXmlDocument`,
  `PackedXmlNode` and `PackedXmlAttribute`). All later packs and all delta builds use it, also for the state machines
  of the base game. It holds the same tree: element names, attributes and text are indexes into a string table, and
  equal subtrees are stored once. `PackedXml` in `TS4Tools.Wrappers` reads it.

`asm` does not write the binary form. An edit of a binary state machine writes it as XML, which the game reads for
this resource type. `ts4tools asm to-xml <path>... --output <folder>` writes each state machine of a package, a folder
or a file as XML. A resource of a package and a file with a name in the `_` form of `unpack` get the name of the key
(`<T>_<G>_<I>[.<n>].jazz`, where `.<n>` is the number of a second or later file of one key). Any other file keeps its
file name: a file with no key in its name, and a file with an S4S name. For a binary state machine, a line number in `check` is a line of that XML. A
delta build removes a resource with an entry that has no data; `asm` counts those and skips them.

`ts4tools asm graph <path>...` writes a state machine as a diagram in Mermaid text (a text format for diagrams that
GitHub, many Markdown viewers and https://mermaid.live draw). The diagram is a flowchart from left to right: `entry`,
one box for each state with the clips that its controllers play (four at most, then a count), `exit`, and one arrow
for each connection. A state that a connection names and that is not declared has a dashed border. Without
`--output`, the text goes to standard output and the paths must hold one state machine, or `--asm <name|key>` must
choose one. With `--output <folder>`, each state machine gets a file with the extension `.mmd`, named as `to-xml` names it
(`--force` overwrites). `--no-clips` leaves the clip names out. The diagram does not show the selectors that choose
between the clips of one state.

Actions that read. A `<path>` is a package, an unpack folder or one state machine file:

A folder is read as an unpack folder when it has a `resources/` folder, when a file name in it holds a key (the `_`
form or the S4S form), or when a file in it is, by its content, a state machine or tuning that names one (it has an `asm_key`). Any other folder is an error
with exit code 1, for each action that reads and each edit, as in `simdata check`. A folder of packages (a Mods
folder) then does not pass as a check that found nothing: give each package as a path. The error gives the number of
package files, as `simdata check` does (see "simdata check"). When the subfolders hold files whose names are keys (the
root of a Sims 4 Studio export, with one subfolder for each type), the error says so: give each subfolder. A folder
with no `resources/` folder that is read and also holds package files gets a `warning:` line with their number,
because its packages are not read. A `--clips` folder that holds no package file and no clip file gets a `warning:`
line too.

- `ts4tools asm list <path>... [--json]`: one line per state machine with its key, form, name and counts. `--json` adds
  the names of the actors, parameters, states, connections and clips.
- `ts4tools asm check <path>... [--clips <path>[,..]] [--json]`: reports each reference that does not resolve. It exits
  1 when there is an error, and 0 when there are only warnings and notes. In `--json`, a problem that belongs to
  states has a `states` array with their names (after `line` and `column`). A problem at a connection, an actor, a
  parameter or the root has no `states`. A problem in tuning (`ASM071`, `ASM072`) has `stateMachine`: the source of
  the state machine that the tuning was checked against. `source` is then the tuning resource.
  A resource of a package that cannot be read (stored data that is damaged or has an unknown compression) does not
  stop the check: a state machine gets `ASM001`, and any other resource gets one `warning:` line and is not checked
  as tuning. A run that takes the tuning from the cache writes the same warning.
- `ts4tools asm cache [--clear]`: prints the folder of the tuning cache, the number and size of its files, and
  whether the cache is in use. `--clear` removes the files. It takes no path. See "The tuning cache" below.

`check` reports these things:

- A connection that names a state that does not exist (`ASM010`), and a state that cannot be reached from `entry`
  (`ASM013`). `entry` and `exit` are built-in states that no file declares.
- A `target`, a `MapNamespace` or a `PostureManifest` that names an actor that does not exist (`ASM021`).
- A `ParameterSelector` that uses a parameter that is not declared (`ASM031`), and a `Choice` value that is not a label
  of its parameter (`ASM032`). The posture parameter `<actor>:posture` is built in.
- A `controller` expression that cannot be read (`ASM040`).
- With `--clips`: a clip that is in none of the given packages or folders and not in the checked paths (`ASM041`). Give
  the game folder. The game finds a clip (type `0x6B20C4F3`) by the FNV-64 hash of its lower-case name.
- Tuning that names a state (`begin_states`, `end_states`) or an actor (`actor_name`, `target_name`, ...) that the
  state machine of its `asm_key` does not have (`ASM071`, `ASM072`). This needs the tuning and the state machine in the
  checked paths. Tuning names a state machine by its instance. When two state machines of the checked paths have the
  same instance (a copy beside the original in an unpack folder, or the same key in two packages), `check` checks the
  tuning against each of them, as an edit of one of them does. The line of such a problem then ends with
  ` (state machine <source>)`, so that you can tell the two apart.

Each rule that is an error holds for all XML state machines of the game. A warning is a probable defect that some game
files have. The line of output is `<source>(<line>,<column>): <severity> <rule>: <message>`.

Actions that edit. The `<path>` is an unpack folder or one state machine file, and the files change in place. To edit a
package, `unpack` it, edit the folder and `pack` it:

- `ts4tools asm rename-state <path> <old> <new>`: the `State` elements and each `Connection`.
- `ts4tools asm rename-actor <path> <old> <new>`: the `Actor`, each `target`, `MapNamespace`, `PostureManifest`, the
  parameters `old:...` and the selectors that use them.
- `ts4tools asm replace-clip <path> <old> <new>`: each controller that plays `<old>`, in all state machines of the path.
  With `--clips`, a new clip that is not found is refused.
- `ts4tools asm connect <path> <from> <to>` and `ts4tools asm disconnect <path> <from> <to>`.
- `ts4tools asm clone-state <path> <state> <new> [--swap-clip <old>=<new>[,..]] [--set <attribute>=<value>[,..]]
  [--no-connections]`: copies a state with its declaration, its content and its connections (each `X -> state` gets a
  `X -> new`, each `state -> Y` a `new -> Y`). The copy gets new `unique_id` values. `--swap-clip` and `--set` change
  the copy only. To change more of the copy later, use `replace-clip --state <new>` or a `set-attr` of the batch
  script. Tuning does not change: name the new state in `begin_states` yourself.
- `ts4tools asm add-state <path> <new> --actor <actor> --clip <clip> [--from <state>[,..]] [--to <state>[,..]]`: adds
  a state that plays one clip on one actor. The new `State` takes its attributes from the last state of the file, and
  the new `Controller` is a copy of the first controller of the file (with its transitions) with the new target and
  clip. A file with no state or no controller gets the attributes that each one of the game has.
- `replace-clip` takes `--state <state>` to change the controllers of one state only.

A selector is the element of a state that chooses which clip plays. A `ParameterSelector` chooses by the value of a
parameter (for example `x:age`), a `PostureSelector` by the posture of an actor, a `RandomSelector` by chance. Each
has `Choice` elements, and a choice can hold a controller, another selector, or a `Reference` to content of another
choice (shared content). `ts4tools asm selectors <path>... [--asm <name|key>] [--state <state>] [--json]` lists the
selectors of each state with a number (`#n`) and, for each choice, its value and what it holds. It also lists the
controllers of each state that are not in a selector, with their number (`#n`, the position among all controllers of
the state) and `unique_id`: `controller #1 (unique_id 5): clip a_bow_x`. With `--json`, the output is an array with one
object for each state machine: `source`, `key`, `name` and `states`. A state machine that cannot be read has `source`,
`key` and `error`, with no `name` and no `states`, and the exit code is 1. A state has `name`, `controllers` and
`selectors`. A controller has `index`, `uniqueId`, `clip` (absent when the clip is not a name, for example a
parameter) and `expression` (the `controller` attribute). A selector has `index`, `kind`, `parameter`, `uniqueId`,
`depth` and `choices`. A choice has `index`, `value` or `weight`, `clips`, `references` (the `unique_id` values that
its `Reference` elements point at) and `nestedSelectors` (the `index` of each selector directly below it). `key` is
absent for a file whose name is not a resource key, `parameter` for a `RandomSelector`, and `uniqueId` for a selector
or a controller without an ID. A script reads this form, not the text.

- `ts4tools asm add-selector <path> <state> <parameter> [--values <value>[,..]]`: puts the content of a state into a
  new `ParameterSelector` with one choice for each label of the parameter, or for each of `--values`. Each choice
  holds a copy of the content with its own `unique_id` values, so the state plays as before until you change a choice.
  Each value of `--values` is one label. The option cannot make a choice with several labels (`child,teen`).
- `ts4tools asm add-choice <path> <state> <value> [--selector <selector>] [--like <choice>] [--clip <clip>]
  [--old-clip <clip>]`: adds a choice as a copy of `--like` (default: the last choice), with new `unique_id` values.
  `--clip` sets its clip. For a `RandomSelector`, `<value>` is the weight. A `<value>` can hold several labels with
  commas (`child,teen`), as game files do. The command refuses a label that a choice of the selector has already.
  When another choice plays the selector through a `Reference` (a shared selector), that choice first gets its own
  copy of the selector, so that only the place you name gets the new choice.
- `ts4tools asm set-choice-clip <path> <state> <choice> --clip <clip> [--selector <selector>] [--old-clip <clip>]`:
  plays another clip in one choice and in all below it. A `Reference` in the choice to content that plays the clip is
  first replaced by a copy of that content, so that no other choice changes. A `Reference` of another choice to
  content in this choice that plays the clip is replaced by a copy too, and that copy keeps the old clip. The same
  applies to a `Reference` to a selector that holds this choice (a shared selector): the other choice gets its own
  copy of the selector. The command follows a `Reference` in shared content too, so content behind two references
  also gets a copy. The output line gives the number of `Reference` elements that a copy replaced, because the file
  grows by these copies. When the choice plays the clip already, the command changes nothing. To change a clip in all
  places of a state, use `replace-clip --state`. `--old-clip` names the clip to replace when the choice plays more
  than one.
- `ts4tools asm remove-choice <path> <state> <choice> [--selector <selector>]`: removes a choice. It refuses the only
  choice of a selector, a choice that a `Reference` of another choice points into, and a choice of a selector that
  another choice plays through a `Reference`. The message names the state, the selector and the choice with the
  `Reference`. Run `unshare-choice` on that choice first. A `Reference` that is not in a choice has no such action:
  remove it, or replace it with its content by hand.
- `ts4tools asm unshare-choice <path> <state> <choice> [--selector <selector>]`: gives a choice its own copy of all
  content that it plays through a `Reference`. The choice plays the same as before, and no other choice changes.
- `ts4tools asm set-controller-clip <path> <state> <controller> --clip <clip> [--clips <path>[,..]]`: plays another
  clip in one controller of a state, and in nothing else. `<controller>` is its `unique_id` or `#n` (its position
  among all controllers of the state, from 1, also those in a selector). A `Reference` elsewhere that points at the
  controller, or at an element that holds it below the state (a shared selector), is first replaced by a copy that
  keeps the old clip; the output line gives the number of these copies. It refuses a controller that is not found
  (the message lists the controllers of the state), a `unique_id` that several controllers of the state have (use the
  number), and a controller whose clip is not a name (a clip from a parameter). When the controller plays the clip
  already, the command changes nothing. Example: `ts4tools asm set-controller-clip work/itch.jazz Itches 34 --clip
  Itchy_Fast` plays `Itchy_Fast` in the controller with `unique_id` 34 of the state `Itches`.
- `ts4tools asm remove-state <path> <state>`: removes the declaration and the body of a state, and each connection from
  it or to it, with the white space before each, so that the file keeps its style. The output gives the number of
  connections. It refuses `entry` and `exit`, a state that does not exist, and a state with content that a `Reference`
  in another state points at (the message names that state and the `unique_id`; remove that `Reference` first). A
  `Reference` inside the state goes with it. Tuning does not change: remove the name from `begin_states` yourself.
  Example: `ts4tools asm remove-state work/itch.jazz Itches` prints a line that ends with `removed state 'Itches'
  with 2 connection(s)`.
- `ts4tools asm add-actor <path> <name> <type>`: adds an `Actor` (`Sim`, `Object` or `Prop`) after the last one. It has
  `master` and `virtual` (as `false`) when another actor of the file has them. It refuses a name that exists, an empty
  name, a name with `:`, `,` or white space, and another type. Example: `ts4tools asm add-actor work/itch.jazz y Sim`.
- `ts4tools asm remove-actor <path> <name>`: removes an actor. It refuses an actor that does not exist, and one that is
  used: by a `target`, `MapNamespace`, `PostureManifest`, a parameter with the prefix `name:` or a selector on one. The
  message gives the number of places and the first one. Remove or change those first. Example: `ts4tools asm
  remove-actor work/itch.jazz y` is refused while the parameter `y:flag` exists.
- `ts4tools asm add-parameter <path> <name> <type> [--values <label>[,..]] [--default <value>]`: adds a `Parameter`
  (`enum`, `bool` or `string`) after the last one. An `enum` needs `--values` (no empty label, none two times); its
  default is the first label or `--default`. A `bool` gets `labels="true,false"` and the default `false` or `--default`
  (`true` or `false`). A `string` takes neither option. `--default` is used by this action only. Example: `ts4tools asm
  add-parameter work/itch.jazz y:mood enum --values happy,sad --default sad`.
- `ts4tools asm remove-parameter <path> <name>`: removes a parameter. It refuses one that does not exist, one that a
  selector uses, and one that a controller expression names as `{name}`.

`--selector` is the parameter of the selector, its `unique_id`, `random`, or `#n`. It is not needed when the state
has one selector. A `<choice>` is its full value (`child,teen` for a choice with two labels) or `#n`. A number (`#n`)
is a position, and an edit that adds or removes a choice can change the numbers. Run `asm selectors` again after
each edit before you use a number, or use the `unique_id` of the selector and the value of the choice, which do not
change. The value of a `PostureSelector` choice starts with a dash (`-stand-FullBody`), and the tool reads a word
that starts with a dash as an option. Give the options first, then `--`, then the path and the names:
`ts4tools asm set-choice-clip --clip a_sit_x -- <path> Wave -sit-FullBody`. `scripts/asm_batch.py` does this for you.
With `--clips`, `add-choice`, `set-choice-clip` and `set-controller-clip` refuse a clip
that is not found.

In an unpack folder, `rename-state` and `rename-actor` also change the tuning files that name the state machine.
Each edit reads the tuning files of the folder, so that an edit that leaves tuning behind is refused (see `--force`
below). `--no-tuning` stops the read: the tuning files are then not changed and not checked. When the path has more than one XML state machine, give `--asm <name|key|file name>` for
each action but `replace-clip` without `--state`. `--dry-run` reports the changes and writes nothing. An edit writes
one line for each file that it changes: `<source>: changed: <what>` (`would change` with `--dry-run`, and
` (binary form, written as XML)` after it for a state machine that was binary). The output texts that this section
quotes are that `<what>`, at the end of the line. The state machine editor shows the same text in its status line. Both
take the text from `AsmEditText`. The one exception is a rename: the editor shows the number of tuning values at the end
of the same line, and the command line writes one more line for each tuning file. An
edit that adds an error is not written, unless you give `--force`. The errors are those of the state machine and
ASM071 and ASM072 of the tuning files that name it: for example, `remove-state` is refused for a state that tuning
still names. With `--no-tuning`, only the errors of the state machine count.
When every added error comes from tuning, the refusal ends with one more line:
`error: <source>: these errors come from the tuning files of the folder. Change the tuning, or give --no-tuning to skip the check.`
When the added errors are of both kinds, the line says that the ASM071 and ASM072 errors come from the tuning
files. An edit that adds only state machine errors has no such line.

The tuning cache. To find the tuning of a state machine, the tool must read each file of the folder (or each
resource of a package) that can be tuning, and look for `asm_key` in it. The tool keeps the result in a cache, so
that the next `asm check` or edit on a source that did not change reads no tuning file. An edit then reads only the
files that it changes: the state machine, and for a rename the tuning files that name it.

- The cache is in the cache folder of the user: `%LOCALAPPDATA%\TS4Tools\Cache` on Windows,
  `~/Library/Caches/TS4Tools` on macOS, and `$XDG_CACHE_HOME/TS4Tools` or `~/.cache/TS4Tools` on Linux. The cache
  files are in its sub-folder `asm-tuning`, one for each folder or package, named by a hash of the path.
- The variable `TS4TOOLS_CACHE_DIR` names another folder (a full path). The value `off` turns the cache off: use it
  to find out if a result comes from the cache. For any other value the tool writes a warning and uses the default
  folder.
- The tool writes no cache file beside a package or into an unpack folder. So `pack` and `compare` never see one,
  and nothing is written into a game folder or a Mods folder.
- The cache is a speed-up only. It never changes a result, also not the warnings of a run. A record of a loose
  file is used only while the file has the same length and the same write time. The records of a package are used
  only while the package file has the same length and the same write time. A file that changed is read again, and
  only that file. A package that changed is read again in full.
- A file that changed in the last 2 seconds gets no record, because a file system stores a write time in steps. The
  next run reads such a file again.
- A record holds what the tool read, not the bytes. So each cache file names the build of the tool and the rules
  that made it (the tuning fields that give a state or an actor name, and the size limit). A cache file of another
  build is ignored: the first run after an update of the tool reads each source again. Two builds of the tool that
  use one cache folder (a release and a build from source) do not share records: each one writes the file again.
- A cache file that is missing, damaged, or of another format version is ignored and written again. A cache folder
  that cannot be written is no error: the tool then reads the tuning on each run.
- A source with more records than fit into 64 MB (about 400,000 loose files) gets no cache file.
- `ts4tools asm cache` prints three lines: `Cache folder:`, `Cache files:` with their number and size, and
  `Cache state:`. The state is `in use`, `not in use, the folder cannot be written (<reason>)`, or `off`.
  `ts4tools asm cache --clear` removes the files. A cache file that was not used for 90 days is removed when the
  tool writes another one. The cache files hold 256 MB together at most: above that, the tool removes the files
  that were not used for the longest time.
- A run that reads no tuning does not use the cache: `list`, `to-xml`, `graph`, `selectors`, an edit with
  `--no-tuning`, and an edit of one state machine file.

An edit changes only the attribute values that it names. All other bytes of the file stay: the byte order mark, the
XML declaration, line ends, quotes and `<X/>` or `<X />`. The data of the authoring tool (`SwingPrivate`, in some
game files) is not read by the game, and `asm` does not check or change it.

The library has the same functions for your own tools, all in `TS4Tools.Wrappers`:

- `AsmDocument`: the model and the edits, with `AsmSelector`, `AsmChoice` and `AsmChoiceEdit` for the selector edits
  (`AsmControllerEdit` for `SetControllerClip`).
  `ControllersOf(state)` gives the controllers of a state as `AsmStateController`. `SetControllerClip`, `RemoveState`,
  `AddActor`, `RemoveActor`, `AddParameter` and `RemoveParameter` are the edits of the actions with the same names.
  `ReferenceTargets` gives the elements that a `Reference` points at, `ReferencesTo` the references that point at an
  element, `IsEditorData` tells the `SwingPrivate` element, and `ClipInstancesOf` gives the two instance IDs that a clip
  of a name can have. An edit that it refuses throws `AsmEditException` and leaves the document as it was.
- `AsmEditText`: the status text of each edit, built from the arguments and the result of the library edit. The command
  line and the editor both use it, so the two say the same about the same edit.
- `AsmGraph` and `AsmGraphOptions`: the diagram. `AsmGraph.ControllersOf` gives the controllers of a state, and
  `AsmGraph.ClipsOf` the clips that they play.
- `AsmValidator`: the rules. `Validate(document, options)` checks one state machine. `Validate(document, tuning,
  instance)` adds ASM071 and ASM072 of the tuning that names that instance. `Errors(document, tuning, instance)`
  gives the errors of both as `rule: message`: the command line (`--force`) and the editor ("Save anyway") compare
  that list before and after an edit. `TuningFindings(document, tuning, instance)` gives ASM071 and ASM072 alone,
  each with its tuning resource: `asm check` uses it. Use these and do not join the checks by hand.
- `AsmTuningReference`: the references from tuning. `AsmTuningNames` holds the state and actor names of one
  reference without the XML. `AsmTuningNames.Validate` is the one place that decides ASM071 and ASM072, and
  `AsmTuningNames.IsFor` the one test for "this `asm_key` names that state machine".
- `AsmTuningFile`: a tuning file, with its references and the rename of a state or an actor in them.
  `CanBeTuning(key, size)` is the rule for which resources the tool reads to find tuning.
  `ReadDataAsync(package, entry, redactor)` reads one such resource of a package and gives its data, or the
  message of a read that failed because the stored data is damaged. The command line and the editor both read
  through it, so that their cache records agree.
- `IAsmTuning`: tuning as the checks take it. `AsmTuningFile` is the form with the XML, and `AsmTuningSummary` the
  form without it, which the cache gives.
- `AsmTuningCache`: the tuning cache. `new AsmTuningCache(AsmTuningCache.DefaultFolder())` is the cache of the
  user, and `AsmTuningCache.None` holds nothing. `OpenFolder(folder)` gives the records of a folder of loose files
  (`Look` at a file before you read it, `Set`, `Save`), and `OpenPackage(package)` those of the file of an open
  package (`HasTuning`, `TuningOf`, `UnreadableMessageOf`, `SetTuning`, and the same for the clip names, `Save`).
  For a package, the cache asks the package for proof that its index is the index of the file
  (`DbpfPackage.TrustedFileStamp()` in `TS4Tools.Core`), so it gives and stores nothing for a file that changed or
  was replaced while the package was open.
- `StyledXml`: an `XDocument` that is written back in the style it was read in.

The app edits a state machine in a window. Select the resource and use Edit > Viewer Tools > "State Machine
Editor...". One resource has one editing window: the command on a resource that is open brings that window to the
front. The window shows the diagram, the content of the selected state and the problems that `asm check` reports, and
it shows the text in the editor, also text that is not committed. When the main window holds a change of the resource
that is not committed (text in the editor, or a change that is not saved to the package), the window is for viewing
only, says why, and offers no edit.

What the window edits. Each edit calls the library operation that the command line calls, so both give the same
result. Each edit shows the same status text as the command line, because both take it from `AsmEditText`. The one
exception is a rename: the editor ends the line with `, N tuning value(s)`, where the command line writes one line for
each tuning file. The edits:

- Connections: add (a button, the menu "Connect to...", or a drag from the handle of a state box to another box) and
  remove (the right-click menu of a connection, or Delete).
- States: add (one actor and one clip), clone, rename and remove.
- Clips: set the clip of one choice or of one controller ("Set clip..."), and replace a clip in the whole document
  ("Replace clip..." in the top row) or in one state ("Replace clip..." in the menu and in the header of the state), as
  `replace-clip` and `replace-clip --state` do. When a choice plays more than one clip (a controller for each actor,
  or a clip through a `Reference`), "Set clip..." first asks which clip to replace, as `--old-clip` does. "+ Choice"
  with a clip asks the same when the choice that it copies plays more than one clip.
- Selectors: put the content of a state into a selector on a parameter, add a choice, remove a choice, and give a
  choice its own copy of shared content ("Own copy").
- Actors: add, rename and remove. Parameters: add and remove.

The window has no edit of other attributes of a controller, of transitions or of tuning (but see the rename below).
The text editor of the main window is for those. Edits that copy shared content need no question, because undo takes
them back.

Undo and redo: Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z. They hold the bytes of the document and of the tuning that an edit
changed, so each step comes back exactly. The window keeps the last 100 steps. A new edit clears redo. An edit that the
library refuses shows its message and changes nothing.

Where a save goes. The window decides one time, when it opens, which kind of package holds the state machine:

- A game package: the file is below the game folder (the setting `GameInstallFolder`, or the game that the tool
  finds, with the macOS packs folder), or a folder above it holds `Data/Client/ClientFullBuild0.package`, or is named
  `The Sims 4 Packs`, or the package is open read-only. The window never writes into a game package. The save command
  is "Save as override": it asks for a package file, new or existing, writes the state machine into it as XML under
  the same key (type, group, instance), asks before it replaces a resource that the file holds, and refuses a file in
  the game folder. A second save goes to the same file with no question: the window does not ask again about the
  resources that it wrote into that file, only about one that it did not write there. A chosen file that is not a
  package is refused with a message, and the window asks for a file again at the next save.
- A mod package: every other package. The save command is "Save". It puts the state machine into the open package, as
  the other editors do (the resource is marked as edited and the preview shows it), and the Save of the main window
  writes the file. "Save as override" is in the window for a mod package too, for a copy that leaves the mod alone.
  When the chosen file is the file of the open package, the window does the normal Save.

A state machine is always written as XML, also one that was binary. A save looks at the resource first: when its
bytes are not the bytes that the window read, something else changed it, and the window asks (overwrite, save as
override, cancel). A save that adds an error that the document did not have at open is refused, with the list and
a button "Save anyway"; this is the rule of `--force`, with the same errors: those of the state machine, and
ASM071 and ASM072 of the tuning. A package that is not open any more gets no Save: the window says
so and offers "Save as override". Closing the window with edits that are not saved asks (save, discard, cancel), and so
does closing the application. While the main window closes a package or itself, the editors that it holds take no
edit, undo or save, and say why in the status line.

The limit of the test for a game package: it looks at the path and at its real place, each link followed. A hard link
in a Mods folder that points at a game package has a path and a place that are both in the Mods folder, so it counts
as a mod package, and a save writes through it into the game file. A symbolic link and a normal copy are handled.
Do not hard link a game package into a Mods folder.

Tuning. When the window opens a mod package, it reads in the background each resource of the package that can be
tuning (the resources that the command line reads: not a state machine or a clip, up to the size limit of the tuning
check) and keeps those that name this state machine. It keeps the result in the tuning cache of the command line
(see "The tuning cache"), with the clip names of the package. The next window on a package file that did not change
then reads only the tuning resources that name its state machine, and no clip. A resource that has a change in
memory that is not saved is always read from memory, and a package with such changes writes no cache. A package
that was saved less than 2 seconds ago gets no cache at that open. The next open after that writes it.
The window is usable at once. The checker then
reports `ASM071` (a state that the state machine does not have) and `ASM072` (an actor) for that tuning after each edit,
so a remove of a state that tuning names adds an error, and a save is refused unless you choose "Save anyway". A rename
of a state or an actor also changes that tuning, as `rename-state` and `rename-actor` do for a folder, and the status
line gives the number of tuning values that changed. Undo takes back the state machine and the tuning together. A rename
before the read has ended is refused with a message: try again. The tuning of a game package is in other packages, and
the window does not read it, so ASM071 and ASM072 do not cover game tuning. In a game package only, a rename or a
remove of a state or an actor asks first, because game tuning that names it will not follow; in a mod package these
edits do not ask. A line beside the note of the problems says that the tuning of the package is being read, until the
read ends, and for a game package that the tuning of the game is not checked.

A save into the open package writes the state machine and each tuning resource that differs from what the package
holds, in one step. A save as override writes the state machine and each tuning resource that differs from the package
as opened or from what the package holds now, so the override package is complete also after an undo that follows a
save into the package. `AsmEditSession` (a type of the application, in `TS4Tools.UI`, not of the library) gives these
with `ChangedTuning()` and `TuningForOverride()`, and `DiffersFromPackage` tells whether a Save has anything to write.
`CaptureForSave()` gives the bytes that a save writes, and `MarkSaved(AsmSaveBytes written, bool intoPackage)` moves
the baselines to those bytes when the save ends: a save as override changes the unsaved mark (the star in the title)
but not what the package holds. While a save runs, the window takes no edit, undo or redo, the save commands are not
available, and a close of the window waits for the save. When the read of the tuning of the package fails, a line
says so, and a rename or a remove of a state or an actor asks first, as in a game package.

Clip picker. "Set clip..." and the clip field of a new state open a picker with a search field and a list. The list
holds the clips that this state machine plays and the clip names of the open package, read from its clip resources. For
a game package the list holds only the clips that the state machine plays, because the window does not read the clips of
the game (about 50,000). You can type a name that is not in the list. Beside the field the picker says where the
name was found: in this package, in the game with its pack, or nowhere. A name found nowhere can still be used, and the
checker reports it.

The window checks each clip in the open package and in the installed game. A clip that is in neither is a warning.

The setting `GameInstallFolder` tells the window where the game is. In the settings dialog it is the row "Game folder".
The folder must be a full path and must hold `Data/Client/ClientFullBuild0.package`, the same test as for a game that
the tool finds. A folder that ends in `.app` (macOS) stands for its `Contents` folder. The window reads all
`*.package` files below that folder. It follows a link to a folder, because a pack can be on another disk behind a
link. It reads each folder one time, so a link back into the game folder does not repeat files. On macOS it also reads
the packs folder beside the app (see "Game folders"). When the folder of the setting is not the game, the window does
not use another folder: the line above the problems says that the folder is not the game.

When the setting is empty, the tool looks for The Sims 4 with `GameInstallLocator.Find()` (`TS4Tools.Core`). The order
is: the variable `TS4TOOLS_GAME_DIR`, the Steam libraries (also a library on another disk, from Steam's
`libraryfolders.vdf`), the EA app entry in the Windows registry, and the default folders. When the variable names a
folder that is not the game, the tool does not look further, and the line above the problems names the variable. The
variable must name the folder that holds `Data`: the tool does not map `.app` to `Contents` for it, as it does for the
setting. On macOS the default folders are `/Applications/The Sims 4.app` and `~/Applications/The Sims 4.app`. An EA
app install in `/Applications/EA Games` (see "Game folders") is not among them, so it needs the setting or the
variable.

The line above the problems says how the scan ended: the game folder with the number of package files and clips, the
game was not found, the named folder is not the game, or the scan failed with its reason. A scan that reads no clip
counts as failed, not as a check of the game. An error in the scan also gets one entry in the crash log of the
application. Until the scan ends, and in each case but the first, the window checks the clips in the open package
only, and a missing clip is a note.

A scan that found the game and read each package file is kept, and the next windows use it. Each other result is not
kept, so the next window scans again. That includes a scan that could not read some package files or folders: the note
gives their number. A package file that is never readable therefore makes each window scan again (about one to two seconds
in the background for a full install). A changed game folder applies to the next window. A window that is open keeps
its result.

#### Batch edits: `scripts/asm_batch.py`

`python3 scripts/asm_batch.py <folder> <edits.json> [--dry-run] [--diff] [--clips <path>[,..]]` applies a list of edits
to the state machines of an unpack folder. It needs Python 3.7 or later, `lxml` (`pip install lxml`) and a `ts4tools`
executable (`--ts4tools <path>`, the `TS4TOOLS` variable, `PATH`, or a build of the checkout).

```json
[
  {"op": "replace-clip", "old": "a_old_x", "new": "a_new_x"},
  {"op": "rename-state", "asm": "My_ASM", "old": "Wave", "new": "Greet"},
  {"op": "clone-state", "asm": "My_ASM", "source": "Greet", "new": "GreetFast",
   "swap-clips": {"a_greet_x": "a_greet_fast_x"}, "set": {"skippable": "true"}},
  {"op": "set-attr", "asm": "My_ASM", "select": "./State[@name='GreetFast']//Controller", "attr": "timescale", "value": "2"},
  {"op": "add-state", "asm": "My_ASM", "name": "Bow", "actor": "x", "clip": "a_bow_x", "from": ["Greet"], "to": ["exit"]},
  {"op": "add-selector", "asm": "My_ASM", "state": "Bow", "parameter": "x:age", "values": ["child", "adult"]},
  {"op": "set-choice-clip", "asm": "My_ASM", "state": "Bow", "choice": "child", "clip": "c_bow_x"},
  {"op": "add-choice", "asm": "My_ASM", "state": "Bow", "value": "teen", "like": "adult", "clip": "t_bow_x"},
  {"op": "set-controller-clip", "asm": "My_ASM", "state": "Greet", "controller": "#1", "clip": "a_greet_big_x"},
  {"op": "remove-state", "asm": "My_ASM", "state": "GreetFast"},
  {"op": "add-actor", "asm": "My_ASM", "name": "y", "type": "Sim"},
  {"op": "add-parameter", "asm": "My_ASM", "name": "y:mood", "type": "enum", "labels": ["happy", "sad"], "default": "happy"},
  {"op": "set-attr", "asm": "My_*", "select": ".//Controller[@target='x']", "attr": "mask", "value": "UpperBody"},
  {"op": "set-attr", "select": ".//Controller", "attr": "controller", "pattern": "loop_count=#1", "replace": "loop_count=#2"},
  {"op": "remove", "asm": "My_ASM", "select": "./State/description"}
]
```

`replace-clip`, `rename-state`, `rename-actor`, `connect`, `disconnect`, `clone-state`, `add-state`, `add-selector`,
`add-choice`, `set-choice-clip`, `remove-choice`, `unshare-choice`, `set-controller-clip`, `remove-state`, `add-actor`,
`remove-actor`, `add-parameter` and `remove-parameter` are made by `ts4tools asm`. The script gives each of them
but the two renames `--no-tuning`: its own check before and after the batch judges the tuning errors (ASM071, ASM072)
one time for the whole batch, and its `--force` applies there. So a batch can remove a state that tuning names and
add it again.
The script gives the tool a tuning cache folder of its own, inside the temporary folder of the batch
(`TS4TOOLS_CACHE_DIR`), so a batch leaves nothing in the cache of the user.
`python3 -m unittest discover -s scripts/tests` tests the command lines that the script builds. `set-attr` and
`remove` are made with lxml on the elements that the XPath expression `select` gives. `asm` is a pattern for the name
of the state machine with `*` and `?`. `--edit-module <file.py>` calls your function `edit(asm, name, path)` for each
state machine, for an edit that needs code.

The script edits state machines in the XML form. For a binary one, write its XML with `ts4tools asm to-xml` and put
that file in the folder first.

The script works on a copy. It runs `ts4tools asm check` before and after the edits, and it copies the changed files
back only when the edits add no error. With `--clips`, a clip that the edits add and that is not found counts as an
error too. An edit that selects or changes nothing stops the batch, because it is probably a mistake in the list.

### simdata check

`ts4tools simdata check <path>... [--json] [--all]` lists the SimData values that differ from the tuning XML of the
same instance. A mod that changes a tuning and keeps an old SimData gives such a difference. The game reads the
SimData, so the change of the tuning does not take effect. The command only reads. `ts4tools simdata --help` gives the
full rules and wins over this section if they disagree.

What it reads:

- A `<path>` is a package, an unpack folder, or a file whose name is a key. In an unpack folder, the files in
  `resources/` can have names in the `_` form or the S4S form, and SimData can be binary or S4S XML. All files that you
  give on their own form one input. A folder with no `resources/` folder in which no file name holds a key is an error,
  so a folder of packages (a Mods folder) does not pass as a check that found nothing: give each package as a path. The
  packages of a Mods folder lie in subfolders too, so use
  `find Mods -iname '*.package' -exec ts4tools simdata check {} +`.
  The error gives the number of package files in the folder and its subfolders, 5 levels deep. It says "or more"
  when the count can be too low: it stops at 1,000 package files or after 100,000 files and folders, and it leaves out a
  deeper folder, a link to a folder and a folder that it cannot read. When such a search finds no package file, the
  error gives no number and says that the search did not read all of the folder. When the subfolders of the folder
  hold files whose names are keys (the root of a Sims 4 Studio export, with one subfolder for each type), the error
  says so: give each subfolder as a path.
- A folder with no `resources/` folder in which a file name holds a key is read as an unpack folder, and its package
  files are not read. When it holds package files (also in its subfolders), a `warning:` line gives their number, and
  the warning counts in the summary. A package beside a `resources/` folder gives no warning: it is the output of
  `pack`.
- Each SimData (type `0x545AC67A`) pairs with the tuning of the same instance in the same input. The tuning is a tuning
  file or the combined tuning (`0x62E94D38`) of a game package. The check expands the shared nodes of combined tuning.
- The group of a SimData is the FNV-24 hash of the instance type of its tuning (`buff` gives `0x0017E8F6`). When more
  than one tuning has the instance, the group chooses. A group that is not that hash gives a `warning:` line.
- The SimData of module tuning (group `0x006CA304`) pairs with the class of the name of its table, for example
  `ui.ui_tuning.UiTuning` in the module `ui.ui_tuning`.
- A resource of a type other than `0x03B33DDF` (a module tuning file) and `0x62E94D38` (combined tuning) is a tuning
  file when it is XML in UTF-8 or UTF-16, of at most 32 MiB, whose first element is `<I>` or `<M>`. The text before
  that element (a declaration, comments) can have any length. Other data of such a type with the instance of a
  SimData is left out with no message: an image, XML with another first element, a tuning in UTF-32. The SimData then
  counts as one with no tuning, and `--all` gives its `note:` line. Up to 0.7.0 a tuning of such a type in UTF-16,
  and one whose first element starts after the first 4 KiB, were left out with no message too. The game data and
  708 mod packages of December 2026 hold no tuning of those two forms, so the results for them did not change. A
  resource of type `0x03B33DDF` or `0x62E94D38` is tuning by its type: the test of the encoding and of the first
  element is not made for it.
- A tuning in UTF-16 whose XML declaration names another encoding is an error for its SimData: `The tuning is in
  UTF-16, and its XML declaration names the encoding utf-8. The game does not read such a file. Change the
  declaration to encoding="utf-16", or save the file as UTF-8.` An editor that saves a tuning as UTF-16 ("Unicode")
  makes such a file, because it keeps the declaration. A test in the game showed that the game does not load such
  a tuning.
- A package does not see the tuning of another package. The check does not read the game when you check a mod.

What it compares:

- Only the tunables that the tuning states. It finds each column by its name in the schema of the SimData.
- Numbers, booleans, strings, localization keys (32 bits) and floats. Floats must be equal as 32-bit floats, with no
  tolerance. A negative number agrees with the same bits in an unsigned column (-1 and 4294967295 in a 32-bit
  column), but a number outside the range of the column never agrees.
- References. A name in a `TableSetReference` or a `UInt64` column is the FNV-64 hash of the lower-case name.
- Resource keys with the same instance, in the type and group forms that the game data has (for example a tuning
  `2f7d0004:00000000:<i>` and a SimData `00B2D882-00000000-<i>`).
- Variants by the FNV-32 hash of the lower-case option, with their value. An optional value in both forms: as a
  variant, and flattened into the column.
- Tuples by column name, and lists as multisets. The same items in another order are not a difference. `--all`
  lists such a list as an `order only` note, because the game itself ships lists in another order. When only cells
  that the check does not judge (an enum key, for example) allow the new order, the list is not judged (type
  `Vector order`).
- A list with other items gives `differ` lines for each tuning item that matches no SimData item. That item is
  compared with a SimData item that is left over, in order, under `path[n]`, where n is the place of the item in the
  tuning, and each cell of it that differs is one line. So an item with two changed columns gives two lines
  (`l[0].k` and `l[0].v`), and the number of lines is not the number of items. For example, tuning `[1,2,4]`
  against SimData `[2,3,1]` gives `nums[2] tuning=4 simdata=3`. Only when an item
  moved on a guess (an enum key, for example) and other items found no match, the list is one difference of type
  `Vector items`, with the SimData value `(no order of the items agrees)`.
- The name of the instance against the name of the tuning (path `(name)`).

What it does not judge. It counts each such cell in the summary, and `--all` lists it as a `note:` line with the
reason:

- Enum values. The tuning holds a name and the SimData holds a number, and the check does not know the numbers.
- Defaults. The tuning does not state the tunable, or it holds `<T/>`. The check does not know the defaults of the
  game scripts.
- A tuning with another shape than the column, a resource key in a form that the game data does not have, a value
  that it cannot read, and a list with too many items in another place to match.
- A value that it cannot read is never a difference. A path, a tuning or a SimData that cannot be read gives one
  `error:` line, and the check goes on with the others. A path that names the same folder or file as an earlier path
  is checked one time, and a `warning:` line says so.

Output. Each difference is one line on stdout:

```
differ <source> <tuning name> <column path> tuning=<value> simdata=<value>
```

The source is the file, or `<package>:<T>:<G>:<I>`. In each part, a backslash is written as `\\`, and a line end, a
tab and other control or format characters as `\r`, `\n`, `\t`, `\uXXXX`, or `\UXXXXXXXX` above U+FFFF. A part with a
space, a `"` or a `=` is in double quotes, and each `"` in it is written as `\"`. Paths on `error:` and `warning:`
lines follow the same rule, after the profile folder is hidden. A path has column names joined by `.`, `[n]` for item
n of a list in the tuning, and `/option` for the value of a variant. The summary on stderr counts the compared cells,
the differences, the lists in another order and the cells that were not judged, by reason. `--json` writes
`{"findings": [...], "summary": {...}}` on stdout. A finding has `status` (`differ`, `error`, `warning`,
`unread-module-tuning`, and with `--all` also `order-only`, `not-judged`, `no-tuning`), `source`, `key`, `tuningSource`, `tuningKey`, `instance`,
`tuning`, `path`, `type`, `reason`, `tuningValue`, `simDataValue`, and `text` for an error, a warning or an
`unread-module-tuning` finding. `source` and
`tuningSource` hold the path of a file as it is, because a script opens it: for a resource of a package, the package
path. `key` and `tuningKey` hold the keys of the SimData and of the resource that holds the tuning (a tuning file, or
the combined tuning of a game package). For a file of an unpack folder or a loose file, they are the keys that the file
names give. For the error of a combined tuning that cannot be read, `key` is the key of that combined tuning. For an
`unread-module-tuning` finding, `source` and `key` are the path and the key of the module tuning file, not of a
SimData, and `text` is the reason. The text lines show the package and the key in one part, `<package>:<key>`, and the JSON has them in two
fields. `text` hides the profile folder, as the lines on stderr do. A field
with no value is left out: an error of a path has only `status`, `source` and `text`, and only a `not-judged` finding
has `reason`. An error finding of a SimData has `unreadModuleTuning` only when its reason is module tuning that cannot
be read (see "Limits"). The summary has `complete`: false when the run stopped (cancelled or failed), and the document is still
valid JSON. Exit code 1 means a difference, or a path or resource that cannot be read.

Limits:

- It does not judge enums or defaults, so a difference there is not found.
- The multiset comparison hides a list that a mod reordered on purpose.
- An item that states no value for a column (a default) can pair with any value of that column. So a difference in
  such a column can show as order only.
- A list of very many wide items can end as "too complex": the comparison of one SimData stops at a step limit
  (`SimDataTuningCheck.MaxSteps`) and gives an `error:` line.
- It does not read the game, so a mod SimData whose tuning is in the game, or in another package, has no tuning.
- When a module tuning file (type `0x03B33DDF`) of the input cannot be read (for example an XML error, a root that is
  not `<I>` or `<M>`, or a file over the size limit), a SimData gets an `error:` line that names the file when no instance tuning (a
  tuning that is not a module) has its instance and it has a name of the form `module.Class` that no tuning that was
  read states, because its class can be in that file. Each such
  SimData gets the line, so `simdata update` writes nothing then, or the other SimData with `--partial`. The reason
  is written one time, in an `error:` line of the file before the first of those SimData:
  `error: <file>: the module tuning cannot be read, so its classes are not known: <reason>`. The line of a SimData
  names the file only: `error: <SimData>: the module tuning <file> cannot be read`. When several module tuning files
  cannot be read, each one gets its line, and the line of a SimData is
  `error: <SimData>: 2 module tuning files cannot be read (the first is <file>)`. The summary counts the
  SimData, not the lines of the files. With `--json` each file is one finding with the status
  `unread-module-tuning`, before the first of those SimData: it has `source` (a path that a script opens), `key` and
  `text` (the reason). The error finding of each such SimData keeps the full text in `text`, and it has the number of
  the files in `unreadModuleTuning`. `errors` of the summary counts the findings with the status `error`.
- On the game data of December 2026 (game version 1.130.87.1020, 417 `Simulation*.package` files, each one input) it
  found no difference and no error in 208,579 pairs. It compared 1,624,127 cells and did not judge 1,148,090. The real-data test
  `SimDataTuningCheckRealDataTests` runs this check. Nothing that the command reports was checked in the game.

In the library, `SimDataCheckInput` (in `TS4Tools.Wrappers`) takes the resources of one input and gives one
`SimDataPairResult` for each SimData. `SimDataTuningCheck.Compare` compares one SimData with the tuning instances
that `TuningXml.Read` or `TuningXml.ReadCombined` gives. The JSON `source` and `tuningSource` are `SimDataFile` and
`TuningFile` of the result, and the JSON `key` and `tuningKey` are `SimDataKey` and `TuningKey`. `SimDataSource` and
`TuningSource` are the names in the text lines.
An error result whose reason is module tuning that cannot be read has each such file of the input, with its reason,
in `UnreadModuleTuning` (the JSON findings with the status `unread-module-tuning`), so a caller that shows many
results can give each reason one time: `SimDataUnreadModuleTuningSet.AddNew` gives the files of a result that the
caller did not show yet. A `SimDataUnreadModuleTuning` object is one resource, and it is equal only to itself: a
package can hold two resources with one key, which are two files with the same name. The results of one call of
`CheckAsync` or `UpdateAsync` share the objects, and another call makes new ones, so use one set for the results of
one call for each input. The list is empty for every other result. `TuningFile` and `TuningKey` are null for such a result, because
no tuning paired. `Error` still holds the full text (`SimDataUnreadModuleTuning.ErrorOf`), and
`SimDataUnreadModuleTuning.ShortErrorOf` gives the short text of the command.

`SimDataCheckInput.CanBeTuning(key, data)` says if the check takes a resource as tuning. It is the one rule for that
question. The check uses it for each resource that it reads to find tuning: each combined tuning, each module tuning
file that it reads, and each other resource that has the instance of a SimData. A combined tuning (type `0x62E94D38`)
and a module tuning file (type `0x03B33DDF`) are tuning by their type. A resource of another type is tuning when it
has at most `TuningXml.MaxTuningFileSize` bytes (32 MiB) and starts like tuning (`TuningXml.LooksLikeTuning`): XML
in UTF-8 or UTF-16 whose first element is `<I>` or `<M>`. UTF-16 is found by its byte order mark, or with no mark by
a zero byte in its first two bytes. A comment before the first element can have any length. The rule follows the parser of the
game: the scripts of the game read a tuning with `ElementTree.parse` (expat 2.2.4), which reads UTF-8 and UTF-16 and
has no such limit. The two differ in these known cases. `CanBeTuning` is true for UTF-16 data whose XML declaration
names another encoding, which the parser of the game refuses: `TuningXml.Read` then refuses it with an error that
says so. It is false for a document type declaration that holds a `>` (an internal subset with a declaration in
it), which the parser of the game reads and `TuningXml.Read` refuses. It does not read the XML declaration, so it is
also true for data in UTF-8 whose declaration names another encoding (`utf-16`, for example, which the parser of
the game and `TuningXml.Read` both refuse). A tuning in UTF-32 of a type other than those two is left out with no error:
the parser of the game has no UTF-32. A SimData and
empty data are not tuning. Call it when your code must know if data that was written is tuning for the check. Do not
repeat the rule in your code. The method judges one key with one data, so it does not find every change that can
change a result of the check. Your code must handle three cases itself: a change of a SimData, a delete, and new data
that is not tuning in the place of data that was tuning. The application handles all three (see "simdata update").

### simdata update

`ts4tools simdata update <path>... [--output <new.package>] [--dry-run] [--partial] [--key <key>[,<key>..]] [--force]
[--json]` writes the values of the tuning into the SimData, where `simdata check` finds a difference. Use it after you
change a tuning, so that the SimData that the game reads has the new value. `ts4tools simdata --help` gives the full
rules and wins over this section if they disagree. The application has the same update for each SimData in Tools >
Update SimData from Tuning, with a review of each value before it writes. It writes each SimData on its own, so one
that cannot be written does not stop the others. It checks the SimData after a commit of tuning or of a SimData.
A commit can also put data that the check does not read as tuning in the place of a tuning: empty data, data that is
no XML, or XML with another first element. The application then checks each SimData of that instance that has a notice. For
empty data in the place of a combined tuning or a module tuning file, it checks each SimData that has a notice. When
a notice goes because the SimData has no tuning now, the status line names the resource. For empty data, the line says
that the resource is empty. For other data, it says that the check reads tuning only as XML of at most 32 MiB, in
UTF-8 or UTF-16, whose first element is `<I>` or `<M>`. A review that starts before that check ends takes the check
over and gives the same sentence: after its status when it has nothing to show (no SimData differs or failed), else
as a line of its dialog above the SimData.

What it reads: the same paths as `simdata check`, by the same code. It pairs each SimData with its tuning by the same
rules, gives the same errors and warnings, and hides the profile folder on stderr in the same way.

What it writes. It writes only a value that the check gives as a `differ` line, and only a scalar of a column that the
SimData has:

- A Boolean, an integer of any width, a `Single`, a `String` or `HashedString`, a localization key, and the name of
  the instance.
- A reference in a `TableSetReference` or a `UInt64` column. When the tuning gives it as a number, the update writes
  that number. When the tuning gives it as a plain name, the update writes the FNV-64 hash of the lower-case name. It
  writes the plain hash and never adds or clears the high bit. The `updated` line shows the name with its hash as
  `tuning=` and the number that it writes as `new=`. A plain name has only printable ASCII characters (a space only
  inside it), no `.`, `/` or `\`, no `:` as its second character, does not start with `0x`, `0b` or `0o` after an
  optional `+` or `-`, and does not have the form of a number (see `form-not-written`).
- A value in a list item, when the check paired each item of the list with the item in the same place.

It writes a value only from one plain text form of the tuning: a Boolean as `true`, `false`, `t` or `f` (any letter
case, no space around it), a number as decimal digits with an optional `-` and no leading zero, a localization key
also as `0x` hex, and a float as digits with an optional sign, decimal point and exponent. ASCII white space around a
number is allowed, because Python strips it. The update refuses other texts with one of two codes:

- `game-does-not-read`: a Boolean that a tunable of type `bool` does not read. Such a tunable reads only the four
  forms above. For any other text it logs an error and uses its default (`1` and ` True ` are such texts).
- `form-not-written`: any other text that is not in the one plain form of the column type, for example `007`,
  `0x10`, `True` for a number, or `nan`. `True` and `False` in a reference column also get this code, because the
  check compares them with 1 and 0, not as a name. In a reference column this code also covers a text that is no
  plain name. The update tests the rules in the order of this list, and a text gets the sentence of the first rule
  that it meets. So a text with white space around it gets the white space sentence only when no earlier rule takes
  it: ` +5` gets the sentence of a text with the form of a number. Before these rules, `True` and `False` get their
  own sentence (see above), and a number of ASCII digits (with an optional `-`) that is larger than 64 bits gets
  `out-of-range`.
  - A text that starts, after optional white space and an optional `+` or `-`, with `0x`, `0b` or `0o` in any letter
    case: the prefix of a number in another base. A reader with base 0 can read such a text as a number, and a name
    can also start so (`0xylo`), so the update does not write the text as a name. It writes a number only from plain
    decimal digits, so it refuses also `0x1F`, which the check reads as a number.
  - A number in another form that the check reads, for example `007` or a number with white space that is not
    ASCII around it. This is the rule of the other column types.
  - A text with the form of a number, for example `+5`, `1_000`, `1 2` or a digit of another script. The rule: after
    the removal of every white space, every control character, `_`, `+` and `-`, at least one character is left and
    each one is a decimal digit (Unicode category Nd). The game's reader for a reference name (`get_resource_key`)
    tries `int(text)` first and hashes the text only when `int()` refuses it. The rule is wider than `int()` on
    purpose, so that it takes each text that `int()` reads: `int()` refuses `1 2` and `5-5`, and the game's Python
    3.7 (Unicode 11.0.0) refuses some digits that are newer.
  - A text with white space around it. The check removes it before it hashes the name.
  - A text with a character that is not printable ASCII (0x20 to 0x7E), for example `buff_Café` or a newline inside.
    The 1,414 names of the game data of December 2026 that the check compares as a name use only `0`-`9`, `A`-`Z`,
    `a`-`z`, `_` and a space inside four of them (for example `puheadModifier_ Ears_RotateIn`). The lower-case rule
    of the game for the hash of other characters is not visible.
  - A text with `.`, `/` or `\`, or with `:` as its second character. `get_resource_key` can hash only a part of it:
    the part after the last path separator (on Windows also after a drive) and before the extension.

  The sentences of a text with the prefix of another base, a text with the form of a number, a text that is not
  printable ASCII, and a text with `.`, `/`, `\` or a drive colon say to write the instance number of the resource in
  plain decimal digits in the tuning, or to change the SimData by hand. An FNV-64 number beside the tuning value is
  the hash of the text, which the update does not write for such a text. The sentence of a text with white space
  around it says to remove the white space. `out-of-range` and the sentence of a number in another form give
  no instance number step. `ts4tools list <package>` shows the instance of each resource in hex (write it in
  decimal), and `ts4tools hash <name> --algorithm fnv64 --decimal` prints the FNV-64 hash of the lower-case name of a
  tuning in decimal (for `buff_Dust_Clean_FreshNFrisky`, 3114134875984001044).

  The update makes no claim about how the game reads the other texts of this code. The game scripts do
  not say which kind of tunable stands in which column type, and kinds of tunables read such texts in different
  ways: `int('007')` is 7 and `int('007', 0)` fails, `int('0x10')` fails and `int('0x10', 0)` is 16.

`simdata check` still reads these texts (for example `1` for a Boolean, or `0x10` or `True` for an integer) and
counts such a cell as before. The check does not read some other forms that Python reads, such as `+5` or `1_000`,
as a number. In a column that is no reference it does not judge them. In a reference column it hashes them as a name,
and the update refuses them (see above).

It refuses the other differences, each with a reason. Each reason has a code, for a script:

| Code | The difference |
|---|---|
| `item-count` | a list with another number of items |
| `item-order` | list items that no order makes agree |
| `variant-option` | the option of a variant |
| `resource-key` | a resource key |
| `float-vector` | a part of a vector of floats |
| `moved-list` | a value in a list whose items moved |
| `unsupported-value` | a value of another kind or column type |
| `unreadable-value` | a text that the update cannot read as a value of the column |
| `game-does-not-read` | a Boolean that a tunable of type `bool` does not read (see above) |
| `form-not-written` | a text in a form that the update does not write (see above) |
| `out-of-range` | a number outside the range of its column, also a number of ASCII digits larger than 64 bits in a reference column |
| `instance-name` | an instance name that cannot be written (no instance, or a name that is too long) |
| `two-differences` | two differences in one value |
| `xml-size-limit` | a new value that would make the XML form of the SimData larger than 8 MiB |
| `not-exact` | a SimData whose XML form does not give back the same bytes |

It never writes a cell that the check does not judge (an enum or a default): such a cell is not compared, and it can
still differ from the tuning. It never makes a SimData for a tuning that has none. In the library, the code is
`SimDataRefusedCell.ReasonCode` (`SimDataRefusalReason`), next to the sentence in `Reason`.

The update changes the text of the value in the XML form of the SimData and converts the XML back. Then it reads the
new data again and runs the check again: each written cell must agree, and every other value and finding must be the
same. Else the SimData gives an `error:` line and is not written.

Where it writes:

- A package must be the only `<path>`, and `--output` is required. The tool never writes the package itself, also not
  through a link: an `--output` that is the same file is a usage error. An existing `--output` needs `--force`. The
  output is a copy of the package in which each updated SimData has its new data, at the place and with the compression
  label of its entry. It is written under a temporary name beside it and renamed, as `replace --output` does. When no
  SimData needs an update, the output is a plain copy of the package (`Wrote <output>: a copy, no SimData needed an
  update`). So exit code 0 means that `--output` holds the result, except with `--dry-run`, which writes nothing.
  With `--key`, the line says `no selected SimData needed an update`, because the other SimData were not read. When a
  refusal or an error stops the writes,
  the tool writes no output. An `--output` that exists already then stays as it was, and the summary says that it
  holds an older result. `--dry-run` writes no output.
- Before the long read, the tool checks `--output`: a folder, or a path whose folder does not exist, is an error
  (exit code 1). The tool reads the package through one open file, and the output is a copy of the bytes that it
  read. Just before and just after that copy, it checks that the package did not change and that no other file took
  its place. A package given through a link is followed to its file. After the copy, it reads the package once more
  and compares its bytes with the bytes that it read: this sees a file with the same length and write time that took
  the place of the package. If one check fails, it writes nothing and says that the package changed after it read it
  (exit code 1).
- A package that cannot be read (for example a damaged file) is an input error with the line of `simdata check`, as
  for a path that does not exist (exit code 1).
- An unpack folder or files change in place, each SimData file through a temporary file beside it and a rename. Just
  before it writes a file, the tool reads it again. A file that changed after the first read is not written, and the
  run ends with an error. A binary file stays binary. A file of SimData XML stays XML: the tool writes the XML of `SimDataXml.ToXml` after it
  makes sure that this XML converts back to exactly the new data. The text form of that XML can differ from the text of
  Sims 4 Studio (for example a decimal with more or fewer digits) with the same value. When that changes the text of
  other values, a `note:` line counts them. `pack` converts such a file, as any edited SimData XML.
- Every result is computed before the first write. When a write in a folder fails, `note:` lines say which files
  changed and which did not. Ctrl+C before the writes changes nothing.
- The writes use temporary files with the name `<file>.tmp-xxxxxxxx`: for a package, two beside `--output` (the copy,
  and the file that the save of that copy writes beside it), or one when the output is an unchanged copy. For an
  unpack folder or a list of files, one beside each SimData file. A failed run removes them. Ctrl+C or Ctrl+\ during
  the writes stops the run, and the tool removes the temporary file of the write in progress. For a package,
  `--output` is then not written. For an unpack folder or files, the tool does not start the next write, and the
  `note:` lines say which files changed. SIGTERM, SIGHUP and SIGKILL end the tool at once and can leave temporary
  files: delete them. In an unpack folder, a file left in `resources/` has a name that `pack` reads as a key. `pack`
  then adds it as a duplicate resource, or stops with an error when the file holds XML that was cut off.

All or nothing: when a difference is refused or a SimData gives an error, nothing is written and the exit code is 1.
`--partial` writes what it can (each SimData with its cells that are not refused), still prints each `refused` line,
and exits 1. `--dry-run` writes nothing, with the exit code of the run that writes. `--key` updates only the SimData
with those keys (any key form of the tool). A key that matches no SimData of the input is an error. When an input cannot be read, that error is the error of
the run, and a `warning:` line (with `--json`, a `warning` finding with `"option": "--key"`, the keys in `keys`, and
no `source`) names each key that
matches no SimData of the inputs that were read, because the key can be in the input that was not read. Exit code 0 means
that each difference of the selected SimData is written (with `--dry-run`: can be written) and nothing failed. A path
that does not exist, or a package that cannot be read, gives the error line of `simdata check` and exit code 1, also
with `--output`. A `<path>` that is a folder or a file that is no package, given with `--output`, is a usage error
(exit code 2). A file with the name `.package` that does not start with `DBPF` is no package, and the error names it.

Output. One line on stdout for each cell, with the quoting of the `differ` line of `simdata check`:

```
updated <source> <tuning name> <column path> tuning=<value> old=<value> new=<value>
refused <source> <tuning name> <column path> tuning=<value> simdata=<value> reason=<code> text=<sentence>
```

A cell that the run does not write has `would-update` in place of `updated`: with `--dry-run`, or when a refusal or an
error stops the writes. The summary on stderr gives the SimData read, the SimData to update and their cells, the
refused cells (with a line `Refused: <n> cell(s) (<code> <n>, ...)`), the errors, the warnings, the cells that were not
compared, and what the run wrote. `--json` writes `{"findings": [...], "summary": {...}}` on stdout, as `simdata
check` does. A finding has `status` (`updated`, `would-update`, `refused`, `error`, `warning`,
`unread-module-tuning`), and the fields of a
finding of the check, with `tuningValue`, `oldValue` and `newValue` for an update. A refusal has `tuningValue`, `simDataValue`,
`reason` (the code) and `reasonText` (the sentence). As in `simdata check`, the `key` of the error of a combined
tuning that cannot be read is the key of that combined tuning. Also as in `simdata check`, each module tuning file
that cannot be read and that gives its error to a SimData is one finding with the status `unread-module-tuning`,
before the first of those SimData: its `key` is the key of that file, its `text` is the reason, and `errors` of the
summary does not count it. The summary has `complete`, the counts, `refusedByReason` (each
code with its count), `notJudgedByReason`, `dryRun`, `partial` and `written`. Each run with exit code 1 still writes a
valid document: when the run stops (an error, an existing output without `--force`, a cancel), it holds the findings
so far and `"complete": false`. A usage error (exit code 2) writes no JSON, as in `simdata check`. When the run
writes a file, it also writes its `Wrote ...` line on stderr, so that a closed or full standard output, which loses
the JSON, does not hide what changed.

This run used two copies of the game package `Delta/SP22/SimulationPreload.package`: `in.package`, the unchanged
copy, and `stale.package`, in which the mood weight of one buff was changed from 1 to 7:

```
$ ts4tools simdata update stale.package --output fixed.package --dry-run
Read 209 SimData resource(s) with tuning in 1 input(s): 1 with differences, 1 to update (1 cell(s)), 0 cell(s) refused, errors: 0, warnings: 0
SimData without tuning in the input: 0, empty SimData skipped: 0
Not compared: 739 cell(s) (default 705, enum 34). The update does not write them, and they can still differ from the tuning.
Wrote nothing: --dry-run
would-update stale.package:545AC67A:0017E8F6:000000000003E215 buff_Dust_Clean_FreshNFrisky mood_weight tuning=1 old=7 new=1
$ ts4tools simdata update stale.package --output fixed.package
...
Wrote fixed.package with 1 updated SimData resource(s)
updated stale.package:545AC67A:0017E8F6:000000000003E215 buff_Dust_Clean_FreshNFrisky mood_weight tuning=1 old=7 new=1
$ ts4tools compare in.package fixed.package
IDENTICAL: 505 resources, header fields equal (0.1s)
```

In an unpack folder, edit the tuning file, run `ts4tools simdata update work/`, then `ts4tools pack work/ out.package`.

Limits:

- It writes only what the check judges, so an enum or a default that differs stays as it is.
- On the game data of December 2026, a test changed 4,771 cells of game SimData and ran the update on each. It gave
  back the bytes of all 4,771 exactly, also of the 329 cells whose tuning gives the reference as a name. The real-data test
  `SimDataTuningUpdateRealDataTests` runs this.
- 2 SimData of the game have copies that do not pass the check that their XML form gives back the same bytes, so
  the update refuses those copies with `not-exact`, and `unpack --use-s4s-filenames` keeps them binary. They are
  `rankedStatistic_Fame` (`545AC67A:009BC58E:000000000002DF45`, in `SimulationFullBuild0` and `ClientFullBuild0` of
  EP06) and `lifeMilestone_Life_AdoptedHorse` (`545AC67A:00224F51:00000000000528AD`, in `SimulationFullBuild0`,
  `SimulationPreload` and `ClientFullBuild0` of EP14). These are 5 resources in all packages of the game, and 3 in
  the `Simulation*.package` files that the test reads. The Delta folders of the two packs (`Delta/EP06` and
  `Delta/EP14`: `SimulationDeltaBuild0`, `SimulationPreload` and `ClientDeltaBuild0`) hold a newer copy of each,
  which the game uses. The XML form of those copies gives back the same bytes (game version 1.130.87.1020), so the
  update and `unpack` treat them as every other SimData. In the 5 older copies, the data of the game is at fault,
  not the conversion. In both, the offset of the list `tests` (a list of lists) points one row too early, at the list of
  ages of its first test. The values that the game meant for `tests` are in rows that no value points at, and in
  the second SimData two values point at one row. The XML form is a tree of values: it holds no row that no value
  points at, and it holds a shared row two times. So no XML form of Sims 4 Studio can give back these bytes. The
  reason in the refusal is `The SimData holds 264 bytes of rows that no value points at, the first at 0x360.` for
  the first, and `The variant value at 0x4B0 holds bytes that another value of the SimData holds too.` for the
  second, each with a second sentence that says that the XML would not give back the same data. Edit such a SimData
  in the application, which writes a cell into the bytes. The same test accepts only these 2 SimData, by
  their keys. Each other SimData that it reads (a SimData of a `Simulation*.package` file that has a tuning) fails
  it when it has no exact XML form (issue #343, `DECISIONS.md` D-0018).
- The run keeps the new data of each SimData that it writes in memory until it writes: at most the decompressed size of
  the SimData that differ, a few times. A dry run, and a run that a refusal or an error stops, drop the data as soon
  as they know that they do not write.
- The rule for a reference given as a name comes from the columns that the game data has. In the game data of
  December 2026 (game version 1.130.60.1030, 413 `Simulation*.package` files, 208,579 pairs), 20,564 cells give a
  name in the tuning (18,416 in
  `UInt64` columns, 2,148 in `TableSetReference` columns). Each one holds the plain FNV-64 hash of the lower-case
  name. In 10,780 of them the hash itself has the high bit set, and in none was the high bit added. No column holds
  both forms. Most of these cells are in `Modifiers[].ModifierName` (17,404) and `slot_types[]` (1,986). `simdata
  check` also takes the hash with the high bit added as agreeing, because a mod can hold that form, but the update
  writes only the plain hash.
- A test in the game (issue [#341](https://github.com/nawglan/TS4Tools/issues/341)) loaded mods whose SimData the
  command wrote. The game showed the written number (`mood_weight` of a buff), the written localization key
  (`buff_name`) and a SimData with a written instance name.
- A second test in the game (issue [#349](https://github.com/nawglan/TS4Tools/issues/349)) loaded a package whose
  SimData the application wrote (Tools > Update SimData from Tuning, which uses the same library code). The tooltip
  of the moodlet showed the written number (`mood_weight`, 1 to 7) and the written reference (`mood_type`, a
  `TableSetReference` column that the tuning gives as a number, from the mood Happy to the mood Flirty). A second
  buff in the same run had the same kind of change in its tuning only, and its tooltip did not change. So the game
  takes both values of the tooltip from the SimData.
- A written reference that the tuning gives as a name was not seen in the game, because no column of the game that
  holds a name has an effect that a player can see. Its value comes from the game data: the plain hash of a name is
  the instance of the resource that the name means. The other kinds of value (a Boolean, a float, a string) were
  not checked in the game.

In the library, `SimDataCheckInput.UpdateAsync` (in `TS4Tools.Wrappers`) gives one `SimDataUpdateResult` for each
SimData of one input, with the new data, the updated cells and the refused cells. `SimDataTuningUpdate.Update` updates
one SimData from the tuning instances that `TuningXml.Read` or `TuningXml.ReadCombined` gives.
`SimDataUpdateOptions.AllowPartial` is the `--partial` of the command. As for the check, the JSON `source` and
`tuningSource` are `SimDataFile` and `TuningFile` of the result, the JSON `key` and `tuningKey` are `SimDataKey` and
`TuningKey`, and `SimDataSource` and `TuningSource` are the names in the text lines. The JSON findings with the
status `unread-module-tuning` come from `UnreadModuleTuning` of the result, as for the check.

### Animations in Blender

`ts4tools blender` turns an animation clip and its rig into a Blender `.blend` file and back. `ts4tools blender --help`
lists the options and the rules, and wins over this section if they disagree. `AGENTS.md`, "Animations in Blender",
has the workflow, the real output lines and the limits. This section adds what a library user needs.

The CLI is the supported way to use the feature. The library entry points below can change, and so can the shape of
the positional records `ClipRestBone` and `ClipBoneTrack`. `TS4Tools.Blender` is not a NuGet package: it serves the
command. There is no "Sample N" block for these entry points, because `TS4Tools.Core.Tests` does not reference
`TS4Tools.Blender`.

#### Tests

The tests of the feature need files from outside the repository. Each test that needs one skips when it is absent. Set
`TS4TOOLS_BLENDER` (the Blender executable), `TS4TOOLS_GAME_DIR` (the game folder) and `TS4TOOLS_S4S_SAMPLES` (the
Sims 4 Studio sample files, default `artifacts/s4s-dumps`). Run `dotnet test tests/TS4Tools.Blender.Tests` and
`dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Blender"`.

#### Library entry points

```csharp
// TS4Tools.Wrappers
ClipAnimation ClipAnimation.FromClip(ClipResource clip, RigResource rig);          // decode the bone channels
ClipApplyResult ClipAnimation.ApplyTo(ClipResource clip, ClipApplyOptions options);  // write an animation into a clip
// TS4Tools.Blender
Task<BlenderInstall> BlenderLocator.FindAsync(string? explicitPath, CancellationToken ct);
Task BlenderClipExchange.BuildAsync(BlenderRunner runner, ClipAnimation animation, string blendPath,
    TimeSpan timeout, CancellationToken ct);                                         // animation -> .blend
Task<BlendContent> BlenderClipExchange.ReadAsync(BlenderRunner runner, string blendPath, string? armature,
    string? action, TimeSpan timeout, CancellationToken ct);                         // .blend -> animation
```

`BlenderLocator.FindAsync` uses the explicit path, else `TS4TOOLS_BLENDER`, else `PATH`, and throws
`BlenderNotFoundException` when there is no Blender of version 4.5 or later. A failed Blender run throws
`BlenderScriptException`. `GameInstallLocator.Find()` (`TS4Tools.Core`) finds the game install.

`ApplyTo` returns a `ClipApplyResult`: the bone channels written, the IK channels removed or kept, the channels kept
because their target is no bone of the animation (for example root motion), `BaseTickCount` (the tick count of the
clip before the change), `FramesDroppedAfterEnd` and `EventsAfterEnd`. A channel that `ApplyTo` keeps loses its frames
at or after the new tick count, except its first frame. Events are kept, also after the new end. Each rotation key
takes the sign of the key before it. Set the options by name (`new ClipApplyOptions { KeepIk = true }`) and read the
result by name: both types can get more properties.

`FromClip` leaves out a key at or after the tick count of the clip and counts it in `ClipAnimation.KeysAfterEnd`. A
channel whose keys all lie there keeps the value of its first key, at tick 0. A second channel for the same bone is
not read. `FromClip` refuses a rig that is not in the clear format. `BlendContent` has named properties, as the
options and the result of `ApplyTo` have.
`BuildAsync` throws `ArgumentException` for an animation whose tick is not 1/30 second, and `InvalidDataException` for
a value that the exchange file cannot hold. It copies the built file to a temporary name beside the target
(`<target>.tmp-xxxxxxxx`, the part of the target name cut when the whole name would have more than 255 bytes) and
renames it, so a failed run or a failed copy leaves an existing file as it was. A `BlenderScriptException` has `TimedOut` set
when Blender did not finish within the time limit.

#### Rules of the exchange

- Game order. The CLI reads the packages of a folder in the order of the game (`Data/Client/Resource.cfg`):
  `ClipHeader.package` (priority -15), then `*DeltaBuild*.package` (-20), then `*FullBuild*.package` (-30), then the
  others. The first package that holds a key has the copy that the game uses. Every clip of `ClientFullBuild0.package`
  has a newer copy in `ClientDeltaBuild0-8.package`. For example, the dance clip `a_motive_bladder_idle_dance_x` has
  152 channels (21 IK) in the delta build and 176 (45 IK) in the full build. The Sims 4 Studio samples were made from the
  delta copies. See also "Game folders".
- Length. The keys of the action give the length of the clip: the first key is tick 0, the last key the last tick.
  `BuildAsync` sets no manual frame range. If no curve has a key at the last tick, it adds one key there with the value
  that holds, and it does the same at tick 0. `ReadAsync` warns (`BlendContent.Warnings`) when the action has a manual frame range that the keys go
  past.
- Visibility. Blender moves only objects that the view layer shows. `ReadAsync` makes the armature visible when it is
  disabled in viewports or hidden, and fails when its collection is excluded from the view layer.
- Pose position. An armature in "Rest Position" shows its rest pose at every frame. `ReadAsync` sets pose position
  for the read and gives a warning.
- Switches. A solo NLA track turns the action off, and time stretching of the scene makes a frame show the keys of
  another frame. The read turns each of them off first, with a warning.
- Pose against keys. At nine frames of the clip, the read compares each value of the pose with the value of its curve
  in the action. A difference (an NLA strip that Blender blends in, a driver, a muted curve) gives one warning with
  the number of curves and an example. The result is the pose as Blender shows it. The influence of the action counts
  only when the armature has an NLA strip.
- Strips alone. The action plays over an NLA strip only for the values that it has curves for. A value that only a
  strip moves has no key to compare with, so the read looks for such values and gives one warning with their number
  and an example. They are part of the result.
- Constraints. The read takes the final pose of each frame, with constraints applied. An armature with no action of
  its own needs the action argument (`--action`): the read assigns that action to the armature, and the constraints
  apply on top.
- Drivers. Blender runs with `--disable-autoexec`, so Python drivers and scripts of the file do not run. `ReadAsync`
  then gives a warning.
- Clip names (CLI). A clip name stands for the instance `FnvHash.Fnv64Lower(name)`, for a lookup and for `--name`.
  This is a planned difference from legacy, which uses `FNV64CLIP.GetHash`: see "8. Hashing".
- Folders (CLI). A folder or a package file that cannot be read gets one `warning:` line in a run, and the search
  goes on. Each folder is walked one time in a run. A `--rigs` or `--base` path that does not exist is an error. A
  package that holds the key but cannot give its data is an error: a copy in a later package is an older copy. An
  empty entry is the record with which a delta build removes a resource: the search of the folder stops there with a
  `note:` line, and the resource counts as not found. In a package file that the command line names, an empty entry
  counts as no entry. A file that the command line names and that also lies below a folder of the search is read
  again there, as a package of that folder. Data under the key of a rig that is no rig with bones is an error that names the package.
- Stop (CLI). For `blender`, Ctrl+C, Ctrl+\, SIGTERM and SIGHUP cancel the run, and a cancelled run stops Blender.
  A second one of them ends the tool at once. Every other command behaves as in the released versions: Ctrl+C and
  Ctrl+\ cancel the run each time, and SIGTERM or SIGHUP end the tool by the signal. The Blender run of `export`,
  `export-rig` and `import` has the time limit `--timeout <seconds>` (default 600). The version check at the start,
  and `blender check`, have a fixed limit of 10 seconds.
- Clip header (CLI). For a clip that comes from a folder, the header search starts in `<package>`: the output is a
  copy of it, so a header that it holds for the clip must follow the new clip.
- Rig of a clip (CLI). The actor is in the text before the first `_` of the clip name. With a `2` (`a2c_..`), the
  letters before it are the first actor and the letters after it the second. A name that ends in `_y` takes the second
  actor. `a` and `t` give `auRig`, `c` gives `cuRig`.
- Limit: root motion is not exchanged. Channels whose target is no bone of the armature (the root motion channels of
  a walk clip, target `0x2AF0A8AE`) keep the values of the base clip. A walk that moves to another rig keeps the root
  motion of the base clip.
- Limit: `export` and `BuildAsync` refuse a clip whose tick is not 1/30 second, and `ReadAsync` refuses a scene that
  does not run at 30 frames per second.

#### The exchange file

`BlenderExchange.Write` and `Read` handle one UTF-8 JSON file that holds a rig and, optionally, one animation. The
Blender script reads and writes the same file. All values are in game coordinates, relative to the parent bone. A
quaternion is x, y, z, w.

| Property | Meaning |
|---|---|
| `format`, `version` | `ts4tools-blender-exchange` and `1` |
| `clipName` | The clip name, or null |
| `tickCount`, `tickLength` | The number of ticks, and the length of one tick in seconds (1/30 in the game clips) |
| `bones` | In rig order: `name`, `parent` (index), and the rest pose as `t` (3 values), `r` (4 values) and `s` (3 values) |
| `tracks` | One per animated bone: `bone` (index) and the keys `t`, `r`, `s` |

`Read` ignores properties that it does not know. It refuses more than 4096 bones, more than 65535 ticks, and values
out of range. `Write` refuses an animation that `Read` refuses (a number that is not finite, a key at or after the
tick count, key ticks that do not ascend, a bone name that is empty, used twice or longer than the 63 bytes that
Blender keeps), so a file from `Write` can always be read back. The message names the bone.

#### How a clip becomes curves

- Decoding: `value[i] = Offset + sign[i] * Scale * index[i] / max`. `sign[i]` is -1 if bit `i` of the frame flags is
  set, else +1. `max` is 1023 for `F3HighPrecisionNormalized` and 4095 for `F4SuperHighPrecisionQuaternion`. A channel
  with no frames (`F3Zero`, `F4Zero`) has each component equal to `Offset`. `F4QuaternionIdentity` is (0, 0, 0, 1).
  `F3` reads `palette[index]` in place of `index / max`.
- A value holds until the next frame, so the curves in Blender use constant interpolation.
- The channel target of a bone is `FnvHash.Fnv32Lower(name)`. Channels whose target is no bone of the rig are ignored.
- Conversion to Blender: game (x, y, z) is Blender (x, -z, y). The Blender matrix of a bone, in armature space, is
  `Translation(0, 0, -0.001) * C * W`. `C` is that axis change and `W` is the game matrix of the bone from the root.
  A bone is 0.001 long.
- The pose value of a bone is `inverse(L_rest) * L_pose`, with both matrices in game coordinates and relative to the
  parent. Its translation is the `location` curve and its rotation is the `rotation_quaternion` curve. No axis change
  applies to them.
- `Duration = (ticks - 1) * tick length`, as in all clips of `ClientFullBuild0.package`. Import encodes rotations as
  `F4SuperHighPrecisionQuaternion` and translations as `F3HighPrecisionNormalized`, and drops a key that repeats the
  value before it.

### Mesh files (OBJ and MS3D)

`TS4Tools.Morphs` (namespace `TS4Tools.Morphs.Meshes`) ports the mesh file code of TS4 MorphMaker (`OBJ.cs`, `MS3D.cs`
and parts of `GEOM.cs`). A CAS morph starts from a base mesh that you edit in a 3D program and bring back. This library
does the file part of that work. The headers of its source files list each planned difference from MorphMaker.

What it does:

- `ObjReader` and `ObjWriter` read and write Wavefront OBJ (`ObjMesh`). `Ms3dReader` and `Ms3dWriter` read and write
  MilkShape 3D (`Ms3dModel`).
- `GeomMeshExporter.ToObj` and `ToMs3d` make an `ObjMesh` or an `Ms3dModel` from GEOMs (`GeomBlock`). Each
  `GeomMeshGroup` is one group of the file. It has a name and one or more GEOMs, which the export joins as MorphMaker
  joins a body and a head.
- `MorphMeshImporter.FromObj` and `FromMs3d` turn a file that you read into a `MorphMesh`: groups of vertices
  (position, normal, vertex ID and, for MS3D, texture coordinate, bones, weights and tag value) and triangles, in the
  vertex order of MorphMaker.
- `GeomVertexIds.AddIdNumbers` is the vertex-ID tool: it gives each vertex of a base GEOM a vertex ID. It uses
  `GeomBlock.AddVertexIds()` to add the vertex ID entry to a GEOM that has none.

What it does not do: it has no user interface. `ts4tools morph` uses it (section "morph"). A `MorphMesh` is the
input of the blend geometry builder (next section). The sample below has no test, because it needs the game: it was run
once as a script against `ClientFullBuild0.package` of the game, on a copy. The samples of the next section run in
`tests/TS4Tools.Morphs.Tests/DocSamplesTests.cs`, because `TS4Tools.Core.Tests` does not reference `TS4Tools.Morphs`.

```csharp
#:project /path/to/TS4Tools/src/TS4Tools.Core/TS4Tools.Core.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Wrappers/TS4Tools.Wrappers.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Morphs/TS4Tools.Morphs.csproj
using TS4Tools;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;

// usage: dotnet run sample.cs -- <copy of a game package> <out folder>
await using var package = await DbpfPackage.OpenAsync(args[0], readWrite: true);

// The mesh: the first GEOM of the package that has vertex IDs and faces.
var geomEntry = package.FindAll(e => e.Key.ResourceType == GeomBlock.TypeId).First(e => HasIds(package, e));
var rcol = (RcolResource)await package.GetResourceAsync(geomEntry);
var geom = (GeomBlock)rcol.Chunks[0].Block;
var groups = new[] { new GeomMeshGroup("TS4Mesh", geom) };

// OBJ: UV set 0, with the vertex IDs as #vid lines.
ObjMesh obj = GeomMeshExporter.ToObj(groups, uvSet: 0, includeVertexIds: true);
await using (var file = File.Create(Path.Combine(args[1], "mesh.obj")))
    ObjWriter.Write(obj, file);

// MS3D needs the rig of the mesh: the adult human rig is the resource 0x8EAF13DE with instance 0xD057FCC534C1BCBB.
var rigEntry = package.Find(e => e.Key.ResourceType == RigResource.TypeId && e.Key.Instance == 0xD057FCC534C1BCBB)!;
var rig = (RigResource)await package.GetResourceAsync(rigEntry);
Ms3dModel model = GeomMeshExporter.ToMs3d(groups, rig, uvSet: 0);
await using (var file = File.Create(Path.Combine(args[1], "mesh.ms3d")))
    Ms3dWriter.Write(model, file);

// Read both files again and import them.
await using var objIn = File.OpenRead(Path.Combine(args[1], "mesh.obj"));
MorphMesh fromObj = MorphMeshImporter.FromObj(ObjReader.Read(objIn));
MorphMesh fromMs3d = MorphMeshImporter.FromMs3d(Ms3dReader.Read(File.ReadAllBytes(Path.Combine(args[1], "mesh.ms3d"))));
Console.WriteLine($"OBJ: {fromObj.Groups[0].Vertices.Count} vertices; MS3D: {fromMs3d.Groups[0].Vertices.Count} vertices");

// The vertex-ID tool: number the vertices of the GEOM, then write a copy of the package.
int next = GeomVertexIds.AddIdNumbers(geom, start: 0);
package.ReplaceResource(geomEntry, rcol);
await package.SaveAsAsync(Path.Combine(args[1], "numbered.package"));
Console.WriteLine($"IDs 0 to {next - 1}");

static bool HasIds(DbpfPackage package, IResourceIndexEntry entry) =>
    package.GetResourceAsync(entry).AsTask().Result is RcolResource { ChunkCount: 1 } r
    && r.Chunks[0].Block is GeomBlock { FaceCount: > 0 } g
    && g.VertexFormats?.Formats.Any(f => f.Usage == GeomUsageType.VertexID) == true;
```

Work on a copy of a game package: `readWrite: true` opens the file for writing, and `SaveAsAsync` writes a new file.
`GeomBlock.TypeId` is the GEOM type `0x015A1849`. A GEOM resource is an `RcolResource` with one chunk, and the chunk
block is the `GeomBlock`. The rig is a `RigResource`. Change the instance of the rig to export a mesh of another age or
species. After `AddIdNumbers`, call `package.ReplaceResource(entry, rcol)`, as for any wrapper (section 5). That is
enough: `ReplaceResource` reads `Data`, and the GEOM resource writes its chunk from the edited block at each read.

Rules of the formats that you will meet:

- Texture coordinates. For UV set 0, the export writes U as it is. For a set above 0, it writes `(U + 1) / 2`, as
  MorphMaker does. OBJ also flips V (`1 - V`) for every set. MS3D does not flip V. The import of an OBJ takes no
  texture coordinate. The import of an MS3D gives the texture coordinate as the file stores it, with no flip and no
  undo of the `(U + 1) / 2`.
- Vertex IDs in OBJ are `#vid` comment lines, one for each `v` line, in the same order. A file has one for each
  position or none, and another count is refused. The writer stores an ID of 2^31 or more as a negative number, as
  MorphMaker does. The reader takes both forms. `ToObj(..., includeVertexIds: true)` refuses a group whose GEOMs have
  no vertex ID entry. An MS3D export always stores an ID for each vertex: the ID of the GEOM, or the vertex index when
  the GEOM has none.
- OBJ faces have 3 corners (a triangle) or 4 (two triangles: corners 1, 2, 3 and 3, 4, 1). A face with another number
  of corners is refused. A positive index can name an element of a later line, as in MorphMaker: the reader checks it
  against the elements of the whole file at the end, and the error gives the line of the face. A negative index counts
  back from the last element read so far, and the reader checks it at its line. A corner needs a position index. It
  can have no texture coordinate or no normal, but `FromObj` refuses a corner with no normal. Other lines (materials,
  smoothing groups) are ignored. Faces before any `g` or `o` line go to a group named `default`. An error of the OBJ
  writer or of `FromObj` names a triangle of a group: a face with 4 corners counts as two triangles. It gives the
  number of the group in the `ObjMesh` and its name, also in `FromObj`, which counts the groups before it sorts them.
- `FromObj` sorts the groups by the LOD in their names (`lod0` to `lod3`, or `LOD0` to `LOD3`, and a name without one
  first), as MorphMaker does. Groups with the same LOD keep their file order. The sort of MorphMaker does not always
  keep it: for 3 groups and for more than 16, groups with the same LOD can come in another order there (`a_lod1`,
  `b_lod1`, `c_lod0` gives `c_lod0`, `b_lod1`, `a_lod1` in MorphMaker, and `c_lod0`, `a_lod1`, `b_lod1` here).
  `FromMs3d` keeps the file order. `FromMs3d` splits a vertex whose triangles give it another normal or texture
  coordinate (more than 0.0001 apart on an axis) into more vertices, so a group can have more vertices than the file.
  `FromMs3d` refuses a model in which the groups list a triangle more than once (in two groups, or twice in one group),
  which neither the export of MorphMaker nor `ToMs3d` writes. The MS3D reader and writer still read and write such a
  file.
- Group names. The OBJ writer refuses an empty name, a name with a space, a tab or a line break, a name with half of a
  surrogate pair (UTF-8 cannot store it, so it would read back as another name), and a name that two groups share.
  The MS3D export refuses a name of more than 32 UTF-8 bytes. Both exports refuse a group name with half of a
  surrogate pair, and the MS3D export also a rig bone name with one. An MS3D file of this library has at most 256
  groups, because a triangle names its group in one byte (MorphMaker declares a limit of 128 and does not check it),
  and at most 65,535 vertices and 65,535 triangles, as MorphMaker. The export refuses more, and a rig with more than
  255 joints after its filter (a vertex names its joint in one byte, and 255 means none).
- The MS3D export leaves out the rig bones whose names contain `_slot`, `ExportPole` or `Fur`, or `CAS_` with `Lip` or
  `Brow`, as MorphMaker does. `Ms3dReader` takes the versions 3 and 4.
- The writers refuse a mesh or a model that the reader would refuse or read back as another one. The readers refuse
  a number that is NaN or infinite (the OBJ reader also one too large for a float), an index that names nothing, and
  a count that the file cannot hold. A binary MS3D file with bytes after its last section is refused too.
- Errors. A file that cannot be read, data that cannot be written, and a mesh that `MorphMeshImporter` cannot import
  give a `MeshFileException`. Only the readers set a place: for OBJ, `Line` is the 1-based line; for MS3D, `Offset`
  is the byte offset. The writers and `MorphMeshImporter` set neither. A GEOM that lacks what an export needs gives an
  `ArgumentException` that names the group by its number and its name. For a vertex with no position, normal,
  element of the UV set, vertex ID, tag value, bone assignments or bone weights, it also names the GEOM and the vertex.
  For a UV set that the GEOM does not have, it names the GEOM and the index of the UV set. For a face with a vertex
  index past the vertices of the GEOM, it names the GEOM and the face. When `includeVertexIds` is true and the GEOMs
  of a group have no vertex ID entry, it names the group only. The export never takes another UV set in its place.
- Numbers in messages. The remarks of `MeshFileException` give the one rule, with every kind of number that a message
  of the library gives; the vertex-ID messages of `GeomBlock` follow it too. In short: a thing in a list or a file
  counts from 1 ("GEOM 1 of group 2" is the first GEOM of the second group), and a value that the data or the API
  stores as an index keeps its base and the message calls it an index ("no UV set with the index 2" is about the
  third set). Every number is in the invariant culture, so a message is the same on every system. A quoted name or
  field of more than 40 characters shows its first 20 and its last 17 characters around `...`.
- `GeomBlock.GetVertexIdState()` says what the vertex-ID tool can do with a GEOM, as a `GeomVertexIdState`:
  `NoVertexFormats` (a new `GeomBlock`), `NotBaseMesh` (3 vertex formats or fewer, as a morph mesh has: position,
  normal and vertex ID; also when it has the entry), `SeveralWeightsEntries` (no vertex ID entry and more than one
  weights entry, for which MorphMaker fails), `HasVertexIdEntry` and `CanAddVertexIdEntry`. The first three are
  refusals. `GeomVertexIdStates.CanNumber(state)` is true for the last two, and `GeomVertexIdStates.Code(state)`
  gives a stable code for a program (`no-vertex-formats`, `not-base-mesh`, `several-weights-entries`,
  `has-vertex-id-entry`, `can-add-vertex-id-entry`). `GeomBlock.DescribeVertexIdState()` gives a sentence for a
  person; do not branch on it.
- `AddIdNumbers` gives the same ID to vertices with an equal position and normal (each axis within 0.0001; it does not
  compare texture coordinates). For `HasVertexIdEntry` it replaces every ID, and for `CanAddVertexIdEntry` it adds the
  entry first. Before it changes anything, it throws `ArgumentException` for the three refused states, and for a
  vertex with no position or no normal (the message gives the vertex, counted from 1). `GeomBlock.AddVertexIds()`
  succeeds only for `CanAddVertexIdEntry`, and throws `InvalidOperationException` for every other state. Its message
  and the `ArgumentException` of `AddIdNumbers` give the sentence of `DescribeVertexIdState()`, which names the state
  and, for a refused state, says what to give instead (a base mesh GEOM, or one with at most one weights entry). For
  `HasVertexIdEntry` the message of `AddVertexIds` also says how to set the IDs. So the entry goes only where
  MorphMaker puts it: right after the one weights entry, or at the end of a base mesh with no weights entry
  (`DECISIONS.md` D-0026 and D-0027; D-0027 gives the counts of game GEOMs with the entry right after the weights
  entry).
  MorphMaker uses the adult rig for the MS3D file of its vertex-ID tool. Use the rig of the age and species of the mesh.
- The OBJ writer writes UTF-8 with no byte order mark, `\n` line ends and the header `# Generated by TS4Tools`. A
  number is in fixed notation with no thousands separator and no exponent: six decimals, or as many more as it needs
  to read back as exactly the same float (`0.1234567`, where MorphMaker writes `0.123457`). So a mesh that the writer
  wrote reads back with the same values, bit for bit.

Limits:

- No output was compared with a file of MorphMaker, because MorphMaker does not run here. The tests check the code
  against the source of MorphMaker and against the rules above.
- No exported MS3D file was opened in MilkShape 3D. One exported OBJ file (a game GEOM of 439 vertices and 670
  triangles) was imported into Blender 5.3.1, which gave the same counts. MS3D
  version 3 and the subversions that the reader takes (1 to 3 for the vertex extras, 1 for the other optional
  sections) are from the comments of the MorphMaker code and from the Irrlicht loader, not from a file that was seen.
- A test (`GeomMeshRealDataTests`) exports 20 GEOMs of the game with vertex IDs, writes and reads the files, imports
  them and numbers a copy. It also exports a horse GEOM of Horse Ranch with `ahRig`, whose vertices use joint 128,
  and reads the joint back. It skips when the game is absent. It does not check the result in the game.

### Morph builders (deformer map, blend geometry, bone delta)

`TS4Tools.Morphs` also ports the three builders of TS4 MorphMaker (`MakeDMAP.cs`, `MakeBGEO.cs` and
`MakeBoneDelta.cs`). A builder takes meshes or values that are in memory and gives a resource of `TS4Tools.Wrappers`.
It reads and writes no file: you add the resource to a package and save the package. The headers of the source files
list each planned difference from MorphMaker, and `DECISIONS.md` D-0028 gives the reasons.

| Builder | Takes | Gives |
|---|---|---|
| `DeformerMapBuilder.BuildAsync` | `DeformerMapBuildOptions`: a base mesh and a morph mesh (`ObjMesh`), with an optional robe pair | `DeformerMapBuildResult`: the `Shape` map and the `Normals` map (`DeformerMapResource`, version 7) |
| `BlendGeometryBuilder.BuildAsync` | a base mesh and a morph mesh (`MorphMesh`), `BlendGeometryBuildOptions` | `BlendGeometryResource` (BGEO) |
| `BoneDeltaBuilder` | `BoneEdit` values, or a `SlotAdjustment` | `ToAdjustment` and `ToEdit` convert, and `Build` makes the BOND (`RcolResource`) |

Rules that hold for all three:

- The two asynchronous builders (deformer map and blend geometry) run on the thread pool. They report a
  `MorphBuildProgress` (`Step`, `Total` and `Stage`, an enum, not a text) to the `IProgress` that you give, from one
  thread at a time, with the steps in increasing order. The last step is the total. A `Progress<T>` with no
  synchronization context (a console program) runs its callback on the thread pool, so two callbacks can run out of
  order: implement `IProgress<T>` yourself when the order matters. They take a `CancellationToken`
  and throw `OperationCanceledException` when you cancel it. The bone delta methods are synchronous, because they only
  convert a few numbers.
- Input that gives no morph gives a `MorphBuildException`, with a message that says what is wrong. A null argument gives
  `ArgumentNullException`, an option outside its range gives `ArgumentOutOfRangeException`, and a name, a pair of
  keys or a null item of a mesh list that the builder refuses gives `ArgumentException`. These checks run before the
  task starts.
- Each builder checks its input before it makes the resource. Where MorphMaker stops with an exception of the runtime
  (for example an index outside an array) or writes a file that no reader can read, the builder refuses the input.

Deformer map:

- `DeformerMapBuildOptions` needs `SkinBase` and `SkinMorph`: the meshes have the same vertices and faces, the base mesh
  has a texture coordinate and a normal at each face corner, and the morph mesh has normals. The map uses the first
  texture coordinates, and U from 0.5 to 1 is the width of the map. A face with a corner below U 0.5 is left out
  (the other half of the body, which the game mirrors), but a corner at most half a pixel below U 0.5 counts as a
  corner on the center line. Give both robe meshes (`RobeBase` and `RobeMorph`) or neither. The groups of the morph
  mesh are not read: a morph mesh that a 3D program exported as one object gives the same maps.
- `Species` is `Human` (the default), `Dog`, `Cat`, `SmallDog` or `Horse`. `AgeGender` is any combination of the flags
  of `AgeGenderFlags`. The form of MorphMaker turns off `Infant` and `Toddler` for a species other than `Human`. The
  builder does not check that combination, and `ts4tools morph dmap` refuses it. `Physique` is `Heavy` to `Ignore`, or `Average`. `Size` is `Draft` (256 x 512 pixels for a human,
  256 x 256 for the others) or `Final` (the default: 512 x 1024 and 512 x 512). MorphMaker has a third size that its
  form never offers, and the builder leaves it out.
- `IgnoreNormals` gives the normals map no deltas. `RobeIsCopyOfSkin` marks the robe of a map that has no robe meshes as
  a copy of the skin data (the default marks it as dropped). `Compress` calls `DeformerMapResource.Compress()` on both
  maps. `ShapeKey` and `NormalsKey` are the keys of the maps. They have no default, because MorphMaker saves a map as
  a file with no key: give the two keys that your package needs. The same key for both maps gives an
  `ArgumentException`. The game names its maps
  with the FNV-64 hash of the lower-case name (`FnvHash.Fnv64Lower`).
- The progress has 13 steps without robe meshes and 23 with them, and one more with `Compress`. These are MorphMaker's
  steps of its progress bar.
- The builder refuses, among others, these cases: only one robe mesh, a morph mesh with no normals, a base mesh and a
  morph mesh with another number of vertices or faces (the message gives both counts, and the group counts when they
  differ too), a morph that moves no pixel of the map by 0.00005 or more (MorphMaker writes a map with no data and
  a `MinCol` above `MaxCol` then), and a mesh pair in which the difference of a position or a normal is not a finite
  number, or gives a delta of the map that is larger than about 1.7e38, half of the largest float (MorphMaker writes a map with an infinite range
  then, of which no byte decodes to a number).
- The byte of a pixel is the byte whose value `SkintightMinVal + byte * SkintightDelta / 255` is nearest to the delta,
  so a delta reads back within half a step (`SkintightDelta / 255`). A delta of at most 0.0001 is 0x80, the byte of
  no delta in the game maps.
- The normal delta of a base normal comes from the morph corner of the same face at the same position, so a morph mesh
  whose normals have other indices than those of the base mesh gives the right normals map.
- The builder does not test each face for each pixel on one thread as MorphMaker does. It works on the rows in parallel,
  and it skips a face only when the face cannot pass the test of the pixel, so the map is the same. A final human map of
  the sample mesh of the tests takes 0.2 seconds, where the code of MorphMaker takes 6 seconds.
- `DeformerMapResource.Compress()` compresses each uncompressed scan line whose compressed form is smaller. A line with
  no delta (all bytes 0x80) becomes an empty line, only in a map of version 7 or 9 with 3 bytes per layer. A line with
  many changes stays as it is. `Uncompress()` gives each compressed line its pixels and each empty line a line of 0x80.
  `Compress()` and `Uncompress()` check every line before they change one. A line with the wrong size gives
  `InvalidOperationException` (`Compress`), and a damaged compressed line gives `InvalidDataException`
  (`Uncompress`). The map does not change then. The image export of a map (`DeformerMapImageConverter`) uses the same
  decoder of a line.

Blend geometry:

- The base mesh and the morph mesh come from `MorphMeshImporter.FromObj` or `FromMs3d`. Each vertex of the base mesh
  needs a vertex ID (`MorphMesh.HasVertexIds`). Use `GeomVertexIds.AddIdNumbers` to number a GEOM before you export it.
  Each group of a mesh is one LOD, and a blend geometry holds 4 LODs at most. The two meshes need the same number of
  groups, and each pair of groups the same number of vertices. The error for another number of groups gives both counts
  of the files, and says that the morph mesh must hold each LOD group of the
  base mesh: a morph OBJ with only LOD 0 for a base with 4 LODs is the usual cause. The error for a pair of groups names
  the group in both meshes and gives both vertex counts.
- `BlendGeometryBuildOptions` takes the morph name, or the key of the result (`new BlendGeometryBuildOptions(key)`).
  A key must have the BGEO type (`0x067CAA11`), and its group and instance are taken as they are: use it to replace a
  blend geometry of the game with the key that it has. Another type gives an `ArgumentException`. The result stores
  its key as its public key, so the data holds that key too. The name is not empty, not only white space, and has only
  printable ASCII chars. The hash does not keep a char above U+007F (it reads it as `?`, and the Kelvin sign U+212A as `k`), so
  two names then give one instance, and a control char does not show in a name. Another name gives an
  `ArgumentException`, as `BoneDeltaBuilder.InstanceOf` does (MorphMaker takes such a name). With a name, the key of the result is the BGEO type
  (`0x067CAA11`), group 0 and the FNV-64 hash of the lower-case name with the high bit set. `MirrorRightToLeft` takes the
  change of each vertex with X below 0 from its mirror vertex on the positive side. `IgnoreNormals` writes no normal
  deltas.
- For an OBJ morph mesh the builder does what MorphMaker does for a file from Blender: it drops an empty first group when
  the morph mesh has one group more than the base mesh, and sorts the groups by their vertex count when they are not in
  decreasing order. The sort keeps the order of groups of one size (the sort of MorphMaker does not always keep it).
- The progress has one step for each group and one more, so `Total` is the number of groups plus 1.
- The builder refuses, among others, these cases: no group or more than 4 groups, a group with no vertex, a base mesh
  with no vertex IDs, vertex IDs of a group that span more than `BlendGeometryBuilder.MaxIdSpan` (1,048,576) values,
  and a delta outside -4.096 to 4.0959 on an axis (MorphMaker wraps such a value without a message).
  `BlendVector.ToDelta()`, `TryFromDelta` and `DeltaScale` (8000) convert one vector, and `TryFromDelta` gives false
  where the builder refuses.

Bone delta:

- A `BoneEdit` holds the values of the bone delta tab of MorphMaker for one bone: `BoneHash` (the FNV-32 hash of the bone
  name, `BoneDeltaBuilder.BoneHash`), the offset, the change of the scale (0 keeps the size) and the rotation as Euler
  angles about X, then Y, then Z. A new `BoneEdit` has every value 0.
- `ToAdjustment(edit, unit, space, rig)` makes the `SlotAdjustment` for the values: the offset and the scale that
  MorphMaker saves, and the rotation in the form of the game (see the differences from MorphMaker below). `unit` is
  `BoneAngleUnit.Degrees` or `Radians`. `space` is `BoneSpace.Local` (the offset and the scale are stored as they
  are) or `Global` (the values are turned by the global rotation of the parent bone). Only `Global` reads the rig. A bone that is not in
  the rig, and every bone when the rig is null, has the identity rotation. `ToEdit(adjustment, unit, space, rig)` is the
  way back.
- `Build(name, adjustments)` makes the BOND (`RcolResource`, type `0x0355E0A6`) with the instance
  `BoneDeltaBuilder.InstanceOf(name)`: the FNV-64 hash of the lower-case name with the high bit set, and group 0.
  `Build(instance, adjustments)` takes the instance as it is, with group 0. `Build(key, adjustments)` takes a whole key
  of the BOND type (`0x0355E0A6`) with any group and instance, and refuses another type with an `ArgumentException`.
  The BOND stores its key as its public key and as the key of its block. A BOND holds at most 10,000 adjustments. `InstanceOf` refuses a name that
  is empty, only white space, or has a char outside printable ASCII, by the rule and for the reasons of the blend
  geometry name.
- A value of an edit that is not finite gives `ArgumentOutOfRangeException`, and a result that a float cannot hold gives
  `MorphBuildException`.

Rigs:

- `MorphRigs.GetRigName(species, ageGender, werewolf)` gives the name of the game rig that MorphMaker uses. `ageGender`
  has exactly one age flag (gender flags do not matter). Human: `iuRig` (infant), `puRig` (toddler), `cuRig` (child),
  else `auRig` (also a baby). A human werewolf (teen to elder): `suRig`. Dog: `cdRig` (child), else `adRig`. Small
  dog: `cdRig` (child), else `alRig`. Cat: `ccRig` (child), else `acRig`. Horse: `chRig` (child), else `ahRig`. Fox:
  `axRig`.
- `MorphRigs.GetRigKey(name)` gives the key of a rig: type `0x8EAF13DE`, group 0 and the FNV-64 hash of the lower-case
  name.
- `MorphRigs.FindAsync(species, ageGender, werewolf, gameFolder, onUnreadable, cancellationToken)` loads the rig from the
  game. A second overload takes the rig name. Without `gameFolder` it finds the game install, as `ts4tools blender`
  does (the variable `TS4TOOLS_GAME_DIR`, then Steam, the EA app and the default folders). It reads the packages in the
  order of the game (see "Game folders"), opens them read-only and gives the rig of the first package that holds it,
  or null when no package does. An empty entry is the record with which a delta build removes a resource of the game:
  when the first entry for the rig is empty, the answer is null too. `onUnreadable` gets each folder or package that it skips. A skipped package can hold
  the newer copy of the rig, so give `onUnreadable` when you must know that. The search runs on the thread pool, and so
  does `onUnreadable`. A wrong argument gives its exception before the task starts, and a token that is cancelled
  gives a cancelled task, never null. The task throws
  `DirectoryNotFoundException` when there is no game folder, `InvalidDataException` when a package holds the rig
  and its data cannot be read, and `ResourceFormatException` when the data is no rig with bones. Both messages name
  the package. The rule of "a rig with bones" has one implementation in the library, which `ts4tools blender` and
  `ts4tools morph` use too, with their own messages.
- MorphMaker ships its rigs as files, and TS4Tools ships no game data. The 13 rig files of MorphMaker were compared with
  the game data of version 1.130.87.1020 by their bones, and each one has a game rig with the same bones. The builders
  take the rig from you: they never search the game.

What differs from MorphMaker, as a user of MorphMaker notices:

- The builders refuse the cases above. MorphMaker stops with an exception or writes a map or a blend geometry that
  cannot be read.
- A deformer map has other bytes than the map of MorphMaker. MorphMaker computes the byte of a pixel from
  `(v + minVal) * 255 / delta`, where its reader and the game read `minVal + byte * delta / 255`, so each of its pixels
  reads back 1 to 2 steps above the delta. It also leaves out each face with a corner a float step below U 0.5: on the
  adult horse, all faces of the right half at the center line of the neck and the back, so that those vertices do not
  move (issue #410). It pairs the normals of the two meshes by their index, which is wrong for a morph mesh with other
  normal indices. The builder fixes these.
- The quaternion of an adjustment has the form of the game, which is not the form of MorphMaker. The game stores
  (x, y, z, w - 1) of the unit quaternion (x, y, z, w): no rotation is (0, 0, 0, 0), and a small turn has a small W
  below 0. 62 of the 63 adjustments of the base game (the BOND of `Data/Client`, game 1.130.87.1020) that hold a
  rotation beside a delta scale fit this rule within 2e-7, and a test in the game showed that (0, 0, 0, 1) turns a
  bone. The packs of that install add 275 such adjustments: 160 fit the rule, and 115 (in EP04, EP11 and EP14) fit
  neither form, 73 of them with a W above 0. None of the 338 is a unit quaternion. `ToAdjustment` writes this
  form. MorphMaker stores the unit quaternion, or W 0 when none of X, Y and Z is above 0.
- `ToEdit` reads this form: it adds 1 to W and scales to unit length. It reads a quaternion of unit length as it is
  (the game has such adjustments with the scale 1, and MorphMaker writes them). The writer of MorphMaker stores W
  as 0 when none of X, Y and Z is above 0, for example for a turn by -45 degrees about X. For a stored W of exactly 0
  with no X, Y or Z above 0 and x*x + y*y + z*z at most 1, `ToEdit` takes W = sqrt(1 - x*x - y*y - z*z), which is
  not below 0, so the file shows -45 degrees. This test comes before the test of the unit length. With x*x + y*y + z*z above 1 the quaternion is not this form: `ToEdit`
  reads it as a unit quaternion or as the form of the game, by its length. A file whose dropped W was below 0 (for example a turn by -200 degrees about X) comes back as the
  opposite turn: -160 degrees where the turn is 160. MorphMaker calls
  `Quaternion.Balance` there, which makes a W from `x*x - y*y - z*z` and gives wrong angles for a turn about Y or Z.
  So `ToEdit` shows other angles than MorphMaker for most adjustments with a rotation. It reads the 115 adjustments
  of the packs by the same rule, and no test in the game shows how the game reads them. The form of the game has
  unit length for a turn by 120 degrees (W -0.5). So `ToEdit` reads a stored W within 2e-4 of -0.5 as the form of the
  game, which is what `ToAdjustment` writes for such a turn, for example for a quarter turn about X and one about Z.
  A unit quaternion with that W (a file of MorphMaker for a turn by 240 degrees) comes back as the opposite turn.
- `ToEdit` shows no rotation for the quaternion (0, 0, 0, 1). A BOND with that quaternion beside a delta scale turns
  the bone in the game (TS4Tools 0.7.0 gave a new adjustment that quaternion). `ToAdjustment` of the values that
  `ToEdit` gives stores (0, 0, 0, 0), which the game reads as no rotation.
- `Build` stores each adjustment as it is given.
- A name is hashed in lower case with the invariant culture. MorphMaker uses the culture of the system, which gives
  another hash for a name with the letter I in Turkish.

Sample 24 reads two OBJ files, builds a blend geometry and adds it to a copy of a package. The OBJ files hold `#vid`
lines for the vertex IDs (see "Mesh files"). Sample 25 builds the two deformer maps with progress and a cancellation
token. Sample 26 changes a `BoneEdit` to an adjustment in global space with a rig of the game and builds a BOND. Each
sample runs in `tests/TS4Tools.Morphs.Tests/DocSamplesTests.cs` with made-up meshes in a temporary folder. Sample 26
skips when the game is absent.

**Sample 24: build a blend geometry from two OBJ files**

```csharp
#:project /path/to/TS4Tools/src/TS4Tools.Core/TS4Tools.Core.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Wrappers/TS4Tools.Wrappers.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Morphs/TS4Tools.Morphs.csproj
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers.CasPartResource;

// usage: dotnet run bgeo.cs -- <base.obj> <morph.obj> <copy of a package> <morph name>
await using var baseFile = File.OpenRead(args[0]);
await using var morphFile = File.OpenRead(args[1]);
MorphMesh baseMorphMesh = MorphMeshImporter.FromObj(ObjReader.Read(baseFile));
MorphMesh morphedMesh = MorphMeshImporter.FromObj(ObjReader.Read(morphFile));

var options = new BlendGeometryBuildOptions(args[3]) { MirrorRightToLeft = false };
BlendGeometryResource bgeo = await BlendGeometryBuilder.BuildAsync(baseMorphMesh, morphedMesh, options);

await using (var package = await DbpfPackage.OpenAsync(args[2], readWrite: true))
{
    package.AddResource(bgeo.Key, bgeo);
    await package.SaveAsync();
}
Console.WriteLine($"Added {bgeo.Key}");
```

**Sample 25: build the deformer maps with progress and a cancellation token**

```csharp
#:project /path/to/TS4Tools/src/TS4Tools.Core/TS4Tools.Core.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Wrappers/TS4Tools.Wrappers.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Morphs/TS4Tools.Morphs.csproj
using TS4Tools;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Hashing;

// usage: dotnet run dmap.cs -- <base.obj> <morph.obj> <copy of a package>
static ObjMesh ReadObj(string path)
{
    using var file = File.OpenRead(path);
    return ObjReader.Read(file);
}

var options = new DeformerMapBuildOptions
{
    SkinBase = ReadObj(args[0]),
    SkinMorph = ReadObj(args[1]),
    Species = Species.Human,
    AgeGender = AgeGenderFlags.Adult | AgeGenderFlags.Female,
    Physique = Physiques.Average,
    Size = DeformerMapSize.Draft,
    Compress = true,
    ShapeKey = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_longneck_shape")),
    NormalsKey = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_longneck_normals")),
};

// A Progress<T> runs the callback on the thread that made it when that thread has a synchronization context (a
// user interface). In a console program it uses the thread pool, and two lines can then print out of order.
var progress = new Progress<MorphBuildProgress>(p => Console.WriteLine($"{p.Stage}: step {p.Step} of {p.Total}"));
using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
DeformerMapBuildResult maps = await DeformerMapBuilder.BuildAsync(options, progress, cancel.Token);

await using (var package = await DbpfPackage.OpenAsync(args[2], readWrite: true))
{
    package.AddResource(options.ShapeKey, maps.Shape);
    package.AddResource(options.NormalsKey, maps.Normals);
    await package.SaveAsync();
}
```

**Sample 26: change a `BoneEdit` to an adjustment in global space and build a BOND**

```csharp
#:project /path/to/TS4Tools/src/TS4Tools.Core/TS4Tools.Core.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Wrappers/TS4Tools.Wrappers.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Morphs/TS4Tools.Morphs.csproj
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;

// usage: dotnet run bond.cs -- <copy of a package> <game folder>
RigResource rig = await MorphRigs.FindAsync(Species.Human, AgeGenderFlags.Adult, gameFolder: args[1])
    ?? throw new InvalidOperationException("The game has no rig for an adult human.");
var edit = new BoneEdit
{
    BoneHash = BoneDeltaBuilder.BoneHash("b__Head__"),
    OffsetY = 0.02,
    ScaleX = 0.1,
    RotationX = 5,
};
SlotAdjustment adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, rig);
RcolResource bond = BoneDeltaBuilder.Build("mymod_longneck", [adjustment]);

// The way back: the values of the adjustment (the angles are in degrees).
BoneEdit shown = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Global, rig);

await using (var package = await DbpfPackage.OpenAsync(args[0], readWrite: true))
{
    package.AddResource(bond.Key, bond);
    await package.SaveAsync();
}
Console.WriteLine($"Added {bond.Key}, rotation about X: {shown.RotationX:F3} degrees");
```

Limits:

- The golden tests compare the builders with the code of MorphMaker itself: 11 source files and the builder methods of
  the pinned commit run as a console program on .NET 10 on Linux. The port gives the same bytes for 9 deformer map builds
  (18 maps), 6 blend geometry builds, 24 conversions of bone values to an adjustment (the offset and the scale have
  the same bits, and the quaternion is the one of MorphMaker in the form of the game), and 36 conversions back for the
  quaternions where `Balance` changes nothing. They do not show what the Windows program gives on .NET Framework 4.8.
  The deformer map builds use the byte rule of MorphMaker for this comparison (an internal option), because the
  builder writes the nearest byte. Its other fixes give the same bytes for these samples.
- The MS3D input of the blend geometry builder has tests with values worked out by hand and no golden value.
- One test in the game (2027-01-01, macOS, game 1.130.87.1220) loaded a file of each kind under the key of a game
  file: a blend geometry (the nose tip moved forward), a pair of deformer maps (wide hips) and a bone delta of scales
  with no rotation (a wide nose). The game showed each change. A second test that day loaded a bone delta with a
  rotation under the key of the game file that tilts the eyes: 38 degrees where the game file holds 12.7. The game
  showed the larger tilt, the same for both eyes. The same rotation as a unit quaternion gave a smaller tilt (the
  form of the game reads it as about 19 degrees). The three screenshots show three different Sims, so the angles
  are estimates. A third test that day showed a bone delta that the command made under a new key (`--name`). A Sim
  modifier under a new key named it, and a copy of the chin slider of the game (a hotspot control, under the key of
  the game) named that modifier. The bone delta moved the chin bone 3 times as far as the modifier of the game, and
  the game showed the larger change. No map with a robe channel of its own, and no blend geometry or deformer map
  under a new key, was seen in the game.
- A file of MorphMaker that differs from the result of a builder for the same input and options is a reason for a new
  look.

### morph

`ts4tools morph <action>` makes the files of a CAS morph: blend geometry (BGEO), deformer maps (DMAP) and bone delta
(BOND). It is the command line of `TS4Tools.Morphs`, so the rules of the library apply: see "Mesh files (OBJ and MS3D)"
and "Morph builders (deformer map, blend geometry, bone delta)" for the file formats and the builders. This section
gives only what the command adds. `ts4tools morph --help` is the authority on options and messages.

The command needs no display and no Blender. It reads the game install only to get a rig (`--rig`), and not when you
give `--rigs`. The defaults are
the settings that TS4 MorphMaker has when it starts, with one exception: `bonedelta` has no default rig (see "Differences
from MorphMaker"). The default of `dmap --age-gender` follows the species (see "dmap"). The header of `src/TS4Tools.Cli/Commands/MorphCommand.cs` gives
the line of the MorphMaker form for each one.

#### Output rules

- `--output` is always a new package, and a missing `--output` is a usage error. An output that is the same file
  (also through a link) as a file that the run reads, or that its rig search can read, is a usage error, also with
  `--force`. These files are:
  - `--package`, the `<package>` of `add-ids` and `export-mesh`, and each mesh or bone file of the action
    (`<base mesh>`, `<morph mesh>`, `--robe-base`, `--robe-morph`, `<edits.json>`),
  - each package file of `--rigs`, and each `*.package` below a folder of `--rigs`,
  - each `*.package` below the game folder, when the run searched the game folder for a rig (`--rig` without
    `--rigs`).

  So `--package` and the `<package>` of `add-ids` and `export-mesh` are never changed.
- The tool does not refuse an output in the game folder or in a Mods folder that is not one of those files, for
  example a new file, or `Resource.cfg`. Give `--output` (and the output of `export-mesh`) a path in a scratch folder,
  as for `pack` and `replace`.
- `--package` is opened before any mesh or bone file is read. A file that is no valid package stops the run there.
- With `--package`, the output is a copy of that package with the new resources. A new resource takes the place of
  the entry with its key, and a `note:` line says so:
  `note: bond.package holds 0355E0A6:00000000:885D8E6A7E5A7430 already; the output holds the new resource in its place`.
  A package can hold more than one entry with one key. Then the new resource takes the place of the first entry in
  index order, the output holds no other entry with that key, and the note gives the count:
  `note: bond.package holds 3 entries under 0355E0A6:00000000:885D8E6A7E5A7430; the output holds the new resource in
  their place, as one entry`. Without `--package`, the output holds the new resources only. (`blender import` and
  `replace` replace only the first entry and keep the others, as in 0.7.0.)
- An existing output is an error (`error: output exists: <file> (use --force to overwrite)`, exit 1) unless you give
  `--force`. The output is written under a temporary name beside it and renamed, so a failed or cancelled run writes no
  file. The file of `export-mesh` follows the same rule. The command looks for an existing output one time, at its
  start. A file that another program puts at the output path during the run is replaced, also without `--force`, and
  no line says so. So do not give two runs the same output at the same time. `pack`, `replace`, `blender` and the other
  commands that write a package follow the same rule.
- The last line on stdout is `Wrote <output>: ...`. It names the new keys for a package, and the counts for a mesh file.
- Exit codes. The command checks its command line in two steps:
  - First it checks each rule that needs no file. Each usage error of the list below, except the last one, comes
    from this step, before the tool looks at a file or a folder that the command line names. So an output that
    exists, a folder of the output that does not exist, a missing file and a file that is no package do not hide a
    usage error.
  - Then it looks at the files, in this order: each `--rigs` path must exist, the output must not be a file that the
    run reads (the last usage error of the list, which compares files), and the tool must be able to write the
    output. Only then does it read a package, a mesh file or a bone file. An output that is a package of the rig
    search is found after the search, when the tool knows which packages the search can read.

  The exit codes:
  - 0: the output was written.
  - 2, a usage error: an unknown action or option, an option that the action does not use, a missing or wrong value,
    a `--name` that the hash cannot keep, a `dmap` species other than Human with `Infant` or `Toddler` in `--age-gender`,
    a text that is no key, a key of the wrong type (a GEOM key of `export-mesh`
    and `add-ids`, `--key`, `--shape-key`, `--normals-key`, `--rig`), a GEOM key that `add-ids` gets twice, a `--names`
    value that the file cannot hold, an empty or white-space value or argument, a `--rigs` value that names no path
    (`--rigs ,`), or an output that is an input or that the tool cannot tell from an input.
  - 1: every other error. Examples: a file that does not exist (also a `--rigs` path), a folder in place of a mesh or
    bone file, a file that cannot be read or is too large, a package that is not valid, a GEOM that the package does not hold or cannot give, a mesh or bone file
    that does not read, a build that the library refuses, a rig that is not found, an output that exists without
    `--force`, and a run that you cancel.

#### Keys and names

- `--name` must not be empty and has only printable ASCII characters, because the hash does not keep another
  character, so two names can give one key. A name that does not fit is a usage error.
- BGEO and BOND with `--name`: type `0x067CAA11` or `0x0355E0A6`, group 0, instance the FNV-64 hash of the lower-case
  name with the high bit set. `ts4tools hash my_morph --algorithm fnv64 --high-bit` prints the same value.
- BGEO and BOND with `--key`: the key as you give it, with its group and instance. Use it to replace a blend geometry
  or a bone delta of the game for a test in the game. Its type must be `0x067CAA11` for `bgeo` and `0x0355E0A6` for
  `bonedelta`. Give exactly one of `--name` and `--key`: both, or neither, is a usage error. The resource stores its
  key inside its data too, and the command writes the key that you give there.
- DMAP with `--name`: type `0xDB43E069`, group 0, and the instances are the FNV-64 hashes of the lower-case texts
  `<name>_Shape` and `<name>_Normals`, with the high bit set. This is the rule of MorphMaker for the maps of a modifier.
- DMAP with `--shape-key` and `--normals-key`: use them to replace the maps of a game morph with the keys that it has.
  Both are needed, they must differ, and both must have the DMAP type. `--name` and these two options exclude each
  other. Any key form of the other commands works.

#### export-mesh

`morph export-mesh <package> <out.obj|out.ms3d> <group>... [--names <name>[,..]] [--uv-set <n>] [--no-vertex-ids]
[--rig <name|key>] [--rigs <path>[,..]]` writes GEOMs of a package to a mesh file. The extension of the output gives the
format.

- Each `<group>` is one group of the file: a GEOM key, or GEOM keys joined with `+` (a body and a head). The export
  joins the GEOMs of a group into one mesh, as MorphMaker does. A key of another type is a usage error.
- The groups are named `TS4Mesh_lod0` to `TS4Mesh_lod3` in order. `--names` gives other names. More than 4 groups
  need `--names`. The names carry `lod0` to `lod3` because the reader of a mesh file sorts the groups by the LOD in
  their names. A mesh with these names comes back in the order of the export. Each group is one LOD of a blend
  geometry. A name that the file cannot hold is a usage error that names `--names`, before the package is read: in
  OBJ an empty name, a name with a space, a tab or a line break, or a name that two groups have; in MS3D a name of more
  than 32 UTF-8 bytes or with a NUL char, or more than 256 groups; in both, half of a surrogate pair.
- `--uv-set <n>` writes the texture coordinates of that set (default 0). A body mesh for `dmap` needs `--uv-set 1`.
- An OBJ file holds the vertex IDs of the GEOMs as `#vid` lines when every GEOM has them. When one does not, a `note:`
  line says so and the file has none. The note comes after the file is written, so a failed run writes no note. `--no-vertex-ids` writes none and
  gives no note.
- An MS3D file needs `--rig`, the game rig of the mesh, and holds the bones of each vertex. `--rig` with an OBJ file
  and `--no-vertex-ids` with an MS3D file are usage errors.

```
$ ts4tools morph export-mesh base.package base.obj 015A1849:000B79EA:E647B5B6CE7BE6DF
note: group 1 ('TS4Mesh_lod0', GEOM 015A1849:000B79EA:E647B5B6CE7BE6DF) has no vertex IDs, so the OBJ file has no #vid lines; 'morph bgeo' needs them in the base mesh: number the GEOMs with 'morph add-ids' first (--no-vertex-ids leaves out this note)
Wrote base.obj: 1 groups, 113 vertices, 104 triangles, no vertex IDs
$ ts4tools morph export-mesh numbered.package h.ms3d 015A1849:000B79EA:E647B5B6CE7BE6DF --rig auRig
note: rig auRig from the game folder <game> (TS4TOOLS_GAME_DIR)
Wrote h.ms3d: 1 groups, 113 vertices, 104 triangles, 110 joints
```

#### add-ids

`morph add-ids <package> <key>... --output <new.package> [--start <n>]` is the vertex-ID tool of MorphMaker. It writes a
copy of `<package>` with the numbered GEOMs.

- The first GEOM starts at `--start` (default 0). Each next GEOM starts after the last ID of the GEOM before it.
  Vertices with the same position and normal get the same ID.
- A GEOM that the tool refuses (a morph mesh, for example) stops the run before it writes anything. A key that is not
  a GEOM key, and a key that you give twice, are usage errors.
- When `<package>` holds more than one entry with a GEOM key that you give, the tool numbers the first entry in index
  order, the output holds only that numbered GEOM under the key, and a `note:` line gives the count.
- Stdout has one line for each GEOM and then the `Wrote` line.

```
$ ts4tools morph add-ids base.package 015A1849:000B79EA:E647B5B6CE7BE6DF --output numbered.package
015A1849:000B79EA:E647B5B6CE7BE6DF: IDs 0 to 89
Wrote numbered.package: 1 GEOMs numbered, next free ID 90
```

The IDs go into the package, not into a mesh file. Run `export-mesh` on the numbered package to get an OBJ file with
`#vid` lines.

#### bgeo

`morph bgeo <base mesh> <morph mesh> (--name <name> | --key <key>) --output <new.package> [--package <package>]
[--mirror] [--ignore-normals]` builds a blend geometry.

- Each mesh file is OBJ or MS3D. The command tells them apart by their content (an MS3D file starts with
  `MS3D000000`), so the extension does not matter. A file that has no group or no face is no mesh, and the error
  names it: `error: <file> is not an OBJ or MS3D mesh: it has no face`.
- The base mesh needs vertex IDs. The morph mesh must hold each group of the base mesh, with the same number of
  vertices in each pair. Each group is one LOD, and a blend geometry holds 4 at most.
- `--mirror` takes the change of each vertex with X below 0 from its mirror vertex on the positive side.
  `--ignore-normals` writes no normal deltas.

```
$ ts4tools morph bgeo base.obj morph.obj --name my_morph --output bgeo.package
Wrote bgeo.package: 067CAA11:00000000:885D8E6A7E5A7430, 1 LODs, 20 vectors
```

#### dmap

`morph dmap <base.obj> <morph.obj> (--name <name> | --shape-key <key> --normals-key <key>) --output <new.package>`
builds the shape map and the normals map. It reads OBJ files only: an MS3D file is an error.

- The maps use the first texture coordinates of the OBJ file. Export a body mesh with `export-mesh --uv-set 1`, as
  MorphMaker exports a body.
- `--robe-base <obj> --robe-morph <obj>` give the robe meshes. Give both or neither.
- `--no-robe-copy-of-skin` is for a call without robe meshes. By default the robe of the maps is a copy of the
  skin-tight data. With the flag, the robe is marked as dropped. With robe meshes the flag is a usage error.
- `--species`: Human (default), Dog, Cat, SmallDog or Horse. `--age-gender`: a list of Baby, Toddler, Child, Teen,
  YoungAdult, Adult, Elder, Infant, Male and Female. `--physique`: Heavy, Fit, Lean, Bony, Pregnant, HipsWide,
  HipsNarrow, WaistWide, WaistNarrow, Ignore (default) or Average.
- The default of `--age-gender` follows the species, as the form of MorphMaker does. For Human it is
  `Teen,YoungAdult,Adult,Elder,Female`, the state of the form when it starts. For the other species it is
  `Teen,YoungAdult,Adult,Elder,Male,Female`: a species button of the form checks Male and Female. The form also turns
  off Infant and Toddler for those species, so `--age-gender` with `Infant` or `Toddler` and a species other than
  Human is a usage error. The map gets the flags of the list and no other: a list with no `Male` or `Female` gives a
  map with no gender flag, as the form does when both boxes are unchecked.
- `--size final` (default) is 512 x 1024 pixels for a human and 512 x 512 for the other species. `--size draft` is
  256 x 512 and 256 x 256.
- `--no-compress` keeps the scan lines of the maps plain. By default they are compressed. `--ignore-normals` writes no
  normal deltas.
- The values are not case sensitive.

```
$ ts4tools morph dmap b0.obj m0.obj --name my_morph --output dmap.package --size draft
Wrote dmap.package: DB43E069:00000000:F39EE78C2A260E2A (shape), DB43E069:00000000:A9115E24772D0A99 (normals), Human, draft size
```

#### bonedelta

`morph bonedelta <edits.json> (--name <name> | --key <key>) --output <new.package> [--package <package>]
[--unit degrees|radians] [--space local|global] [--rig <name|key>] [--rigs <path>[,..]]` builds a bone delta from the
bones of a JSON file.

- The defaults are radians and global space, as in MorphMaker. Global space turns the values of each bone by the
  rotation of its parent bone in the rig, so it needs `--rig`. A call with neither `--space local` nor `--rig` is a
  usage error. `--rig` with `--space local` is a usage error too, because local space reads no rig.
- A bone that the rig does not hold gets a `warning:` line and no rotation:
  `warning: bone entry 2 (hash 0x12345678): the rig auRig has no such bone, so the values are not turned (no rotation)`.
- The rigs are the ones that MorphMaker uses: `iuRig` infant, `puRig` toddler, `cuRig` child, `auRig` teen to elder
  (also a baby), `suRig` werewolf, `axRig` fox, `ccRig` kitten, `acRig` cat, `cdRig` puppy and small dog child,
  `adRig` dog, `alRig` small dog, `chRig` foal and `ahRig` horse.

The bone file:

```json
{
  "bones": [
    { "bone": "b__Head__", "offset": [0, 0.02, 0], "scale": [0.1, 0, 0], "rotation": [0.1, 0, 0] },
    { "hash": "0x12345678", "offset": [0.01, 0, 0] }
  ]
}
```

The rules of the file. The command reads it strictly and every break is an error (exit 1) that names the file and the
entry, counted from 1:

- The file is one JSON object with the property `bones` and no other property. A UTF-8 byte order mark is allowed.
- `bones` is an array of objects. It has at least 1 bone and at most 10,000, and the file has at most 16 MiB.
- Each entry has `bone` (a bone name) or `hash` (the FNV-32 hash of the bone name), exactly one of them. `bone` is a
  text that is not empty. `hash` is a number from 0 to 4294967295 or a text `0x` with 1 to 8 hex digits.
- `offset`, `scale` and `rotation` are each an array of exactly 3 finite numbers. A value that is not given is 0.
- A property that an entry gives twice, and a property that is not one of these, is an error.
- A file names each bone one time. The same bone by name and by hash is the same bone.
- A scale of 0 keeps the size, and 0.5 makes the bone 1.5 times as large. The rotation turns about X, then Y, then Z.

```
$ ts4tools morph bonedelta edits.json --name my_morph --output bond.package --rig auRig
note: rig auRig from the game folder <game> (TS4TOOLS_GAME_DIR)
warning: bone entry 2 (hash 0x12345678): the rig auRig has no such bone, so the values are not turned (no rotation)
Wrote bond.package: 0355E0A6:00000000:885D8E6A7E5A7430, 2 adjustments
```

#### The rig

`--rig` names the rig, by its name (`auRig`) or by its key (`8EAF13DE:00000000:D057FCC534C1BCBB`), as the `--rig`
of `blender export`. A key of another type is a usage error. The search is the one of `blender export-rig`, with the
same notes, warnings and errors:

- The rig is looked for in each `--rigs` path in turn. A package file is read as it is. The packages of a folder are
  read in the order of the game (`ClipHeader.package`, then `*DeltaBuild*.package`, then `*FullBuild*.package`, then
  the others).
- Without `--rigs`, the rig comes from the packages of the game folder, in the same order. The folder is
  `TS4TOOLS_GAME_DIR`, else the Steam library, the EA app entry or the default folder. A `note:` line names it:
  `note: rig auRig from the game folder <game> (TS4TOOLS_GAME_DIR)`. With `--rigs`, the game folder is not searched.
- `--rigs` without `--rig` is a usage error, and so is a `--rigs` value that names no path. A `--rigs` path that does not exist is an error (exit 1), and so is a rig
  that no searched package holds: `error: rig auRig (8EAF13DE:00000000:D057FCC534C1BCBB) not found in the game folder
  <game>; give --rigs <path> or set TS4TOOLS_GAME_DIR`. With `--rigs`, the text ends in `; give a --rigs path that holds the rig`.
- A package that cannot be read gets a `warning:` line, and the search goes on. An empty entry in a package of a folder
  removes the rig there (a `note:` line says so). Data under the key of the rig that is no rig with bones stops the
  run with an error that names the package.

#### Workflow

```bash
export TS4TOOLS_GAME_DIR=<game>
T=src/TS4Tools.Cli/bin/Release/net10.0/ts4tools
K=015A1849:000B79EA:E647B5B6CE7BE6DF                       # a GEOM of the base mesh: `$T list <package> --type 0x015A1849`
mkdir -p in/resources
$T extract <game>/Data/Client/ClientFullBuild0.package $K in/resources/015A1849_000B79EA_E647B5B6CE7BE6DF.geom
$T pack in/ base.package                                   # a scratch package with that one GEOM
$T morph add-ids base.package $K --output numbered.package # 1. vertex IDs
$T morph export-mesh numbered.package base.obj $K          # 2. the base mesh, with #vid lines
cp base.obj morph.obj                                      # 3. edit morph.obj in a 3D program (same vertices, same order)
$T morph bgeo base.obj morph.obj --name my_morph --output bgeo.package               # 4. blend geometry
$T morph export-mesh numbered.package b0.obj $K --no-vertex-ids                      # 5. a mesh for the maps
$T morph dmap b0.obj m0.obj --name my_morph --output dmap.package --package bgeo.package   # 6. maps into the same package
$T morph bonedelta edits.json --name my_morph --output out.package --package dmap.package --rig auRig   # 7. bone delta
$T scan out.package --roundtrip                            # 8. every resource parses and round-trips
```

Step 5 uses `--uv-set 0` because the sample GEOM is a head. A body mesh for a real map comes from a body GEOM with
`--uv-set 1`. Step 3 makes `m0.obj` from `b0.obj` in the same way.

#### Differences from MorphMaker

`src/TS4Tools.Cli/Commands/MorphCommand.cs` and `MorphBoneFile.cs` list each planned difference from legacy in their
headers. The command differs from the MorphMaker form in these ways:

- MorphMaker writes each result as a loose file (`.bgeo`, `.dmap`, `.bond` or a numbered `.geom`) in a save dialog.
  The command writes a package, because the game reads a package and the other commands work on one.
- `export-mesh` reads the GEOMs of a package that you give. MorphMaker exports the meshes that it ships, and TS4Tools
  ships no game data (`DECISIONS.md` D-0027).
- `bgeo` tells OBJ from MS3D by the content of each file. MorphMaker looks at the extension of the base file only.
- `add-ids` writes the numbered GEOMs into a copy of the package and no mesh file. `export-mesh` writes the mesh file.
- `bonedelta` reads the bones from a JSON file, where MorphMaker has a form that takes one bone at a time. The file
  names a bone by its name or by its hash.
- A bone file that names one bone twice is an error. MorphMaker adds an adjustment each time, so its BOND can hold two
  adjustments for one bone. In a file that you write by hand, a second entry for a bone is most likely a mistake, and
  one entry holds all the values of a bone. No BOND with two adjustments for one bone was tried in the game.
- A bone file with no bone is an error. MorphMaker can save a BOND with no adjustment, which moves no bone.
- `bonedelta` reads one `--unit` and one `--space` for all bones. In MorphMaker you can switch the unit or the space
  between two bones, so one BOND can hold bones that were entered in two spaces.
- `bonedelta` makes a new BOND from the file at each run. MorphMaker can also open a BOND file and change it. To change
  a BOND, edit the bone file and run the command again.
- MorphMaker asks before it starts a new BOND or deletes an adjustment, and its save dialog proposes a file name and
  asks before it replaces a file. The command asks nothing: `--output` has no default, and an existing output needs
  `--force`.
- `bgeo --key` and `bonedelta --key` take a key of any group and instance. MorphMaker gives a BGEO and a BOND group 0.
  The maps of `dmap` have keys, where MorphMaker saves each map as a file with no key.
- The rig comes from `--rigs` or the game install, and only from a package. MorphMaker ships its rigs and also reads a
  loose RIG file. To use a loose rig file, put it into a package with `pack` and give its key to `--rig`.
- `export-mesh` names the groups `TS4Mesh_lod0` to `TS4Mesh_lod3`, where MorphMaker names the head groups
  `TS4Head_lod0` to `TS4Head_lod3`, because the command exports any GEOM.
- `add-ids --start` refuses a negative number. MorphMaker takes one, and its vertex-ID tool counts it as 0.
- `--name` has only printable ASCII characters (see "Keys and names"). MorphMaker refuses only a name that is empty or a
  space.
- A mesh file has at most 512 MiB, and a bone file at most 16 MiB and 10,000 bones. MorphMaker has no such limit.
- `bgeo --mirror` is an option of the command. The code of MorphMaker reads its mirror box, but the form hides it, so a
  MorphMaker user cannot turn it on.
- `dmap --age-gender` takes each flag on its own (for example `Teen` alone, or `Baby`). The form has one box for the four
  ages Teen to Elder and no box for Baby.
- `bonedelta` has no default rig. The form starts with the adult rig chosen (`MakeBoneDelta.cs` line 36), so a form user
  in global space chooses no rig. The command needs `--rig` for global space. The 13 rig files of MorphMaker are game
  data, which TS4Tools never copies or ships, and the rig of a species and an age comes from the game install of the
  user (`DECISIONS.md` D-0028, `docs/licensing.md`, "TS4 MorphMaker"). So the user names the rig (`--rig`) and where to
  find it (`--rigs`, or the game install).
- `export-mesh --uv-set` takes any whole number from 0. The form offers UV0 and UV1 only. For a GEOM that has no such UV
  set, the export stops with exit 1 and a message that names the GEOM and the group and gives the UV sets that the GEOM
  has (for example `GEOM 1 of group 1 ('TS4Mesh_lod0') has no UV set with the index 2: its 2 UV sets have the indices
  0 to 1.`).
- `export-mesh` needs `--rig` for an MS3D file. The form takes the rig from the age of the head mesh that the user
  chose (`MakeBGEO.cs` line 108) and ships the rigs. The command exports any GEOM of a package and ships no rig.
- `export-mesh` writes the vertex IDs of the GEOMs into an OBJ file by default, and `--no-vertex-ids` leaves them out.
  The form has no such choice: its head export always writes them (`MakeBGEO.cs` line 114) and its body export never
  (`MakeDMAP.cs` line 106). A GEOM with no vertex IDs gets a `note:` line, and the file has no `#vid` lines.
- `add-ids` reads GEOM resources of a package by their keys. The form reads one loose GEOM file at a time, asks for its
  start number, and shows the last ID that it used (`MakeBGEO.cs` lines 340-366). With several keys the command numbers
  them in the order of the command line, and each GEOM starts after the last ID of the GEOM before it.
- `bonedelta` stores a rotation in the form of the game files: (x, y, z, w - 1) of the unit quaternion (x, y, z, w)
  with w at or above 0, and (0, 0, 0, 0) for no rotation. So a small turn has a small W below 0. MorphMaker stores
  the unit quaternion, or W 0 when none of X, Y and Z is above 0. "Morph builders (deformer map, blend geometry, bone delta)" above gives the game data and
  the test in the game behind this form, and how `BoneDeltaBuilder.ToEdit` reads both forms.

The builders keep the differences that the library sections list (for example the nearest byte of each map pixel).

#### Limits

- Tests compare the builders with the code of MorphMaker on made-up meshes, and `tests/TS4Tools.Cli.Tests/MorphCommandTests.cs` runs the actions.
- One test in the game (2027-01-01, macOS, game 1.130.87.1220) loaded a file of each kind under the key of a game
  file: a blend geometry (the nose tip moved forward), a pair of deformer maps (wide hips) and a bone delta of scales
  with no rotation (a wide nose). The game showed each change. A second test that day loaded a bone delta with a
  rotation under the key of the game file that tilts the eyes: 38 degrees where the game file holds 12.7. The game
  showed the larger tilt, the same for both eyes. The same rotation as a unit quaternion gave a smaller tilt (the
  form of the game reads it as about 19 degrees). The three screenshots show three different Sims, so the angles
  are estimates. A third test that day showed a bone delta that the command made under a new key (`--name`). A Sim
  modifier under a new key named it, and a copy of the chin slider of the game (a hotspot control, under the key of
  the game) named that modifier. The bone delta moved the chin bone 3 times as far as the modifier of the game, and
  the game showed the larger change. No map with a robe channel of its own, and no blend geometry or deformer map
  under a new key, was seen in the game. The files came from this command
  (`--key`, `--shape-key`, `--normals-key`). No MS3D file that it wrote was opened in MilkShape 3D.
- The sample commands above ran on a head GEOM of `ClientFullBuild0.package` and on made-up edits. The edits are no
  real morph.
- The command writes the morph resources only. It does not change a sculpt or a CAS part to point at them. Use the
  library for that (`SculptResource`).
- A mesh file that the command reads has at most 512 MiB, and a bone file at most 16 MiB. The limit holds also for a
  file that reports no length (a pipe): the command reads one byte past the limit at most and then stops with an
  error that names the file.
- A named pipe (FIFO) with no writer as a mesh file or a bone file makes the run wait. Ctrl+C ends that wait with
  `error: cancelled`. A FIFO given as a package (`<package>`, `--package` or a file of `--rigs`) makes the run wait
  until a writer opens it, as it does for the other commands. Ctrl+C does not end that wait.
- `bgeo --key` and `bonedelta --key` were added for a test in the game. That test is the one above.

### extract / replace

- `ts4tools extract <package> <key> <file>` writes the decompressed bytes of one resource. With
  `--use-s4s-filenames` the `<file>` argument is optional. Without `<file>`, the output goes to the current directory
  under the name that `unpack --use-s4s-filenames` gives the resource, and a file that has that name already is not
  overwritten; a failed write removes the file that it made. A `<file>` that you name is written in place, as 0.5.0
  wrote it, so a pipe and a symbolic link work, and an existing file keeps its mode. When `<file>` is the standard
  output (`/dev/stdout`, `/dev/fd/1`, `/proc/self/fd/1`, or a symbolic link to one of them), the tool writes the data
  to its standard output and does not open the path, and the line "Extracted ..." goes to stderr. So stdout holds the
  data only, and `>`, `>>`, a pipe, a socket and a terminal work, also when the program that starts the tool makes
  its end non-blocking (Node.js does). A reader that closes the pipe before the end (`| head -c 4`) makes the
  command fail with an `error:` line and exit 1, as in 0.5.0. A closed standard output (`>&-`) gives
  `error: the standard output is closed`, and one that is open for reading only (`1</dev/null`) gives
  `error: the standard output is not open for writing`, with exit 1. With `2>&1` into one file, the lines of stderr (a `warning:` line and the
  "Extracted" line) follow the data. Do not give `/dev/stderr`: the `warning:` lines go there too and mix with the
  data. An existing `<file>` is overwritten. A SimData resource follows the rule of `unpack`: S4S XML when that XML gives back the same bytes, else binary with a `note:` line.
- `ts4tools replace <package> <key> <file> [--output <package>]` swaps one resource's bytes for the file. A SimData file that holds XML text is converted to binary, and a `note:` line says so. Without `--output` it edits `<package>` in place. Always pass `--output` for anything that is not your own scratch copy.

### hash

`ts4tools hash <text>...` computes the FNV hashes of a text, for the id of a new resource or string. It needs no package and no game.

```
$ ts4tools hash my_mod
my_mod
  FNV-32            0xA75CB4FE          2807870718
  FNV-32, high bit  0xA75CB4FE          2807870718
  FNV-64            0x2AB1C925B4441CFE  3076461184246095102
  FNV-64, high bit  0xAAB1C925B4441CFE  12299833221100870910
  FNV-24            0x5CB459            6075481
```

- "High bit" means that the top bit of the hash is 1. Tuning XML writes an id in decimal (`s="..."`). Resource keys use hex. The file names of `unpack` use hex without `0x`.
- `--algorithm fnv24|fnv32|fnv64` prints only the value, one line for each text. `--high-bit` sets the top bit (not for `fnv24`), and `--decimal` prints decimal. Example: `id=$(ts4tools hash my_mod --algorithm fnv64 --high-bit)`. For a file name in an unpack folder, remove the `0x`: `${id#0x}`. `pack` ignores a file that has `0x` in its name.
- `--json` writes an array with one object for each text: `text`, then `fnv32`, `fnv32HighBit`, `fnv64`, `fnv64HighBit` and `fnv24` in hex, each followed by the same name with `Decimal` (for example `fnv64Decimal`). The values are strings, because many JSON readers lose digits of a 64-bit number.
- Letter case does not change a hash. A text with characters that are not ASCII gives a `warning:` line, because the hash uses `?` in their place. A text with a space at its start or end, or with a line end, a tab or another control character, also gives one, because the hash includes it. The warning shows a control character, a format character (for example U+202E), U+2028, U+2029 and a backslash as an escape (`\r`, `\u202E`, `\\`), and a control or format character above U+FFFF with 8 digits (`\U000E0001`). To hash several names, give each name as its own argument.
- A text that is empty or has only spaces is a usage error (exit code 2). If a text starts with `-`, put `--` before it, and put the options before the `--`. Everything after `--` is text.
- Which hash: `ts4tools hash --help` has the list. The reasons, with counts over 708 mod packages:
  - Interactions, buffs and the aspirations of a Sim with their objectives: FNV-64. Of 8,210 interactions, 4,374 have the FNV-64 hash of their name as the instance, 2,023 have it with the high bit, 316 have the FNV-32 hash (with or without the high bit), and 1,497 have another value.
  - All other tuning: FNV-32, because an FNV-32 id fits in 32-bit and 64-bit fields. The game keeps the ids of some types in `uint32` fields, and a 64-bit id does not fit there. Known cases are the traits of dating candidates (`MatchmakingCandidateData.trait_ids`), the traits that are relationship expectations (`SimKnowledge.known_relationship_expectations_ids`), relationship bits (`RelationshipTrack.track_bit_id`), bucks perks (`BucksData.UnlockedPerk.perk`), household milestones, achievements and their objectives (`HouseholdMilestoneDataTracker`, `AccountEventDataTracker`), and recipes in the picker of family recipes (`PickerBaseRowData.option_id`). This list can be incomplete. Many mods use FNV-64 for other types too. The cost of FNV-32 is that two names get the same hash more easily.
  - The name that a CAS part stores gives its instance for 16 of 2,189 CAS parts only, so any name that no other mod uses is good for a new one.
  - The top byte of a string table instance is the language (see "8. Hashing"), so do not use the high bit there.
  - A SimData resource has the instance of its tuning: 9,825 of 9,884 have the instance of another resource in the package.
- The command does not give the clip hash of s4pe (`FNV64CLIP`). The game finds a clip by the FNV-64 value as the command prints it without `--high-bit`. If the top bit of that value is 1, keep it.

### Agent workflow: edit a package without writing C#

1. `ts4tools info my.package` and `ts4tools list my.package --type 0x03B33DDF --json` to see what is inside.
2. `ts4tools unpack my.package work/`.
3. Edit files in `work/resources/`:
   - tuning and other XML/text: edit them as text (keep UTF-8, keep line endings);
   - STBL: do not hand-edit the binary; use the library (Samples 4 and 14) to write a new `.stbl` into `work/resources/`, or `extract` one, edit it in a small C# script and `replace` it;
   - other binary: hex-edit with care, keeping sizes consistent with the format.
4. `ts4tools pack work/ out.package` (add new files named `<T>_<G>_<I>.<ext>` to add resources).
5. Verify: `ts4tools compare my.package out.package` to review exactly what changed, then `ts4tools scan out.package --roundtrip`. Note that scan exits 1 whenever any resource is merely unwrapped or newer than legacy, which is normal for game data; compare its per-type counts against a scan of the original rather than relying on the exit code.

### Edit many XML resources at once

`ts4tools` has no XML transform of its own. Use `unpack`, any tool that changes files, and `pack`. That reads the
package one time and writes it one time, however many resources change. Give `unpack` the types that you edit, so that
a large package needs no full unpack:

```bash
T=ts4tools
$T unpack in.package work/ --type 0x03B33DDF        # only the types to edit
for f in work/resources/*.xml; do
  xsltproc fix.xsl "$f" > "$f.tmp" && mv "$f.tmp" "$f"
done
$T pack work/ out.package                           # the other resources come from in.package
$T compare in.package out.package                   # each changed resource
$T scan out.package --roundtrip
```

`xsltproc` is on macOS and on most Linux systems. Saxon, `sed`, Python or any other tool works the same way. Keep
`in.package` where it is until `pack` ends, or give its new place with `pack --source`.

`compare` reports each resource whose bytes changed, also when only the form of the XML changed. An XML tool reads the
XML and writes it again, and that can change bytes that you did not mean to change. Check these points so that
`compare` shows only the real changes:

- Encoding: keep UTF-8. Tell the tool to write UTF-8 (in XSLT, `<xsl:output encoding="utf-8"/>`).
- The byte order mark (BOM, the bytes `EF BB BF` at the start): keep it if the file had one, and do not add one. Look
  with `head -c 3 file | xxd`.
- Line endings: tuning files in the game and in mods often have CRLF line endings. An XML parser turns CRLF into LF,
  so the output has LF. Write CRLF again if the file had it (for example `sed -i 's/$/\r/'` on the LF output, or
  `unix2dos`).
- The XML declaration, the quotes around attribute values, the order of attributes, empty elements (`<T/>` or
  `<T></T>`) and the space between elements can change. Copy the declaration of the input, and use an XSLT with
  `<xsl:output method="xml" indent="no"/>` and an identity template that copies each node that you do not change.
- Change only the files that need a change. A file that the tool rewrites with no real change still shows in
  `compare` when its bytes differ. Test with `grep -l` first, and run the tool on those files only.

## 15. Further reading

- `AGENTS.md`: repo rules and build commands.
- `docs/real-data-validation.md`: how the library was validated against real packages.
- `docs/unsupported-resources.md`: generated list of resource types and versions the wrappers cannot handle (created by `scripts/scan-unsupported.sh`).
- `docs/legacy-analysis/`: notes on the legacy s4pi/s4pe code.
