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
//   the .grannyrig files that it ships (TS4Tools ships no game data, DECISIONS.md D-0027). MorphMaker also reads a
//   loose RIG file (CustomRig_button_Click, MakeBoneDelta.cs lines 41-71). The command reads a rig from a package
//   only, because the search of 'blender' reads packages: put a loose rig file into a package with 'pack', and give
//   its key to --rig.
// - The output follows the rules of the other commands of the tool: --output has no default, an existing output needs
//   --force, and an output that is an input is refused. MorphMaker proposes a file name in its save dialog (for
//   example S4_067CAA11_00000000_<instance>_<name>, MakeBGEO.cs line 323 and MakeBoneDelta.cs line 291), and the
//   dialog asks before it replaces a file (OverwritePrompt, Form1.cs line 420 and the other Write methods).
// - export-mesh names the groups TS4Mesh_lod0 to TS4Mesh_lod3, where MorphMaker names the head groups TS4Head_lod0 to
//   TS4Head_lod3 (MakeBGEO.cs lines 109 and 115), because the command exports any GEOM, not only a head. The names
//   keep the LOD in them, so that the reader of a mesh file (MorphMeshImporter) sorts the groups by their LOD.
// - bonedelta has no default rig. The form starts with the adult rig chosen (MakeBoneDelta.cs line 36
//   "currentRig = GetTS4Rig(Species.Human, AgeGender.Adult)", Form1.cs lines 212-213 select the first item of the list
//   of rigs and load its bones), so a form user in global space chooses no rig. The command needs --rig for global
//   space. Reason: the 13 rig files of MorphMaker are game data, which TS4Tools never copies or ships, and the rig of a
//   species and an age comes from the game install of the user (DECISIONS.md D-0028, docs/licensing.md "TS4
//   MorphMaker"). So the tool has no rig of its own to choose, and the user names the rig (--rig) and where to find it
//   (--rigs, or the game install).
// - export-mesh --uv-set takes any whole number from 0 (MorphCommandLine.ParseWholeNumber). The form offers UV0 and UV1
//   only (Form1.Designer.cs lines 1349-1365), and MakeBGEO.cs lines 108 and 114 pass 0 or 1. For a GEOM that has no
//   such UV set the export stops (exit 1) with a message of the library that names the GEOM and the group and gives
//   the UV sets that the GEOM has (for example "has no UV set with the index 2: its 2 UV sets have the indices 0 to
//   1"). MorphMaker tests a set with GEOM.hasUVset (GEOM.cs lines 542-545).
// - export-mesh needs --rig for an MS3D file. The form takes the rig from the age that its list of head meshes gives
//   (MakeBGEO.cs line 108: SelectRig(age)), from the rigs that it ships. The command exports any GEOM of a package and
//   ships no rig (the difference about the default rig above), so the user names the rig.
// - export-mesh writes the vertex IDs of the GEOMs into an OBJ file by default, and --no-vertex-ids leaves them out. The
//   form has no such choice: its head export always writes them (MakeBGEO.cs line 114, the argument true) and its body
//   export never (MakeDMAP.cs line 106, the argument false). A GEOM with no vertex IDs gets a note and a file with no
//   #vid lines.
// - add-ids reads GEOM resources of a package by their keys. The form reads one loose GEOM file at a time, asks for its
//   start number, and shows the last ID that it used (NumberGEOM_button_Click, MakeBGEO.cs lines 340-366). With several
//   keys the command numbers them in the order of the command line, and each GEOM starts after the last ID of the GEOM
//   before it.
// - add-ids refuses a negative --start (MorphCommandLine.ParseAddIds gives the reason).
// - --name has only printable ASCII characters (MorphNames gives the reason: the hash of MorphMaker does not keep a
//   character above U+007F). MorphMaker refuses only a name that is empty or a space.
// - A mesh file has at most 512 MiB (MaxMeshFileBytes), and MorphBoneFile states the limits of the bone file.
//   MorphMaker has no limit. The command reads the whole file into memory.
// - bgeo offers --mirror. The code of MorphMaker reads its mirror box (MakeBGEO.cs line 238), but the form hides the
//   box (Form1.Designer.cs line 1150), so a MorphMaker user cannot turn it on. The command offers it because the code
//   of MorphMaker implements it, and the default is off, as the box is.
// - dmap --age-gender takes each flag of AgeGenderFlags on its own (Baby, Teen, YoungAdult, Adult, Elder, ...). The
//   form has the boxes Infant, Toddler, Child, Adult (the four ages Teen to Elder at once), Male and Female
//   (MakeDMAP.cs lines 338-345), so it cannot make a map for one of the four ages or for Baby. The map stores the
//   flags, and the command gives them as the library takes them.
// - bonedelta reads one --unit and one --space for all bones of the file. In MorphMaker the user can switch the radio
//   buttons between two bones (MakeBoneDelta.cs lines 377-428 show the values again in the new unit or space), and
//   SaveBone (lines 215-264) reads the buttons when it saves each bone, so one BOND can hold bones that were entered
//   in two spaces. A file states its values in one unit and one space, as the form shows them at one time.
// - bonedelta makes a new BOND from the file at each run. MorphMaker can also open a BOND file and change its
//   adjustments (BOND_File_button_Click, MakeBoneDelta.cs lines 92-130), and it asks before it starts a new BOND or
//   deletes an adjustment (lines 75-79 and 147). The file holds every value, so a change is an edit of the file and
//   a new run, and a run asks nothing.
//
// The defaults are the initial states of the controls of the MorphMaker form, with one exception: bonedelta has no
// default rig (see the difference above). Each default below names the control:
// - dmap --size: final (DMapBodyPart_radioButton, the button "Final, Full Quality" of Form1.Designer.cs line 778, is
//   checked, line 771).
// - dmap --no-compress: compress is the default (CompressDMap_checkBox is checked, Form1.Designer.cs line 795).
// - dmap --no-robe-copy-of-skin: the robe is a copy of the skin by default (DMapCopySkin_checkBox is checked,
//   Form1.Designer.cs line 745). The box is disabled when robe meshes are given (MakeDMAP.cs line 197), so the flag
//   is refused with --robe-base.
// - dmap --ignore-normals: off (NoNormalsDmap_checkBox is not checked, Form1.Designer.cs lines 732-740).
// - dmap --species: Human (DmapHuman_RadioButton is checked, Form1.Designer.cs line 879).
// - dmap --age-gender: teen, young adult, adult, elder and female for Human (Form1.cs lines 182-183 check the boxes
//   "Adult" and "Female", and the box "Adult" gives the four ages, MakeDMAP.cs line 342). For another species, the
//   same four ages with male and female: a species button runs Set_DMapSpecies (MakeDMAP.cs lines 224-244), which
//   unchecks and disables Infant and Toddler and checks Male and Female. So for another species than Human,
//   --age-gender with Infant or Toddler is a usage error (MorphCommandLine.ParseAgeGender).
// - dmap --physique: Ignore (Form1.cs line 184 selects item 9 of the list of Physiques).
// - bgeo --mirror and --ignore-normals: off (BGEOmirror_checkBox and NoNormalsBGEO_checkBox are not checked,
//   Form1.Designer.cs lines 1138-1150 and 1213-1221; the mirror box is also hidden, line 1150).
// - bonedelta --unit: radians (BONDRadians_radioButton is checked, Form1.Designer.cs line 1622).
// - bonedelta --space: global (BONDGlobal_radioButton is checked, Form1.Designer.cs line 1656). The form also has a
//   default rig, and the command has none, so a run in global space needs --rig (the difference above). --space local
//   reads no rig.
// - export-mesh --uv-set: 0 (HeadMeshUV0_radioButton is checked, Form1.Designer.cs line 1349).
// - add-ids --start: 0 (GetIDStartNumber.Designer.cs line 43).

