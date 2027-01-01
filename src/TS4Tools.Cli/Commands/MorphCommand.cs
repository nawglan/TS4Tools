// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only, and TS4 MorphMaker
// (legacy_references/TS4MorphMaker/) is a WinForms program. The morph work itself is in TS4Tools.Morphs. The nearest
// reference code is the MorphMaker click handlers that these actions replace:
// - export-mesh: ExportFace (legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 46-118: the four head LODs as one
//   group each, named TS4Head_lod0 to TS4Head_lod3, UV set 0 or 1, vertex IDs in the OBJ file, an MS3D file with the
//   rig of the age) and ExportBodyGo_button_Click (MakeDMAP.cs lines 38-108: the body and the head joined into one
//   group with GEOM.AppendMesh, UV set 1, no vertex IDs).
// - add-ids: NumberGEOM_button_Click (MakeBGEO.cs lines 340-366) with GetIDStartNumber (GetIDStartNumber.cs lines
//   21-33, start number 0 in GetIDStartNumber.Designer.cs line 43).
// - bgeo: BGEOgo_button_Click (MakeBGEO.cs lines 130-324).
// - dmap: DMapGo_button_Click (MakeDMAP.cs lines 246-375), and the keys of the maps of a modifier (EditMorphs.cs lines
//   256 and 279, EditPackage.cs lines 485-500: FNVhash.FNV64(name + "_Shape") | 0x8000000000000000, with FNV.cs lines
//   77-88, which hashes the lower-case text).
// - bonedelta: BOND_Save_button_Click (MakeBoneDelta.cs lines 266-292) with SaveBone (lines 215-264).
//
// Planned differences from legacy, for a command line with no display:
// - MorphMaker writes each result as a loose file (a .bgeo, .dmap, .bond or numbered .geom file) in a save dialog. This
//   command writes a package (a copy of --package, or a new one), because a package is what the game reads and what
//   the other commands of the tool work on.
// - export-mesh reads the GEOMs of a package that the user gives, where MorphMaker exports the meshes that it ships.
//   MorphMaker ships game data, and TS4Tools ships none (DECISIONS.md D-0027).
// - bgeo tells OBJ from MS3D by the content of each file (an MS3D file starts with its id), where MorphMaker looks
//   at the extension of the base file only and reads both files in that format. A file with another extension then
//   still reads.
// - add-ids writes the numbered GEOMs into a copy of the package and no OBJ or MS3D file: export-mesh writes those.
// - bonedelta reads the values of the bones from a JSON file, where MorphMaker has a form with one bone at a time.
// - bgeo and bonedelta take --key, a key of any group and instance, in place of --name. MorphMaker gives a BGEO the
//   key of the name and a BOND the key of the name or of a hex instance, always in group 0 (MakeBGEO.cs lines 316-317,
//   MakeBoneDelta.cs lines 271-290), and a morph of a test in the game must take the key of the resource that it
//   replaces.
// - The rig comes from --rigs or the game install, by the search of 'blender' (PackageSearch), where MorphMaker reads
//   the .grannyrig files that it ships (TS4Tools ships no game data, DECISIONS.md D-0027).
//
// The defaults are the initial states of the controls of the MorphMaker form:
// - dmap --size: final (DMapBodyPart_radioButton, the button "Final, Full Quality" of Form1.Designer.cs line 778, is
//   checked, line 771).
// - dmap --no-compress: compress is the default (CompressDMap_checkBox is checked, Form1.Designer.cs line 795).
// - dmap --no-robe-copy-of-skin: the robe is a copy of the skin by default (DMapCopySkin_checkBox is checked,
//   Form1.Designer.cs line 745). The box is disabled when robe meshes are given (MakeDMAP.cs line 197), so the flag
//   is refused with --robe-base.
// - dmap --ignore-normals: off (NoNormalsDmap_checkBox is not checked, Form1.Designer.cs lines 732-740).
// - dmap --species: Human (DmapHuman_RadioButton is checked, Form1.Designer.cs line 879).
// - dmap --age-gender: teen, young adult, adult, elder and female (Form1.cs lines 182-183 check the boxes "Adult" and
//   "Female", and the box "Adult" gives the four ages, MakeDMAP.cs line 342).
// - dmap --physique: Ignore (Form1.cs line 184 selects item 9 of the list of Physiques).
// - bgeo --mirror and --ignore-normals: off (BGEOmirror_checkBox and NoNormalsBGEO_checkBox are not checked,
//   Form1.Designer.cs lines 1138-1150 and 1213-1221; the mirror box is also hidden, line 1150).
// - bonedelta --unit: radians (BONDRadians_radioButton is checked, Form1.Designer.cs line 1622).
// - bonedelta --space: global (BONDGlobal_radioButton is checked, Form1.Designer.cs line 1656), so --rig is needed
//   unless --space local is given.
// - export-mesh --uv-set: 0 (HeadMeshUV0_radioButton is checked, Form1.Designer.cs line 1349).
// - add-ids --start: 0 (GetIDStartNumber.Designer.cs line 43).

using TS4Tools.FileTable;
using TS4Tools.IO;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using MessageText = TS4Tools.Wrappers.MessageText;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools morph &lt;action&gt; ...</c>: make CAS morphs.</summary>
internal static class MorphCommand
{
    /// <summary>The largest mesh file that the command reads (512 MiB). A body mesh of the game is a few MiB.</summary>
    private const long MaxMeshFileBytes = 512L * 1024 * 1024;

    /// <summary>The group names of an export with no --names, one for each LOD, in the form that
    /// <see cref="MorphMeshImporter.FromObj"/> sorts by.</summary>
    private static readonly string[] DefaultGroupNames = ["TS4Mesh_lod0", "TS4Mesh_lod1", "TS4Mesh_lod2", "TS4Mesh_lod3"];

    /// <summary>The species of a deformer map: the species that <see cref="DeformerMapBuilder"/> takes.</summary>
    private static readonly Species[] MapSpecies = [Species.Human, Species.Dog, Species.Cat, Species.SmallDog, Species.Horse];

    /// <summary>The default ages and genders of a deformer map (see the file header).</summary>
    private const AgeGenderFlags DefaultAgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult
        | AgeGenderFlags.Elder | AgeGenderFlags.Female;

