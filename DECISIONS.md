# Decisions

This file records the decisions that change a contract, a rule or the direction of TS4Tools. Each entry gives the
decision, the reason and the options that were not taken. A person or an agent can read an entry later and judge the
decision again.

The design documents stay in `docs/superpowers/specs/`. An entry links to its design document and does not copy it.

## Rules

- The entry with the highest number is first. The number gives the order in which the entries were added, not the
  date of the decision.
- An entry does not change after it is accepted, except for its status and for a link that no longer leads to its
  target. A new decision gets a new entry that names the entry it replaces. The status of the old entry then says
  `replaced by D-xxxx`.
- An entry describes the code on the day the entry was written (the `Written` line), which can be later than the
  day of the decision (the `Date` line). A fact that became true between those two days has its date and is in the
  paragraph `Later facts`. The code and `AGENTS.md` describe the code as it is now.
- A change needs an entry when it changes a contract (an API, a command line option, a file format), a rule of the
  project, or the direction of the project, and the reason is not clear from the code alone. `AGENTS.md` states the
  same rule.
- An entry states only what the code, the documents, the changelog, the issues and the pull requests confirm. When a
  record gives no reason for an option that was not taken, the entry says so.

## Format of an entry

```
## D-0000: short title

- Date: the day of the decision
- Written: the day the entry was written
- Status: accepted, replaced by D-xxxx, or withdrawn

Context: the problem, in two or three sentences.

Decision: what was decided.

Later facts: what became true between the day of the decision and the day the entry was written, each fact with its
date. Leave this paragraph out when there is no such fact.

Options that were not taken:

- Each option with its reason.

Consequences: what the decision costs, and what would make it worth a new look.

Links:

- The issue, the pull request, the design document.
```

## D-0028: the morph builders give a resource, take their input from the caller, and are checked against the code of TS4 MorphMaker run on .NET 10

- Date: 2026-12-31
- Written: 2026-12-31
- Status: accepted

Context: issue #142 ports the three morph builders of TS4 MorphMaker: the deformer maps (`MakeDMAP.cs`), the blend
geometry (`MakeBGEO.cs`) and the bone delta (`MakeBoneDelta.cs`). In MorphMaker they are event handlers of a WinForms
window. They read their input from text boxes, show a progress bar, report an error in a dialog and save a file.
MorphMaker does not run on the machines that build TS4Tools, so D-0027 had no result of MorphMaker to compare with.

Decision:

- The builders are in `src/TS4Tools.Morphs`, as D-0027 says: `Deformers/DeformerMapBuilder`,
  `BlendGeometry/BlendGeometryBuilder`, `BoneDeltas/BoneDeltaBuilder`, with `Building/MorphBuildProgress` and
  `Building/MorphBuildException`. A builder takes meshes that are in memory (`ObjMesh`, `MorphMesh`) and gives a
  wrapper of `TS4Tools.Wrappers` (`DeformerMapResource`, `BlendGeometryResource`, an `RcolResource` with one
  `BondBlock`). It reads and writes no file. The caller saves the resource.
- The DMAP and BGEO builders are async, report a `MorphBuildProgress` to an `IProgress` of the caller and take a
  `CancellationToken`. The stage of the progress is an enum value and not an English text. The bone delta methods
  are synchronous, because they only convert a few numbers.
- Input that gives no morph gives a `MorphBuildException`. Where MorphMaker stops with an exception of the runtime
  for such input (an index outside an array), or writes a file that cannot be read, the builder refuses the input
  with a message. Each such case is a planned difference from legacy in the comment at the top of the file of the
  builder. Examples: a base mesh with no vertex IDs for a BGEO, more than 4 groups for a BGEO, a delta outside the
  range of a BGEO vector (MorphMaker wraps the value), and a morph mesh that moves no pixel of a deformer map
  (MorphMaker writes a map with `MinCol` above `MaxCol`).
- The deformer map sampler does not test every face for every pixel on one thread, as `GetDeltas` does. It works
  on the rows in parallel, and `UvFaceGrid` skips a face for a pixel only when the face can pass neither test of
  `PointInOrNearMesh`. The order of the faces stays. The line-by-line port of the loop stays in the library as an
  internal sampler, and tests compare both samplers bit for bit. A final human map of the sample mesh takes 0.2
  seconds, where the code of MorphMaker takes 6 seconds.
- `DeformerMapResource` gets `Compress()` and `Uncompress()`, ports of `DMAP.cs` lines 697-802 and 629-695. They
  are in the wrapper, because the wrapper already decodes a compressed line for the image export, and that export
  now uses the same decoder. They follow D-0026: `Compress` makes an empty line (flag 2) only for a map of version
  7 or 9 with 3 bytes per layer. `BlendVector` gets `ToDelta`, `TryFromDelta` and `DeltaScale`.
- The bone delta conversion does not port `Quaternion.Balance` (`Geometry.cs` lines 1041-1052). That method computes
  W from `x*x - y*y - z*z`, where a unit quaternion needs `x*x + y*y + z*z`, and it loses the sign of W. MorphMaker
  calls it before it shows the angles of a stored adjustment, so it shows wrong angles for a rotation with Y or Z
  not 0. `ToEdit` scales the quaternion to unit length in its place. `ToAdjustment` has no such call in MorphMaker.
  When this decision was made, `ToAdjustment` gave the quaternion of MorphMaker and `ToEdit` read a stored
  quaternion as a unit quaternion. Game data later decided against that form: both now use the form of the game
  (D-0024, "The quaternion of an adjustment with a delta scale").
- A built BOND keeps the W of each quaternion. The writer of MorphMaker stores W as 0 when none of X, Y and Z is
  above 0 (`BOND.cs` lines 203-210), which also changes the identity (0, 0, 0, 1) and a rotation with negative X.
  This is the behavior that `BondBlock` already had (D-0024).
- The rig of a species and an age comes from the game install of the user (`Rigs/MorphRigs`), as D-0027 and
  `docs/licensing.md` say. The 13 rig files of MorphMaker were compared with the game data of version 1.130.87.1020
  by their bones. Each one has a game rig with the same bones: `auRig`, `cuRig`, `puRig`, `iuRig`, `acRig`,
  `ccRig`, `adRig`, `cdRig`, `alRig`, `ahRig`, `chRig`, `axRig` and `suRig` (the werewolf). The builders still take
  the rig from the caller. The rule for the order of the game packages moved from `TS4Tools.Cli` to
  `TS4Tools.Core` (`FileTable/GamePackages`, internal), so that the command line tool and the library use one rule.
  `TS4Tools.Morphs` compiles that source file into its own assembly, under the namespace
  `TS4Tools.Morphs.FileTable`, as `TS4Tools.Blender` does with `TemporaryFile.cs`. It has no `InternalsVisibleTo` grant of Core: a package dependency gives a lowest version
  only, so a later `TS4Tools.Core` with another internal class breaks an older `TS4Tools.Morphs` at run time.
- No DXT encoder is added. The issue asked for a replacement of the native `squishinterface` library. No `.cs`
  file of MorphMaker calls that library (`docs/licensing.md`), and the three builders make no DXT image.
- The golden values of the tests come from the code of MorphMaker itself. A console program outside the repository
  compiles 11 source files of the pinned commit with no change (`OBJ.cs`, `DMAP.cs`, `Geometry.cs`, `Enums.cs`,
  `BGEO.cs`, `BOND.cs`, `RIG.cs`, `MS3D.cs`, `FNV.cs`, `GEOM.cs`, `TGI.cs`) and the builder methods of
  `MakeDMAP.cs`, `MakeBGEO.cs` and `MakeBoneDelta.cs`, with the window controls turned into parameters. It runs on
  .NET 10 on Linux. The inputs are meshes that this project made. The tests hold those inputs and the bytes or the
  SHA-256 of each result (`tests/TS4Tools.Morphs.Tests/Golden`). No file of MorphMaker is in the repository. For
  each sample the port gives the same bytes as that program: 9 deformer map builds (18 maps: draft and final
  size, human, dog and cat, with and without a robe, compressed, with no normals), 6 blend geometry builds (plain,
  mirror, no normals, vertex IDs in another order, no change), 24 conversions of bone values to an adjustment (after
  D-0024 the offset and the scale have the same bits, and the quaternion is the one of MorphMaker in the form of
  the game), and 36 conversions of an adjustment to bone values
  for the quaternions where `Balance` changes nothing ((1, 0, 0, 0), (0, 0, 0, 0) and (0, 0, 0, 1)). The 4 sample
  BOND files differ from the port only in the W values that MorphMaker stores as 0.
- The deformer map tests run the builder with the internal rule `DeformerMapRules.MorphMaker`, which writes the
  pixel byte of MorphMaker. That byte is the only thing that the rule changes. The public builder always uses
  `DeformerMapRules.Fixed`. A test shows that each byte of the fixed rule is 1 or 2 below the byte of MorphMaker on
  the samples, with the same header and the same robe channels.
- The byte of a deformer map pixel is `(byte)` of a negative double in MorphMaker (`DMAP.cs` lines 233-241). C#
  does not define the result. The port writes `(byte)(int)`, the rule of the x64 runtimes. On .NET 10 the code of
  MorphMaker gives the same bytes with and without that change.