using TS4Tools.FileTable;
using TS4Tools.IO;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using static TS4Tools.Cli.Commands.MorphCommandLine;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools morph &lt;action&gt; ...</c>: make CAS morphs. The first phase, which parses the command line,
/// is <see cref="MorphCommandLine"/> (MorphCommandLine.cs).</summary>
internal static class MorphCommand
{
    /// <summary>The largest mesh file that the command reads (512 MiB). A body mesh of the game is a few MiB. Planned
    /// difference from legacy: MorphMaker reads a mesh file of any size (see the file header).</summary>
    private const long MaxMeshFileBytes = 512L * 1024 * 1024;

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
              warning and no rotation. A rotation is stored in the form of the game files,
              (x, y, z, w - 1) of the unit quaternion, and not as the unit quaternion that
              TS4 MorphMaker stores, with W 0 when none of X, Y and Z is above 0
              (docs/agent-guide.md, "morph", "Differences from MorphMaker").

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
        folder is not refused: give the output a scratch path. With --package, the output is a
        copy of that package with the new resources added, or put in the place of the entry
        with the same key. When the package holds more than one entry with that key, the output
        holds only the new one. A note says so, with the count of entries when it is more than
        one. add-ids does the same for a GEOM key that <package> holds more than once: it
        numbers the first entry. Without --package, the output holds the new resources only.
        The output is written under a temporary name beside it and renamed, so a run that fails
        or is cancelled writes no file. The last line on stdout is 'Wrote <output>: ...' with the keys of the new
        resources.