    public static readonly CommandSpec Spec = new(
        "morph",
        "ts4tools morph <action> [options]",
        "Make CAS morphs: mesh files, vertex IDs, blend geometry, deformer maps, bone deltas.",
        $$"""
        Actions:
          morph export-mesh <package> <out.obj|out.ms3d> <group>... [--names <name>[,..]]
                  [--uv-set <n>] [--no-vertex-ids] [--rig <name|key>] [--rigs <path>[,..]]
              Write GEOM meshes of <package> to an OBJ or an MS3D file, as the mesh export of
              TS4 MorphMaker does. The extension of the output gives the format. Each <group> is
              one group of the file: a GEOM key, or GEOM keys joined with '+' (for example a
              body and a head), which the export joins into one mesh. The groups are named
              {{DefaultGroupNames[0]}} to {{DefaultGroupNames[3]}} in order, or by --names. More than 4
              groups need --names. An OBJ file holds the vertex IDs of the GEOMs as #vid lines
              when every GEOM has them. Else a note says that the file has none. An MS3D file
              needs --rig, the game rig of the mesh, and holds the bones of each vertex. A key
              that is not a GEOM key, and a name that the file cannot hold, are usage errors.
          morph add-ids <package> <key>... --output <new.package> [--start <n>]
              Give each vertex of the base mesh GEOMs a vertex ID (the vertex-ID tool of TS4
              MorphMaker), and write a copy of <package> with the numbered GEOMs. The first GEOM
              starts at --start, and each next GEOM starts after the last ID of the GEOM before
              it. Vertices with the same position and normal get the same ID. A GEOM that the
              tool refuses (for example a morph mesh) stops the run before anything is written.
              One line on stdout gives the IDs of each GEOM.
          morph bgeo <base mesh> <morph mesh> (--name <name> | --key <key>) --output <new.package>
                  [--package <package>] [--mirror] [--ignore-normals]
              Build a blend geometry (BGEO) from a base mesh and the same mesh with the morph.
              Each mesh file is OBJ or MS3D (an MS3D file starts with MS3D000000). The base mesh
              needs vertex IDs: number the GEOMs with add-ids before the export. Each group of a
              mesh is one LOD, at most 4, and both meshes need the same groups. With --name, the
              key is the type 067CAA11, group 0, and the FNV-64 hash of the lower-case name with
              the high bit set. --key gives the key as it is (the type 067CAA11, any group and
              instance), for example the key of a blend geometry of the game.
          morph dmap <base.obj> <morph.obj> (--name <name> | --shape-key <key> --normals-key <key>)
                  --output <new.package> [--package <package>] [--robe-base <obj> --robe-morph <obj>]
                  [--species <species>] [--age-gender <flag>[,..]] [--physique <physique>]
                  [--size draft|final] [--ignore-normals] [--no-robe-copy-of-skin] [--no-compress]
              Build the two deformer maps (shape and normals) from a base OBJ mesh and the same
              mesh with the morph. The maps use the first texture coordinates of the OBJ file:
              export a body mesh with --uv-set 1, as TS4 MorphMaker exports a body. With --name,
              the keys are the keys that TS4 MorphMaker gives the maps of a modifier of that
              name: the type DB43E069, group 0, and the FNV-64 hash of the lower-case texts
              '<name>_Shape' and '<name>_Normals' with the high bit set.
          morph bonedelta <edits.json> (--name <name> | --key <key>) --output <new.package> [--package <package>]
                  [--unit degrees|radians] [--space local|global] [--rig <name|key>] [--rigs <path>[,..]]
              Build a bone delta (BOND) from the values of the bones in a JSON file. With --name,
              the key is the type 0355E0A6, group 0, and the FNV-64 hash of the lower-case name
              with the high bit set. --key gives the key as it is (the type 0355E0A6, any group
              and instance). In global space, the values are turned by the rotation of the parent bone
              in the rig, as TS4 MorphMaker does. A bone that the rig does not hold gets a
              warning and no rotation.

        The bone file of bonedelta:
          { "bones": [ { "bone": "b__Head__", "offset": [0, 0.02, 0], "scale": [0.1, 0, 0],
                         "rotation": [0.1, 0, 0] } ] }
          Each entry has "bone" (a bone name) or "hash" (the FNV-32 hash of the bone name, a
          number or a text '0x...'), not both. "offset", "scale" and "rotation" are each 3
          numbers, and each one that is not given is 0. A scale of 0 keeps the size, and 0.5
          makes the bone 1.5 times as large. The rotation turns about X, then Y, then Z. A file
          names each bone one time, holds at most {{BondBlock.MaxAdjustmentCount}} bones and has at most 16 MiB.

        A mesh file of bgeo and dmap has at most 512 MiB. A file that has no face is no mesh,
        and is an error.

        A name (--name) has only printable ASCII characters and is not empty: the hash does not
        keep other characters, so two names would give one key.

        Rigs (--rig) are the rigs of the game that TS4 MorphMaker uses:
          iuRig  human infant          ccRig  cat child (kitten)
          puRig  human toddler         acRig  cat
          cuRig  human child           cdRig  dog child and small dog child (puppy)
          auRig  human teen to elder   adRig  dog
                 (also a baby)         alRig  small dog
          suRig  human werewolf        chRig  horse child (foal)
          axRig  fox                   ahRig  horse
        The rig is looked for in each --rigs path in turn: a package file, read as it is, or a
        folder, whose *.package files are read in the order of the game (ClipHeader.package,
        then *DeltaBuild*.package, then *FullBuild*.package, then the others). Without --rigs,
        the rig is read from the packages of the game folder in that order: the environment
        variable {{GameInstallLocator.EnvironmentVariable}}, else the Steam library, the EA app entry or the
        default folder. With --rigs, the game folder is not searched. A note on stderr names
        the game folder when the rig comes from there. A --rigs path that does not exist is an
        error, and a --rigs value that names no path is a usage error. --rig takes a rig name or
        a key of the rig type ({{KeyFormat.Hex32(RigResource.TypeId)}}).

        Output. --output is a new package. An output that is a file that the run reads or that
        its rig search can read is a usage error, also with --force: --package, the <package>
        of add-ids and export-mesh, a mesh or bone file, a package of --rigs, and a package of
        the game folder when the run searched it for a rig. So --package and the <package> of
        add-ids and export-mesh are never changed. Another path in the game folder or in a Mods
        folder is not refused: give the output a scratch path. With --package, the output is a copy of that package with the new resources
        added, or put in the place of a resource with the same key (a note says so). Without
        --package, the output holds the new resources only. The output is written under a
        temporary name beside it and renamed, so a run that fails or is cancelled writes no
        file. The last line on stdout is 'Wrote <output>: ...' with the keys of the new
        resources.

        Defaults are the settings of TS4 MorphMaker when it starts.

        Options:
          --output <path>       The new file (required for add-ids, bgeo, dmap, bonedelta).
          --package <package>   bgeo, dmap, bonedelta: a package that the output is a copy of.
          --force               Overwrite an existing output file.
          --names <name>[,..]   export-mesh: the names of the groups.
          --uv-set <n>          export-mesh: the UV set to write (default 0, the first).
          --no-vertex-ids       export-mesh: an OBJ file with no vertex IDs, and no note.
          --rig <name|key>      export-mesh: the rig of an MS3D file (required for MS3D).
                                bonedelta: the rig of global space (required for global).
          --rigs <path>[,..]    export-mesh, bonedelta: packages or folders (searched for
                                *.package) that hold the rig. With --rigs, the game folder is
                                not searched.
          --start <n>           add-ids: the first vertex ID (default 0).
          --name <name>         bgeo, bonedelta: the name of the morph, which gives the key.
                                dmap: the name of the modifier that gives the keys of the maps.
          --key <key>           bgeo, bonedelta: the key of the new resource, in place of --name.
                                Give exactly one of --name and --key.
          --mirror              bgeo: take the change of each vertex with X below 0 from its
                                mirror vertex on the positive side.
          --ignore-normals      bgeo, dmap: write no normal deltas.
          --shape-key <key>     dmap: the key of the shape map (with --normals-key).
          --normals-key <key>   dmap: the key of the normals map (with --shape-key).
          --robe-base <obj>     dmap: the robe base mesh (with --robe-morph).
          --robe-morph <obj>    dmap: the robe mesh with the morph (with --robe-base).
          --species <species>   dmap: {{string.Join(", ", MapSpecies)}} (default Human).
          --age-gender <f>[,..] dmap: any of Baby, Toddler, Child, Teen, YoungAdult, Adult,
                                Elder, Infant, Male, Female (default
                                Teen,YoungAdult,Adult,Elder,Female).
          --physique <physique> dmap: Heavy, Fit, Lean, Bony, Pregnant, HipsWide, HipsNarrow,
                                WaistWide, WaistNarrow, Ignore or Average (default Ignore).
          --size draft|final    dmap: draft is 256 x 512 pixels for a human (256 x 256 for the
                                others), final 512 x 1024 (512 x 512). Default final.
          --no-robe-copy-of-skin  dmap without robe meshes: mark the robe of the maps as dropped.
                                By default it is a copy of the skin-tight data.
          --no-compress         dmap: do not compress the scan lines of the maps.
          --unit degrees|radians  bonedelta: the unit of the rotation (default radians).
          --space local|global  bonedelta: the space of the values (default global).
        The values of --species, --age-gender, --physique, --size, --unit, --space and --rig can
        be in any letter case.

        Limits. Tests compare the builders with the code of TS4 MorphMaker on made-up meshes.
        No morph that this command made was loaded in the game, and no MS3D file that it wrote
        was opened in MilkShape 3D.
        """,
        1, int.MaxValue, ["--force", "--no-vertex-ids", "--mirror", "--ignore-normals", "--no-robe-copy-of-skin", "--no-compress"],
        [
            "--names", "--uv-set", "--rig", "--rigs", "--output", "--start", "--name", "--key", "--package", "--shape-key",
            "--normals-key", "--robe-base", "--robe-morph", "--species", "--age-gender", "--physique", "--size", "--unit",
            "--space",
        ]);