- The builder does not keep a defect of MorphMaker that this work found. Each one is a planned difference from
  legacy in the comment of its file, with a test:
  - The byte of a pixel. MorphMaker computes it from `(v + minVal) * 255 / deltaVal` (`DMAP.cs` lines 233-241),
    and its own reader computes the value back from `minVal + byte * deltaVal / 255`. `minVal` is negative, so the
    stored byte is 1 to 2 steps above the exact one: with a range of 0.14 a delta of -0.01 reads back as
    -0.009059. The builder writes the nearest byte, `round((v - minVal) * 255 / deltaVal)`, cut to 0 to 255. A
    component within 0.0001 of zero stays 0x80, as in MorphMaker. The game data (version 1.130.87.1020) stands
    behind both rules: all 1,292 maps of version 7 have a range with `minVal = -deltaVal / 2`, as this formula
    expects, and in each of the 1,242 maps with data 0x80 is the most common byte, also at the border of the data
    (69.6% of 321,015,234 skin-tight bytes).
  - The center line of a mesh (issue #410). `TrianglesUV1` drops a face when a corner has U below 0.5. In the horse
    mesh of that report, the 14 vertices that move on the center line each have a copy at U = 0.5 - 0.000001,
    which is 0.001 pixel left of the map. MorphMaker drops every face of the right half at the center line, the
    map starts at column 13, and those vertices get no delta. The builder puts a corner that is at most half a
    pixel left of the map on the map and keeps the face. For that mesh the map then starts at column 0, and the
    Y delta of a center vertex reads back with a largest error of 0.00116, where one step is 0.00102.
  - The delta of a normal. `DeltaOBJ` (`OBJ.cs` lines 459-478) places the morph normals by position index and
    subtracts them by normal index. The builder pairs each base normal with the morph normal of the same corner
    of the same face. When the corners of one base normal have different morph normals, the last corner in face
    order wins, which is the order of MorphMaker. Where MorphMaker is right, the result is the same.
  - Two points at the same distance in `GetInterpolatedDeltas`. MorphMaker sorts with `List.Sort`, which does not
    keep their order. The builder takes the first in list order.
  - The comparison of a robe row with the skin row. MorphMaker compares the whole row. The builder compares the
    columns `MinCol` to `MaxCol`, the ones that the map stores.
  - A difference that is not a finite number, or a range that is not. MorphMaker takes each difference of a base
    and a morph value (`DeltaOBJ`) and writes the map with any range. Two finite values of opposite sign can differ
    by more than a float holds, and a mesh that a program makes can hold any value. The range of a map is a little more than
    twice its largest delta (the delta of a pixel comes from the differences of the vertices around it), so a delta
    above half of the largest float (about 1.7e38) gives an infinite range too. No byte of such a map decodes to a number. The encoder of the map (`DeformerMapEncoder`) is the one place
    that every delta and the range pass, and it refuses a delta or a range that is not finite with a
    `MorphBuildException`. `DeltaMesh` refuses a difference that is not finite before that, with a message that
    names the vertex or the normal.
  - The name of a blend geometry or a bone delta. The hash of MorphMaker does not keep a char above U+007F
    (it reads it as `?`, and the Kelvin sign U+212A as `k`), so `café` and `cafè` give one instance, and one morph replaces the other in the game. Both builders refuse a name
    with a char outside printable ASCII with one check (`MorphNames`). That also refuses a control char, which the
    hash keeps and which does not show in a name.
  - `Compress` keeps a compressed line only when it is smaller than the plain line. MorphMaker also keeps one of
    the same size. All 198,831 compressed lines of the game maps with 3 bytes per layer are smaller, by at least
    24 bytes.
- The deformer map builder does not compare the group counts of the base and the morph mesh. It reads no group of
  the morph mesh, and the morph mesh of the report of #410 has 1 group where the base mesh has 2. Other face or
  vertex counts give a `MorphBuildException` with both counts.
- A scale in global space keeps the conversion of MorphMaker, with its limit. A BOND stores a scale along the
  axes of the bone only, so a scale along a global axis has no exact form unless the rotation of the bone is a
  multiple of 90 degrees. On `Neck1` of `ahRig`, a scale of 0.5 on global Y is stored as (0.195, 0.350, 0), and
  `ToEdit` gives it back as (0, 0.299, 0.250). The remarks of `BoneDeltaBuilder` state the limit.
- `TS4Tools.Morphs` becomes a NuGet package, as D-0027 planned for this step. Its API is now under the changelog
  rule.

Options that were not taken:

- Keep the single loop of `GetDeltas`. It gives the same map, 30 times slower, and the user interface of issue
  #144 needs a build that a user can wait for.
- Put the scan-line compression into `TS4Tools.Morphs`. The decoder of a compressed line is in the wrapper, and a
  second place for the rules of a scan line (D-0026) is a second place to get them wrong.
- Keep the bytes of MorphMaker for a pixel, a normal and the center line, so that a map equals a map of
  MorphMaker. A first version of this work did that. Each of the three gives a morph that differs from the mesh
  of the user, and the report of #410 shows that a user sees it.
- Refuse a scale in global space for a bone whose rotation is not a multiple of 90 degrees. MorphMaker takes it,
  and the result is close for a small scale.
- Port `Balance` so that `ToEdit` shows what MorphMaker shows. A user who reads wrong angles and saves them
  changes the rotation of the bone.
- Write the W of a BOND quaternion as MorphMaker does. D-0024 decided that for `BondBlock`, and a built BOND goes
  through the same writer as an edited one.
- Give the builders a path of the game folder and let them find the rig and the base mesh. A library that reads
  the game install in a builder is hard to test, and the command line tool of #143 and the application of #144
  already know where the game is.
- Take the expected values only from the cited lines by hand, as #141 did. That checks what the reader of the code
  understood. A run of the code checks what the code does.
- Commit the console program as a test tool. It is made of files of MorphMaker, and the repository holds no file
  of the reference (`AGENTS.md`).

Consequences: the golden values show that the port equals the code of MorphMaker on .NET 10 for the samples. They
do not show what the Windows program gives on .NET Framework 4.8: a difference in the floating-point code of the
two runtimes is possible, and none was looked for. The MS3D input of the blend geometry builder has tests with
values worked out by hand and no golden value. No built morph was loaded in the game when this decision was made.
Tests in the game on 2027-01-01 loaded a blend geometry, a pair of deformer maps and two bone deltas (D-0024, and
`docs/agent-guide.md`, "Limits" of the morph builders). A deformer map of
the builder differs from a map of MorphMaker for the same input in the bytes of its pixels. A user of MorphMaker who
moves to TS4Tools gets another result in the cases that the builders refuse, in the angles that `ToEdit` gives,
and in the quaternion of a BOND: after D-0024 the builder stores a rotation in the form of the game,
(x, y, z, w - 1), where MorphMaker stores the unit quaternion (with W 0 when none of X, Y and Z is above 0). A file of MorphMaker that differs from the result of a builder for the same
input and the same options, or a morph that the game does not show as MorphMaker's does, is a reason for a new
look.

Links:

- Issue #142, epic #137, the command line tool in #143 and the user interface in #144.
- D-0027 for the mesh files and the project, D-0024, D-0025 and D-0026 for the wrappers.

## D-0027: mesh files are read into a library of their own, and an imported mesh is not a GEOM

- Date: 2026-12-29
- Written: 2026-12-29
- Status: accepted

Context: issue #141 ports the mesh file code of TS4 MorphMaker: the OBJ and MS3D files that a user edits in Blender
or MilkShape, the export of a base mesh from GEOM resources, and the tool that gives vertex ID numbers to a GEOM.
These files are not package resources. MorphMaker reads a mesh file into `GEOM` objects (`GEOM.cs` lines 975-1179).
The object that `GEOMsFromOBJ` makes is not a valid GEOM: its UV arrays are null and its faces and bones are those of
a reference mesh. MorphMaker never writes such an object to a file. It is a holder of positions, normals and IDs for
the BGEO builder. MorphMaker is a WinForms program, so it does not run on the machines that build TS4Tools.

Decision:

- The code is in a new project, `src/TS4Tools.Morphs`, and not in `TS4Tools.Wrappers`. The morph builders of issue
  #142 go into the same project. The project is not a NuGet package (`IsPackable` is false) until those builders
  exist, because its entry points can still change.
- `MorphMeshImporter` gives a `MorphMesh` (groups of vertices with position, normal, optional ID and faces, and for
  MS3D also texture coordinate, bones, weights and tag value), not a `GeomBlock`. It takes no reference mesh. So the
  GEOM wrapper needs no way to build a GEOM from nothing. The wrapper got what the vertex-ID tool needs: three new
  methods of `GeomBlock`, `GetVertexIdState()`, the one rule of which format lists take vertex IDs,
  `DescribeVertexIdState()`, a sentence for a person about that state, and `AddVertexIds()`, which adds the entry to
  a GEOM that the rule takes; the new enum `GeomVertexIdState`; and the new static class `GeomVertexIdStates` with
  `Code` and `CanNumber`. The rule gives a state of the enum, with a stable code (`GeomVertexIdStates.Code`), not a
  sentence: `TS4Tools.Wrappers` is a NuGet package, and a caller (the `ts4tools` command of #143, the application)
  must be able to tell each refusal, "the tool renumbers the entry" and "`AddVertexIds` adds the entry" apart without
  reading English text. The rule takes a list only when the list that results is one that `AddIDNumbers` of
  MorphMaker makes for it without failing (`GEOM.cs` lines 1960-2014):
  more than 3 formats (a base mesh), and, when the list has no vertex ID entry, at most one weights entry. With two or
  more, MorphMaker writes past its array and throws (lines 1992-2006). That failure is the reason of the refusal.
  Three counts of game data stand behind the rule. A later game version can differ, so the messages do not state
  them:
  - The work on the first commit of this branch counted 31,728 GEOM resources in six client packages of the game.
    382 of them have a VertexID entry, each one directly after the weights entry. The names of the six packages and
    the game version of that count were not recorded.
  - A review scan on 2026-12-29 (game version 1.130.87.1020, the install of the third count) of the client packages
    of `Data`, EP14, EP01, GP01 and SP02 found 382 GEOMs with a VertexID entry,
    15, 339 and 28 in three of those packages, each with exactly one weights entry and the VertexID entry directly
    after it. Which three packages they are and the total of GEOMs that the scan read were not recorded.
  - A read-only count of the game data of December 2026 (game version 1.130.87.1020) found no GEOM with two or more
    weights entries among the 26,874 GEOM blocks of the 18 packages `ClientFullBuild0-8` and `ClientDeltaBuild0-8`
    of the `Data` folder, and none among 2,000 GEOM blocks of EP01.

  The test `GeomMeshRealDataTests.GameGeomsWithVertexIds_ExportAndImport_KeepTheValues` checks that form, and
  anyone with the game can repeat it: each of the first 20 game GEOMs with a VertexID entry and faces (in the order of
  the game packages and of the instances) has exactly one weights entry and the VertexID entry directly after it.

  So `AddVertexIds` makes two forms, and D-0026 allows both: the entry directly after the only weights entry, the
  form of the 382 GEOMs above, and the entry at the end of a base mesh with no weights entry, the form that
  `AddIDNumbers` makes (lines 2007-2011). A test compares the rule with a port
  of the legacy lines for every list of 0 to 6 entries (299,593 lists) and finds no difference. A list with the entry
  alone, which an earlier version of the method made for a new `GeomBlock`, and a list with the entry after the first
  of two weights entries, which the version before this one made, are in neither.
- The library takes the GEOMs and the rig from the caller. MorphMaker takes its base meshes and rigs from game data
  that is embedded in the program. TS4Tools does not hold game data (`docs/licensing.md`).
- A file that cannot be read gives a `MeshFileException` with the line (OBJ) or the offset (MS3D). MorphMaker shows a
  dialog and puts zeros in place of a bad number, or reads out of its arrays. A mesh or model in memory that cannot be
  written or imported gives a `MeshFileException` with neither. A GEOM or a rig that cannot be exported gives an
  `ArgumentException`.
- The readers check what MorphMaker does not check: each count against the bytes that remain, each index (all but
  the index of the MS3D model comment, which nothing reads and which is kept as it is), the id and the version of an
  MS3D file (3 and 4), its subversions, and bytes after the last section (D-0025). The writers
  refuse what their readers refuse. An MS3D model that was read and not changed writes back the same bytes.
- A defect of MorphMaker is not ported. The comment at the top of each file lists them as planned differences from
  legacy, each with the MorphMaker lines. Examples: a negative OBJ index names the element before the right one, the
  format `N6` writes `1,234.500000`, an MS3D file of meshes with and without tag values stores extras of two sizes,
  and a translation key frame stops the MS3D writer.
- What a file of a user depends on stays as MorphMaker has it: the OBJ export flips V and the MS3D export does not,
  a UV set above 0 maps U to (U + 1) / 2, the rounding of the MS3D weights, the bone filter of the MS3D export, and
  the rule of the vertex-ID tool (two vertices with the same position and normal within 1e-4 share an ID). The OBJ
  reader still reads the thousands separators that MorphMaker writes, and negative `#vid` numbers, which are the
  `int` form of an ID of 2^31 or more. The OBJ writer writes an ID in that `int` form, so that MorphMaker reads the
  file.
- An MS3D joint index is an unsigned byte, and 255 means no joint. MorphMaker stores the index with `(sbyte)`
  (`MS3D.cs` lines 1339-1346). The horse rigs of the game (`ahRig`, `chRig`) have 130 joints after the bone filter,
  so files of MorphMaker hold the bytes 0x80 and 0x81. A signed reading gives -128 and -127, which name no joint.
- The output is the same on every system: OBJ files have `\n` line ends, numbers of the invariant culture in fixed
  notation (six decimals, or as many more as the value needs to read back as the same float, and no exponent) and no
  date in the header. The group comment of an MS3D file has `\r\n` line ends, the bytes that
  MorphMaker writes on Windows.
- Not ported: members of `OBJ.cs` and `MS3D.cs` with no caller (`OBJ.AddIDnumbers`, `FacesUV1`, `AddEmptyUV`,
  `FlipUV`, `addArrays`, `foundVert`, `Vertex`, `MS3D.MaxVertexID`, `GroupVertexRange`, `GroupNumberOfVertices`, the
  comment parsers of `MS3D.cs` lines 1077-1199), and what belongs
  to the builders of #142: `OBJ.DeltaOBJ`, `TrianglesUV1`, and the comparison of the groups of a base mesh and a
  morph mesh in `MakeBGEO.cs` lines 183-203. The WinForms callers are not ported. Their defects (the werewolf head
  meshes are swapped, the vertex-ID tool always exports with the adult rig and goes on after a cancelled save) have
  no place in a library that takes the meshes and the rig from the caller.
- No file of MorphMaker is in the tests. The expected values come from the cited MorphMaker lines, worked out by
  hand, and from game data: a real-data test exports 20 game GEOM with vertex IDs to OBJ and MS3D, reads the files
  back and compares the IDs, and exports a horse GEOM of Horse Ranch with the 130 joints of `ahRig`, writes and reads
  the MS3D file and compares the joints 128 and 129 of its vertices with the bones that the GEOM names.

Options that were not taken:

- Put the code into `TS4Tools.Wrappers`. That project holds package resources, each with a resource handler, and it
  is a NuGet package whose API is under the changelog rule. A mesh file has no resource type.
- Build a `GeomBlock` from a mesh file, as MorphMaker builds a `GEOM`. The wrapper would need setters for every list
  and a way to hold a GEOM that its own writer refuses (D-0025). Nothing writes such a GEOM.
- Read an MS3D joint index as a signed byte, as MorphMaker declares it, and refuse more than 128 joints.
  The export of a horse mesh would then fail, and the horse files of MorphMaker would lose two joints.
- Keep the dialogs of MorphMaker as a callback that asks to go on with zeros. A zero in place of a bad coordinate
  gives a morph that pulls a vertex to the origin, and a library with a callback of that kind is hard to use from
  the command line.
- Write OBJ numbers as MorphMaker does (`N6`). A thousands separator is not a part of the OBJ format, and six
  decimals change a value that needs more (0.1234567 reads back as 0.123457).

Consequences: a result of this library was not compared with a result of MorphMaker, and no exported file was
opened in MilkShape. Blender 5.3.1 imported one exported OBJ file (a game GEOM of 439 vertices and 670 triangles) with
the same counts. Joint indices from 128 on are tested with made-up data and with a horse GEOM of the game exported
with `ahRig`, not with a file of MorphMaker. Version 3 of MS3D and the weights of vertex extra subversion 1
(0 to 255, where MorphMaker reads percent) rest on the MS3D loader of Irrlicht, not on a file. A file of MorphMaker
or MilkShape that the readers refuse, or a result of MorphMaker that differs from this library for the same input,
is a reason for a new look. The project becomes a package, with the changelog rule for its API, when the builders of
#142 are in it.

Links:

- Issue #141, epic #137, the builders in #142.
- D-0024, D-0025 and D-0026 for the GEOM wrapper.

## D-0026: a caller cannot set a form that neither the game nor TS4 MorphMaker makes

- Date: 2026-12-29
- Written: 2026-12-29
- Status: accepted

Context: D-0024 let TS4Tools write each form that TS4 MorphMaker reads, also a form that MorphMaker only copies from
a file that it loaded. On 2026-12-29 the owner of the project tested five packages in the running game (game version
1.130.87.1220, macOS). Each package replaced resources of the base game with a form that only TS4Tools writes. Two of
the three tested forms had a control package:

- The plain tank top of the base game, with 4-byte face indices in its 4 GEOM resources: the mesh was torn into
  spikes that met in one point. The control package, with 2-byte indices and the same widened mesh, was whole. A
  reader that takes 4-byte indices as 2-byte indices gives this result.
- All 271 BOND resources of the `Data/Client` packages of the base game, with one external key in the ContexData
  header and with doubled offsets: the faces were exaggerated exactly as with the control package. So the game reads
  that form.
- The 288 deformer maps of version 7 of the `Data/Client` packages of the base game, written as version 8 (each file
  differed from the game file in the version number only): the game crashed after 35 seconds. That package had no
  control package at the time of the test.

MorphMaker never makes the two forms that failed. It copies the face index size of the mesh that it loaded or sets 2
(`GEOM.cs` lines 879, 958 and 1122). It makes a new deformer map with version 7 (`DMAP.cs` line 141) and writes back
the version that a loaded file had.

Decision: the owner decided: "if it isn't possible to write it out in MorphMaker, then it should also not be possible
to write it out in TS4Tools", for these two edits and for the other resource types. The code reads this as the rule
of kept-only forms:

- A form selector is a property that selects the form (the layout) of the written file and not its content: a
  version, a layout, the width of a field, or a flag that changes which fields are stored.
- A value of a form selector is allowed when game data has resources with it, or when MorphMaker gives it to a
  resource that it makes itself.
- Every other value is kept only. A resource that was loaded with it opens, gives back its bytes with no edit, can be
  edited in its content and saved with that value, and can be changed to an allowed value and back. No edit puts a
  resource into a kept-only value that the reader did not give it. A new resource was loaded with no value.
- The refusal sits where the member checked its values before. A setter that refused values before refuses a
  kept-only value too (`ArgumentOutOfRangeException`). Where D-0025 keeps the setter open, so that the order of the
  assignments does not matter, the writer refuses when `Data` is read (`InvalidOperationException`). The mark "loaded
  with" belongs to the resource. A block of an RCOL resource (`GeomBlock`, `BondBlock`) and a scan line of a deformer
  map do not know their resource, so the writer of the resource makes the check for them. The message names
  the property and the value, the values of the game, the value that MorphMaker makes, that the value is written only
  for a resource that was loaded with it, and the value to set. For example: `DMAP: Version is 8. The game has maps of
  version 5, 7 and 9, and TS4 MorphMaker makes version 7. Version 8 is written only for a map that was loaded with it
  (the game crashed on such maps in a test). Set Version to 5, 7 or 9.`

The literal sentence of the owner also forbids forms that the game has and that MorphMaker cannot write: deformer
maps of version 9 (MorphMaker reads them as version 7), sim presets of version 1 and 2, hotspot controls of version 11,
sculpts of version 96, LRLE version 0, and every rig and sim outfit, because MorphMaker has no writer for them. The
implementation keeps a form that the game has as allowed, because the current game decides what is correct
(`AGENTS.md`). This is the reading of the implementation, not a statement of the owner.

The members, each with its allowed values, its kept-only values and the place of the refusal. The counts come from a
scan of every package of the game install, each copy of a resource counted once:

- `GeomBlock.FaceIndexSize`: 2 (all 192,010 game GEOM, and a new GEOM of MorphMaker); 1 and 4; the setter and the
  writer. The setter takes 1 or 4 only for a block that the reader gave that size. The writer of the GEOM
  (`RcolResource`) takes 1 or 4 only for a GEOM that was loaded with that size. So both must hold, and a block that
  `ReplaceChunk`, `AddChunk` or `InsertChunk` moves into another GEOM does not carry its size there.
- `RcolResource.Version` of a GEOM or a BOND: 3 (all game GEOM and BOND, and MorphMaker); every other version; the
  writer. Every other RCOL type writes any version, as before. The writer also refuses a GEOM with another number of
  chunks than one, a GEOM whose chunk is not a `GeomBlock` unless the resource was loaded so, and a GEOM whose chunk
  key has the type of another registered block, when the reader does not open the chunk under that type. That is not
  a kept-only form: the GEOM reader refuses another number of chunks, and reads the chunk by the type of its key and then as a `GeomBlock`, so the refusal follows D-0025.
- `RcolResource.HeaderLayout` of a BOND: `ContextData` (all 2,036 game BOND, and MorphMaker); `Rcol`, the layout of
  s4pi; the writer.
- `BondBlock.Version`: 1 (all game BOND, and MorphMaker); every other version; the writer of the BOND
  (`RcolResource`), for a version that no chunk of the BOND had at load. `BondBlock.Serialize` alone writes any
  version. A block that is moved into another BOND does not carry its version there, and a new block of a version
  that the BOND was loaded with is written.
- `DeformerMapResource.Version`: 5, 7 and 9 (250, 1,292 and 18 game maps; MorphMaker makes 7); 0 to 4, 6 and 8; the
  writer.
- `DeformerMapResource.HasRobeChannel`: 0, 1 and 2; 3 to 255, only the value that the map was loaded with; the writer.
- `ScanLine.RobeChannel`: 0, 1 and 2; 3 to 255, each value that a line of the loaded map had; the writer. An empty
  line stores no robe byte, so its value is not checked.
- `ScanLine.OtherFlag`: 0 (1 and 2 stay refused, as before); 3 to 255, each value that a line of the loaded map had,
  in any place and number; the writer. No game map has such a line, and MorphMaker only copies one.
- `ScanLine.IsEmpty` below version 7: the game has empty lines only in maps of version 7 and 9, and MorphMaker makes
  them only in maps of version 7. An empty line in a map of version 0 to 6 is written only for a map that was loaded
  below version 7 with an empty line; the writer.
- `SimModifierResource.Version`: 112 and 144 (552 and 5,383 game SMOD; MorphMaker makes 144); every other version; the
  setter.
- `ContextData.Version` of an SMOD: 3 (all game SMOD, and MorphMaker); every other version; the writer, because
  `ContextData` is a plain class whose version any code can set. The BGEO and sculpt writers refused another version
  than 3 before this decision.
- `CasPresetResource.Version`: 7 and 12 (1,882 and 5,233 game presets; MorphMaker makes 12); 8 to 11; the setter.
- `SimOutfitResource.Version`: the versions of the game (0x12, 0x14, 0x15 to 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25 and
  0x26); the other versions of the legacy layout (0x00 to 0x11 and 0x13); the writer. MorphMaker makes no sim outfit,
  so the game alone decides.
- `RigResource.Major` and `Minor`: 3.1 (every game rig); every other version, only the exact pair that the rig was
  loaded with; the writer. MorphMaker writes no rig.
- `RigResource.Layout`: `Compact` (every game rig); `Extended` at major 4 or above, where it changes the bytes; the
  writer.
- `RigResource.SetRawGrannyData`, which sets the format `RawGranny`: the method throws `InvalidOperationException` for
  a rig that the reader did not give as raw or wrapped Granny data, a new rig too. Every game rig is a Clear rig, and
  MorphMaker reads every rig as the Clear format.

Not covered, on purpose:

- Header fields that do not change the layout: `PublicChunksCount` and `Unused` of a GEOM. The game has 0 and 0, but
  the bytes after them do not depend on them.
- `B1`, `B2` and `B3` of a deformer map of version 9. Issue [#403](https://github.com/nawglan/TS4Tools/issues/403)
  covers the full support of version 9.
- The count of LRLE mip levels and of BGEO levels of detail.
- The key counts of a ContexData header. They are references, so they are content.

1-byte face indices were not tested in the game when this decision was made. The rule alone kept them only: MorphMaker
does not make them, and no game file has them. `Later facts` gives the test that followed.

Later facts: On 2026-12-29, after the decision, the owner tested three more packages in the running game, on the same
Mac and with the same game version (1.130.87.1220).

- The control package for the deformer maps: the same 288 maps with no change, in version 7. The game did not crash.
  So the crash of the first test came from version 8 and not from a package that replaces these maps.
- The round pearl earrings of the base game, with 1-byte face indices in their 3 GEOM resources (82, 52 and 36
  vertices): when the earrings were selected in Create a Sim, the game showed the busy cursor, did not show the
  earrings and no longer answered. The report that macOS wrote at the force quit shows an access to an invalid
  address (`EXC_BAD_ACCESS`, `SIGSEGV`) on the main thread, in code of the game.
- The control package for the earrings, with 2-byte indices and the same raised mesh: the game showed the earrings
  in the raised place. So the game does not show a mesh with 1-byte indices, and the test agrees with the rule, which
  kept that size only before.

Options that were not taken:

- Record the result of the test in the documents and keep the edits possible. A caller could then still write a
  deformer map that crashes the game, or a mesh that the game tears, with no warning.
- The literal reading of the sentence of the owner: forbid every form that MorphMaker cannot write. That forbids forms
  that the game has, such as deformer maps of version 9, and every write of a rig and a sim outfit. The current game
  decides what is correct, so a form of the game stays allowed.
- Refuse to read files with such a form. A file that MorphMaker, s4pi or an older TS4Tools wrote would then not open,
  and the user could not change it to an allowed form. D-0024 keeps those readings so that such a file opens.

Consequences:

- This decision narrows D-0024, which the same pull request added. "MorphMaker wins where no game data decides" stays
  for reading and for the layout of what is written. A form that MorphMaker only copies is no longer a value that a
  caller can set: deformer map versions 6 and 8, the face index sizes 1 and 4, CPRE versions 8 to 11, a rig of major
  4 and the `Extended` layout, `OtherFlag` lines, and an empty line below version 7.
- Against the earlier state of this pull request: the setters of `FaceIndexSize`, `SimModifierResource.Version` and
  `CasPresetResource.Version` refuse values that they took, and the writers of GEOM and BOND (`RcolResource`), DMAP,
  SMOD, SIMO and RIG refuse states that they wrote. `SetRawGrannyData` refuses a Clear rig.
- Against TS4Tools 0.7.0: a new sim outfit has the version 0x14, where it had 1, and the writer refuses the versions
  0x00 to 0x11 and 0x13 for a resource that was not loaded with them. 0.7.0 wrote them. Code that worked on 0.7.0 now
  gets an exception when it writes a deformer map of version 0 to 4 (a new map had version 1 in 0.7.0), a robe channel
  of 3 or more, a BOND block of version 4 (the default of 0.7.0), an RCOL version other than 3 for a GEOM or a BOND
  (a new GEOM had version 0 in 0.7.0), an SMOD with a `ContextData.Version` other than 3, or a rig of another version
  than 3.1 (a new rig had version 4.2 in 0.7.0). It gets the exception earlier, from the setter
  (`ArgumentOutOfRangeException`), when it sets an SMOD to another version than 112 or 144, and from the method when
  it calls `SetRawGrannyData` on a Clear rig. `CHANGELOG.md` gives
  each case with the step that works.
- A rig with a skeleton name or long IK chains can be written only from a rig that was loaded with the extended
  layout. No game rig has that layout.
- A test in the game that shows that the game reads a kept-only form is a reason to allow it.

Links:

- Issue [#140](https://github.com/nawglan/TS4Tools/issues/140), pull request
  [#401](https://github.com/nawglan/TS4Tools/pull/401), issue [#403](https://github.com/nawglan/TS4Tools/issues/403)
- [`CHANGELOG.md`](CHANGELOG.md), the #140 items of the GEOM, the BOND, the deformer map, the SMOD, `CasPresetResource`,
  `SimOutfitResource` and the rig
- The remarks of `GeomBlock.FaceIndexSize`, `RcolResource.Version` and `HeaderLayout`, `BondBlock.Version`,
  `DeformerMapResource.Version`, `ScanLine`, `SimModifierResource.Version`, `CasPresetResource.Version`,
  `SimOutfitResource.Version`, `RigResource.Major`, `Layout` and `SetRawGrannyData` in `src/TS4Tools.Wrappers`

## D-0025: a reader refuses what its writer cannot give back, and a writer refuses what its reader refuses

- Date: 2026-12-27
- Written: 2026-12-28
- Status: accepted

Context: Issue [#140](https://github.com/nawglan/TS4Tools/issues/140) brings the wrappers of the formats of TS4
MorphMaker in line with that second reference. The s4pi readers of SMOD, RIG, DMAP and GEOM read with a
`BinaryReader`: they check no count against the data, and most of them stop after their last field and drop any byte
after it on save. The s4pi writers write states that their own reader cannot read. The reviews of the branch of #140
found, round after round, a reader that took data that the writer then changed or dropped, and a writer that saved
data that the reader then refused.

Decision: the readers and writers that the branch changed (SMOD, RIG, NameMap, sculpt, DMAP, GEOM, and the CPRE, HOTC
and SPRE wrappers of D-0023) follow five rules:

- A reader drops no byte after its last field. The readers of SMOD, RIG, NameMap (s4pi refuses such bytes too),
  sculpt, DMAP, GEOM (bytes after the TGI list), CPRE, HOTC and SPRE refuse such bytes. The branch also changed the
  BGEO and LRLE readers, and they read every byte: the BGEO reader refuses a body that its header does not describe
  to the end, and the last LRLE mip runs to the end of the data. A BOND is read in the MorphMaker layout first (D-0024),
  and that reading refuses a body that does not end at the end of the data. The s4pi reading, the fallback, still
  stops after the last adjustment, as s4pi does. Each game and sample mod BOND gives back data of the same length
  (scan of December 2026), so none of them has bytes after that. The BOND writer refuses what its reader refuses:
  more than 10,000 adjustments and a null item.
- A reader uses no count without a check: it refuses a count that the data cannot hold before it reserves memory for
  it (`CountGuard`, `GeomReadGuard` for GEOM, and the count check of the readers of CPRE, HOTC, SPRE and the sculpt).
  A DMAP reader also refuses an uncompressed scan line whose stored size is not its real size, and a row or column
  range whose maximum is below its minimum. A GEOM reader refuses a face index count that is not a multiple of 3.
- A writer refuses, with `InvalidOperationException` and a message that names the property to change, every state
  that its reader refuses or reads as another thing. The DMAP writer refuses a row range that does not give the number
  of scan lines, a reversed range, a width above 8,192, more than 8,192 lines and a null list or line. The RIG writer
  refuses a name above 1,024 chars, more than 10,000 bones, more than 1,000 IK chains, an IK chain with more than 1,000
  bones, a null bone or chain, the extended layout for major 4 with a minor other than 1 or 2 and for a major above 4 (the reader
  reads that layout only for 4.1 and 4.2; below major 4 the layout changes nothing), and raw Granny data that would read
  back as a Clear rig or not at all (D-0024). D-0026 adds the forms that neither the game nor TS4 MorphMaker makes,
  which a writer refuses for a resource that was not loaded with them. The RIG and NameMap
  writers refuse a name with half of a surrogate pair (a lone surrogate), which UTF-8 cannot store. s4pi refuses it too, with
  `EncoderFallbackException`, and modern .NET would store U+FFFD in its place. The difference from s4pi is the exception:
  `InvalidOperationException` with the name, the position and the code. The DMAP and RIG readers and writers share their limits of counts, sizes and ranges through
  one constant or one helper, so that the two sides cannot drift.
- A writer also refuses a value that the version does not store, when that value is not the one that the reader gives
  for the version. Below major 4 the RIG writer refuses a skeleton name and an IK chain with an info node or a slot info
  index other than 0. The same holds for a rig of major 4 or above whose `Layout` is `Compact`, the TS4 MorphMaker
  layout, which stores none of them (D-0024). The layout `Extended` exists only for 4.1 and 4.2, and the writer takes it
  only for a rig that was loaded with it (D-0026). Below version 6 the DMAP writer refuses a `Species` other than
  `Invalid`, below version 7 a skin-tight range other than 0, and below version 9 it refuses a `B1` other than 3 and a
  `B2` or `B3` other than 0. The GEOM writer refuses a value in the trailing field of a slot ray that the version does
  not store (`Unknown18` from version 0x0E, `Unknown18Wide` before it). The DMAP robe range and the fields that a kind
  of scan line does not store are not refused, see the list below.

  This rule refuses at write time, when `Data` is read. D-0023 refuses such a value in the setter, and it rejects a
  refusal at write time because the error then comes far from the edit. RIG, DMAP and the GEOM slot ray are a stated
  exception to D-0023. Their fields (`Major`, `SkeletonName`, `IkChain.SlotInfoIndex`, the DMAP `Version`,
  `Species`, `SkintightMinVal`, `SkintightDelta`, `B1`, `B2` and `B3`, and `Unknown18` and `Unknown18Wide`) are
  plain auto-properties since TS4Tools 0.7.0, with no order between them. An object initializer or a caller can set
  the fields before `Version` or `Major`. A check in the setter would refuse code that 0.7.0 accepted, and the result
  would depend on the order of the assignments. `IkChain.InfoNodeIndices` is an array that a caller changes in place,
  so no setter sees the change. A slot ray holds no version: the version belongs to its GEOM block, so a setter of the
  slot ray cannot know which field the version stores. Each message names the property and the value. For RIG and
  DMAP it also names the value that the reader gives for the current version, and the version to set when the writer
  takes one that stores the field (for a rig that was not loaded with the `Extended` layout, none).
  The version to set is one that the writer takes: D-0026 makes the writer refuse a RIG version other than 3.1, the
  `Extended` layout and a DMAP version of 0 to 4, 6 or 8 for a resource that was not loaded with them. The setters
  stay open for the reason above, so a caller can still assign such a value, and the writer refuses it.
- A writer does not refuse a resource that its reader accepted, when no edit was made. A round trip of each game and
  sample mod resource of these types that the reader accepts gives back its bytes (scan of December 2026).

Where such a rule differs from legacy, the code has a comment with the words "planned difference from legacy", the
legacy file and lines, and the reason, as `AGENTS.md` asks.

These rules do not mean that a save gives back every byte that a read took. The readers accept some data that their
writer then writes in another form, and the DMAP writer drops some values that the file cannot hold. The known
cases, each stated in the code:

- A DMAP before version 7 with a scan-line flag of 2 or more and the size of a compressed line (5 bytes or more):
  the reader takes the line as compressed, as s4pi does (`ReadBoolean`), and the writer stores the flag as 1. The
  MorphMaker reading does not read such a line (D-0024). A flag 2 line of 3 bytes is an empty line, and a line of 4
  bytes with a flag of 3 or more is a line with a robe byte and no data, both as TS4 MorphMaker reads them (the
  second one also in version 8, and not in version 7 and 9, where the reader refuses the flag as before). The
  writer stores those two kinds as they were read, so they give back their bytes. Both kinds are kept only (D-0026):
  the writer refuses them for a map that was not loaded with them.
- A GEOM with the TGI offset that TS4 MorphMaker writes: the reader accepts it, and the writer stores the real
  offset. MorphMaker also stores a chunk length in the RCOL index that is too small by the same amount, and the writer stores
  the real length. `ts4tools scan` counts the resource as `legacy-normalized` (`LegacyNormalization`, field `RCOL chunk
  index, GEOM TGI offset`).
- A DMAP whose size field of the scan lines (s4pi "totalBytes") holds a wrong value that is not 0: the reader does not
  check it, as s4pi and MorphMaker do not, and the writer stores the real size.
- A DMAP robe range that the file does not hold (a version below 7, or a robe channel that is not present): the
  reader gives the skin-tight range, and the writer drops a robe range that was set, without notice, as TS4Tools
  0.7.0 and MorphMaker do. `DeformerMapImageConverter.ImportFromImage` switches the robe channel off for an image with
  no robe data, and a user can switch it off in the property grid. A refusal would stop each such save of a map that
  held a robe range.
- A DMAP scan line with a value in a field that its kind of line does not store (for example the robe channel of an
  empty line, or the pixels of a compressed line): the writer ignores the field, as s4pi does, and the reader gives
  its default. A line made in code as `new ScanLine { IsEmpty = true }` has the robe channel `Present` (the value 0),
  and a refusal would stop that save. So for DMAP the third and the fourth rule hold except for this case and the
  robe range.
- A RIG or NameMap name with a byte that is not valid UTF-8: the reader gives U+FFFD, as the s4pi `ReadChars` does,
  and the writer stores the bytes EF BF BD. U+FFFD is a valid char, so the writer does not refuse such a name. A name
  that a caller sets with a lone surrogate is refused (the third rule).
- An SMOD with no object entry (object count 0), which is what s4pi and TS4Tools 0.7.0 write for an SMOD made from
  an empty resource: this is a repair and not a refusal. The reader takes it with the body after the header, and the
  writer gives it the one object entry that all game data has. So `ts4tools scan --roundtrip` reports such a file as
  `roundtrip-mismatch`. It is not `legacy-normalized`: that class is for what the legacy writer always writes again
  in place of a stored value (`LegacyNormalization`: a field, and for an RCOL with several chunks the padding
  between them). The legacy writer of that class is the one of s4pi, or the one of TS4 MorphMaker for the object
  entry of a BOND in its header layout (D-0024). For an SMOD it is the one of s4pi, which writes the stored object
  entries, so it writes the count 0 again. No game or sample mod SMOD has the count 0.

Options that were not taken:

- Keep the s4pi behavior: read past the end and write any state. A user then loses bytes without notice, or saves a
  resource that the reader of the same class refuses. `AGENTS.md` says that "legacy does the same" is not enough reason to keep a
  behavior that is worse for the user.
- Make the writer more tolerant than the reader, or the reader more tolerant than the writer. Round 3 of the review
  made the DMAP writer refuse a wrapped row range that the reader still read: the reader then gave a resource whose
  `Data` threw. Round 4 made both sides use the same rules.
- Refuse an SMOD with the object count 0. Files that s4pi and TS4Tools 0.7.0 wrote would then not open.
- Count the SMOD repair as `legacy-normalized`. The rule of that class does not fit, and this decision does not
  change the classification.
- Refuse at the setter, as D-0023 does, for RIG, DMAP and the GEOM slot ray. These properties were plain
  auto-properties in 0.7.0: a check in the setter would refuse code that 0.7.0 accepted, and an object initializer
  would then work in one order of assignments and fail in another. A setter cannot see a change in place of
  `IkChain.InfoNodeIndices`, and a slot ray does not know the version of its GEOM. Of the five wrappers of D-0023,
  CPRE, HOTC and SPRE were read-only before this change and the sculpt had no typed wrapper, so no caller set their
  fields. The `SubRegion` of `SimModifierResource` was a plain `uint` in 0.7.0, and this change gives it the type
  `SimSubRegion`, so each caller of it changes its code anyway.
- Refuse a DMAP robe range that the file does not hold. Each image import with no robe data into a map that held a
  robe range would then fail to save, until the user set the robe range to the skin-tight range by hand. The robe
  range belongs to the robe channel: the file holds it only when that channel is present.

Consequences: no game resource of the changed types is refused. A scan of the game and of the sample mods gives the
same counts for these types as TS4Tools 0.7.0 (December 2026), with `parse-error` and `roundtrip-mismatch` at 0 for the
game data. One DMAP of the sample mods is a `parse-error` in both versions. It is damaged: its size field of the scan
lines is 4 bytes larger than the data that follows, and the header of its first line is zero. The new reader refuses
its first line, because the stored size is not the real size. 0.7.0 read that line and refused the second one, with
the message "Invalid scan line compression value". A resource that a third-party tool damaged in one of these ways
gets an error in place of its typed view, and the error says what is wrong. The package keeps the bytes of the
resource: `ts4tools extract`, `unpack` and `pack`, and a save of the package keep them. A new limit in a reader needs
the same limit in its writer, in the same change. A file that is refused for a reason that a game file turns out to
have is worth a new look.

Links:

- Issue [#140](https://github.com/nawglan/TS4Tools/issues/140)
- [`CHANGELOG.md`](CHANGELOG.md), the #140 items of the SMOD, DMAP, RIG, NameMap and GEOM
- [`DeformerMapResource.cs`](src/TS4Tools.Wrappers/CasPartResource/DeformerMapResource.cs),
  [`RigResource.cs`](src/TS4Tools.Wrappers/RigResource/RigResource.cs),
  [`SimModifierResource.cs`](src/TS4Tools.Wrappers/MiscResource/SimModifierResource.cs),
  [`GeomBlock.cs`](src/TS4Tools.Wrappers/MeshChunks/Blocks/GeomBlock.cs),
  [`ScanEngine.cs`](src/TS4Tools.Cli/Scan/ScanEngine.cs)

## D-0024: the sculpt gets a typed wrapper, CPRE versions 8 to 11 come from MorphMaker alone, and MorphMaker wins where the references disagree

- Date: 2026-12-27
- Written: 2026-12-28
- Status: accepted

Context: Issue [#140](https://github.com/nawglan/TS4Tools/issues/140) asks for the formats that TS4 MorphMaker reads.
s4pi has no code for the sculpt type `0x9D1AB874`, and TS4Tools read it as an `RcolResource` with one raw chunk. TS4
MorphMaker reads CAS presets of versions 8 to 11, which TS4Tools refused. The reviews of the branch found places where
s4pi and MorphMaker read or write the same data in different ways, and no game data decides.

Decision:

- Type `0x9D1AB874` is read by the typed `SculptResource`, which reads and writes body versions 96 and 176 only. The
  `RcolResource` for the type and `RcolConstants.Untagged9D1AB874` are gone. All 3,542 sculpts of the game give back
  their bytes.
- `CasPresetResource` reads versions 8 to 11 from the version gates of the MorphMaker reader alone. No game or mod
  resource of these versions was found, so nothing confirms their layout. `docs/agent-guide.md` and `CHANGELOG.md`
  say so. The class writes such a version only for a preset that was loaded with it, and `Version` does not take it
  for any other preset (D-0026).
- Where s4pi and MorphMaker disagree about a format that MorphMaker reads or writes, and no game data decides,
  MorphMaker wins. The owner of the project decided this on 2026-12-28. The rule, as `AGENTS.md` states it: a reading
  is the TS4Tools reader with the layout of one reference, and it keeps every check of that reader. It reads a file
  when it passes those checks and ends at the end of the data. The reader takes the MorphMaker reading. It takes the
  s4pi reading only for a file that the MorphMaker reading does not read, so that a file of s4pi still opens. A new
  resource and a written file follow MorphMaker too. D-0026 narrows this for writing: a form that MorphMaker only
  copies from a loaded file, and that no game file has, is written only for a resource that was loaded with it. The
  cases:
  - A RIG of major version 4 (issue [#396](https://github.com/nawglan/TS4Tools/issues/396)). s4pi reads a skeleton
    name and long IK chains, MorphMaker does not. The reader tries the MorphMaker layout, then the s4pi layout, and
    `RigResource.Layout` keeps the result. Data that both layouts read is read as MorphMaker, and the writer refuses
    s4pi layout data that would read back as MorphMaker. A new rig has the MorphMaker layout and version 3.1. The
    writer writes another version than 3.1 and the s4pi layout only for a rig that was loaded with them (D-0026),
    where 0.7.0 wrote any rig of major 4 in the s4pi layout. A s4pi reading that gives a skeleton name with bytes that
    are not UTF-8 gets U+FFFD in the name, as every RIG name with such bytes does (D-0025). All game rigs are 3.1,
    where the two agree.
  - A DMAP scan line with the flag 2 before version 7 (issue
    [#400](https://github.com/nawglan/TS4Tools/issues/400)). With the stored size 3 it is an empty line, as MorphMaker
    reads and writes it. The writer writes an empty line before version 7 only for a map that was loaded before
    version 7 with an empty line (D-0026). With the size of a compressed line it is a compressed line, as s4pi reads
    it, and a save stores the flag as 1. The MorphMaker reading does not read such a map: it takes 3 bytes of the line
    and then reads the rest of the line as the next line. So this is the s4pi reading for data that the MorphMaker
    reading does not read. The 250 version 5 maps of the game hold only 0 and 1.
  - A DMAP scan line with a flag of 3 or more before version 7. s4pi reads it as a compressed line. MorphMaker reads
    the size, the flag and the robe byte and no data, 4 bytes, and writes them back. With the stored size 4 the
    reader takes the MorphMaker reading and keeps the flag (`ScanLine.OtherFlag`). The writer writes such a flag only
    for a map that was loaded with a line of that flag (D-0026). With the size of a compressed line the MorphMaker
    reading does not read the map, so the s4pi reading stays, as for the flag 2. In an exported image such a line is
    0x80, the value for no delta. MorphMaker writes no pixels for it, so its later rows move up: the image here keeps
    each row at its place. In version 7 and 9 the reader refuses a flag of 3 or more, as TS4Tools
    0.7.0 did, although MorphMaker reads such a line in every version: a reading keeps every check of the TS4Tools
    reader (D-0025), and the game maps of version 7 and 9 hold only the flags 0, 1 and 2. Version 8 has no such
    check to keep, because 0.7.0 did not read the version, and no map of version 8 is known. So a version 8 line
    of 4 bytes with such a flag is read as MorphMaker reads it. With another stored size it is refused: MorphMaker
    does not take the stored size of such a line, and the writer computes it again, so a save would change the
    file (D-0025). s4pi reads no map of version 8, so the line is no compressed line either. The same holds for a
    version 8 line with flag 2 and a stored size other than 3.
  - A new DMAP has version 7 and the ranges -0.75 and 1.5, as MorphMaker makes it. It had version 1, which no map
    of the game has.
  - The format of a RIG. s4pi takes a rig as the Clear format only for version 3 or 4 with minor 1 or 2, and passes
    every other rig through as raw Granny data. MorphMaker reads every rig as Clear, in its own layout. The reader
    reads data of another version in the MorphMaker layout first, and keeps it as raw data only when that layout does
    not read it to the end. The s4pi layout stays the fallback for 4.1 and 4.2 alone. The writer writes the
    MorphMaker layout for any version that it takes: 3.1, and another version only for a rig that was loaded with it
    (D-0026). All game and sample mod rigs are 3.1, and none is raw.
  - The link tag of an SMOD and of a sculpt. s4pi stores the value that it read, and MorphMaker computes it from the
    delay-load keys when it writes. Every game and sample mod SMOD and sculpt stores the computed value, so the data
    fits both. The writer computes it. A file whose stored tag is another value keeps it while its delay-load keys
    are present or absent as in the file, so that an unedited file gives back its bytes. The SMOD setter takes only
    the current value or the computed one, and the sculpt property is read-only.
  - A new SMOD is the SMOD that MorphMaker makes (version 0x90, one object entry). Its public key is the key of the
    resource and not 0:0:0, because every game and sample mod SMOD holds its own key.
  - The face index size of a GEOM. s4pi refuses a size other than 2 bytes. MorphMaker reads 1, 2 or 4 bytes and
    writes the size back. All 192,006 game GEOM and the sample mod GEOM have 2 bytes. Tests in the game showed that
    the game reads 4-byte indices as 2-byte indices and stops responding on 1-byte indices (D-0026). The reader takes 1, 2 and 4, `GeomBlock.FaceIndexSize`
    keeps the size, and the indices of a face are 32-bit. The setter takes 1 and 4 only for a block that was loaded
    with that size, and the writer only for a GEOM that was loaded with that size (D-0026). The sub-mesh count stays limited to 1: MorphMaker reads the field and then reads one face
    list whatever it holds, so its reading does not read the data of a second sub-mesh.
  - A GEOM chunk that ends after the bone hashes. MorphMaker stops there for any version and reads no state list and
    no TGI list. The reader accepts such a chunk only when its TGI size is 0 and its TGI offset points at that end,
    and a save gives back the bytes. 35 game GEOMs of the versions 0x0D and 0x0E, which have no state list, end
    there, and they gave back their bytes before this decision too. Two forms are new: a version 0x0F chunk with no
    state list, and a version 0x05 or 0x0C chunk with no TGI list. No game or sample mod GEOM has one of them, and
    the MorphMaker writer does not write them. For a chunk of any version with no TGI list the reader does not accept
    the too small TGI offset of the MorphMaker writer (the case below), because that writer always writes the list.
  - A new GEOM has RCOL version 3 and the chunk key 0:0:0, where s4pi gives version 0 and the GEOM type in the key.
    Here the game decides: every game GEOM stores those values, and MorphMaker writes the same.
  - Not a case of the rule: for a version 5 GEOM the MorphMaker writer changes the bone index of a bone with the
    weight 0. That is a change at write time and no other way to read the file, so the bytes stay as they were read.
  - The header of a BOND. s4pi reads it as an RCOL header (version, public chunks, unused, external count, chunk
    count). MorphMaker reads the same five numbers as version, public keys, external keys, delay-load keys and
    objects, with three key lists. All 2,036 game BOND hold 3, 1, 0, 0, 1 and read the same both ways. The reader
    tries the MorphMaker layout first and needs one public key and one object for it. MorphMaker writes one object
    and reads one body. It reads any number of public keys, but `RcolResource` gives each chunk one key, so the one
    public key is the key of the one chunk: a planned difference from MorphMaker. Other data gets the s4pi reading
    (a BOND with two public keys too, or it is refused). `RcolResource.HeaderLayout` keeps the layout. In the
    MorphMaker layout `Unused` is the count of external keys, `ExternalResources` holds the external keys and then
    the delay-load keys, and the chunk is a `BondBlock` whatever its key says. The writer refuses s4pi layout data
    that the MorphMaker layout would read with other values. The s4pi layout is kept only: the writer writes it only
    for a BOND that was loaded with it (D-0026). A test in the game showed that the game reads a BOND with one
    external key in the MorphMaker layout (D-0026). The type of a BOND stays `RcolResource`.
  - The stored object entry of a BOND in `ts4tools scan --roundtrip`. The MorphMaker writer computes the position
    and the length of its one object again, at the place after its three key lists. s4pi has its index at another
    place when the BOND has an external key. The scan rule (`LegacyNormalization`) follows the layout that the
    reader takes, so a BOND that differs only in that entry is `legacy-normalized`. This is the one place where
    that class follows a writer other than the one of s4pi. The rule gets no resource type, so it takes the
    MorphMaker layout for any data that the BOND reader reads in it. A survey of 509,383 RCOL resources of the game
    and the sample mods found no resource of another type that the rule reads so with another result, and no BOND
    with an external key.
  - A new BOND is a complete resource, as MorphMaker makes it: version 3, one public key, one block of version 1
    with no adjustments. The public key is the key of the resource, as all game BOND have it and as MorphMaker sets
    it on save. A new adjustment is all zeros, as in MorphMaker and in s4pi. The two do not disagree here: only
    TS4Tools 0.7.0 gave the scale 1 and the quaternion (0, 0, 0, 1). The game holds both forms. The MorphMaker writer sets W to 0 for some adjustments: the BOND writer
    does not do that, because it would change about 9,400 adjustments of the game. The builder of a bone delta
    (`BoneDeltaBuilder.ToAdjustment`) is another case: for an edit with no rotation it gives (0, 0, 0, 0), as a
    file of MorphMaker holds it. A test in the game decided that (2027-01-01, game 1.130.87.1220, pull request
    #417): a BOND with scale deltas and (0, 0, 0, 1) on bones with no change twisted the chin and the mouth, and
    the same BOND with (0, 0, 0, 0) did not. The builder first kept (0, 0, 0, 1), on the reason of the 9,400
    adjustments. That reason was wrong for it: all of those have the scale 1, the other form.
  - The quaternion of an adjustment with a delta scale. MorphMaker keeps a unit quaternion (x, y, z, w) and stores
    it, or W 0 when none of X, Y and Z is above 0, and it reads a stored quaternion with a W that it makes from X, Y
    and Z. Game data decides against both: the base game (the 271 BOND of `Data/Client`, 1.130.87.1020, the newest
    copy of each key) has 63 adjustments with a rotation beside a
    delta scale, 62 of them fit (x, y, z, sqrt(1 - x*x - y*y - z*z) - 1) within 2e-7, with turns of up to 83 degrees,
    and none is a unit quaternion. So the base game stores the difference from the identity, and the test above is
    the case of no rotation. The packs of that install add 275 such adjustments. 160 fit, and 115 (in EP04, EP11 and
    EP14) fit neither form, 73 of them with a W above 0, which w - 1 of a unit quaternion cannot be. No data and no
    test shows how the game reads those. `BoneDeltaBuilder.ToAdjustment` writes (x, y, z, w - 1) with w at or above
    0, and `ToEdit` adds 1 to W and scales to unit length, also for those 115. It reads a quaternion of unit length
    as it is (10 game adjustments, all with the scale 1, and the files of MorphMaker). A file of MorphMaker holds
    such a quaternion with W 0 when none of X, Y and Z is above 0: `ToEdit` reads a stored W of exactly 0 with no X,
    Y or Z above 0 and x*x + y*y + z*z at most 1 as that form and takes W = sqrt(1 - x*x - y*y - z*z), which is
    not below 0. This test comes before the test of the unit length. So a turn by -45 degrees of such a file shows
    as -45 degrees. A file whose dropped W was below 0
    (for example a turn by -200 degrees about X) comes back as the opposite turn, as with `Balance` of MorphMaker,
    which also makes a W that is not below 0. No game adjustment has that form with a part larger than 1e-5, where
    both readings agree. There is one exception to the unit reading: a W
    within 2e-4 of -0.5 is the form of the game, because a turn by 120 degrees has unit length in that form and
    `ToAdjustment` writes it. A unit quaternion with that W (a turn by 240 degrees in a file of MorphMaker) so comes
    back as the opposite turn. Through `ToEdit` and `ToAdjustment`, each of the 62 comes back within 1e-6. The BOND
    writer still stores what an adjustment holds. A test in the game agrees (2027-01-01, game 1.130.87.1220): a
    BOND of the builder that turns the eyes by 38 degrees, under the key of the game file that turns them by 12.7,
    showed the larger tilt. The same rotation as a unit quaternion showed a smaller tilt, as (x, y, z, w - 1)
    predicts (about 19 degrees). The screenshots show different Sims, so the angles are estimates.
  - The version of a name map. s4pi refuses a version other than 1, and MorphMaker reads any version with the same
    layout. The reader does the same and keeps the version. All game and sample mod name maps have version 1.
  - A name map with a repeated hash. s4pi refuses it, because it holds a dictionary, and MorphMaker keeps both
    entries. The class keeps every entry in file order (`Entries`), so such a map gives back its bytes. The
    dictionary view shows the first entry of a hash, as the lookups of MorphMaker do. `Remove` removes every entry
    of the hash, a planned difference from MorphMaker, which removes the first one: the next name would then show as
    the name of the hash. No game or sample mod name map repeats a hash.
  - The TGI offset of a version 0x0E or 0x0F GEOM that MorphMaker wrote (issue
    [#398](https://github.com/nawglan/TS4Tools/issues/398)). s4pi checks the offset. MorphMaker computes it too small
    (63 bytes for each slot ray in every version, and no geometry state list) and ignores it. `GeomBlock` ports the
    MorphMaker formula and accepts exactly its value, a planned difference from s4pi. A save changes only two
    fields, and both are fields that the s4pi writer always computes again. The MorphMaker tool ignores the
    offset, but the reading keeps the offset check of the TS4Tools reader and accepts only the value that MorphMaker
    writes. Every other wrong offset is still
    refused. The writer writes the real offset and the real chunk length of the RCOL index, which MorphMaker stores too small
    by the same amount. The scan counts the change as `legacy-normalized`, because the s4pi writer always computes
    both fields again. All 192,006 GEOM of the game store the real offset.
  - The image rows of a dropped DMAP robe channel (issue [#397](https://github.com/nawglan/TS4Tools/issues/397)).
    This is no question of the file: it is the exported image. The rows are 0x80, the value for no delta, as
    MorphMaker gives them. The 0 of s4pi decodes to the largest negative delta, so the s4pi image shows a value that
    the map does not hold, and MorphMaker wins.
  - DMAP versions 6 and 8. MorphMaker reads version 6 (the species, no ranges) and version 8 (as version 7), and
    s4pi reads every version with the layout of version 5. The class reads both versions as MorphMaker does, and
    writes them only for a map that was loaded with that version (D-0026). No game resource has either version, so
    nothing confirms their layout. The game crashed on maps of version 8 in a test (D-0026).
  - The ranges of a DMAP before version 7. The file holds none. MorphMaker gives fixed ranges for such a map (one
    pair for a shape map, one for a normals map), and the class gives the same values in read-only properties. The
    stored properties stay 0, as the fields of MorphMaker do.
- The class remarks of `DeformerMapResource` list each planned difference of that class from MorphMaker that is
  left, each with its reason.

Options that were not taken:

- Keep the sculpt as an RCOL with a raw block. The user could not see or edit a field, and the body is no RCOL chunk
  list in the sense of s4pi: it is the ContexData header that the SMOD also has. The cost is a breaking change: code
  that casts a sculpt to `RcolResource` fails.
- Refuse CPRE versions 8 to 11 as unsupported, as before. A preset of such a version from MorphMaker or another tool
  would then not open, and the MorphMaker reader is the only description of these versions that the project knows.
- Follow s4pi alone in four cases and track each one in an issue until game data decides: the major 4 rig (#396),
  the image rows of a dropped robe channel (#397), the GEOM TGI offset (#398) and the DMAP flag 2 case (#400). The
  first form of this branch did that. No such game data exists, so the issues would stay open with no end, and a
  file that MorphMaker wrote (a version 0x0F GEOM, a version 5 DMAP with an empty line) would not open.
- Follow MorphMaker alone in those cases, with no s4pi reading at all. A file that s4pi or TS4Tools 0.7.0 wrote in a
  layout that the MorphMaker reading does not read would then not open.
- Let s4pi win where both readings fit a file or neither does. The branch did that until 2026-12-28. The owner of
  the project then decided that MorphMaker wins for the objects that MorphMaker works with.
- Refuse a RIG of major version 4 as a version with no known layout. That breaks code that writes the 0.7.0 layout.
  D-0026 later made the writer refuse that layout for a rig that was not loaded with it, but such a rig still opens.
- Keep the GEOM refusal with a better message. Every version 0x0F GEOM that MorphMaker saves would then not open.

Consequences: a CPRE of version 8 to 11 that the game reads in another way would be read wrong without an error. A game
or mod file of such a version is worth a check against this layout. A game file that shows how the game reads one of the
cases above decides that case, and the code then follows the game. Until then it is not known whether the game loads any
form of the list above for which the list names no game data: a major 4 rig in either layout, a rig of another version,
a deformer map of version 6 or with a line flag of 2 or more before version 7, a GEOM with the offset of MorphMaker,
a version 0x0F GEOM with no state list, a version 0x05 or 0x0C GEOM with no TGI list, a
BOND with delay-load keys or with more than one external key, a name map of another version than 1 or with a repeated
hash, and a link tag that is not the derived value. Tests in the game on 2026-12-29 (D-0026) decided four forms: the
game crashed on deformer maps of version 8, it tore a GEOM with 4-byte face indices, it stopped responding on a GEOM
with 1-byte face indices, and it read a BOND with one external key.

Links:

- Issue [#140](https://github.com/nawglan/TS4Tools/issues/140), issues
  [#396](https://github.com/nawglan/TS4Tools/issues/396), [#397](https://github.com/nawglan/TS4Tools/issues/397),
  [#398](https://github.com/nawglan/TS4Tools/issues/398) and [#400](https://github.com/nawglan/TS4Tools/issues/400)
- [`CHANGELOG.md`](CHANGELOG.md), the #140 items of the sculpt and of `CasPresetResource`, and the items of the rig,
  the deformer map, the SMOD, the name map, the GEOM and the BOND
- The class remarks of `RigResource`, `DeformerMapResource`, `SimModifierResource`, `SculptResource`,
  `NameMapResource`, `GeomBlock` and `RcolResource` (`HeaderLayout`) in `src/TS4Tools.Wrappers`
- [`LegacyNormalization.cs`](src/TS4Tools.Wrappers/Utilities/LegacyNormalization.cs) and
  [`ScanEngine.cs`](src/TS4Tools.Cli/Scan/ScanEngine.cs), for the scan rule of a BOND
- [`docs/agent-guide.md`](docs/agent-guide.md), "Sculpt" and "CAS presets and sim hotspot controls"
- [`SculptResource.cs`](src/TS4Tools.Wrappers/CasPartResource/SculptResource.cs)

## D-0023: three preset and hotspot wrappers become editable, with one contract for fields that only some versions hold

- Date: 2026-12-27
- Written: 2026-12-28
- Status: accepted

Context: Issue [#140](https://github.com/nawglan/TS4Tools/issues/140) brings the formats of TS4 MorphMaker into
TS4Tools. `CasPresetResource`, `SimHotspotControlResource` and `SimPresetResource` were read-only and wrote back the
bytes that they read. Each of them, and `SculptResource` and the `SubRegion` of `SimModifierResource`, has fields that
only some versions hold. MorphMaker has no rule for a change of version. Its CPRE writer writes only the fields of
the version and drops the others without notice, and its HOTC writer writes the version 14 fields for every version.

Decision:

- The three wrappers can be edited. They build their data from their properties at each read of `Data`.
- All five wrappers follow one contract, the five rules of `docs/agent-guide.md`, "Fields that only some versions
  hold":
  1. `Version` refuses a version that has no known layout (`ArgumentOutOfRangeException`). `SimModifierResource`
     takes any version, as its reader does. D-0026 later limited both: `CasPresetResource` takes 8 to 11, and
     `SimModifierResource` takes another version than 112 and 144, only for a resource that was loaded with it.
  2. A higher version gives each field that it adds a default. A lower version refuses (`InvalidOperationException`)
     while a field that it lacks holds a value other than that default.
  3. A setter or a list method refuses at once (`InvalidOperationException`) a value that the current version cannot
     hold, and the message names the `Version` to set.
  4. `Data` refuses only what a setter cannot see: a list that a property grid changed in place (an item, or the
     number of items), and for the sculpt a changed `ContextData.Version`. D-0026 adds the `ContextData.Version` of
     an SMOD: the writer refuses another version than 3 that the SMOD was not loaded with.
  5. A float compares by its bits, so that a set of -0 over 0, or of another NaN, is saved.
- Two raise defaults follow game data, because all game data holds one value there: `Species.Human` for a hotspot
  raised to version 14 or 15 (every version 14 and 15 hotspot of the game holds a species, none holds 0), and
  `SculptResource.NoSpecularKey` and `NoBumpMapKey` for a sculpt raised to 176 (all 931 distinct version 176 sculpts
  of the game hold the typed key, 888 of them with instance 0, and none holds 0:0:0). The defaults of
  `CasPresetResource` are those of a new MorphMaker preset. The other raise defaults are 0 or the value that means
  absent. For example, the `PrototypeId` of a sim preset raised to version 5 is 0, because it is an id that the user
  sets.
- Two styles for "this version has no such field" stay. CPRE, HOTC and SPRE use null: they had nullable members
  before this change (for example `BodySubType`, `Unknown4` and `Unknown1`), and their names follow Sims4Studio.
  `SculptResource` and `SimModifierResource` use a non-nullable property and a value that means absent
  (`SimSubRegion.None`, `NoSpecularKey`, `NoBumpMapKey`, the key 0:0:0). The sculpt keys have a real "no texture" form
  in game data, and a version 96 sculpt reads as that form.

Options that were not taken:

- Drop the value of a field that a lower version lacks, as MorphMaker does. Round 1 of the review found this as a loss
  of user data.
- Keep such a value hidden and write it again after a raise. The data that the user sees would then differ from the
  data that the wrapper holds, and a save at the lower version would still lose it.
- Accept a value that the version cannot hold and refuse it when `Data` is read. The error then comes far from the
  edit that caused it. D-0025 keeps this behavior for RIG, DMAP and the GEOM slot ray, as a stated exception with its
  reason.
- Refuse such a value with an argument exception. A caller could not tell it from a bad index or a null, which are
  argument errors.
- One style for absent fields. A change of the nullable members of CPRE, HOTC and SPRE, or a nullable
  `SimModifierResource.SubRegion`, is a breaking change with no gain for the user.

Consequences: a new field that only some versions hold, in these five wrappers or in a wrapper that gets its setters
in a later change, follows the five rules and the style of its wrapper. A wrapper whose fields were plain properties
before this change (RIG, DMAP and the GEOM slot ray) follows the fourth rule of D-0025: the writer refuses such a value
when `Data` is read. D-0025 gives the reason. A raise default that is not 0 needs a survey of the game data, written next to the default. A
version that adds a field to one of these formats needs a layout, a default and a test of the raise and the lower.

Links:

- Issue [#140](https://github.com/nawglan/TS4Tools/issues/140)
- [`docs/agent-guide.md`](docs/agent-guide.md), "Fields that only some versions hold"
- [`CHANGELOG.md`](CHANGELOG.md), the #140 items of `SimHotspotControlResource`, `CasPresetResource`,
  `SimPresetResource` and `SimModifierResource`, and the additions of `SculptResource`

## D-0022: the redactor hides the forms of the profile folder that the file system proves, and no bare account name

- Date: 2026-12-27
- Written: 2026-12-27
- Status: accepted

Context: `PathRedactor` hides the profile folder in error text, so that a user can paste the text into an issue
(issue [#176](https://github.com/nawglan/TS4Tools/issues/176)). It compares text. Issue
[#189](https://github.com/nawglan/TS4Tools/issues/189) lists the forms of a path that still show the account name:
a path through a symbolic link, another Unicode form, a percent-encoded file URI, a relative path, the account name
outside the profile and the folder of another account. `scan` already resolves its roots and the hidden folders
through the file system, but the other commands and the application did not.

Decision:

- `PathRedactor.ForCurrentUser` also hides the path that the profile folder and the Documents folder lead to through
  symbolic links or junctions (`PathCanonicalizer`, in the mode that follows links and lists no folder), on every
  system, with the token of the folder. The file system proves that this path is the folder, so the entry is not a
  second name without proof (`IsProfileAlias`, issue [#221](https://github.com/nawglan/TS4Tools/issues/221)). The
  redactor does not read the file system for a folder whose path text is not fully qualified, or is a network or
  device path (one that starts with two separators, or a separator and `?`). A failure of that read adds nothing,
  does not make `Default` fall back, and gives no warning.
- A combining mark (Unicode categories Mn, Mc and Me) after a hidden folder is part of the name, on every system.
  `/home/jose` followed by U+0301 is the folder `josé` of another account, not the profile `/home/jose`.
- These forms stay not hidden, and the code and the documents say so:
  - a path that reaches the profile through a link that is not in the path of the profile itself, in commands
    other than `scan`: the redactor cannot know such links from the text;
  - a percent-encoded file URI: no code path of the tools writes such text;
  - a relative path that the user typed: the text holds no full path to compare;
  - the folder of another account: only the profile of the current user is known;
  - the macOS form `/System/Volumes/Data/Users/<name>`: no code path of the tools writes it, and it could not be
    tested on a Mac.

Options that were not taken:

- Hide the account name as a folder name outside the profile and the Documents folders (`D:\<name>\Mods`), or hide
  the last name of the profile folder as a whole path segment anywhere. A short or common account name (`sims`,
  `mods`, `data`, `user`) would replace unrelated folder names in every path, and the token `~` would then stand for
  a folder that is not the profile. A report with a wrong path is worse for the person who reads an issue than a
  rare leak that the user can see and edit before they paste the text.
- Hide the other Unicode form (NFC or NFD) of each hidden folder on macOS, where both forms name one folder. The
  `ts4tools` tool is built with `InvariantGlobalization`. A test with the runtime configuration of the tool showed
  that `string.Normalize` then returns its input as it is and that `IsNormalized` is always true. So the code would
  work in the application and in the tests, and do nothing in the tool. The ways around it were a call into
  CoreFoundation on macOS only, which no test on Linux can run, a build of the tool for macOS without
  `InvariantGlobalization`, which changes how the tool formats and sorts text, and normalization tables of our own.
  No report shows this form in a real error line, so none of them was taken.
- Resolve the Windows short forms of the profile from the temp variables too. They are names without proof (issue
  #221): the file system expands the short form of the folder of another account too, so that folder would get the
  profile token.

Consequences: The redactor of every command reads the file system at its first use, for two folders, one link test
for each name of their paths. The test for a network path is on the text of the folder only: a folder on a mounted
share with a plain path, and a link whose target is a share, are read, so a share that does not answer can delay the
start of each command. A path through another link, another Unicode form of a name on macOS and the other
forms above still show the account name. A report of one of these forms in a real error line would make it worth a
new look.

Links:

- Issue [#189](https://github.com/nawglan/TS4Tools/issues/189)
- [`PathRedactor.cs`](src/TS4Tools.Core/Privacy/PathRedactor.cs)

## D-0021: the application offers no cleanup of the folder of kept edits

- Date: 2026-12-27
- Written: 2026-12-27
- Status: accepted

Context: The files of external edits are in `<Documents>/TS4Tools/Edits` (D-0013). A run that does not end leaves
its file there: the application or the computer stopped while an editor was open, or the user chose "Close anyway".
In the temporary folder the system cleared such files. In the Documents folder nothing does. Issue
[#377](https://github.com/nawglan/TS4Tools/issues/377) asked to decide if the application offers a cleanup, for
example for files older than a number of days that equal the resource in the package.

Decision:

- The application offers no cleanup. It never deletes a file that it cannot prove to hold no edit, and the file of
  a run that did not end can hold an edit. The rule of D-0013 stays: the user deletes these files.
- Tools > Open Kept Edits Folder says how many files of external edits the folder holds, also when it holds none.
  So the user sees that files are there, and the command opens the folder where the user can delete them. When the
  files of a folder cannot be listed, the status says so and gives no count.
- A file that the application knows to hold no edit is still deleted, and now for each kind of run. One class
  ([`ExternalEditFileCleanup`](src/TS4Tools.UI/Services/ExternalEditFileCleanup.cs)) records each delete that did
  not return and each delete that failed, for the text editor, the hex editor, the helpers and the hex editor of a
  row of the property grid. When the window closes, it deletes these files again. A file whose write time changed
  since the failed delete, or cannot be read, stays: a program wrote to it, so it can hold an edit. The file of a
  helper run that returned changed data goes to the cleanup only after that data was applied, declined or written
  to a copy, and only when its write time is still the one of the read of its data. When the copy cannot be
  written, that file can be the only copy of the edit, so a failed delete leaves it.

Options that were not taken:

- A command that lists the files older than a number of days whose bytes equal the resource of the same key in the
  open package, and deletes them after a confirmation. The owner chose no cleanup on 2026-12-27 and gave no reason
  against this option. These facts speak against it: the name of a file has the key and not the package, so a file
  can belong to another package with the same key, and a file that differs from the open package is never safe to
  delete, so the command would leave most files of real edits to the user anyway.
- A cleanup at the start with no question. It deletes files in the Documents folder of the user that the
  application cannot prove to hold no edit.

Consequences: The folder grows by one file for each run that did not end, until the user deletes the files. It also
grows by one file for each helper run whose changed data was neither applied nor declined, could not be written to
a copy, and whose delete failed. A file of such a run holds a copy of a resource, so a large resource leaves a large
file. Reports of a folder that grew large would make the first option worth a new look.

Links:

- Issue [#377](https://github.com/nawglan/TS4Tools/issues/377)
- D-0013 (the folder), which this entry does not replace
- [`MainWindowViewModel.Help.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.Help.cs) (the command and its
  status)

## D-0020: a review that takes over the check of a write that is not tuning says why a notice went

- Date: 2026-12-27
- Written: 2026-12-27
- Status: accepted

Context: A write of data that the SimData check does not read as tuning starts a check that carries a record of the
write (D-0012). When that check removes a notice because the SimData has no tuning now, the status line says why. A
review ("Review and Update..." of the notice, or Tools > Update SimData from Tuning) takes over each check of its
instances that still waits or runs, and that check then ends with no result. The record did not go to the review, so
the notice went with no word (issue [#373](https://github.com/nawglan/TS4Tools/issues/373)). The time for this is
short: the check starts as soon as the application is idle, and the user must start the review before it ends.

Decision:

- When the review cancels the checks that it takes over, it gets the record of each check that has one, by instance.
  The checks that one write started share one record. A close of the package or another package ignores the records.
- Before the review applies its verdicts to the notices, it notes the notices that are shown of each instance with a
  record. After that, it uses the rule of the check: a sentence comes for a record when at least one of those notices
  went because its SimData has no tuning now while every combined tuning could be read, and the package still holds
  a live entry with the written key. The names go into the list of the record, and the sentence is the one of the
  check: it names the SimData when one notice went, else it counts them, and it says that the resource is empty when
  every live entry with the key is empty. The check and the review call one method for this rule. An error line of
  the check still wins over its sentence.
- When the review has nothing to show, the sentences come after its status, in the order of the first SimData of
  each record in the package, each after a space.
- When the dialog of the review opens, each sentence is a line of the dialog, after the lines of the tuning that
  cannot be read and above the SimData. It is bold, as the lines of the tuning that cannot be read are, and Copy takes
  it. The statuses after the dialog (Cancel, Update) do not change.
- When the package holds no SimData of the instances of the review, no sentence comes: a notice of a SimData that is
  gone is not the case of no tuning.
- A review that is stopped takes over no check, so the check runs and gives its sentence as before.

Options that were not taken:

- Keep the last sentence of the consequences of D-0012 (the review sets no line). The notice would go with no word,
  in exactly the case that D-0012 gave the status line for.
- A status line after the dialog. The statuses after the dialog report the write, and the line of the dialog stays in
  view while the user decides.
- Give the record to a later check in the place of the review. The review already applied its verdict to the
  notices, so no later check runs for them.

Consequences: The status of a review with nothing to show gets longer. A record whose other checks ended before the
review already holds their notices, and the sentence of the review counts them too, as the sentence of the last check
does.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs),
  `CancelSimDataChecks`, `NotReadAsTuningLine`, `ReviewSimDataAsync`
- Entry D-0012, the status line for a write of data that is not tuning
- Issue [#373](https://github.com/nawglan/TS4Tools/issues/373)

## D-0019: the SimData check reads a plain tuning in UTF-16 and with any length of text before its first element

- Date: 2026-12-27
- Written: 2026-12-27
- Status: accepted

Context: `SimDataCheckInput.CanBeTuning` is the one rule for which resources the SimData check reads as tuning
(issue #364). For a plain type it asks the quick test `TuningXml.LooksLikeTuning`. That test read UTF-8 only, and
only the first 4 KiB. So the check, `ts4tools simdata check`, `simdata update` and the application left out a tuning
in UTF-16, and one with a long comment before its first element, with no message. The reader `TuningXml.Read` reads
both. D-0012 gave the application a status line for one path (a commit that makes a notice go) and named a change of
the quick test as a separate decision (issue [#372](https://github.com/nawglan/TS4Tools/issues/372)). The decision
uses these facts:

- A scan on 2026-12-27 read every resource of at most 32 MiB that is no SimData and no combined tuning: 4,448,697
  resources in the 3,227 packages of the game install, and 143,818 resources in 708 mod packages. None is data that
  the old quick test refused and that `TuningXml.Read` reads. So the case comes from a write of a user (an editor
  that saves as UTF-16, a long comment), not from data that exists.
- The scripts of the game read a tuning file with `ElementTree.parse` on the bytes of the resource
  (`sims4/tuning/serialization.py`, `ETreeTuningLoader.feed` and `ETreeClassCreator.feed`, with the bytes from
  `sims4/resources.py`, `ResourceLoader.cook`). No script decodes the bytes or tests them before the parse. The
  scripts find the tuning files of a mod by their keys (`merged_tuning_manager.py`, `sims4.resources.list_local`),
  not by their content.
- The parser of that call is expat. The game install has `Game/Bin/Python/DLLs/pyexpat_x64.pyd` and no
  `_elementtree` module, so `ElementTree` uses its Python code with `pyexpat`. The file holds the text
  `expat_2.2.4`, the path of a build of Python 3.7.0, and the encoding names of expat: `UTF-8`, `UTF-16`,
  `UTF-16LE`, `UTF-16BE`, `US-ASCII` and `ISO-8859-1`.
- A build of the source of expat 2.2.4 on 2026-12-27 parsed a tuning in UTF-8 with and without a byte order mark,
  in UTF-16 (little-endian and big-endian, each with and without a mark), in ISO-8859-1 by its declaration, and with
  a comment of 100,000 characters before the first element. It refused UTF-32, and UTF-16 with a declaration that
  names UTF-8. `ElementTree.parse` of Python 3.7.17 (with expat 2.5.0) gave the same result for each file.
- A test in the game on 2026-12-27 (by the maintainer, on a Mac install) used three packages. Each holds one override of the
  interaction `mirror_PracticeSpeech`
  (`E882D22F:00000000:0000000000003543`) with the name "Sleep" in the place of "Practice Speech", and the three
  hold the same text. With no package the mirror showed "Practice Speech". With the tuning in UTF-8 it showed
  "Sleep". With the tuning in UTF-16 (little-endian, a byte order mark, `encoding="utf-16"`) it showed "Sleep" too:
  the game loads a tuning in UTF-16. With the tuning in UTF-16 and the declaration `encoding="utf-8"` of the UTF-8
  file, the interactions of the mirror were gone, and the game wrote no exception file: the game does not load
  such a tuning.
- The game test did not cover UTF-16 with no byte order mark, big-endian UTF-16, UTF-32 or a long comment. For
  those the evidence is the script code, the parser module of the install and the two runs. A search of the web on
  2026-12-27 found no report that the game reads or refuses a tuning in UTF-16.

Decision:

- `TuningXml.LooksLikeTuning` reads UTF-8 and UTF-16. It finds UTF-16 by its byte order mark, or with no mark by a
  zero byte in the first two bytes, as expat does (`xmltok.c`, `initScan`). It has no limit of its own for the text
  before the first element. `CanBeTuning` still gives it at most 32 MiB for a plain type. The test stays a test on
  bytes that throws nothing, and its cost grows with the length of the data and no faster.
- `TuningXml.Read` reads UTF-16 with no byte order mark also when it starts with white space. The XML reader of
  .NET finds UTF-16 with no mark only by a first character `<`, so `Read` gives it such data after a byte order
  mark.
- `TuningXml.Read` refuses UTF-16 data whose XML declaration names another encoding, before the XML reader gets
  it, with an error that names the cause and says what to do. An editor that saves a tuning as UTF-16 keeps
  `encoding="utf-8"` in the declaration, so this is the usual form of a UTF-16 tuning. The game does not load it
  (the test in the game above). The declaration can name `utf-16`, or `utf-16le` or `utf-16be` for that byte order,
  as the parser of the game takes them. For a few names (`ucs-2`, `ISO-10646-UCS-2` and `ucs-4` for either byte
  order, `unicode` for little-endian data, `unicodeFFFE` for big-endian data) the XML reader of .NET read such data before, so a module
  tuning file of that form was compared in 0.7.0 and is an error now. The quick test takes it as tuning, so the SimData gets that error and
  not a silent "no tuning".
- The rule changes for every caller at one time, because `CanBeTuning` is the one rule: the check, both commands and
  the application. A plain tuning of those two forms is now compared, and one that cannot be read gives an error to
  its SimData.
- A plain tuning in UTF-32 is still left out with no message. `TuningXml.Read` reads most forms of it, and the
  parser of the game does not, so the game does not use it as tuning. A module tuning file in UTF-32 is tuning by
  its type, as before: the check reads it, although the game does not.
- In the application, a write of a UTF-16 tuning is a write of tuning: it starts the check of its instance, with or
  without a notice. The rule of D-0012 stays for data that the check does not read (empty data, an image, XML with
  another first element, UTF-32). The second sentence of its status line gives the new rule: "It reads tuning only as
  XML of at most 32 MiB, in UTF-8 or UTF-16, whose first element is <I> or <M>."

Options that were not taken:

- Keep the rule and report the resource: a `note:` line in `simdata check --all` and a count in the summary, for a
  resource of a tuning type that has the instance of a SimData and that the quick test refuses. The user would then
  learn that the check left a tuning out, and would have to save the file again in another form, for a tuning that
  the game reads as it is. The check would also need a list of the tuning types, which it does not have: it reads
  each resource of the instance.
- Close the issue because no data has the case. The application can make the case with one Replace Resource, and
  D-0012 added a status line only because of it.
- Read to the first element with the XML reader of `TuningXml.Read`, so that the two cannot differ. Data that is no
  XML would then cost an exception for each resource of the instance of a SimData, and the test would read UTF-32,
  which the game does not.
- Keep a limit for the text before the first element (a larger one than 4 KiB). The parser of the game has none, and
  the cost of the test grows only with the length of the data (32 MiB of UTF-16 with no end of a comment took less
  than 0.1 s), so a limit would only keep a way to differ from the game.
- Read the XML declaration in the quick test, and give false for UTF-16 data that names another encoding. The
  SimData would then count as one with no tuning, with no message, for the file that an editor makes most often.
  An error tells the user that the game does not read the tuning.

Consequences: `simdata check` can give exit code 1, and `simdata update` can write, for a package for which 0.7.0
found nothing (`CHANGELOG.md`). The tests of D-0012 that used a UTF-16 tuning as data that the check does not read
use other data now. These known differences between the quick test, `TuningXml.Read` and the parser of the game stay.
Data with a document type declaration that holds a `>` (an internal subset) gets false from the quick test, and
`TuningXml.Read` refuses every document type declaration on purpose, while the parser of the game reads one. A
tuning in UTF-32 gets false, `TuningXml.Read` reads most forms of it, and the parser of the game does not. Both are older than
this decision.
The quick test does not read the XML declaration, so data in UTF-8 whose declaration names another encoding gets
true. The XML reader and the parser of the game then each decide by that name: both refuse `utf-16`, and for
`windows-1252` the XML reader refuses the data and `ElementTree.parse` of Python 3.7.17 reads it. That is older
than this decision too. The decision is worth a new look after a game update with another Python or another expat,
or after a test in the game that shows that the game does not load one of the forms that the test above did not
cover (UTF-16 with no byte order mark, big-endian UTF-16, a long comment before the first element).

Links:

- [`TuningTree.cs`](src/TS4Tools.Wrappers/SimDataResource/TuningTree.cs), `TuningXml.LooksLikeTuning`
- [`SimDataCheckInput.cs`](src/TS4Tools.Wrappers/SimDataResource/SimDataCheckInput.cs), `CanBeTuning`
- Entry D-0012, the status line for a write of data that is not tuning
- Issue [#372](https://github.com/nawglan/TS4Tools/issues/372)

## D-0018: the XML form of SimData stays inexact for data with rows that no value points at

- Date: 2026-12-26
- Written: 2026-12-26
- Status: accepted

Context: `SimDataXml.TryToExactXml` gives the XML form of a SimData only when that XML gives back the same bytes,
and `unpack --use-s4s-filenames` and `simdata update` depend on it. On the game data of December 2026, 3 game
SimData of the `Simulation*.package` files failed this guard. Issue
[#343](https://github.com/nawglan/TS4Tools/issues/343) asked for the cause and for a decision: make the XML form
exact, or state why it cannot be.

Decision: The XML form stays as it is, and these SimData stay inexact, because the cause is in the data of the game.
The 3 resources are 2 SimData: `rankedStatistic_Fame` (`545AC67A:009BC58E:000000000002DF45`, EP06) and
`lifeMilestone_Life_AdoptedHorse` (`545AC67A:00224F51:00000000000528AD`, in `SimulationFullBuild0` and
`SimulationPreload` of EP14). The `ClientFullBuild0` package of each of the two packs holds one more copy, so 5
resources of the game fail the guard. Both have a column `tests`, a list of lists of test variants, and each test of
the kind `sim_info` holds a list of ages. The offset of `tests` points one row too early in the table of lists, at
the list of ages of the first test. A reader that follows the offsets, as the decoder does, gets the ages in the
place of the tests. The rows that the game meant for `tests` are reached by no value. In
`lifeMilestone_Life_AdoptedHorse` the list of ages is reached two times. All other game SimData that were checked
give back the same bytes.

The exact decoder now makes sure that each row of each table is reached, and names the count and the first position
of the rows that are not. The check covers characters too, because they are the rows of the tables of type Char8.
Characters that no value points at (a text, or Char8 values of a list) get a message of their own (`of characters`
in the place of `of rows`), so that the reason names what the bytes are. The real-data test
`SimDataTuningUpdateRealDataTests` accepts only the 2 SimData that are known, by their keys. It reads the SimData of
the `Simulation*.package` files that have a tuning, and each other one of them with no exact XML form fails the
test. No test reads the SimData of the other packages of the packs for this. `SimDataXmlRealDataTests` makes sure
that each of the 2 gives its known reason. The guide names the 2 SimData and the cause.

Options that were not taken:

- An XML form with more elements, which hold the rows that no value points at and the identity of a shared row. Sims
  4 Studio does not write and does not read such elements, so the file would no longer be the XML form of Sims 4
  Studio, which is the purpose of the form. The gain is 2 of the SimData of the game.
- A decoder that corrects the offset of such a list. The XML would then hold the tests that the game meant, and not
  what the bytes say. `FromXml` would write a correct SimData, which is not the same bytes, so the guard would still
  give false. No test in the game shows how the game reads these rows.
- A fixed count of 3 in the real-data test. The count belongs to one version of the game: a later version can
  correct one of the SimData. The list of keys accepts that, and still fails for a new SimData.
- A list of the reasons that the test accepts, by the text of the message. The first form of this change had it. A
  message does not tell a known SimData from a new one with the same kind of defect, and each new wording of a
  message changed what the test accepted.

Consequences: `simdata update` refuses these SimData with `not-exact`, and `unpack --use-s4s-filenames` keeps them
binary. A mod that changes one of them edits it in the application, which writes a cell into the bytes. If a later
game version has many SimData of this kind, or if a test in the game shows that the game reads the rows that no
value points at, the first option is worth a new look.

Links:

- Issue [#343](https://github.com/nawglan/TS4Tools/issues/343)
- [`docs/superpowers/specs/2026-12-17-simdata-xml-design.md`](docs/superpowers/specs/2026-12-17-simdata-xml-design.md),
  the design of the XML form, with a later fact for this decision
- `docs/agent-guide.md`, "simdata update"

## D-0017: the scripts run on the Python version of the game, and the Blender scripts on the Python of Blender

- Date: 2026-12-26
- Written: 2026-12-26
- Status: accepted

Context: The scripts of the `scripts` folder had no stated Python version. `installs_table.py` needed Python 3.10
and `asm_batch.py` needed 3.9. On a machine whose `python3` is 3.7, `scripts/scan-unsupported.sh` wrote a report
with no "Installs checked" table, and the tests of `asm_batch.py` failed (pull request
[#388](https://github.com/nawglan/TS4Tools/pull/388)).

Decision:

- Each Python script of the `scripts` folder, and each test in `scripts/tests`, runs on the Python version of
  The Sims 4. That version is 3.7 now: the game install has `Game/Bin/python37_x64.dll`. A person who writes
  scripts for the game has that version, and one version for all scripts is one thing to test.
- When the game moves to a newer Python, the scripts can use that version. That change gets a new entry that
  replaces this one, because an accepted entry does not change. The places that name the version then change too.
  `git grep -nE '3\.7|python37|python-37|D-0017'` finds them. On the day of this entry they are: the rule in
  `AGENTS.md`, the job `scripts-python-37` with its container image and the comment in the job `build` in
  `.github/workflows/ci.yml`, the rows for `lxml` and for the container image in `docs/licensing.md` (`lxml` 5.4.0
  is the version that the job installs on Python 3.7), the sentence on `asm_batch.py` in `docs/agent-guide.md`,
  and the comments in the scripts and their tests. The search also finds texts on the Python of the game that are
  not about the scripts (`docs/agent-guide.md` on the digits that the game reads, `SimDataTuningUpdate.cs` and its
  tests). They need a look too. The search does not find the ruleset `protect-main`, which names the job (see
  Consequences).
- A script can still run on a newer Python. The scripts must not need one.
- The exception is the Blender scripts: `src/TS4Tools.Blender/Scripts/ts4tools_blender.py` and
  `tests/TS4Tools.Blender.Tests/Scripts/make_test_blend.py`. Blender runs them in its own Python, so they can use
  what the Blender versions that the tool accepts (4.5 or later) support.
- CI has the job `scripts-python-37`, which runs the tests of `scripts/tests` on Python 3.7.17, in the official
  Python container image (`python:3.7.17-bookworm`, pinned by its digest).
  `test_python_version.py` loads each script, so newer syntax, or an annotation that Python 3.7 cannot evaluate,
  fails there. A call of a newer library function fails only in a test that runs that line.

Options that were not taken:

- State no version and use the `python3` of each machine. That is what was there, and it gave the two failures
  above.
- Require a current Python (3.10 or later) for the scripts. A machine that is set up for work on game scripts has
  3.7 as its `python3`, and each of the scripts was made to run there with a few lines.
- Hold the Blender scripts to 3.7 too. They never run outside Blender, so the limit has no use there.
- Get Python 3.7 with `actions/setup-python` on a Linux runner. Its list of versions
  (`versions-manifest.json` of `actions/python-versions`, read on 2026-12-26) has Python 3.7 on Linux only for
  `ubuntu-22.04` and older images. GitHub retires `ubuntu-22.04` on 2027-04-17
  ([actions/runner-images#14254](https://github.com/actions/runner-images/issues/14254)), with days before that
  date on which each job on the image fails.
- Get Python 3.7 with `actions/setup-python` on a Windows or macOS runner. The same list has 3.7.9 for Windows and
  3.7.17 for macOS on Intel processors, with no limit on the runner image. The container was taken for three
  reasons: the job stays on Linux beside the other script check of the `build` job, Windows gets 3.7.9 and not the
  last release 3.7.17, and the macOS files need a runner with an Intel processor. A Windows job is the option to
  look at first if the container image goes away: the game runs its Python on Windows.
- Check the version with a static tool. No such tool is in the build now, and a new one is a dependency to review.
  The tests on the real version find what a load and the tested lines show.

Consequences: The scripts cannot use syntax or library functions newer than Python 3.7, for example `match`,
`str.removeprefix` or `Path.is_relative_to`. Annotations such as `str | None` need
`from __future__ import annotations`. The CI job depends on the container image on Docker Hub and on the `lxml`
5.4.0 package on PyPI. If one of them is not there, the job fails for a reason that is not in the pull request. The
job is a required check of the ruleset `protect-main` (added on 2026-12-26). While it fails, a pull request can
merge only by a person with the administrator role, who can bypass the ruleset. The ruleset is a setting of the
repository on GitHub and names the job by its check name `scripts-python-37`. A change that gives the job another
check name, or removes the job, must change the ruleset in the same step, or each pull request waits for a check
that never reports. The comment above the job in `.github/workflows/ci.yml` names the changes that do that. A
reason for a new look: the game ships a newer Python, or the job can no longer get Python 3.7.

Links:

- Pull request [#388](https://github.com/nawglan/TS4Tools/pull/388)
- `.github/workflows/ci.yml`, job `scripts-python-37`
- `scripts/tests/test_python_version.py`
- `AGENTS.md`, "Rules in brief"

## D-0016: a corrections file replaces legacy type tags, and each wrapped type has a tag

- Date: 2026-12-26
- Written: 2026-12-26
- Status: accepted

Context: `ExtList` (`TS4Tools.Core`) reads the legacy list `Extensions.txt` and adds the types of
`TS4ToolsExtensions.txt`. An addition for a type that the legacy list names was ignored. 45 types that a TS4Tools
wrapper parses showed the tag `UNKN` in `ts4tools list`, `scan` and the application. 12 of them are in the legacy
list with the tag `UNKN`, so an addition could not give them a tag. The legacy tag of `0x78C8BCE4` is `WRMF`, and
the magic of its data is `WMRF` (issue [#327](https://github.com/nawglan/TS4Tools/issues/327)). The new test below
found 11 more wrapped types with `UNKN`: types of earlier games that a legacy wrapper list names with a tag.

Decision:

- A new embedded file, `TS4ToolsExtensionCorrections.txt`, replaces the tag and the extension of a legacy entry,
  in its place in the list order. `ExtList` reads the legacy list, then applies the corrections, then adds the
  additions. A correction for a type that the legacy list does not name, or for the `*` entry, stops the load with
  an error. An addition for a type that the legacy list names stays ignored, and a test still forbids one.
- `Extensions.txt` stays a byte-identical copy of the legacy file.
- The s4pi compatibility layer (`s4pi.Extensions.ExtList`) reads the legacy list only, so recompiled plugins see the
  legacy values.
- A test requires a tag that is not `UNKN` for each type that a wrapper of `TS4Tools.Wrappers` claims. Its list of
  exceptions gives a reason for each type: 12 types of wrappers ported from legacy have no resource in the game
  install, no entry in the legacy list and no tag in a legacy wrapper list.
- The rule for a tag of the two TS4Tools files, in this order. A tag has four characters. 13 legacy entries get a
  correction and 44 types are added. The other legacy entries keep their legacy tags.
  - The magic of the data, where the data starts with one. A magic is a fixed identifier of four ASCII letters or
    digits, for example `WMRF` or `H2OM`. A text header, such as the `version#NNNN` of the pickle data, is not one.
  - The tag of a legacy wrapper list (`ImageResources.txt`, `RCOLResources.txt`), where one exists, with its
    extension.
  - The legacy tag that names the format of the data in other types of the same wrapper, with its extension:
    `THUM` and `.png` for the four thumbnail types. The `_XML` entries that the file held before this decision
    follow the same step. A legacy tag that names one type is not copied: the pickle type `0x1C99B344` keeps the
    legacy `ANCH`, and the two other pickle types get the TS4Tools names `ACCH` and `TDCH`, so that the tag tells
    the three caches apart.
  - The class name of TS4 MorphMaker, where that name has four characters (`SPRE`, `CPRE`, `HOTC`).
  - Else a TS4Tools name. Most are made from the Sims 4 Studio, game Python or TS4 MorphMaker name of the type
    (`SCLP` from the MorphMaker class `Sculpt`). The catalog tags have the form of the legacy catalog tags (`C` and
    three letters). `SWB2` and `SWH2` come from the file extensions `.swb2` and `.swh2` that the wrappers of the two
    types name. `JSON`, an entry from before this decision, names the format of the data. The comment above each
    group of `TS4ToolsExtensions.txt` gives the source of its tags.

Options that were not taken:

- Edit `Extensions.txt`. It would stop being a copy of legacy, and the plugins of the compatibility layer, which
  read the same file, would see other values.
- Let any addition replace a legacy entry. An addition for a legacy type by mistake would then change a legacy tag
  with no notice. The corrections file makes each replacement explicit, and tests keep the two files apart.
- Keep `UNKN` for the 12 types that the legacy list names. The tools would then say "unknown" for types that they
  parse.
- Give `0x12952634` another tag, because `0x3EAAA87C` now has its tag `LDNB` too. No resource of `0x12952634` is
  in the game install, so no data shows what it is. A tag need not be unique (`_XML`, `THUM`).
- Keep `.xml` for `0x6DFF1A66`. Its data is never XML, so the name misleads. The cost is a change of the file names
  of `unpack` for the type.
- Give `.bnry` to the four thumbnail types that the legacy list does not name. Legacy gives `.png` to the same data
  in the other types of the same wrapper.

Consequences: The tags that are TS4Tools names are not names of the game or of another tool, so a person who looks
for them elsewhere finds nothing. A wrapper for a new type must add a line to one of the two TS4Tools files, and the
test enforces it. The `unpack` file names of 13 types change, and `pack` still reads a folder with the old names.
The rule covers the types that a wrapper claims. `docs/unsupported-resources.md` still shows `UNKN` for four types
in "Fully supported types": `0xB8444447`, `0xD99F5E5C`, `0xE4EF61F1` and `0xE8E9FA42`. Their wrapper column says
`(default)`, which means that no wrapper claims them. Each of their resources in the game install is empty, so the
scan has no problem to report for them, and no data shows a tag.
A reason for a new look: a game or tool name for a type that has a TS4Tools name, or data that shows what
`0x12952634` holds.

Links:

- Issue [#327](https://github.com/nawglan/TS4Tools/issues/327)
- `src/TS4Tools.Core/Extensions/TS4ToolsExtensionCorrections.txt`, `TS4ToolsExtensions.txt`
- `docs/agent-guide.md`, "Type tags and extensions"

## D-0015: a module tuning file that cannot be read is reported one time, and it is no result

- Date: 2026-12-26
- Written: 2026-12-26
- Status: accepted

Context: A module tuning file (type `0x03B33DDF`) that cannot be read gives an error to each SimData whose class can
be in it (D-0011). `ts4tools simdata check` and `simdata update` wrote the same long line for each of them, and the
review dialog of the application showed the same reason under each one. The game holds 487 module SimData, 141 in
one package, so an error of another SimData was hard to find. The error named only the first file that cannot be
read. Issue [#365](https://github.com/nawglan/TS4Tools/issues/365) asks to give the reason one time, and to decide
what `--json` and the dialog do.

Decision: This entry replaces one statement of D-0011, "The error names the file", for an input with several module
tuning files that cannot be read. The rest of D-0011 stays.

- The library gives each such error result every module tuning file of the input that cannot be read, with its
  reason, as data (`UnreadModuleTuning`, a list of `SimDataUnreadModuleTuning`). The class of the SimData can be in
  each of them. With one file, the text of the error is the text of 0.7.0. With several, it gives their number, and
  the name and the reason of the first: "2 module tuning files cannot be read, so their classes are not known. The
  first is <file>: <reason>".
- A `SimDataUnreadModuleTuning` object is one resource, and it is equal only to itself. A package can hold two
  resources with one key, and two such module tuning files have the same name and can have the same reason. They
  are two files in the count and in the output.
- The command line writes one `error:` line with the reason for each file, before the first SimData that has its
  error. The line of each SimData names the file only, or the number of files and the first.
- The line of a file is no result. The summary counts the SimData, as in 0.7.0, and the exit code does not change.
- With `--json`, each file is one finding with the status `unread-module-tuning` (`source`, `key`, and the reason
  in `text`), before the first SimData finding that has its error. The error finding of a SimData keeps the full
  text and has the number of the files in `unreadModuleTuning`. `errors` of the summary counts the findings with
  the status `error`.
- The review dialog shows one line for each file above the SimData, and the short error under each SimData. The
  list of the SimData whose update failed gives the reason of each file with the first SimData, because the review
  is closed when that list opens. The status line names the first failure with the text of the library.
- The status line after a commit (D-0011, D-0008) does not change: it names one SimData and has the full text.

Options that were not taken:

- Keep one file in the result (the first that cannot be read). The first version of the change did that. With two
  damaged files, the user repairs one and learns about the other only in the next run, and a public property with
  one file cannot name more later without a break of the API.
- Put the file in `tuningSource` and `tuningKey` of the error finding. Those fields mean the tuning that paired
  with the SimData, and they hold one file.
- Put the list of the files in each JSON finding. A file decides the number of unreadable module tuning files and
  the number of SimData with their error, so the output grows with the product of the two numbers.
- Count the line or the finding of a file as an error. The count of errors in the summary then changes for the
  same input, and issue #365 asks to keep it. An old script that counts the findings with the status `error` gets
  the number of 0.7.0.
- Give each SimData the full text only for the first SimData, with no line of the file. The first SimData line
  then stays as long as before, and a script cannot tell which line holds the reason.
- Compare two `SimDataUnreadModuleTuning` by their parts (a record). Two resources with one key then count as one
  file in the lines and as two in the number of a SimData.

Consequences: A script that reads the `--json` findings meets a finding that is not about a SimData. Its `key` is
the key of the module tuning file. A script that looks for the reason in the line of a SimData must read the line
of the file. A reason for a new look: a user or a script that needs the reason in each line.

Links:

- Issue [#365](https://github.com/nawglan/TS4Tools/issues/365)
- D-0011, which this entry replaces in part
- `docs/agent-guide.md`, "simdata check", "Limits"

## D-0014: TS4Tools declares GPL-3.0-only

- Date: 2026-12-26
- Written: 2026-12-26
- Status: accepted

Context: The project stated its licence in two ways. `PackageLicenseExpression` said `GPL-3.0-only`, and `README.md`
and the first paragraph of `NOTICE` said version 3. The License text of the About tab of the Settings window said
"either version 3 of the License, or (at your option) any later version". `docs/licensing.md` kept the choice open
as a "Decide" (issue [#328](https://github.com/nawglan/TS4Tools/issues/328)).

Decision: TS4Tools is under version 3 of the GNU General Public License, and under no later version
(`GPL-3.0-only`). The About tab now names version 3 alone, with the words of `NOTICE`. `README.md` states "no later
version" in words. `PackageLicenseExpression` and `NOTICE` do not change. `LicenceStatementTests` reads the four
places and fails when one of them names a later version.

Options that were not taken:

- `GPL-3.0-or-later`, the terms of the legacy s4pi/s4pe code and of TS4 MorphMaker. The legacy code allows both
  choices. The owner chose `GPL-3.0-only`: three of the four places and every published library package already
  said it, so only the About tab changes. A release under "or later" cannot be taken back for that release, and a
  later move from `GPL-3.0-only` to "or later" stays possible.

Consequences: The applications of the releases up to 0.7.0 show the "or later" text in their About tab, and that
does not change. Their library packages state `GPL-3.0-only`. This entry is a record of the decision, not legal
advice. A reason for a new look: a dependency or a reference that the project wants to use and that needs a later
GPL version.

Links:

- Issue [#328](https://github.com/nawglan/TS4Tools/issues/328)
- `docs/licensing.md`, section 3

## D-0013: kept edits live in Documents/TS4Tools/Edits

- Date: 2026-12-24
- Written: 2026-12-24
- Status: accepted

Context: The text editor, the hex editor and the helpers work on a file of the resource. When the application
cannot apply the changes in that file, it keeps the file and names it in the status bar. These files were in the
temporary folder of the system, as in s4pe. The system can clear that folder, and the next status message removes
the path, so a user could lose a kept edit or not find it again (issue
[#179](https://github.com/nawglan/TS4Tools/issues/179)).

Decision:

- The files of external edits go to `<Documents>/TS4Tools/Edits`: the file of one run of the text editor, the hex
  editor or a helper, the file of the hex editor of a row of the property grid, and the copy of data of a helper
  that was not applied. The names of the files do not change. A file that holds no edit is deleted after the run.
  The folder holds the kept edits. It also holds the file of a run that did not end (the window closed while the
  program was open, or the application or the computer stopped), and the file of the hex editor of a row when the
  hex editor gave the file to a program that the application could not wait for. The application never deletes
  these files. The user can delete them.
- Each run creates the folder when it is missing, off the UI thread. It decides the folder once for each run. When
  the system gives no Documents folder, the folder cannot be created, or the write of the file in it fails, the file
  goes to the temporary folder of the system, so that an edit never fails because of the new folder.
- Tools > Open Kept Edits Folder opens the folder in the file manager, so the user can find a kept file after the
  status message is gone. The command does not create the folder. It looks at the disk each time, and it keeps no
  record of the files. It counts the files of external edits in the temporary folder. When the folder does not exist
  and the temporary folder holds such files, it opens the temporary folder.
- The path of a file goes to the text editor and the hex editor in quotes when it has white space, also with the
  "wants quotes" setting off. The path of a Documents folder often has a space on Windows (a profile name of two
  words, a OneDrive folder of an organization), and the temporary folder mostly has none.
- The file of Edit > Open in Text Editor stays in the temporary folder: the application never reads it back, so it
  never holds a kept edit.

Later facts: On 2026-12-24 and 2026-12-25 the owner tested a build of commit `3a3a9c0f` on macOS 27.2 (Apple
Silicon) for issue [#376](https://github.com/nawglan/TS4Tools/issues/376). The build was the plain executable of a
release, not an application bundle. The editor was TextEdit, started through `/usr/bin/open -W -n -e`, because macOS
ends a system application that another program starts directly.

- With a real Documents folder: the status names a kept edit of the text editor as
  `~/Documents/TS4Tools/Edits/<file>`, and the file holds the change. Tools > Open Kept Edits Folder opens the folder
  in Finder. The file of a helper and the file of the hex editor of a row are in the folder while the program is
  open, and they are gone after the program ends with no change.
- With a plain file in the place of the `Edits` folder: the file of the text editor goes to the temporary folder of
  the user (below `/var/folders`), the commit prompt comes, the status names the kept file there, and
  Tools > Open Kept Edits Folder opens the temporary folder.
- macOS did not refuse the Documents folder. The terminal that started the application had no permission for the
  Documents folder, and the application had no entry of its own under Files and Folders or Full Disk Access. The
  application still wrote to `Documents/TS4Tools/Edits`. The cause is not known. So the behavior after a refusal by
  macOS was not tested.
- The Windows cases (a Documents folder in OneDrive, "Controlled folder access") were not tested.

Options that were not taken:

- Stay in the temporary folder. The system can clear it, and the application never deletes a kept file, so the
  user is the only one who can save the file, and the user does not know that the file is at risk.
- The application-data folder (the folder of `settings.json`). The owner chose Documents and gave no reason
  against this folder. One fact speaks against it: the folder is hidden on Windows (`AppData`) and macOS
  (`Library`), and on Linux it starts with a dot (`.config`).
- A log of the paths of kept files. The issue gave it as one option. A fixed folder that a menu command opens
  needs no log.

Consequences: A helper program or a script that looked for these files in the temporary folder must look in the new
folder. The files that 0.6.2 and earlier kept stay in the temporary folder: the application does not move them, and
Tools > Open Kept Edits Folder says when the temporary folder holds such files. A Documents folder that a security
setting protects (Windows "Controlled folder access") or that a cloud service syncs gets these files, or the files go
to the temporary folder after a failed write. The behavior with a
real Documents folder on Windows and macOS was not tested.

Links:

- [`ExternalEditFolder.cs`](src/TS4Tools.UI/Services/ExternalEditFolder.cs)
- Issue [#179](https://github.com/nawglan/TS4Tools/issues/179)

## D-0012: a write of data that is not tuning checks the notices of its instance, and says why a notice went

- Date: 2026-12-24
- Written: 2026-12-24
- Status: accepted, in part replaced by D-0019 (a plain tuning in UTF-16 is tuning for the check, and the second
  sentence of the status line) and by D-0020 (a review that takes over the check gives the reason)

Context: The check after a commit started only when the written data was tuning by
`SimDataCheckInput.CanBeTuning` or was a SimData. A commit that put other data in the place of a tuning (a plain
tuning saved as UTF-16, data that is no XML, empty data) started no check. The notice then still counted the values
of a tuning that the check no longer read (issue [#369](https://github.com/nawglan/TS4Tools/issues/369)). The quick
test of the library (`TuningXml.LooksLikeTuning`) reads only UTF-8 XML, so a UTF-16 tuning that `TuningXml.Read`
reads is left out with no error.

Decision:

- A write of empty data, or of data of a resource that is no SimData and that `CanBeTuning` says no to, follows the
  rule of a delete of tuning (D-0010): the check runs for the instance of each notice that is shown when it is the
  instance of the written key, and for every notice that is shown when the type is a combined tuning or a module
  tuning file (that happens only with empty data). No more checks start than there are notices, so the limit does not
  apply. The write does not read the old data. An empty SimData follows the same rule for its own instance.
- When such a check removes a notice that was shown because the SimData has no tuning now (the result "no tuning"),
  the status line names the SimData and the written resource and says why: "The SimData of buff_b is no longer
  compared with a tuning: the check does not read 6017E896:00000000:0000000000000002 as tuning. It reads tuning only
  as UTF-8 XML of at most 32 MiB whose first element (<I> or <M>) starts in the first 4 KiB: save a tuning in UTF-16
  or another encoding as UTF-8, and keep the text before the first element short." The line gives the whole rule of
  `CanBeTuning` for a plain type, so that it is also true for a UTF-8 tuning with a long comment before its first
  element. For empty data the second part is "6017E896:00000000:0000000000000002 is empty." An error line of the
  same check wins. No line
  comes when the notice stays, when it goes because the SimData agrees with another tuning, or when the package no
  longer holds a live entry with that key. This differs from a delete, which removes the notice with no status line
  (D-0010): the user asked for the delete, but a write of UTF-16 text looks like the same tuning to the user.
- A check carries the record of such a write (its key). A new check of the same instance takes the record over from
  the check that it cancels, unless the new check comes from a write of that same key.
- Every check that one write starts shares that record, and the record collects the notices that went. A write of
  empty data over a combined tuning or a module tuning file starts one check for each notice. The status line of the
  last check counts the notices of all of them: "2 SimData resources are no longer compared with a tuning:
  62E94D38:00000000:0000000000000099 is empty." A line for each check would name only the SimData of the check that
  ends last.

Options that were not taken:

- No status line. The notice would go with no word, and a user who saved a tuning as UTF-16 would think that the
  SimData agrees with it.
- Read UTF-16 tuning in the quick test. `CanBeTuning` is the rule of the library for every caller (issue #364), and a
  change of it changes what the check and `ts4tools simdata check` read. That is a separate decision.
- Start the check for every instance of the written key, also with no notice. Such an instance has no notice that can
  be wrong, and the number of checks would no longer be bounded by the notices.

Consequences: Add Resource writes empty data first, so a new entry in the instance of a notice starts a check. When
the new entry replaces the tuning of a notice, the line of empty data replaces the status of the add, because the new
resource of a tuning type is empty. A review that takes over such a check does not carry the key, so it sets
no line.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs)
- Entry D-0010, the check after a delete of a tuning
- Issue [#369](https://github.com/nawglan/TS4Tools/issues/369)

## D-0011: a commit of a combined tuning or a module tuning file checks the SimData that it can pair with

- Date: 2026-12-24
- Written: 2026-12-24
- Status: accepted, in part replaced by D-0015 (the file that the error names, when several module tuning files
  cannot be read)

Context: The check after a commit ran only for the instance of the written resource. A module tuning file (type
`0x03B33DDF`) pairs with SimData of other instances: the library pairs a module SimData with a class of the file by
its row name `module.Class`. So a commit of such a file found no SimData of its own instance and checked nothing. A
combined tuning (type `0x62E94D38`) holds many instances, and D-0008 excluded its commit. D-0010 closed the same gap
for a delete and a restore, but a restore of a module tuning file gave every live SimData of the package to the
check. Issue [#355](https://github.com/nawglan/TS4Tools/issues/355) asks to close the gap for a commit.

Decision: This entry replaces three statements. In D-0008, the words "A commit of combined tuning (type `0x62E94D38`)
and a batch (an import, a paste, Duplicate) start no check", for the combined tuning only: a batch still starts no
check. In D-0010, the sentence "A commit of combined tuning still starts no check, as D-0008 states." And in D-0010,
the part of "A restore of a combined tuning or of a module tuning file gives every live SimData of the package to the
check" that is about a module tuning file. The rest of D-0008 and D-0010 stays.

- A commit of a module tuning file gives to the check the instance of the file, when a live SimData has it, and the
  instance of every live SimData of the module group (`0x006CA304`, `SimDataTuningCheck.ModuleGroup`). Its key type is
  enough, as for a combined tuning and as in the library: the quick test for tuning (`TuningXml.LooksLikeTuning`)
  says no to module tuning that the XML reader reads, for example UTF-16. A file that the reader cannot read gives
  the error of the check to each SimData that the next statement names: its notice stays, and the status line names
  the SimData and the file, as for each check that cannot compare (D-0008).
- The library (`SimDataCheckInput.PairAsync`) gives an error result, not "no tuning", to a SimData whose class can be
  in a module tuning file (type `0x03B33DDF`) that cannot be read. That is a SimData for which no instance tuning (a
  tuning that is not a module) has its instance, and that has a name of the form `module.Class` that no tuning that
  was read states. The error names the file. For a file of that type the XML reader decides if it can be read, not
  the quick test of its first bytes, which keeps images and other data of other types out. A file with a root that
  is not `<I>` or `<M>`, or over the size limit, is a file that cannot be read. `ts4tools simdata check` and
  `simdata update` use the library, so they give the error too: exit code 1, and `simdata update` writes nothing
  without `--partial`.
- A commit of a combined tuning gives to the check the instance of every live SimData of the package, as a restore
  of a combined tuning does. Its key type is enough. Its data can be the binary `DATA` form or `<combined>` XML, and
  it can be far larger than the size limit of a tuning file, so the test for tuning does not apply to it.
- A restore of a module tuning file gives the same instances as a commit of it, and no longer every live SimData of
  the package. A restore of a combined tuning still gives every live SimData of the package. A delete does not change:
  it checks every notice that is shown, so the notices bound it.
- The limit of a restore (32 instances) applies to a commit too, with the same rule: above it, only the instances of
  a SimData with a notice get the check. For a module tuning file the own instance of the file follows the same rule.
  The SimData that pairs with a module class is in the module group, and one rule for every instance is the rule of a
  restore.
- When a commit or a restore skips instances because of the limit, the notice bar says so: "The SimData of 33
  instances was not checked against its tuning." The sentence comes after the text about the SimData that differ, when
  there is one. It shows at the write. The application keeps the set of those instances, not only their number. A
  later command that skips instances adds them to the set, so the number does not go down while SimData that got no
  check remain.
- "Review and Update..." of the notice reviews the SimData with a notice and the SimData of the instances of the set.
- An instance leaves the set when a check after a commit or a review looked at it and compared every SimData of it.
  That is true for every review: from the notice, and Tools > Update SimData from Tuning for the selected rows or for
  the package. So the review that the status of a restore names (D-0010) takes its instances out of the sentence. The
  pass makes the notice of each SimData of such an instance that differs, as the skipped check would have made it, so
  that Cancel leaves those notices. An instance stays in the set when a SimData of it was not compared: the SimData or
  its tuning cannot be read, or a combined tuning or a module tuning file that can hold its tuning cannot be read. A
  review that is stopped removes none. An instance with no SimData in the package leaves the set at the next review
  that looks at it, and it counts until then.
- The sentence goes with the last instance of the set, when the user clicks Dismiss, and when the package closes.
- The status of a restore keeps its second sentence, as D-0010 states. A commit adds no sentence about skipped
  instances to the status line.
- A commit of a SimData, and of a plain tuning, does not change.
- With the setting "Check the SimData after a commit of tuning" off, a commit starts no check, and no instance is
  skipped because of the limit.

The decision rests on these facts, measured on 2026-12-23:

- Game data (3,227 packages): 487 live SimData are in the module group, and each has a row name of the form
  `module.Class`. Of the 319,790 live SimData in other groups, none has a row name with a dot. So in the game, the
  SimData that pairs with a module class is only in the module group. The game has no resource of type `0x03B33DDF`:
  its module tuning is in combined tuning. One game package holds at most 141 SimData of the module group, and 3
  packages hold more than 32.
- Mods (708 packages): 6 live SimData are in the module group, in 4 packages, at most 2 in one package. 19 packages
  hold module tuning files (108 files, at most 31 in one package). 69 SimData outside the module group have a row name
  with a dot, but none of them has the name of a class of a module tuning file of its package. The combined tuning
  of mods was not read for this. 12 packages hold a module tuning file and SimData only in other groups.
- The instance of a module SimData is the FNV-64 hash of its row name in 254 of the 487 game SimData, and not in the
  other 233.

A known gap: a SimData outside the module group whose row name is a module class gets no check after a commit or a
restore of the module tuning file. The measured data holds no such SimData. Tools > Update SimData from Tuning finds
it.

Options that were not taken:

- Check every live SimData of the package after a commit of a module tuning file, as the restore did. 12 packages of
  mods hold a module tuning file and SimData only of other groups. A package with more than 32 such SimData would
  reach the limit for no result, and the notice would ask the user to review the whole package.
- Find the instance of a module SimData from the hash of `module.Class`. Only 254 of the 487 game SimData have that
  instance, so the check would miss the others.
- Give "no tuning" to a module SimData when a module tuning file cannot be read, as the library did before. A commit
  of a module tuning file with an XML error now starts the check of the module SimData. "No tuning" counts as "agrees"
  for a notice, so that commit removed a true notice of a SimData that differs, and a review took such an instance out
  of the set with no comparison.
- Let the quick test of the first bytes decide if a file of the module tuning type is tuning. That test says no to
  tuning that the XML reader reads (a long comment before the root, UTF-16), so a valid file got an error with a
  false reason, or was left out with no error.
- Keep only the number of skipped instances, with "Review and Update..." of the notice for the whole package. A second
  command with fewer skipped instances made the number go down. The review of the selected rows, which the status of
  a restore names (D-0010), could not take its instances out of the sentence. And the review of the whole package
  offered to write SimData that the notice does not name.
- Tell of the skipped instances in the status line after the commit, as a restore does. A commit is often a step of
  another command: a save, Save As, a close or a change of the selection asks, commits and then sets its own status.
  Three ways were tried in the review of this change. A line that replaced the status removed "Save error: ..." and
  the note of a resource that is marked deleted. A sentence after the status went after the status of an older command
  when the commit set none. And Save As replaced the sentence with "Package saved" while its file picker was open. The
  next status line replaces a status line, which is the reason that D-0008 gives for the notice.
- Keep no check for a combined tuning and show only a status line. The user would then have to start the review for
  each commit, also for a package with a few SimData, where the check costs little.
- No limit. A game package holds up to 141 SimData of the module group, and a combined tuning can pair with every
  SimData of a package. Each check reads each combined tuning of the package, so the work of one commit would grow
  with the package.

Consequences: One commit can now start up to 32 checks. Each check makes one pass over the entries of the package and
reads each combined tuning of the package. So a commit of a combined tuning in a package with up to 32 SimData reads
it up to 32 times. If that is slow, one read of the combined tuning for all checks of a command is worth a new look.
"Review and Update..." of a notice with the sentence about skipped instances reviews those instances too, which takes
longer in a large package than a review of the SimData with a notice: the review has Stop. The set holds one number
for each skipped instance, at most one for each SimData of the package. A new type of tuning that pairs with
SimData of other instances needs a reach in `SimDataTuningReachOf`.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs)
- Entry D-0008, the rules of the notice, and entry D-0010, the delete and the restore of a tuning
- Issue [#355](https://github.com/nawglan/TS4Tools/issues/355)

## D-0010: a delete of a tuning checks the SimData of its notice, and a restore above the limit says what it did not check

- Date: 2026-12-23
- Written: 2026-12-23
- Status: accepted, in part replaced by D-0011 (a commit of combined tuning, and the SimData that a restore of a
  module tuning file gives to the check)

Context: D-0009 made the notice follow a delete, a restore and a key change of its SimData at once. The review of
#350 left four cases open (issue [#351](https://github.com/nawglan/TS4Tools/issues/351)). A delete of a tuning
started no check, so the notice still counted the values of a tuning that was marked deleted. A restore above the
limit of 32 instances checked only the SimData with a notice, and no text told the user so. A restore of a resource
that is no tuning started a check that found nothing new. After Dismiss, a restore of a SimData that still differed
showed a new notice.

Decision: This entry replaces the words "but not combined tuning" of one statement of D-0009: "A restore of another
resource of an instance with a live SimData (its tuning, but not combined tuning) runs the check too". A restore of a
combined tuning now runs the check too (see below). The rest of D-0009 stays.

- A delete (Delete, `ToggleDeleted`) of a resource that is no SimData starts the check after a commit for its
  instance, when a notice of that instance is shown. The check does not read a resource that is marked
  deleted. It compares the SimData with another tuning that still pairs with it (for example a combined tuning that
  holds the instance): the notice then gets the new count, or it goes when they agree. With no other tuning, the
  notice goes with no status line. A delete of a combined tuning or of a module tuning file runs the check for every
  SimData with a notice, because such a tuning pairs with SimData of other instances. No more checks start than there
  are notices, so the limit of a restore does not apply. An instance with no notice that is shown gets no check, and
  neither does an instance whose SimData the same command marked deleted: its notice is hidden already. With the
  setting "Check the SimData after a commit of tuning" off, no check starts and the notice keeps its text, as for a
  restore.
- A restore of a combined tuning or of a module tuning file gives every live SimData of the package to the check, with
  the limit of a restore, so that a delete and a restore of such a tuning bring the notice back. The delete removed the
  notice of each SimData that paired with that tuning, for the reason that D-0009 gives for the restore of a plain
  tuning. A commit of combined tuning still starts no check, as D-0008 states.
- When a restore gives more than 32 instances to check, its status counts the instances that got no check and names
  the command for them: "Restored 40 resource(s). The SimData of 33 instances was not checked against its tuning:
  use Tools > Update SimData from Tuning." Tools > Update SimData from Tuning reviews the instances of the selected
  rows, and the whole package when every row or no row is selected. After a restore of a combined tuning or of a
  module tuning file, the selected row is that tuning, and the command with that selection finds no SimData. So when
  that restore gave the instances to check, the second sentence is: "The SimData of 33 instances was not checked
  against its tuning: use Tools > Update SimData from Tuning with every row selected (Edit > Select All, with the
  filter off)." The command comes first, so that a status bar that cuts the sentence hides only the detail. Edit >
  Select All selects only the rows that the filter shows. With the setting off, no instance is skipped because of the
  limit, and the status has no second sentence.
- A restore of a resource that is no tuning, in an instance with a live SimData, still starts the check. The restore
  does not read the resource to find out.
- After Dismiss, a restore of a SimData that still differs still shows a new notice, as D-0009 states.

Options that were not taken:

- Read the restored resource in the restore, and start the check only for tuning. The check reads the resource for
  that purpose already (`SimDataCheckInput` reads each resource of the instance and tests it with
  `TuningXml.LooksLikeTuning`). A read in the restore is the same read, done in the command on the UI thread, and it
  saves only the rest of the check of one instance.
- Keep a dismissed SimData quiet until its data changes. A check after a commit makes a notice after Dismiss too, so a
  second rule for a restore would make the two differ. The user can dismiss the notice again.
- Remove the notice at the delete of the tuning, with no check. Another tuning of the instance can still pair with
  the SimData, and only a check knows that.
- Start the check of every instance of a deleted tuning, also with no notice. After the delete, a SimData with no
  notice can pair with another tuning (a combined tuning that holds the instance) and differ from it. But the number
  of checks would no longer be bounded by the notices, and the case needs a package that holds the instance in two
  tunings with different values. So such a SimData gets no notice until the next check, review or Tools > Update
  SimData from Tuning.

Consequences: One command can start many checks. A delete of many tunings, or of one combined tuning or module
tuning file, starts at most one check for each notice. A restore of one combined tuning or module tuning file starts
up to 32 checks, also for a SimData with no notice, and above the limit one check for each notice. Each check
makes one pass over the entries of the package and reads each combined tuning of the package, and each module tuning
file when the SimData has no tuning of its own. If a package with many notices or a large combined tuning makes a
delete or a restore slow, a lower limit, or one read of the combined tuning for all checks of a command, is worth a
new look.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs)
- Entry D-0009, the notice after a delete, a restore and a key change
- Issue [#351](https://github.com/nawglan/TS4Tools/issues/351)

## D-0009: a delete or a key change of a SimData changes its notice at once, and Update lists each failure

- Date: 2026-12-23
- Written: 2026-12-23
- Status: accepted, in part replaced by D-0010 (a restore of combined tuning)

Context: D-0008 accepted that the text of a notice can be out of date between a delete or a key change of its
SimData and the next check, review or save. A notice of a deleted SimData still counted, and a notice of a SimData
with a new key kept the name of the old tuning and the count of the old pairing. After Update, the status named only
the first SimData that failed, and the check before the writes had no progress and no Stop. Issue
[#347](https://github.com/nawglan/TS4Tools/issues/347) lists these points from the review of #346.

Decision: This entry replaces two statements of D-0008. In rule 1: "A notice follows the entry of its SimData
through a key change", for a key change in Resource Details. In the consequences: "The status gives the reason of the
first SimData that failed and counts the others", which is no longer the only report. Rule 1 of D-0008 drops the
notice of a deleted SimData only at a later check, review or save: this entry adds what happens before that. It also
answers "If the first-time user does not see the notice bar, its place or its colors are worth a new look". The rest
of D-0008 stays.

- A notice whose SimData is marked deleted is not shown and not counted, from the moment of the delete. The notice
  is kept: a restore shows it again, while no check, review or save dropped it (they drop it, as D-0008 says). The
  application reads the mark from the entry that the notice holds, with no pass over the package. Dismiss removes
  every notice, also a hidden one, so a restore does not show its old text. A restore of a SimData also runs the
  check after a commit for it, with its own rules (the setting turns it off), with or without a notice: a commit of
  its tuning while it was marked deleted started no check, so the text that the restore shows again can be old, and a
  SimData with no notice can differ now. That check makes a notice also after Dismiss, as a check after a commit does.
  A restore of another resource of an instance with a live SimData (its tuning, but not combined tuning) runs the
  check too: while the tuning was marked deleted, a check found no tuning for the SimData and removed its notice.
  A restore that gives more than 32 instances to check is a batch, which starts no check in D-0008: then only the
  SimData with a notice get the check.
- When Resource Details gives a SimData with a notice a new key, the notice goes at once. If the resource is still a
  SimData, the check after a commit runs for its new key, with its own rules (the setting turns it off). It makes a
  new notice when the SimData differs from the tuning that pairs with it now. A notice no longer follows a SimData to
  a new key with its old text.
- After the writes of Update, when the update of at least one SimData failed, a dialog lists each such SimData with
  its reason, one line each, with Copy and Close. The status still gives the counts and the first failure, and it is
  set before the dialog opens. A new run of the command makes a new review, so it cannot show a reason such as
  "changed since the review": the dialog is the only place for it. The dialog shows only text, and it names the next
  step: a new run of the command for a SimData that failed after the review, and the cause to remove for a SimData
  whose update failed in the review already (a new run gives the same error). The reason of such a SimData starts
  with "failed in the review", so that the user can tell the two kinds apart. The list holds both, because the status
  counts both as failed and each count needs its lines. A SimData that is not written because a value is refused is
  not in the list: the review showed it with its reason, and the status counts it on its own.
- The check before the writes (the new reads of the data that the review read) holds the busy state, with the count
  of the reads in the progress bar and Stop, as the dry run of the review does. After Stop no further SimData is
  written: each one that waits fails with the reason "stopped before the write" and keeps its notice. The SimData
  that were written before Stop stay written.
- After the review, a text that names a SimData gives its place among the SimData with its key ("buff_b (2nd of 2
  with this key)") when another live SimData has that key, as the review dialog does.
- The notice bar has a line in the accent color of the theme at its top, and "Review and Update..." is an accent
  button. A look at the real window (issue #347, point 8) showed that the bar with its first colors read as a second
  status line in the dark theme: the same gray and the same text color as the status bar below it. In the light theme
  the difference was small too. The text and the place of the bar stay.

Options that were not taken:

- Keep the old text until the next check, review or save (D-0008). The user saw a count that included a SimData
  that is marked deleted, and a name that is wrong after a key change.
- Drop the notice of a deleted SimData at once. A restore, which is one key press, would then lose the notice, and
  the check after a restore would find the difference again only when the setting is on and the restore is no batch.
- Keep the notice of a SimData with a new key and change only its text. Its count comes from the old pairing, and
  only a new check knows the values that differ now.
- Write the reasons of all failures into the status. The status is one line, and the next status replaces it.
- No busy state for the check before the writes. On a large package the reads take time, and the user could not see
  the progress or stop them.

Consequences: A command that marks entries deleted or restores them must raise the change of the notice once
(`NoteSimDataDeletedMarksChanged`); today only Delete (`ToggleDeleted`) does that to a SimData without a replace, and
a replace moves the notice to the new entry in the same step. A command that changes a key must call
`NoteSimDataKeyChanged`; today only Resource Details changes a key. No test finds a new command that forgets its
call, so a second command that marks entries deleted, restores them or changes a key makes these calls worth a new
look: one common point for them would then be safer. While the check before the writes holds the busy
state, a change from outside the editor and a check after a commit wait for it, and a save, like every command that
needs the busy state, is refused until it ends.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs)
- [`SimDataUpdateFailuresViewModel.cs`](src/TS4Tools.UI/ViewModels/SimDataUpdateFailuresViewModel.cs)
- Entry D-0008, the rules of the notice
- Issue [#347](https://github.com/nawglan/TS4Tools/issues/347)

## D-0008: the application tells of old SimData with a notice, and writes it only after a review

- Date: 2026-12-23
- Written: 2026-12-23
- Status: accepted, in part replaced by D-0009 (rule 1 for a delete and a key change, and the report of failures) and
  D-0011 (a commit of combined tuning)

Context: Step 4 of issue [#295](https://github.com/nawglan/TS4Tools/issues/295) asks that the application tells the
user when a SimData differs from its tuning after a commit, and that it offers the update. The issue sets three
limits: never change a SimData silently, the update is a choice of the user, and a tuning with no SimData gets
none. A commit can come from the Commit command, from a commit prompt of a selection change, a save or a close, and
from a program outside the built-in editor.

Decision: The application follows five rules.

- The check after a commit shows a notice bar above the status bar. It does not open a dialog. The notice of a SimData
  stays until one of these: the user dismisses it; the package closes or another package opens; a later check after a
  commit or a review finds no difference for it, finds it empty, or finds no tuning that pairs with it while every
  combined tuning can be read; a later check, a review or a save finds that the SimData is no longer in the package
  (it is marked deleted, or its key has another type now); or the user clicks Update in a review that lists it. After
  Update the notice that the review saw stays only for a SimData whose write failed (it changed since the review, its
  entry is gone, or the write was refused) or whose dry run gave an error. A SimData that the review shows as not
  written because of a refused value loses its notice: the user saw the list and chose. That notice goes when the
  dialog closes, but only if it is still the notice that the review saw. The dialog blocks input, not work that
  already runs: an external editor can exit and write a tuning while the dialog is open. A check after that write
  compares the SimData with a tuning that the review did not show, so the notice that it makes or renews stays. A
  check of an instance of the review that started before the review read its data, and that still waits when the dry
  run ends, would compare the data that the review read: the review takes it over. It cancels that check and makes the
  notice that the check would have made, so the notice is one that the review saw. A review that is stopped, or whose
  package closes, during its dry run takes over no check. The notice of a written SimData goes at its write, whatever
  check made it: before the write, the application found the same data and keys as the review (see Consequences), and
  the write makes the SimData agree. So a notice that a check makes after the review stays for each SimData that is
  not written, also when the check runs while the writes go on. A check or a review that cannot compare a SimData (the
  SimData or its tuning cannot be read, or a combined tuning that cannot be read can hold its tuning) keeps its notice
  and makes none. Cancel keeps every notice, and the notices that the review made for the checks that it took over. A
  notice follows the entry of its SimData through a key change and a change of its place among SimData with one key. A
  replace (an import or a paste with Replace, a change from outside the editor) moves it to the new entry. A save
  makes new entries: each save of the open package follows the notices when it starts, and when it ends each notice
  takes the new entry at the key and the place among the live SimData with that key that its SimData had. A save keeps
  the order of the live entries and drops only the deleted ones, so that is the same SimData. A save that fails or is
  stopped makes no new entries. Its start still drops the notice of a SimData that is marked deleted or whose key has
  another type now, as a check does.
- The check runs in the background. It reads the package on the UI thread and compares on the thread pool. It does
  not hold the busy state, and it never writes.
- Nothing is written before the user sees the review dialog and clicks Update. Cancel is the default button.
- A SimData with a refused value is not written, as rule 1 of D-0007 says for the command line. A checkbox of the
  dialog, off by default, writes the other values of such a SimData. This is the `--partial` of the command line.
- Each SimData of a review is written on its own. A SimData that cannot be written does not stop the others. The
  command line writes nothing when one SimData of the run cannot be written.

Three smaller rules belong to the decision. A check that fails gives a status line and no dialog. A commit of
combined tuning (type `0x62E94D38`) and a batch (an import, a paste, Duplicate) start no check: Tools > Update
SimData from Tuning covers them. A commit of a SimData itself starts the check too. The setting "Check the SimData
after a commit of tuning" turns the check off.

Options that were not taken:

- A question in a dialog after each commit. A commit can be a step of a selection change, a save or a close, and a
  second dialog in that step stands between the user and what they asked for. An author who keeps a SimData
  different on purpose would get the question after each commit of its tuning.
- Only a status line. The next status line replaces it, so the user can miss it.
- All or nothing across the SimData of one review, as the command line does. The dialog shows the full list before
  the choice, and it states for each SimData what Update does with it, so the user knows the result in advance. A
  script that reads only an exit code does not.
- A lock in `DbpfPackage` for reads from another thread. The reads of the state machine editor and of the resource
  names already follow the rule "read on the UI thread, and read again when the package changed", and the check
  uses the same rule.
- A check of every SimData after a batch import. No record gives a measurement. The menu command does this check
  when the user asks for it.

Consequences: The update of the application and `ts4tools simdata update` use the same library code and the same
refusal codes: both take the code of a reason from `SimDataRefusal.Code` in `TS4Tools.Wrappers`, and a test pins the
code of each reason. A new `SimDataRefusalReason` needs a code there, a line in the help of `simdata` and a row in
docs/agent-guide.md. A review writes the new data of the dry run for a SimData only when a new dry run would see the
same input for it. Before the write the application compares two things. Each resource that the dry run read for that
SimData must still be live, with the key that it had at the read and the same data by length and SHA-256. And the keys
of the resources that its pairing can use must be the same keys in the same order: the resources of its instance,
every combined tuning and every module tuning (type `0x03B33DDF`). A resource that was added, restored, marked deleted
or given another key there stops the write of that SimData. The status gives the reason of the first SimData that
failed and counts the others. A save makes new entries, keeps the order of the live entries and drops only the deleted
ones. So after a save, the resource that the dry run read is the live entry with the same key and the same place among
the live entries with that key, also when two resources have that key, and a save alone does not stop the write. If an
entry with that key was also deleted, restored, added or given another key, the keys of the pairing usually differ,
and the write stops. An add and a delete together can leave the same keys in the same order: a replace from outside
the editor marks the old entry deleted and adds the new one at the end. Then the data of the resource at that place
decides. One case is not compared: a tuning of another instance of the review can give a module class to the SimData.
A change of that tuning stops the SimData of its own instance and the SimData whose tuning it is (the first module
class of a SimData with no tuning of its own). It does not stop a SimData that takes a second module class from it, or
a module class next to its own tuning. A package can hold two live SimData with one key: the review and the notice
treat each as its own SimData, and the dialog names its place among them. If the first-time user does not see the
notice bar, its place or its colors are worth a new look.

Links:

- [`MainWindowViewModel.SimDataCheck.cs`](src/TS4Tools.UI/ViewModels/MainWindowViewModel.SimDataCheck.cs)
- [`SimDataUpdateReviewViewModel.cs`](src/TS4Tools.UI/ViewModels/SimDataUpdateReviewViewModel.cs)
- Entry D-0007, the rules of the update
- Issue [#295](https://github.com/nawglan/TS4Tools/issues/295)

## D-0007: `simdata update` writes only what it can prove, and writes all of it or nothing

- Date: 2026-12-23
- Written: 2026-12-23
- Status: accepted

Context: A mod that edits a tuning often keeps the old SimData of the same instance, and `simdata check` lists the
values that differ. Issue [#295](https://github.com/nawglan/TS4Tools/issues/295) asks for an update that never
changes a SimData silently, and that stops with a message when it cannot do the update in full. When the rules
were made, nothing that the command writes was checked in the game, so each rule had to come from the game data or
from the decompiled game scripts. A later test in the game
(issue [#341](https://github.com/nawglan/TS4Tools/issues/341)) showed that the game reads a number, a localization
key and an instance name that the command wrote. A written reference was not seen in the game.

Decision: `ts4tools simdata update` follows four rules.

- All or nothing. When the run refuses one difference, or one SimData gives an error, it writes nothing and exits
  with code 1. `--partial` writes what can be written. `--key` limits the run to chosen SimData.
- For a package, exit code 0 means that `--output` holds the result, except with `--dry-run`. A run that needs no
  update writes `--output` as an unchanged copy.
- It writes a number, a Boolean or a float only when the text of the tuning has the plain form of the column type.
  It refuses every other text: `007`, hex in an integer column and `nan` get the code `form-not-written`, and a
  Boolean that a tunable of type `bool` does not read, such as `1`, gets `game-does-not-read`. A localization key
  also takes `0x` hex, and the update writes it as hex. The sentence of such a refusal states only what the game
  scripts prove for every tunable class of the column type.
- It writes a reference that the tuning gives as a plain name as the plain FNV-64 hash of the lower-case name, and
  never adds or clears the high bit. `simdata check` stays wider: it accepts the hash with or without the high bit,
  because it reads mods. The update refuses a text that is no plain name. `docs/agent-guide.md`, "simdata update",
  lists those texts with their codes. Each kind has its own reason:
  - A text with the form of a number, such as `+5`, `1_000` or `1 2`. The game's reader for a reference name
    (`get_resource_key`, `core/sims4/resources.py` lines 254-265) tries `int(text)` first, and `int()` reads `+5`
    as the number 5. The rule is wider than `int()` on purpose, so that it takes each text that `int()` reads.
  - A text that starts with `0x`, `0b` or `0o` after optional white space and an optional `+` or `-`. A reader
    with base 0 (`core/sims4/tuning/tunable.py` line 1390) can read such a text as a number.
  - A text with `.`, `/` or `\`, or with `:` as its second character. When `int()` refuses a text,
    `get_resource_key` hashes `os.path.splitext(os.path.split(text)[1])[0]`, which can be only a part of the text.
  - A text with white space around it. The check removes that white space before it hashes the name, and
    `get_resource_key` does not trim.
  - A text with a character that is not printable ASCII. The names of the game data of December 2026 have only
    printable ASCII characters, and the lower-case rule of the game for other characters is not visible.

  No name cell of that game data has a text that the update refuses.

Options that were not taken:

- Write what can be written by default, and list the rest. The issue says that an update that the tool cannot do in
  full must stop with a message, so the partial write is an option that the user gives.
- Write no output file when no SimData needs an update. The first form of the command did this. With `--force`, an
  old output file then stayed in place with exit code 0, and a script could install an older result (review round
  1, commit `99aaa795`).
- Accept every text that Python reads, such as `007`. A plain tunable reads a text with `int(text)`
  (`core/sims4/tuning/tunable.py` lines 132-151), and a resource key reference reads it with `int(text, 0)` (line
  1390 of the same file). The two give different results for some texts, and the game scripts do not say which
  tunable class stands in a column of the SimData.
- Give one code, `game-does-not-read`, to every text that the update does not write. The code then stated a wrong
  fact for a text that the game reads (review rounds 2 and 3, commits `0f4af048` and `48dcac21`).
- Refuse a reference that the tuning gives as a name. The command did this until commit `aef7d80e`, with the code
  `reference-name`, because no rule for the high bit was known. On the game data, 329 of 4,771 changed cells were
  refused for this reason. A probe of the check then counted the game data of December 2026: in all 20,564 cells
  where the tuning gives a name, the SimData holds the plain hash, and in no cell the high bit was added. The code
  `reference-name` was removed before a release held it.

Consequences: On the game data of December 2026, the real-data test changed 4,771 cells, and the update gave back
the exact bytes of all of them. The rule for a reference name comes from the columns that the game data has. A mod
whose SimData holds a hash with the high bit added agrees for the check, and a cell of that mod that differs gets
the plain hash. A mod whose reference names have characters that are not printable ASCII (a name in another
language) gets `form-not-written` for each such cell, and the author must write the instance number in plain
decimal digits. The refusal codes are part of the output and of the JSON document, so a change of the meaning of a
code breaks a script that reads it. Two things are worth a new look at these rules: a test in the game of a value
that the command wrote, and a table of the tunable class of each column, which would let the update write the
texts that the third rule refuses.

Links:

- [`SimDataTuningUpdate.cs`](src/TS4Tools.Wrappers/SimDataResource/SimDataTuningUpdate.cs), `SimDataRefusalReason`,
  `Classify` and `GameText`
- [`SimDataUpdateCommand.cs`](src/TS4Tools.Cli/Commands/SimDataUpdateCommand.cs)
- `docs/agent-guide.md`, "simdata update"
- Issue [#295](https://github.com/nawglan/TS4Tools/issues/295), pull request
  [#340](https://github.com/nawglan/TS4Tools/pull/340)
- Issue [#341](https://github.com/nawglan/TS4Tools/issues/341), the test in the game

## D-0006: the game folder rules stay as copies in the editor code

- Date: 2026-12-09
- Written: 2026-12-19
- Status: accepted

Context: The settings of the application can name the game folder. The clip scan of the editor
(`AsmGameClipScan`) must test that folder with the same rule as `GameInstallLocator` in `TS4Tools.Core`, which tests
the folder of `TS4TOOLS_GAME_DIR`. It must also find the packs folder of a macOS install as the locator does. Both
rules (`IsGameFolder` and `MacPacksFolder`) are private in the locator. During the work on the editor, the same
locator file was also on the branch `feat/blender-clip-exchange`.

Decision: The editor keeps its own copy of each rule and does not change the locator. The copies are
`AsmGameClipScan.BasePackage` (the folder holds `Data/Client/ClientFullBuild0.package`) and
`AsmGameClipScan.MacPacksFolder`. They stay until the locator has a public entry for a named folder. The copy of
`MacPacksFolder` is not exact: it accepts `.app` and `Contents` in any letter case, and the rule of the locator
accepts them only in exactly the letter case that is written here.

Later facts: On 2026-12-11 the branch `feat/blender-clip-exchange` merged (pull request
[#275](https://github.com/nawglan/TS4Tools/pull/275)). On 2026-12-19 the locator had no public entry for a named
folder.

Options that were not taken:

- Make the rules of the locator public in the same work. Issue
  [#271](https://github.com/nawglan/TS4Tools/issues/271) gives the reason: the locator file was on the branch
  `feat/blender-clip-exchange` at that time.

Consequences: Two places hold each of these rules, and a change of one place needs the same change in the other.
The save rules of the editor (`AsmSaveRules`) use the copies too. The clip scan has two rules for the folder of the
settings that the locator does not have: a folder that ends in `.app` stands for its `Contents`, and the scan refuses
a path that is not full. When the locator file is no longer on another branch, the reason for the copies ends. A
public entry of the locator for a named folder, with the copies removed, is then worth a new look.

Links:

- [`AsmGameClipScan.cs`](src/TS4Tools.UI/Services/AsmGameClipScan.cs), the comments of `BasePackage` and of
  `MacPacksFolder`
- [`GameInstallLocator.cs`](src/TS4Tools.Core/FileTable/GameInstallLocator.cs), `IsGameFolder` and `MacPacksFolder`
- Commit `6db643f7`, which added `BasePackage`, and commit `b0c7f718`, which added `MacPacksFolder`
- Commit `35f32a5c`, which named both as copies of the rules of the locator, said when to replace them, and made
  `MacPacksFolder` accept any letter case
- Commit `d352958b`, which added the two rules of the settings to the comment
- Issue [#271](https://github.com/nawglan/TS4Tools/issues/271), pull request
  [#274](https://github.com/nawglan/TS4Tools/pull/274)

## D-0005: the editor keeps two safeguards for the bytes of a save

- Date: 2026-12-10
- Written: 2026-12-19
- Status: accepted

Context: A save of a state machine in the editor has awaits. An edit during them could be marked as saved without
being written.

Decision: The editor takes the bytes that a save is about to write before the first await (`CaptureForSave`), and it
marks exactly those bytes as saved when the save ends (`MarkSaved`). The editor also refuses each edit, undo and redo
while a save runs. The refusal is the first safeguard, and the capture is the second one. Both are kept on purpose.

Options that were not taken:

- Only the refusal of edits in the editor. The capture holds also for a save that does not go through the editor,
  which the refusal does not cover (the comment of `AsmEditSession.CaptureForSave` says this).
- Only the capture of the bytes. No record gives a reason. `docs/agent-guide.md` states the refusal as behavior
  that the user sees: the window takes no edit, undo or redo while a save runs.

Consequences: Two places hold the same promise. A change of one of them needs a look at the other. If every save goes
through the refusal of the editor one day, the capture protects nothing more, and it is worth a new look.

Links:

- [`AsmEditSession.CaptureForSave`](src/TS4Tools.UI/Services/AsmEditSession.cs), the capture
- [`AsmViewerViewModel.Editing.cs`](src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.Editing.cs),
  `RefuseEdit`, the refusal
- [`docs/agent-guide.md`](docs/agent-guide.md), the paragraph on the state machine window with the sentence that
  starts "While a save runs"
- Commit `14689606`, which added the comment of `CaptureForSave`, and commit `593e1eae`, which added the sentence of
  the guide
- Pull request [#274](https://github.com/nawglan/TS4Tools/pull/274)

## D-0004: a window handler that adds a status line lets the exception go on

- Date: 2026-12-10
- Written: 2026-12-19
- Status: accepted

Context: The handler that asks "save, discard or cancel" when the state machine window closes can throw. The
application has one handler for exceptions that nothing else catches.

Decision: The window handler catches the exception only to set a status line, and then throws it again.
The handler of the application (`App.OnUnhandledException`) writes it to the crash log and reports it in the main
window. The window handler does not catch an out-of-memory error. The handler of the application leaves that error
unhandled, so that the process ends, and the handler of the process writes it to the crash log.

Options that were not taken:

- Catch the exception in the window handler and show only a status line. Then the crash log never gets the exception
  and the main window does not report it. The message of commit `14689606` gives the crash log as the reason: that
  commit removed such a catch as a regression. Commit `d8473e19` then added the catch that throws again, and its
  comment names the report in the main window.

Consequences: The user sees the failure twice, in the window of the action and in the main window. A new window
handler that catches an exception follows the same rule. The text of issue
[#271](https://github.com/nawglan/TS4Tools/issues/271) words this rule as "a handler does not catch it to show a
status line". The code catches it for the status line and rethrows it, so the entry follows the code.

Links:

- [`AsmViewerWindow.axaml.cs`](src/TS4Tools.UI/Views/Viewers/AsmViewerWindow.axaml.cs), the handler of the closing event
- [`App.axaml.cs`](src/TS4Tools.UI/App.axaml.cs), `OnUnhandledException`
- Commit `14689606`, which removed the catch with no rethrow, and commit `d8473e19`, which added the
  catch that throws again and its comment
- Pull request [#274](https://github.com/nawglan/TS4Tools/pull/274)

## D-0003: `add-parameter` in `scripts/asm_batch.py` accepts `"labels"` and `"values"`

- Date: 2026-12-10
- Written: 2026-12-19
- Status: accepted

Context: The batch key for the labels of a new parameter was `"labels"`. The command line option of the same action,
and the key of `add-selector` in the same script, is `values`.

Decision: `add-parameter` takes `"values"` as another name for `"labels"`. An edit that gives labels in both keys is
refused. A label with a comma in it is refused.

Options that were not taken:

- Rename the key to `"values"`. The records keep `"labels"` as the first name: the design plan of the editor, the
  help text and the example of the script use it. No record gives a further reason.
- Refuse an unknown key. No record gives a reason.

Consequences: One setting has two names in the script. The help text names both. A change that drops `"labels"` needs
a new entry that replaces this one.

Links:

- [`scripts/asm_batch.py`](scripts/asm_batch.py), the help text and the `add-parameter` code
- [`scripts/tests/test_asm_batch.py`](scripts/tests/test_asm_batch.py)
- [`docs/superpowers/plans/2026-12-09-asm-editor.md`](docs/superpowers/plans/2026-12-09-asm-editor.md), the batch keys
  of `add-parameter`
- Commit `e765e70b`
- Pull request [#274](https://github.com/nawglan/TS4Tools/pull/274)

## D-0002: `ts4tools asm` edits count the tuning errors

- Date: 2026-12-10
- Written: 2026-12-19
- Status: accepted

Context: A rename or a remove in a state machine can leave tuning behind that names a state or an actor that is gone.
The library finds these references (`AsmTuningReference`) and checks them: ASM071 is a state that the state machine
does not have, and ASM072 is an actor. The state machine editor already refused a save that added such an error. The
command line did not.

Decision: Each edit action of `ts4tools asm` reads the tuning files of the folder and does not write an edit that adds
ASM071 or ASM072. `--force` writes it anyway. `--no-tuning` is an option of each edit action: it reads no tuning, so
those errors do not count and a rename changes no tuning file.

Later facts: Since 2026-12-11 (commit `fd41e3c6`), when an added error comes from tuning, the refusal names the
tuning files and `--no-tuning`, and `asm check` finds ASM071 and ASM072 with the same rule of the library as an edit
(`AsmValidator.TuningFindings`). Since 2026-12-11, the tuning cache (`ts4tools asm cache`, pull request
[#277](https://github.com/nawglan/TS4Tools/pull/277)) makes the second run on an unchanged folder read no tuning
file.

Options that were not taken:

- Leave the command line as it was. An edit from the command line could then leave tuning behind, where the editor
  refused the same edit. The commit message gives "as the state machine editor does at a save" as the reason for the
  change.
- Count the errors with no way out. The decision keeps two ways out, `--force` and `--no-tuning`. No record gives
  a further reason for them.

Consequences: Each edit reads the tuning files of the folder. The tuning cache of the later facts removes that
cost for a folder that did not change.

Links:

- [`docs/agent-guide.md`](docs/agent-guide.md), the section on `asm` edits and `--force`
- [`docs/superpowers/specs/2026-12-09-asm-editor-design.md`](docs/superpowers/specs/2026-12-09-asm-editor-design.md),
  the section "Tuning"
- Commit `e765e70b`, and commit `fd41e3c6` for the later facts of the refusal and of `asm check`
- Pull request [#274](https://github.com/nawglan/TS4Tools/pull/274), pull request
  [#277](https://github.com/nawglan/TS4Tools/pull/277)

## D-0001: a package below the setting `GameInstallFolder` is a game package

- Date: 2026-12-09
- Written: 2026-12-19
- Status: accepted

Context: The state machine editor must never write into the game folder. It decides one time, when it opens, which
kind of package holds the state machine. A user can name a game folder in the settings, and the tool can find the game
by itself.

Decision: A package below the folder of the setting `GameInstallFolder` is a game package. This holds also when the
named folder does not hold the game, because the editor does not test the folder. A setting that is not a full path is
ignored. When a path cannot be tested, the package also counts as a game package. The rule is "when in doubt, do not
write into the game folder". For a game package the save command is "Save as override".

Options that were not taken: No record names an option. The code and the tests show the tradeoff: a folder that the
user named by mistake makes the packages below it read-only for the editor, and the user can change the setting.

Consequences: A wrong setting costs the user a "Save as override" for packages of that folder. A package that is in no
game folder but cannot be tested is also treated as a game package. The test for a package below a folder that holds
`Data/Client/ClientFullBuild0.package` needs no setting.

Links:

- [`AsmSaveRules.cs`](src/TS4Tools.UI/Services/AsmSaveRules.cs)
- [`AsmSaveRulesTests.cs`](tests/TS4Tools.UI.Tests/AsmSaveRulesTests.cs), the test with a settings folder that holds
  no base package
- [`docs/superpowers/specs/2026-12-09-asm-editor-design.md`](docs/superpowers/specs/2026-12-09-asm-editor-design.md),
  the section "Where a save goes"
- Commit `53330e69`
- Pull request [#274](https://github.com/nawglan/TS4Tools/pull/274)