        Defaults are the settings of TS4 MorphMaker when it starts, with one exception: the
        form starts with a rig chosen and bonedelta has none, so the default global space
        needs --rig. The default of dmap --age-gender follows the species, as the form of TS4
        MorphMaker does.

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
          --species <species>   dmap: {{string.Join(", ", DeformerMapBuilder.MapSpecies)}} (default Human).
          --age-gender <f>[,..] dmap: any of Baby, Toddler, Child, Teen, YoungAdult, Adult,
                                Elder, Infant, Male, Female (default
                                Teen,YoungAdult,Adult,Elder,Female for Human, and
                                Teen,YoungAdult,Adult,Elder,Male,Female for the others).
                                Infant and Toddler are for Human only.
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
        Tests in the game (2027-01-01, macOS) showed a blend geometry, a pair of deformer maps
        and two bone deltas (scales, and a rotation) that this command made under keys of game
        files. A third test showed a bone delta under a new key: a Sim modifier under a new
        key names it, and the chin slider of the game names that modifier. No blend geometry
        and no deformer map under a new key was seen in the game, and no MS3D file that it
        wrote was opened in MilkShape 3D.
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

    /// <summary>
    /// Runs an action in two phases, in this order. The first phase (<see cref="MorphCommandLine.Parse"/>, in
    /// MorphCommandLine.cs)
    /// checks the whole command line and touches no file, so that a usage error (exit 2) is never hidden by an output
    /// that exists, a folder that is missing or a file that does not read. The second phase (the Run methods) starts
    /// with the checks of the file system (<see cref="CheckRunOutput"/>) and then reads the files.
    /// </summary>
    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        // A message of the library and of the bone file quotes at most 40 chars of a name from a file or the command
        // line (TS4Tools.Morphs.Meshes.MessageText.Quote). The redactor must see the name before that cut, because it
        // finds a folder only as a whole. The filter holds for both phases.
        using var quoteFilter = TS4Tools.Morphs.Meshes.MessageText.UseQuoteFilter(context.Redactor.Redact);

        // Phase 1: the command line. No file system.
        var request = MorphCommandLine.Parse(args, context);