    internal static readonly Dictionary<string, string[]> ActionOptions = new(StringComparer.Ordinal)
    {
        ["export-mesh"] = ["--names", "--uv-set", "--no-vertex-ids", "--rig", "--rigs", "--force"],
        ["add-ids"] = ["--output", "--start", "--force"],
        ["bgeo"] = ["--name", "--key", "--output", "--package", "--mirror", "--ignore-normals", "--force"],
        ["dmap"] =
        [
            "--name", "--shape-key", "--normals-key", "--output", "--package", "--robe-base", "--robe-morph", "--species",
            "--age-gender", "--physique", "--size", "--ignore-normals", "--no-robe-copy-of-skin", "--no-compress", "--force",
        ],
        ["bonedelta"] = ["--name", "--key", "--output", "--package", "--unit", "--space", "--rig", "--rigs", "--force"],
    };

    public static Task<int> RunAsync(ParsedArgs args, CliContext context) =>
        RunAsync(args, context, context.FindGame ?? GameInstallLocator.Find);

    /// <summary>For tests: <paramref name="findGame"/> replaces the search for the game install.</summary>
    internal static async Task<int> RunAsync(ParsedArgs args, CliContext context, Func<GameInstall?> findGame)
    {
        string action = args.Positionals[0];
        if (!ActionOptions.TryGetValue(action, out var allowed))
            throw new UsageException($"unknown action '{Printable(action)}' for 'morph' ({string.Join(", ", ActionOptions.Keys)})");
        foreach (var option in Spec.Flags.Concat(Spec.ValueOptions))
        {
            if (!allowed.Contains(option) && (args.Has(option) || args.Get(option) is not null))
                throw new UsageException($"option {option} is not used by 'morph {action}'");
        }
        CheckNoEmptyValue(args);

        var sources = new PackageSources(findGame, context);
        return action switch
        {
            "export-mesh" => await ExportMeshAsync(args, context, sources).ConfigureAwait(false),
            "add-ids" => await AddIdsAsync(args, context, sources).ConfigureAwait(false),
            "bgeo" => await BlendGeometryAsync(args, context, sources).ConfigureAwait(false),
            "dmap" => await DeformerMapAsync(args, context, sources).ConfigureAwait(false),
            _ => await BoneDeltaAsync(args, context, sources).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// Refuses an empty or white-space value of an option, and an empty or white-space argument. Every value of the
    /// command is a path, a key, a name, a number or a word, and none of them can be empty: an empty path would reach
    /// .NET as an argument error, with no word of the option. One check for all of them, so that a new option is
    /// covered too.
    /// </summary>
    /// <exception cref="UsageException">A value or an argument is empty.</exception>
    private static void CheckNoEmptyValue(ParsedArgs args)
    {
        foreach (var option in Spec.ValueOptions)
        {
            if (args.Get(option) is { } value && string.IsNullOrWhiteSpace(value))
                throw new UsageException($"{option} is empty");
        }
        for (int i = 1; i < args.Positionals.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(args.Positionals[i]))
                throw new UsageException(string.Create(CultureInfo.InvariantCulture,
                    $"argument {i} of 'morph {args.Positionals[0]}' is empty"));
        }
    }

    /// <summary>A text of the command line or of a file (a name, a key text, an option value) that a message quotes,
    /// by the rule of the CLI (<see cref="MessageText.Printable"/>): each character that a reader cannot see as it is,
    /// and the backslash, is written as an escape, so that the two characters \n of a name differ from a line end.
    /// A path is not escaped here: the line of stderr escapes the whole message and keeps the backslash
    /// (<see cref="CliContext.OneLine"/>), and that changes nothing in a text that went through this method.</summary>
    private static string Printable(string text) => MessageText.Printable(text);

    // ---- export-mesh ----

    private static async Task<int> ExportMeshAsync(ParsedArgs args, CliContext context, PackageSources sources)
    {
        var p = args.Positionals;
        if (p.Count < 4)
            throw new UsageException("'morph export-mesh' needs <package> <out.obj|out.ms3d> <group>...");
        string package = p[1];
        string output = p[2];
        bool ms3d = Path.GetExtension(output).ToLowerInvariant() switch
        {
            ".obj" => false,
            ".ms3d" => true,
            _ => throw new UsageException($"the output of 'morph export-mesh' must end in .obj or .ms3d: {output}"),
        };
        string? rigName = args.Get("--rig");
        if (ms3d && args.Has("--no-vertex-ids"))
            throw new UsageException("--no-vertex-ids is for an OBJ file: an MS3D file always stores a vertex ID");
        if (ms3d && rigName is null)
            throw new UsageException("an MS3D file needs --rig <name|key>, the game rig of the mesh (for example auRig)");
        if (!ms3d && rigName is not null)
            throw new UsageException("--rig is for an MS3D file: an OBJ file has no bones");
        var rig = CheckRigOptions(args, rigName);

        var groupKeys = p.Skip(3).Select(ParseGroup).ToList();
        var names = GroupNames(args.Get("--names"), groupKeys.Count, ms3d, context);
        int uvSet = ParseWholeNumber(args.Get("--uv-set"), "--uv-set", 0);

        OutputFiles.CheckOutput(output, args, context, temporaryNames: 1);
        PackageSearch.CheckListPaths(args, "--rigs");
        PackageSearch.CheckOutputNotRead(output, [package], args, sources);

        var groups = await ReadGroupsAsync(package, groupKeys, names, context).ConfigureAwait(false);
        string summary;
        Func<Stream, CancellationToken, Task> write;
        if (ms3d)
        {
            var rigResource = await FindRigAsync(rig!, output, args, context, sources).ConfigureAwait(false);
            Ms3dModel model;
            try
            {
                model = GeomMeshExporter.ToMs3d(groups, rigResource, uvSet);
            }
            catch (ArgumentException ex)
            {
                throw new CliException(LibraryText(ex, context));
            }
            summary = string.Create(CultureInfo.InvariantCulture,
                $"{model.Groups.Count} groups, {model.Vertices.Count} vertices, {model.Triangles.Count} triangles, {model.Joints.Count} joints");
            write = (stream, ct) => Ms3dWriter.WriteAsync(model, stream, ct);
        }
        else
        {
            bool ids = !args.Has("--no-vertex-ids");
            string? missing = ids ? FirstGroupWithoutIds(groups, groupKeys) : null;
            if (missing is not null)
                ids = false;
            ObjMesh obj;
            try
            {
                obj = GeomMeshExporter.ToObj(groups, uvSet, ids);
            }
            catch (ArgumentException ex)
            {
                throw new CliException(LibraryText(ex, context));
            }
            // After the export, so that the note never comes before an error that it has nothing to do with.
            if (missing is not null)
            {
                context.Note(
                    $"{missing} has no vertex IDs, so the OBJ file has no #vid lines; 'morph bgeo' needs them in the base mesh: number the GEOMs with 'morph add-ids' first (--no-vertex-ids leaves out this note)");
            }
            int triangles = obj.Groups.Sum(g => g.Faces.Count);
            summary = string.Create(CultureInfo.InvariantCulture,
                $"{obj.Groups.Count} groups, {obj.Positions.Count} vertices, {triangles} triangles, {(ids ? "with" : "no")} vertex IDs");
            write = (stream, ct) => ObjWriter.WriteAsync(obj, stream, ct);
        }

        await WriteFileAsync(output, write, context).ConfigureAwait(false);
        context.Out.WriteLine($"Wrote {output}: {summary}");
        return ExitCodes.Success;
    }

    /// <summary>The keys of one group argument: one GEOM key, or GEOM keys joined with '+'.</summary>
    /// <exception cref="UsageException">A key is empty, has no key form, or is not a GEOM key.</exception>
    private static IReadOnlyList<ResourceKey> ParseGroup(string text)
    {
        var parts = text.Split('+');
        if (parts.Any(string.IsNullOrWhiteSpace))
            throw new UsageException($"the group '{Printable(text)}' has an empty key: join GEOM keys with '+'");
        return [.. parts.Select(ParseGeomKey)];
    }

    /// <summary>A key of the GEOM type, checked when the arguments are parsed, before any file is read.</summary>
    /// <exception cref="UsageException">The text has no key form, or the key is not a GEOM key.</exception>
    private static ResourceKey ParseGeomKey(string text)
    {
        var key = KeyFormat.ParseKey(text);
        if (key.ResourceType != GeomBlock.TypeId)
            throw new UsageException($"'{Printable(text)}' is not a GEOM key (type {KeyFormat.Hex32(GeomBlock.TypeId)})");
        return key;
    }

    /// <summary>
    /// The names of the groups: the default names, or the names of --names, checked by the rules of the file format
    /// (<see cref="GeomMeshExporter.CheckGroupNames"/>) before the package is read.
    /// </summary>
    /// <exception cref="UsageException">The count does not fit, or a name cannot be written.</exception>
    private static string[] GroupNames(string? list, int count, bool ms3d, CliContext context)
    {
        if (list is null)
        {
            if (count > DefaultGroupNames.Length)
                throw new UsageException(string.Create(CultureInfo.InvariantCulture,
                    $"{count} groups need --names: the default names are {DefaultGroupNames[0]} to {DefaultGroupNames[^1]}, one for each of 4 LODs"));
            return DefaultGroupNames[..count];
        }
        var names = list.Split(',');
        if (names.Length != count)
            throw new UsageException(string.Create(CultureInfo.InvariantCulture,
                $"--names gives {names.Length} names for {count} groups; give one name for each group"));
        try
        {
            GeomMeshExporter.CheckGroupNames(names, ms3d);
        }
        catch (ArgumentException ex)
        {
            // The library quotes the name as it is: escape it here, with the backslash, as a name of the command line.
            throw new UsageException("--names: " + Printable(LibraryText(ex, context)));
        }
        return names;
    }

    /// <summary>The GEOMs of each group, read from the package.</summary>
    private static async Task<List<GeomMeshGroup>> ReadGroupsAsync(string package, List<IReadOnlyList<ResourceKey>> groupKeys,
        string[] names, CliContext context)
    {
        await using var opened = await PackageFiles.OpenReadAsync(package, context.CancellationToken).ConfigureAwait(false);
        var read = new Dictionary<ResourceKey, GeomBlock>();
        List<GeomMeshGroup> groups = [];
        for (int g = 0; g < groupKeys.Count; g++)
        {
            List<GeomBlock> blocks = [];
            foreach (var key in groupKeys[g])
            {
                if (!read.TryGetValue(key, out var block))
                {
                    block = (GeomBlock)(await ReadGeomAsync(opened, package, key, context).ConfigureAwait(false)).Chunks[0].Block;
                    read.Add(key, block);
                }
                blocks.Add(block);
            }
            groups.Add(new GeomMeshGroup(names[g], blocks));
        }
        return groups;
    }

    /// <summary>The GEOM resource with the key (a GEOM key, checked by <see cref="ParseGeomKey"/>): an RCOL with one
    /// GEOM chunk.</summary>
    /// <exception cref="CliException">The package does not hold the key, its data cannot be read, or it is no GEOM.</exception>
    private static async Task<RcolResource> ReadGeomAsync(DbpfPackage package, string path, ResourceKey key, CliContext context)
    {
        string compact = KeyFormat.Compact(key);
        var entry = package.Find(key) ?? throw new CliException($"GEOM {compact} not found in {path}");
        ReadOnlyMemory<byte> data;
        try
        {
            data = await package.GetResourceDataAsync(entry, context.CancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is PackageFormatException or InvalidDataException or IOException)
        {
            // For example a damaged zlib stream: the message of the reader names neither the key nor the package.
            throw new CliException($"GEOM {compact} in {path}: its data cannot be read: {LibraryText(ex, context)}");
        }
        // An entry with no data is the record with which a delta build removes a resource.
        if (data.IsEmpty)
            throw new CliException($"GEOM {compact} in {path} has no data (the entry removes the resource)");
        try
        {
            if (new GeomResourceFactory().Create(key, data) is RcolResource { ChunkCount: 1 } rcol && rcol.Chunks[0].Block is GeomBlock)
                return rcol;
        }
        catch (Exception ex) when (ex is ResourceFormatException or InvalidDataException or ArgumentException)
        {
            throw new CliException($"GEOM {compact} in {path} is not an RCOL with one GEOM chunk: {LibraryText(ex, context)}");
        }
        throw new CliException($"GEOM {compact} in {path} is not an RCOL with one GEOM chunk");
    }

    private static bool HasVertexIds(GeomBlock geom) =>
        geom.VertexFormats?.Formats.Any(f => f.Usage == GeomUsageType.VertexID) == true;

    /// <summary>The first group with a GEOM that has no vertex ID entry, as a text for a note, or null.</summary>
    private static string? FirstGroupWithoutIds(List<GeomMeshGroup> groups, List<IReadOnlyList<ResourceKey>> keys)
    {
        for (int g = 0; g < groups.Count; g++)
        {
            for (int b = 0; b < groups[g].Blocks.Count; b++)
            {
                if (!HasVertexIds(groups[g].Blocks[b]))
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"group {g + 1} ('{Printable(groups[g].Name)}', GEOM {KeyFormat.Compact(keys[g][b])})");
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Writes a file under a temporary name beside <paramref name="output"/> and renames it, so that a failure or a
    /// cancel leaves no part of the file and keeps an existing output.
    /// </summary>
    private static async Task WriteFileAsync(string output, Func<Stream, CancellationToken, Task> write, CliContext context)
    {
        string full = Path.GetFullPath(output);
        string temp = TemporaryFile.Beside(full);
        try
        {
            var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                try
                {
                    await write(stream, context.CancellationToken).ConfigureAwait(false);
                }
                catch (MeshFileException ex)
                {
                    throw new CliException($"{output}: {LibraryText(ex, context)}");
                }
            }
            context.BeforeOutputRename?.Invoke(output);
            // A cancel that came during the write stops the run here, before the output is replaced.
            context.CancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
        }
    }

    // ---- add-ids ----

    private static async Task<int> AddIdsAsync(ParsedArgs args, CliContext context, PackageSources sources)
    {
        var ct = context.CancellationToken;
        var p = args.Positionals;
        if (p.Count < 3)
            throw new UsageException("'morph add-ids' needs <package> <key>... --output <new.package>");
        string package = p[1];
        var keys = p.Skip(2).Select(ParseGeomKey).ToList();
        if (keys.GroupBy(k => k).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new UsageException($"the GEOM {KeyFormat.Compact(twice.Key)} is given more than once");
        string output = RequireOutput(args, "add-ids", "<package>");
        // Source: GetIDStartNumber.cs lines 21-33 takes any int. Planned difference from legacy: a negative start is
        // refused, because the vertex-ID tool counts it as 0, so the IDs would not start where the user asked.
        int start = ParseWholeNumber(args.Get("--start"), "--start", 0);
        CheckCopyOutput(output, package, [], args, context, sources);

        List<(ResourceKey Key, RcolResource Resource)> geoms = [];
        await using (var opened = await PackageFiles.OpenReadAsync(package, ct).ConfigureAwait(false))
        {
            foreach (var key in keys)
                geoms.Add((key, await ReadGeomAsync(opened, package, key, context).ConfigureAwait(false)));
        }
        // Every state is checked before the first GEOM is numbered, so that a refused GEOM stops the run with no change.
        foreach (var (key, resource) in geoms)
        {
            var geom = (GeomBlock)resource.Chunks[0].Block;
            if (!GeomVertexIdStates.CanNumber(geom.GetVertexIdState()))
                throw new CliException($"GEOM {KeyFormat.Compact(key)}: {geom.DescribeVertexIdState()}");
        }

        int next = start;
        List<string> lines = [];
        List<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources = [];
        foreach (var (key, resource) in geoms)
        {
            ct.ThrowIfCancellationRequested();
            int first = next;
            try
            {
                next = GeomVertexIds.AddIdNumbers((GeomBlock)resource.Chunks[0].Block, first);
            }
            catch (ArgumentException ex)
            {
                throw new CliException($"GEOM {KeyFormat.Compact(key)}: {LibraryText(ex, context)}");
            }
            lines.Add(next > first
                ? string.Create(CultureInfo.InvariantCulture, $"{KeyFormat.Compact(key)}: IDs {first} to {next - 1}")
                : $"{KeyFormat.Compact(key)}: no vertex");
            // The GEOM resource writes its chunk from the edited block at each read of Data.
            resources.Add((key, resource.Data));
        }

        await WriteCopyAsync(package, output, resources, context).ConfigureAwait(false);
        foreach (var line in lines)
            context.Out.WriteLine(line);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {geoms.Count} GEOMs numbered, next free ID {next}"));
        return ExitCodes.Success;
    }

    // ---- bgeo ----

    private static async Task<int> BlendGeometryAsync(ParsedArgs args, CliContext context, PackageSources sources)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'morph bgeo' needs <base mesh> <morph mesh> (--name <name> | --key <key>) --output <new.package>");
        var (name, key) = NameOrKey(args, "bgeo", "a blend geometry", BlendGeometryResource.TypeId, "blend geometry", context);
        string output = RequireOutput(args, "bgeo", "--package");
        string? package = args.Get("--package");
        var held = await CheckBuildOutputAsync(output, package, [p[1], p[2]], args, context, sources).ConfigureAwait(false);

        var baseMesh = ToMorphMesh(await ReadMeshFileAsync(p[1], context).ConfigureAwait(false), context);
        var morphMesh = ToMorphMesh(await ReadMeshFileAsync(p[2], context).ConfigureAwait(false), context);
        var options = (key is { } given ? new BlendGeometryBuildOptions(given) : new BlendGeometryBuildOptions(name!)) with
        {
            MirrorRightToLeft = args.Has("--mirror"),
            IgnoreNormals = args.Has("--ignore-normals"),
        };
        BlendGeometryResource bgeo;
        try
        {
            bgeo = await BlendGeometryBuilder.BuildAsync(baseMesh, morphMesh, options, null, context.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is MorphBuildException or ArgumentException)
        {
            throw new CliException(LibraryText(ex, context));
        }

        await SaveAsync(package, held, output, [(bgeo.Key, bgeo.Data)], context).ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {KeyFormat.Compact(bgeo.Key)}, {baseMesh.Groups.Count} LODs, {bgeo.Vectors.Count} vectors"));
        return ExitCodes.Success;
    }

    /// <summary>A mesh file that was read: an OBJ mesh or an MS3D model.</summary>
    private sealed record MeshFile(string Path, ObjMesh? Obj, Ms3dModel? Model);

    /// <summary>Reads a mesh file. A file that starts with the id of MS3D is MS3D, any other file is OBJ.</summary>
    /// <exception cref="CliException">The file is missing, larger than <see cref="MaxMeshFileBytes"/>, does not read,
    /// or has no group or no face (it is no mesh, for example random bytes, an empty file or a package).</exception>
    private static async Task<MeshFile> ReadMeshFileAsync(string path, CliContext context)
    {
        byte[] data = await LimitedFile.ReadAsync(path, MaxMeshFileBytes, "a mesh file that the tool reads",
            context.CancellationToken).ConfigureAwait(false);
        MeshFile file;
        try
        {
            if (data.AsSpan().StartsWith(Ms3dRules.Id))
            {
                file = new MeshFile(path, null, Ms3dReader.Read(data));
            }
            else
            {
                using var stream = new MemoryStream(data, writable: false);
                file = new MeshFile(path, await ObjReader.ReadAsync(stream, context.CancellationToken).ConfigureAwait(false), null);
            }
        }
        catch (MeshFileException ex)
        {
            // The message of a reader gives the line (OBJ) or the offset (MS3D).
            throw new CliException($"{path}: {LibraryText(ex, context)}");
        }
        // The OBJ reader skips a line that is no OBJ statement, so a file that is no mesh can read as an OBJ mesh
        // with nothing in it. Without this check the error would come from a builder, with no path ("the meshes have
        // no group").
        bool noGroup = file.Obj is { } o ? o.Groups.Count == 0 : file.Model!.Groups.Count == 0;
        bool noFace = file.Obj is { } m ? m.Groups.All(g => g.Faces.Count == 0) : file.Model!.Triangles.Count == 0;
        if (noGroup || noFace)
            throw new CliException($"{path} is not an OBJ or MS3D mesh: it has no {(noGroup ? "group" : "face")}");
        return file;
    }

    private static MorphMesh ToMorphMesh(MeshFile file, CliContext context)
    {
        try
        {
            return file.Obj is { } obj ? MorphMeshImporter.FromObj(obj) : MorphMeshImporter.FromMs3d(file.Model!);
        }
        catch (MeshFileException ex)
        {
            throw new CliException($"{file.Path}: {LibraryText(ex, context)}");
        }
    }

    // ---- dmap ----

    private static async Task<int> DeformerMapAsync(ParsedArgs args, CliContext context, PackageSources sources)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'morph dmap' needs <base.obj> <morph.obj> (--name <name> | --shape-key <key> --normals-key <key>) --output <new.package>");
        var (shapeKey, normalsKey) = MapKeys(args, context);
        string output = RequireOutput(args, "dmap", "--package");
        string? package = args.Get("--package");
        string? robeBase = args.Get("--robe-base");
        string? robeMorph = args.Get("--robe-morph");
        if ((robeBase is null) != (robeMorph is null))
            throw new UsageException("give both --robe-base and --robe-morph, or neither");
        if (robeBase is not null && args.Has("--no-robe-copy-of-skin"))
            throw new UsageException("--no-robe-copy-of-skin is for maps with no robe meshes: with --robe-base the robe comes from the robe meshes");
        var species = ParseSpecies(args.Get("--species"));
        var ageGender = ParseAgeGender(args.Get("--age-gender"));
        var physique = ParseName(args.Get("--physique"), "--physique", Enum.GetValues<Physiques>(), Physiques.Ignore);
        var size = (args.Get("--size") ?? "final").ToLowerInvariant() switch
        {
            "final" => DeformerMapSize.Final,
            "draft" => DeformerMapSize.Draft,
            _ => throw new UsageException($"--size must be draft or final: '{Printable(args.Get("--size")!)}'"),
        };
        List<string> inputs = [p[1], p[2]];
        if (robeBase is not null)
            inputs.AddRange([robeBase, robeMorph!]);
        var held = await CheckBuildOutputAsync(output, package, inputs, args, context, sources).ConfigureAwait(false);

        var options = new DeformerMapBuildOptions
        {
            SkinBase = await ReadObjAsync(p[1], context).ConfigureAwait(false),
            SkinMorph = await ReadObjAsync(p[2], context).ConfigureAwait(false),
            RobeBase = robeBase is null ? null : await ReadObjAsync(robeBase, context).ConfigureAwait(false),
            RobeMorph = robeMorph is null ? null : await ReadObjAsync(robeMorph, context).ConfigureAwait(false),
            Species = species,
            AgeGender = ageGender,
            Physique = physique,
            Size = size,
            RobeIsCopyOfSkin = !args.Has("--no-robe-copy-of-skin"),
            IgnoreNormals = args.Has("--ignore-normals"),
            Compress = !args.Has("--no-compress"),
            ShapeKey = shapeKey,
            NormalsKey = normalsKey,
        };
        DeformerMapBuildResult maps;
        try
        {
            maps = await DeformerMapBuilder.BuildAsync(options, null, context.CancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is MorphBuildException or ArgumentException)
        {
            throw new CliException(LibraryText(ex, context));
        }

        await SaveAsync(package, held, output, [(shapeKey, maps.Shape.Data), (normalsKey, maps.Normals.Data)], context)
            .ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {KeyFormat.Compact(shapeKey)} (shape), {KeyFormat.Compact(normalsKey)} (normals), {species}, {size.ToString().ToLowerInvariant()} size"));
        return ExitCodes.Success;
    }

    /// <summary>The keys of the two maps: from --name, as MorphMaker names the maps of a modifier, or from
    /// --shape-key and --normals-key.</summary>
    private static (ResourceKey Shape, ResourceKey Normals) MapKeys(ParsedArgs args, CliContext context)
    {
        string? shapeText = args.Get("--shape-key");
        string? normalsText = args.Get("--normals-key");
        if (args.Get("--name") is not null)
        {
            if (shapeText is not null || normalsText is not null)
                throw new UsageException("give --name or --shape-key and --normals-key, not both");
            string name = RequireName(args, "dmap", "a deformer map", context);
            return (MapKey(name + "_Shape"), MapKey(name + "_Normals"));
        }
        if (shapeText is null || normalsText is null)
            throw new UsageException("'morph dmap' needs --name <name>, or both --shape-key <key> and --normals-key <key>");
        var shape = KeyOption(shapeText, "--shape-key", DeformerMapResource.TypeId, "deformer map");
        var normals = KeyOption(normalsText, "--normals-key", DeformerMapResource.TypeId, "deformer map");
        if (shape == normals)
            throw new UsageException($"--shape-key and --normals-key are the same key {KeyFormat.Compact(shape)}: the maps need two keys");
        return (shape, normals);
    }

    /// <summary>
    /// The key that MorphMaker gives a map of a modifier: the deformer map type, group 0, and the FNV-64 hash of the
    /// lower-case text with the high bit set (EditPackage.cs lines 485-500). It is the instance rule of a BOND, so
    /// <see cref="BoneDeltaBuilder.InstanceOf"/> gives it.
    /// </summary>
    private static ResourceKey MapKey(string text) =>
        new(DeformerMapResource.TypeId, 0, BoneDeltaBuilder.InstanceOf(text));

    /// <summary>The key of an option (--shape-key, --normals-key, --key), which must have the type
    /// <paramref name="type"/>. The group and the instance are taken as they are.</summary>
    /// <exception cref="UsageException">The text has no key form, or the key has another type.</exception>
    private static ResourceKey KeyOption(string text, string option, uint type, string what)
    {
        var key = KeyFormat.ParseKey(text);
        if (key.ResourceType != type)
            throw new UsageException($"{option} '{Printable(text)}' is not a {what} key (type {KeyFormat.Hex32(type)})");
        return key;
    }

    /// <summary>
    /// The name (--name) or the key (--key) of the new resource of bgeo and bonedelta: exactly one of them. A key
    /// must have the type <paramref name="type"/>, and is taken with its group and instance as they are.
    /// </summary>
    /// <exception cref="UsageException">Both or neither is given, the name is not valid, or the key does not fit.</exception>
    private static (string? Name, ResourceKey? Key) NameOrKey(ParsedArgs args, string action, string nameWhat, uint type,
        string keyWhat, CliContext context)
    {
        if (args.Get("--key") is { } text)
        {
            if (args.Get("--name") is not null)
                throw new UsageException("give --name or --key, not both");
            return (null, KeyOption(text, "--key", type, keyWhat));
        }
        if (args.Get("--name") is null)
            throw new UsageException($"'morph {action}' needs --name <name> or --key <key>");
        return (RequireName(args, action, nameWhat, context), null);
    }

    private static Species ParseSpecies(string? text) => ParseName(text, "--species", MapSpecies, Species.Human);

    /// <summary>The names of the flags of <see cref="AgeGenderFlags"/> that --age-gender takes (all but None).</summary>
    private static IEnumerable<AgeGenderFlags> AgeGenderNames() =>
        Enum.GetValues<AgeGenderFlags>().Where(f => f != AgeGenderFlags.None);

    private static AgeGenderFlags ParseAgeGender(string? text)
    {
        if (text is null)
            return DefaultAgeGender;
        var flags = AgeGenderFlags.None;
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
            flags |= ParseName(part, "--age-gender", AgeGenderNames().ToArray(), AgeGenderFlags.None);
        return flags;
    }

    /// <summary>The value of <paramref name="allowed"/> whose name is <paramref name="text"/> in any letter case, or
    /// <paramref name="fallback"/> when the option is not given.</summary>
    private static T ParseName<T>(string? text, string option, IReadOnlyList<T> allowed, T fallback)
        where T : struct, Enum
    {
        if (text is null)
            return fallback;
        foreach (var value in allowed)
        {
            if (string.Equals(value.ToString(), text, StringComparison.OrdinalIgnoreCase))
                return value;
        }
        throw new UsageException($"{option}: '{Printable(text)}' is not a name of {string.Join(", ", allowed)}");
    }

    private static async Task<ObjMesh> ReadObjAsync(string path, CliContext context)
    {
        var file = await ReadMeshFileAsync(path, context).ConfigureAwait(false);
        return file.Obj ?? throw new CliException($"{path} is an MS3D file, and 'morph dmap' reads OBJ files only");
    }

    // ---- bonedelta ----

    private static async Task<int> BoneDeltaAsync(ParsedArgs args, CliContext context, PackageSources sources)
    {
        var p = args.Positionals;
        if (p.Count != 2)
            throw new UsageException("'morph bonedelta' needs <edits.json> (--name <name> | --key <key>) --output <new.package>");
        var (name, key) = NameOrKey(args, "bonedelta", "a BOND", BondBlock.TypeId, "BOND", context);
        string output = RequireOutput(args, "bonedelta", "--package");
        string? package = args.Get("--package");
        // The defaults are the ones of MorphMaker: radians and global space (see the file header).
        var unit = (args.Get("--unit") ?? "radians").ToLowerInvariant() switch
        {
            "radians" => BoneAngleUnit.Radians,
            "degrees" => BoneAngleUnit.Degrees,
            _ => throw new UsageException($"--unit must be degrees or radians: '{Printable(args.Get("--unit")!)}'"),
        };
        var space = (args.Get("--space") ?? "global").ToLowerInvariant() switch
        {
            "global" => BoneSpace.Global,
            "local" => BoneSpace.Local,
            _ => throw new UsageException($"--space must be local or global: '{Printable(args.Get("--space")!)}'"),
        };
        string? rigName = args.Get("--rig");
        if (space == BoneSpace.Global && rigName is null)
            throw new UsageException("--space global (the default, as in TS4 MorphMaker) needs --rig <name|key>, the rig whose bone rotations turn the values; or give --space local");
        if (space == BoneSpace.Local && rigName is not null)
            throw new UsageException("--rig is for --space global: local space reads no rig");
        var rigRef = CheckRigOptions(args, rigName);
        var held = await CheckBuildOutputAsync(output, package, [p[1]], args, context, sources).ConfigureAwait(false);
        PackageSearch.CheckListPaths(args, "--rigs");

        var edits = await MorphBoneFile.ReadAsync(p[1], context).ConfigureAwait(false);
        RigResource? rig = null;
        if (rigRef is not null)
        {
            rig = await FindRigAsync(rigRef, output, args, context, sources).ConfigureAwait(false);
            var hashes = rig.Bones.Select(b => b.Hash).ToHashSet();
            foreach (var edit in edits.Where(e => !hashes.Contains(e.Edit.BoneHash)))
                context.Warn($"{edit.Label}: the rig {rigRef.Label} has no such bone, so the values are not turned (no rotation)");
        }

        List<SlotAdjustment> adjustments = [];
        foreach (var edit in edits)
        {
            try
            {
                adjustments.Add(BoneDeltaBuilder.ToAdjustment(edit.Edit, unit, space, rig));
            }
            catch (Exception ex) when (ex is MorphBuildException or ArgumentException)
            {
                throw new CliException($"{p[1]}: {edit.Label}: {LibraryText(ex, context)}");
            }
        }
        RcolResource bond;
        try
        {
            bond = key is { } given ? BoneDeltaBuilder.Build(given, adjustments) : BoneDeltaBuilder.Build(name!, adjustments);
        }
        catch (ArgumentException ex)
        {
            throw new CliException(LibraryText(ex, context));
        }

        await SaveAsync(package, held, output, [(bond.Key, bond.Data)], context).ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {KeyFormat.Compact(bond.Key)}, {adjustments.Count} adjustments"));
        return ExitCodes.Success;
    }

    // ---- shared ----

    /// <summary>--name, checked by the rule of a morph name (<see cref="MorphNames.Check"/>).</summary>
    private static string RequireName(ParsedArgs args, string action, string what, CliContext context)
    {
        string name = args.Get("--name") ?? throw new UsageException($"'morph {action}' needs --name <name>");
        try
        {
            MorphNames.Check(name, what, "name");
        }
        catch (ArgumentException ex)
        {
            throw new UsageException("--name: " + LibraryText(ex, context));
        }
        return name;
    }

    private static string RequireOutput(ParsedArgs args, string action, string source) =>
        args.Get("--output")
        ?? throw new UsageException($"'morph {action}' needs --output <new.package>: it never changes {source}");

    /// <summary>The checks of an output package that is a copy of <paramref name="package"/>: it is none of the
    /// inputs, and it can be written with two temporary names, one on the other (the copy of the package beside the
    /// output, and the file that the save of that copy writes beside it).</summary>
    private static void CheckCopyOutput(string output, string package, IReadOnlyList<string> inputs, ParsedArgs args,
        CliContext context, PackageSources sources)
    {
        PackageSearch.CheckOutputNotRead(output, [package, .. inputs], args, sources);
        OutputFiles.CheckOutput(output, args, context, temporaryNames: 2);
    }

    /// <summary>
    /// The checks of the output of a builder, before any mesh or bone file is read: the output is none of the input
    /// files, and it can be written (a copy of <paramref name="package"/>, or a new package with one temporary name).
    /// <paramref name="package"/> is opened here, so that a file that is no valid package stops the run before the
    /// build. Returns the keys that it holds, or null without <paramref name="package"/>.
    /// </summary>
    private static async Task<HashSet<ResourceKey>?> CheckBuildOutputAsync(string output, string? package,
        IReadOnlyList<string> inputs, ParsedArgs args, CliContext context, PackageSources sources)
    {
        if (package is null)
        {
            OutputFiles.CheckOutput(output, args, context, temporaryNames: 1);
            PackageSearch.CheckOutputNotRead(output, inputs, args, sources);
            return null;
        }
        CheckCopyOutput(output, package, inputs, args, context, sources);
        await using var opened = await PackageFiles.OpenReadAsync(package, context.CancellationToken).ConfigureAwait(false);
        return [.. opened.FindAll(_ => true).Select(e => e.Key)];
    }

    /// <summary>
    /// Writes the new resources: into a copy of <paramref name="package"/> (a resource with the key of an entry takes
    /// its place, with a note; <paramref name="held"/> holds the keys of the package), or into a new package that
    /// holds them only. Each new entry is ZLIB-compressed.
    /// </summary>
    private static async Task SaveAsync(string? package, HashSet<ResourceKey>? held, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, CliContext context)
    {
        if (package is null)
        {
            // The path of 'pack' for a package made from nothing: a temporary file beside the output, renamed.
            using var created = DbpfPackage.CreateNew();
            foreach (var (key, data) in resources)
                created.SetCompression(created.AddResource(key, data)!, PackageFiles.ZlibCompression);
            await PackCommand.SaveAtomicallyAsync(created, output, context.CancellationToken, () =>
            {
                context.BeforeOutputRename?.Invoke(output);
                // A cancel that came during the write stops the run here, before the output is replaced.
                context.CancellationToken.ThrowIfCancellationRequested();
            }).ConfigureAwait(false);
            return;
        }

        await WriteCopyAsync(package, output, resources, context).ConfigureAwait(false);
        foreach (var key in resources.Select(r => r.Key).Where(held!.Contains))
            context.Note($"{package} holds {KeyFormat.Compact(key)} already; the output holds the new resource in its place");
    }

    /// <summary>The copy of <paramref name="package"/> with the resources (<see cref="PackageFiles.WriteCopyWithResourcesAsync"/>).</summary>
    private static Task WriteCopyAsync(string package, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, CliContext context) =>
        PackageFiles.WriteCopyWithResourcesAsync(package, output, resources, [], context.CancellationToken,
            context.BeforeOutputRename is { } seam ? () => seam(output) : null);

    /// <summary>--rigs is read only with --rig. Returns the rig of --rig (a name or a key,
    /// <see cref="PackageSearch.ParseRig"/>), or null without it.</summary>
    /// <exception cref="UsageException">--rigs is given without --rig, or --rig is empty or a key of another type.</exception>
    private static RigRef? CheckRigOptions(ParsedArgs args, string? rigName)
    {
        if (args.Get("--rigs") is not null && rigName is null)
            throw new UsageException("--rigs is read only with --rig: no rig is read");
        if (rigName is null)
            return null;
        if (string.IsNullOrWhiteSpace(rigName))
            throw new UsageException("--rig is empty");
        return PackageSearch.ParseRig(rigName);
    }

    /// <summary>
    /// The rig: from each --rigs path, else from the game install, by the search that 'blender' uses
    /// (<see cref="PackageSearch.FindRigAsync"/>), with its notes, warnings and errors. Then refuses an output that is
    /// a package that the search could read (with --force it would replace a package of the game or of --rigs), and
    /// reads the rig by the rule of the library (<see cref="PackageSearch.ReadRig"/>).
    /// </summary>
    private static async Task<RigResource> FindRigAsync(RigRef rig, string output, ParsedArgs args, CliContext context,
        PackageSources sources)
    {
        var (from, data, place) = await PackageSearch.FindRigAsync(rig, [], args, context, sources).ConfigureAwait(false);
        PackageSearch.CheckOutputNotRead(output, [from], args, sources);
        return PackageSearch.ReadRig(rig, from, data, place, context);
    }

    /// <summary>A whole number from 0 to <see cref="int.MaxValue"/>, or <paramref name="fallback"/> when the option is
    /// not given.</summary>
    private static int ParseWholeNumber(string? text, string option, int fallback)
    {
        if (text is null)
            return fallback;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            throw new UsageException($"{option} must be a whole number from 0 to {int.MaxValue}: '{Printable(text)}'");
        return value;
    }

    /// <summary>The message of a library exception, redacted, without the "(Parameter 'x')" that .NET adds to the
    /// message of an <see cref="ArgumentException"/>. Its control characters are escaped where the line is written
    /// (<see cref="CliContext.OneLine"/>).</summary>
    private static string LibraryText(Exception ex, CliContext context) =>
        StripParameter(context.Redactor.Redact(ex.Message), (ex as ArgumentException)?.ParamName);

    private static string StripParameter(string text, string? paramName)
    {
        if (paramName is null)
            return text;
        string suffix = $" (Parameter '{paramName}')";
        return text.EndsWith(suffix, StringComparison.Ordinal) ? text[..^suffix.Length] : text;
    }
}