        // Phase 2: the run. The first use of the file system is here.
        var sources = new PackageSources(context.FindGame ?? GameInstallLocator.Find, context);
        return request switch
        {
            ExportMeshRequest r => await RunExportMeshAsync(r, args, context, sources).ConfigureAwait(false),
            AddIdsRequest r => await RunAddIdsAsync(r, args, context, sources).ConfigureAwait(false),
            BlendGeometryRequest r => await RunBlendGeometryAsync(r, args, context, sources).ConfigureAwait(false),
            DeformerMapRequest r => await RunDeformerMapAsync(r, args, context, sources).ConfigureAwait(false),
            BoneDeltaRequest r => await RunBoneDeltaAsync(r, args, context, sources).ConfigureAwait(false),
            _ => throw new InvalidOperationException($"no run for {request.GetType().Name}"),
        };
    }

    /// <summary>
    /// The first checks of the second phase, in this order: each --rigs path exists (exit 1), the output is none of
    /// the files that the run reads (a usage error, exit 2, also with --force: it needs the file system, because it
    /// compares the files), and the output can be written (<see cref="OutputFiles.CheckOutput"/>, exit 1).
    /// <paramref name="temporaryNames"/> is 1 for a new file and 2 for a copy of a package (the copy beside the output,
    /// and the file that the save of that copy writes beside it).
    /// </summary>
    private static void CheckRunOutput(string output, IReadOnlyList<string> inputs, int temporaryNames, ParsedArgs args,
        CliContext context, PackageSources sources)
    {
        PackageSearch.CheckListPaths(args, "--rigs");
        PackageSearch.CheckOutputNotRead(output, inputs, args, sources);
        OutputFiles.CheckOutput(output, args, context, temporaryNames);
    }

    // ---- export-mesh ----

    private static async Task<int> RunExportMeshAsync(ExportMeshRequest r, ParsedArgs args, CliContext context,
        PackageSources sources)
    {
        CheckRunOutput(r.Output, [r.Package], 1, args, context, sources);

        var groups = await ReadGroupsAsync(r.Package, r.GroupKeys, r.Names, context).ConfigureAwait(false);
        string summary;
        Func<Stream, CancellationToken, Task> write;
        string? note = null;
        if (r.Ms3d)
        {
            var rigResource = await FindRigAsync(r.Rig!, r.Output, args, context, sources).ConfigureAwait(false);
            Ms3dModel model;
            try
            {
                model = GeomMeshExporter.ToMs3d(groups, rigResource, r.UvSet);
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
            bool ids = r.VertexIds;
            string? missing = ids ? FirstGroupWithoutIds(groups, r.GroupKeys) : null;
            if (missing is not null)
                ids = false;
            ObjMesh obj;
            try
            {
                obj = GeomMeshExporter.ToObj(groups, r.UvSet, ids);
            }
            catch (ArgumentException ex)
            {
                throw new CliException(LibraryText(ex, context));
            }
            if (missing is not null)
            {
                note =
                    $"{missing} has no vertex IDs, so the OBJ file has no #vid lines; 'morph bgeo' needs them in the base mesh: number the GEOMs with 'morph add-ids' first (--no-vertex-ids leaves out this note)";
            }
            int triangles = obj.Groups.Sum(g => g.Faces.Count);
            summary = string.Create(CultureInfo.InvariantCulture,
                $"{obj.Groups.Count} groups, {obj.Positions.Count} vertices, {triangles} triangles, {(ids ? "with" : "no")} vertex IDs");
            write = (stream, ct) => ObjWriter.WriteAsync(obj, stream, ct);
        }

        await WriteFileAsync(r.Output, write, context).ConfigureAwait(false);
        // After the write, as the other notes of 'morph': the note comes only when the file exists.
        if (note is not null)
            context.Note(note);
        context.Out.WriteLine($"Wrote {r.Output}: {summary}");
        return ExitCodes.Success;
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
    /// GEOM chunk. It is the first entry with the key in index order (<see cref="DbpfPackage.Find(ResourceKey)"/>).</summary>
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

    private static async Task<int> RunAddIdsAsync(AddIdsRequest r, ParsedArgs args, CliContext context, PackageSources sources)
    {
        var ct = context.CancellationToken;
        CheckRunOutput(r.Output, [r.Package], 2, args, context, sources);

        List<(ResourceKey Key, RcolResource Resource)> geoms = [];
        Dictionary<ResourceKey, int> entries;
        await using (var opened = await PackageFiles.OpenReadAsync(r.Package, ct).ConfigureAwait(false))
        {
            foreach (var key in r.Keys)
                geoms.Add((key, await ReadGeomAsync(opened, r.Package, key, context).ConfigureAwait(false)));
            entries = EntryCounts(opened, r.Keys);
        }
        // Every state is checked before the first GEOM is numbered, so that a refused GEOM stops the run with no change.
        foreach (var (key, resource) in geoms)
        {
            var geom = (GeomBlock)resource.Chunks[0].Block;
            if (!GeomVertexIdStates.CanNumber(geom.GetVertexIdState()))
                throw new CliException($"GEOM {KeyFormat.Compact(key)}: {geom.DescribeVertexIdState()}");
        }

        int next = r.Start;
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

        await WriteCopyAsync(r.Package, r.Output, resources, context).ConfigureAwait(false);
        // A GEOM key that the package holds more than once: the GEOM that was numbered is the first entry (ReadGeomAsync),
        // and the output holds it as the one entry under the key (WriteCopyAsync).
        foreach (var (key, count) in entries.Where(e => e.Value > 1).OrderBy(e => r.Keys.IndexOf(e.Key)))
        {
            context.Note(string.Create(CultureInfo.InvariantCulture,
                $"{r.Package} holds {count} entries under {KeyFormat.Compact(key)}; the numbered GEOM comes from the first of them in index order, and the output holds it in their place, as one entry"));
        }
        foreach (var line in lines)
            context.Out.WriteLine(line);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {r.Output}: {geoms.Count} GEOMs numbered, next free ID {next}"));
        return ExitCodes.Success;
    }

    // ---- bgeo ----

    private static async Task<int> RunBlendGeometryAsync(BlendGeometryRequest r, ParsedArgs args, CliContext context,
        PackageSources sources)
    {
        var held = await CheckBuildOutputAsync(r.Output, r.Package, [r.BaseMesh, r.MorphMesh], args, context, sources)
            .ConfigureAwait(false);

        var baseMesh = ToMorphMesh(await ReadMeshFileAsync(r.BaseMesh, context).ConfigureAwait(false), context);
        var morphMesh = ToMorphMesh(await ReadMeshFileAsync(r.MorphMesh, context).ConfigureAwait(false), context);
        var options = (r.Key is { } given ? new BlendGeometryBuildOptions(given) : new BlendGeometryBuildOptions(r.Name!)) with
        {
            MirrorRightToLeft = r.Mirror,
            IgnoreNormals = r.IgnoreNormals,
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

        await SaveAsync(r.Package, held, r.Output, [(bgeo.Key, bgeo.Data)], context).ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {r.Output}: {KeyFormat.Compact(bgeo.Key)}, {baseMesh.Groups.Count} LODs, {bgeo.Vectors.Count} vectors"));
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

    private static async Task<int> RunDeformerMapAsync(DeformerMapRequest r, ParsedArgs args, CliContext context,
        PackageSources sources)
    {
        List<string> inputs = [r.BaseObj, r.MorphObj];
        if (r.RobeBase is not null)
            inputs.AddRange([r.RobeBase, r.RobeMorph!]);
        var held = await CheckBuildOutputAsync(r.Output, r.Package, inputs, args, context, sources).ConfigureAwait(false);

        var options = new DeformerMapBuildOptions
        {
            SkinBase = await ReadObjAsync(r.BaseObj, context).ConfigureAwait(false),
            SkinMorph = await ReadObjAsync(r.MorphObj, context).ConfigureAwait(false),
            RobeBase = r.RobeBase is null ? null : await ReadObjAsync(r.RobeBase, context).ConfigureAwait(false),
            RobeMorph = r.RobeMorph is null ? null : await ReadObjAsync(r.RobeMorph, context).ConfigureAwait(false),
            Species = r.Species,
            AgeGender = r.AgeGender,
            Physique = r.Physique,
            Size = r.Size,
            RobeIsCopyOfSkin = r.RobeIsCopyOfSkin,
            IgnoreNormals = r.IgnoreNormals,
            Compress = r.Compress,
            ShapeKey = r.ShapeKey,
            NormalsKey = r.NormalsKey,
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

        await SaveAsync(r.Package, held, r.Output, [(r.ShapeKey, maps.Shape.Data), (r.NormalsKey, maps.Normals.Data)], context)
            .ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {r.Output}: {KeyFormat.Compact(r.ShapeKey)} (shape), {KeyFormat.Compact(r.NormalsKey)} (normals), {r.Species}, {r.Size.ToString().ToLowerInvariant()} size"));
        return ExitCodes.Success;
    }

    private static async Task<ObjMesh> ReadObjAsync(string path, CliContext context)
    {
        var file = await ReadMeshFileAsync(path, context).ConfigureAwait(false);
        return file.Obj ?? throw new CliException($"{path} is an MS3D file, and 'morph dmap' reads OBJ files only");
    }

    // ---- bonedelta ----

    private static async Task<int> RunBoneDeltaAsync(BoneDeltaRequest r, ParsedArgs args, CliContext context,
        PackageSources sources)
    {
        var held = await CheckBuildOutputAsync(r.Output, r.Package, [r.Edits], args, context, sources).ConfigureAwait(false);

        var edits = await MorphBoneFile.ReadAsync(r.Edits, context).ConfigureAwait(false);
        RigResource? rig = null;
        if (r.Rig is not null)
        {
            rig = await FindRigAsync(r.Rig, r.Output, args, context, sources).ConfigureAwait(false);
            var hashes = rig.Bones.Select(b => b.Hash).ToHashSet();
            foreach (var edit in edits.Where(e => !hashes.Contains(e.Edit.BoneHash)))
                context.Warn($"{edit.Label}: the rig {r.Rig.Label} has no such bone, so the values are not turned (no rotation)");
        }

        List<SlotAdjustment> adjustments = [];
        foreach (var edit in edits)
        {
            try
            {
                adjustments.Add(BoneDeltaBuilder.ToAdjustment(edit.Edit, r.Unit, r.Space, rig));
            }
            catch (Exception ex) when (ex is MorphBuildException or ArgumentException)
            {
                throw new CliException($"{r.Edits}: {edit.Label}: {LibraryText(ex, context)}");
            }
        }
        RcolResource bond;
        try
        {
            bond = r.Key is { } given ? BoneDeltaBuilder.Build(given, adjustments) : BoneDeltaBuilder.Build(r.Name!, adjustments);
        }
        catch (ArgumentException ex)
        {
            throw new CliException(LibraryText(ex, context));
        }

        await SaveAsync(r.Package, held, r.Output, [(bond.Key, bond.Data)], context).ConfigureAwait(false);
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {r.Output}: {KeyFormat.Compact(bond.Key)}, {adjustments.Count} adjustments"));
        return ExitCodes.Success;
    }

    // ---- shared ----

    /// <summary>
    /// The checks of the output of a builder, before any mesh or bone file is read (<see cref="CheckRunOutput"/>: a
    /// copy of <paramref name="package"/>, or a new package). <paramref name="package"/> is opened here, so that a
    /// file that is no valid package stops the run before the build. Returns the number of entries of the package
    /// under each key, or null without <paramref name="package"/>.
    /// </summary>
    private static async Task<Dictionary<ResourceKey, int>?> CheckBuildOutputAsync(string output, string? package,
        IReadOnlyList<string> inputs, ParsedArgs args, CliContext context, PackageSources sources)
    {
        if (package is null)
        {
            CheckRunOutput(output, inputs, 1, args, context, sources);
            return null;
        }
        CheckRunOutput(output, [package, .. inputs], 2, args, context, sources);
        await using var opened = await PackageFiles.OpenReadAsync(package, context.CancellationToken).ConfigureAwait(false);
        return EntryCounts(opened, null);
    }

    /// <summary>The number of entries under each key of <paramref name="package"/> (of <paramref name="keys"/> only,
    /// when it is not null). A package can hold two entries with one key.</summary>
    private static Dictionary<ResourceKey, int> EntryCounts(DbpfPackage package, IReadOnlyCollection<ResourceKey>? keys)
    {
        var counts = new Dictionary<ResourceKey, int>();
        foreach (var entry in package.FindAll(e => keys is null || keys.Contains(e.Key)))
            counts[entry.Key] = counts.GetValueOrDefault(entry.Key) + 1;
        return counts;
    }

    /// <summary>
    /// Writes the new resources: into a copy of <paramref name="package"/>, or into a new package that holds them
    /// only. In a copy, a resource with the key of an entry takes its place, and the other entries with that key are
    /// removed, so that the output holds one entry under each new key; a note says so (<paramref name="held"/> holds
    /// the number of entries of the package under each key). Each new entry is ZLIB-compressed.
    /// </summary>
    private static async Task SaveAsync(string? package, Dictionary<ResourceKey, int>? held, string output,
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
        foreach (var key in resources.Select(r => r.Key))
        {
            int count = held!.GetValueOrDefault(key);
            if (count == 1)
                context.Note($"{package} holds {KeyFormat.Compact(key)} already; the output holds the new resource in its place");
            else if (count > 1)
                context.Note(string.Create(CultureInfo.InvariantCulture,
                    $"{package} holds {count} entries under {KeyFormat.Compact(key)}; the output holds the new resource in their place, as one entry"));
        }
    }

    /// <summary>The copy of <paramref name="package"/> with the resources, one entry under each key of them
    /// (<see cref="PackageFiles.WriteCopyWithResourcesAsync"/> with <c>oneEntryPerKey</c>).</summary>
    private static Task WriteCopyAsync(string package, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, CliContext context) =>
        PackageFiles.WriteCopyWithResourcesAsync(package, output, resources, [], context.CancellationToken,
            context.BeforeOutputRename is { } seam ? () => seam(output) : null, oneEntryPerKey: true);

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
}
