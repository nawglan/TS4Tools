// No legacy equivalent: TS4 MorphMaker (legacy_references/TS4MorphMaker/) is a WinForms program with no command line.
// This file holds the first phase of 'morph': MorphCommandLine parses and checks the whole command line of an action
// and touches no file, so that a usage error (exit 2) comes before every check of the file system. The second phase,
// the run, is MorphCommand in MorphCommand.cs (with the command spec, the option table of each action and the Run
// methods). The file header of MorphCommand.cs lists each default and each planned difference from legacy with its
// MorphMaker source. The code of a default or a difference of this phase carries a citation here too: the constants of
// the age and gender defaults, and a "Source:" comment at the place of the default of --species, --physique, --size,
// --unit, --space, --uv-set and --start.
//
// Rule of this file: no code here looks at a file or a folder of the command line (File, Directory, FileStream,
// OutputFiles, PackageFiles, DbpfPackage, FileIdentity, LimitedFile, PackageSearch.CheckListPaths, an await). The text
// of a library message goes through the path redactor of the context (LibraryText), as every line of stderr does.
// MorphCommandLine is a class of its own, not a part of MorphCommand, so that each call into MorphCommand names the
// class. MorphUsageOrderTests checks the rule on the text of this file (no 'partial', no 'using static', each call on
// a list of calls that were read), and checks the order on a table of command lines.

using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using MessageText = TS4Tools.Wrappers.MessageText;

namespace TS4Tools.Cli.Commands;

/// <summary>The first phase of <c>ts4tools morph</c>: the command line of an action, parsed and checked, with no file
/// system (see the file header). <see cref="MorphCommand.RunAsync"/> runs the result.</summary>
internal static class MorphCommandLine
{
    /// <summary>The group names of an export with no --names, one for each LOD, in the form that
    /// <see cref="MorphMeshImporter.FromObj"/> sorts by.</summary>
    internal static readonly string[] DefaultGroupNames = ["TS4Mesh_lod0", "TS4Mesh_lod1", "TS4Mesh_lod2", "TS4Mesh_lod3"];

    /// <summary>The default ages and genders of a human deformer map: the initial state of the form.</summary>
    /// <remarks>Source: legacy_references/TS4MorphMaker/src/Form1.cs lines 182-183 check the boxes "Adult" and
    /// "Female", and MakeDMAP.cs line 342 gives the box "Adult" the four ages Teen, YoungAdult, Adult and
    /// Elder.</remarks>
    internal const AgeGenderFlags DefaultAgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult
        | AgeGenderFlags.Elder | AgeGenderFlags.Female;

    /// <summary>The default ages and genders of a deformer map of another species than Human.</summary>
    /// <remarks>Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 224-244 (Set_DMapSpecies, which each
    /// species button runs, lines 200-222): for a species other than Human it unchecks Infant and Toddler and checks
    /// Male and Female. The age boxes keep their initial state (Adult, <see cref="DefaultAgeGender"/>), so the form
    /// then gives Teen, YoungAdult, Adult, Elder, Male and Female.</remarks>
    internal const AgeGenderFlags DefaultAnimalAgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult
        | AgeGenderFlags.Adult | AgeGenderFlags.Elder | AgeGenderFlags.Male | AgeGenderFlags.Female;

    /// <summary>The command line of one action, parsed and checked. Made by <see cref="Parse"/>, which touches no
    /// file.</summary>
    internal abstract record Request;

    /// <summary>export-mesh.</summary>
    internal sealed record ExportMeshRequest(string Package, string Output, bool Ms3d, RigRef? Rig,
        List<IReadOnlyList<ResourceKey>> GroupKeys, string[] Names, int UvSet, bool VertexIds) : Request;

    /// <summary>add-ids.</summary>
    internal sealed record AddIdsRequest(string Package, List<ResourceKey> Keys, string Output, int Start) : Request;

    /// <summary>bgeo.</summary>
    internal sealed record BlendGeometryRequest(string BaseMesh, string MorphMesh, string? Name, ResourceKey? Key,
        string Output, string? Package, bool Mirror, bool IgnoreNormals) : Request;

    /// <summary>dmap.</summary>
    internal sealed record DeformerMapRequest(string BaseObj, string MorphObj, ResourceKey ShapeKey, ResourceKey NormalsKey,
        string Output, string? Package, string? RobeBase, string? RobeMorph, Species Species, AgeGenderFlags AgeGender,
        Physiques Physique, DeformerMapSize Size, bool RobeIsCopyOfSkin, bool IgnoreNormals, bool Compress) : Request;

    /// <summary>bonedelta.</summary>
    internal sealed record BoneDeltaRequest(string Edits, string? Name, ResourceKey? Key, string Output, string? Package,
        BoneAngleUnit Unit, BoneSpace Space, RigRef? Rig) : Request;

    /// <summary>
    /// The first phase of a run: every check of the command line that needs no file system and no file content. The
    /// action, the options that it takes, empty values, the count of the arguments, names and keys, the words of
    /// the options (--size, --unit, --space, --species, --age-gender, --physique), the numbers (--start, --uv-set),
    /// --names, the rules of --rig, --rigs and --space, a --rigs value that names no path, and the extension of the
    /// output of export-mesh. Touches no file.
    /// </summary>
    /// <exception cref="UsageException">The command line is not valid.</exception>
    internal static Request Parse(ParsedArgs args, CliContext context)
    {
        string action = args.Positionals[0];
        if (!MorphCommand.ActionOptions.TryGetValue(action, out var allowed))
            throw new UsageException($"unknown action '{Printable(action)}' for 'morph' ({string.Join(", ", MorphCommand.ActionOptions.Keys)})");
        foreach (var option in MorphCommand.Spec.Flags.Concat(MorphCommand.Spec.ValueOptions))
        {
            if (!allowed.Contains(option) && (args.Has(option) || args.Get(option) is not null))
                throw new UsageException($"option {option} is not used by 'morph {action}'");
        }
        CheckNoEmptyValue(args);
        return action switch
        {
            "export-mesh" => ParseExportMesh(args, context),
            "add-ids" => ParseAddIds(args),
            "bgeo" => ParseBlendGeometry(args, context),
            "dmap" => ParseDeformerMap(args, context),
            _ => ParseBoneDelta(args, context),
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
        foreach (var option in MorphCommand.Spec.ValueOptions)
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
    internal static string Printable(string text) => MessageText.Printable(text);

    // ---- export-mesh ----

    private static ExportMeshRequest ParseExportMesh(ParsedArgs args, CliContext context)
    {
        var p = args.Positionals;
        if (p.Count < 4)
            throw new UsageException("'morph export-mesh' needs <package> <out.obj|out.ms3d> <group>...");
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
        // Source (the default of the form): legacy_references/TS4MorphMaker/src/Form1.Designer.cs line 1349
        // (HeadMeshUV0_radioButton is checked). Planned difference from legacy: the form offers UV0 and UV1 only, the
        // command takes any whole number (see the file header of MorphCommand.cs).
        int uvSet = ParseWholeNumber(args.Get("--uv-set"), "--uv-set", 0);
        return new ExportMeshRequest(p[1], output, ms3d, rig, groupKeys, names, uvSet, !args.Has("--no-vertex-ids"));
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
    internal static ResourceKey ParseGeomKey(string text)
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

    // ---- add-ids ----

    private static AddIdsRequest ParseAddIds(ParsedArgs args)
    {
        var p = args.Positionals;
        if (p.Count < 3)
            throw new UsageException("'morph add-ids' needs <package> <key>... --output <new.package>");
        var keys = p.Skip(2).Select(ParseGeomKey).ToList();
        if (keys.GroupBy(k => k).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new UsageException($"the GEOM {KeyFormat.Compact(twice.Key)} is given more than once");
        string output = RequireOutput(args, "add-ids", "<package>");
        // Source: GetIDStartNumber.cs lines 21-33 takes any int. Planned difference from legacy: a negative start is
        // refused, because the vertex-ID tool counts it as 0, so the IDs would not start where the user asked.
        // The default is the text of the box of the form: GetIDStartNumber.Designer.cs line 43 ("0").
        int start = ParseWholeNumber(args.Get("--start"), "--start", 0);
        return new AddIdsRequest(p[1], keys, output, start);
    }

    // ---- bgeo ----

    private static BlendGeometryRequest ParseBlendGeometry(ParsedArgs args, CliContext context)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'morph bgeo' needs <base mesh> <morph mesh> (--name <name> | --key <key>) --output <new.package>");
        var (name, key) = NameOrKey(args, "bgeo", "a blend geometry", BlendGeometryResource.TypeId, "blend geometry", context);
        string output = RequireOutput(args, "bgeo", "--package");
        return new BlendGeometryRequest(p[1], p[2], name, key, output, args.Get("--package"), args.Has("--mirror"),
            args.Has("--ignore-normals"));
    }

    // ---- dmap ----

    private static DeformerMapRequest ParseDeformerMap(ParsedArgs args, CliContext context)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'morph dmap' needs <base.obj> <morph.obj> (--name <name> | --shape-key <key> --normals-key <key>) --output <new.package>");
        var (shapeKey, normalsKey) = MapKeys(args, context);
        string output = RequireOutput(args, "dmap", "--package");
        string? robeBase = args.Get("--robe-base");
        string? robeMorph = args.Get("--robe-morph");
        if ((robeBase is null) != (robeMorph is null))
            throw new UsageException("give both --robe-base and --robe-morph, or neither");
        if (robeBase is not null && args.Has("--no-robe-copy-of-skin"))
            throw new UsageException("--no-robe-copy-of-skin is for maps with no robe meshes: with --robe-base the robe comes from the robe meshes");
        // Source (the defaults of the form): legacy_references/TS4MorphMaker/src/Form1.Designer.cs line 879
        // (DmapHuman_RadioButton is checked: Human), Form1.cs line 184 (Physiques_comboBox item 9: Ignore) and
        // Form1.Designer.cs lines 771 and 778 (DMapBodyPart_radioButton, "Final, Full Quality", is checked: final).
        var species = ParseName(args.Get("--species"), "--species", DeformerMapBuilder.MapSpecies, Species.Human);
        var ageGender = ParseAgeGender(args.Get("--age-gender"), species);
        var physique = ParseName(args.Get("--physique"), "--physique", Enum.GetValues<Physiques>(), Physiques.Ignore);
        var size = (args.Get("--size") ?? "final").ToLowerInvariant() switch
        {
            "final" => DeformerMapSize.Final,
            "draft" => DeformerMapSize.Draft,
            _ => throw new UsageException($"--size must be draft or final: '{Printable(args.Get("--size")!)}'"),
        };
        return new DeformerMapRequest(p[1], p[2], shapeKey, normalsKey, output, args.Get("--package"), robeBase, robeMorph,
            species, ageGender, physique, size, !args.Has("--no-robe-copy-of-skin"), args.Has("--ignore-normals"),
            !args.Has("--no-compress"));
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

    /// <summary>The names of the flags of <see cref="AgeGenderFlags"/> that --age-gender takes (all but None).</summary>
    private static IEnumerable<AgeGenderFlags> AgeGenderNames() =>
        Enum.GetValues<AgeGenderFlags>().Where(f => f != AgeGenderFlags.None);

    /// <summary>
    /// The ages and genders of --age-gender, or the default of the species. The flags are the ones that the list
    /// names, and no other: a list with no gender word gives a map with no gender flag, as the form writes when the
    /// boxes Male and Female are both unchecked (MakeDMAP.cs lines 343-344). For a species other than Human, the
    /// default also has Male and Female, and Infant and Toddler are refused.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 224-244 (Set_DMapSpecies) unchecks and disables
    /// the boxes Infant and Toddler for a species other than Human, and checks Male and Female; lines 338-345 make
    /// the flags from the boxes. So the form cannot give an animal map the age Infant or Toddler. In the form, a user
    /// who switches back to Human keeps Male and Female checked: that is a state of the form, which a command line
    /// does not have, so the Human default stays the initial state of the form (<see cref="DefaultAgeGender"/>).
    /// The check is here and not in <see cref="DeformerMapBuilder"/>: the checks of the library refuse a single value
    /// that the form does not offer (a species, a physique, a size), and take any combination of the known flags of
    /// <see cref="AgeGenderFlags"/>, also the ones that the form cannot make (Baby, Teen alone, no gender). A rule
    /// for a combination is not one of the checks of the library.
    /// </remarks>
    /// <exception cref="UsageException">A word is no flag name, or an animal map gets Infant or Toddler.</exception>
    private static AgeGenderFlags ParseAgeGender(string? text, Species species)
    {
        if (text is null)
            return species == Species.Human ? DefaultAgeGender : DefaultAnimalAgeGender;
        var flags = AgeGenderFlags.None;
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
            flags |= ParseName(part, "--age-gender", AgeGenderNames().ToArray(), AgeGenderFlags.None);
        if (species != Species.Human && (flags & (AgeGenderFlags.Infant | AgeGenderFlags.Toddler)) != 0)
            throw new UsageException(
                $"--age-gender: Infant and Toddler are for a Human map, not for --species {species} (TS4 MorphMaker turns both off for a species other than Human)");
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

    // ---- bonedelta ----

    private static BoneDeltaRequest ParseBoneDelta(ParsedArgs args, CliContext context)
    {
        var p = args.Positionals;
        if (p.Count != 2)
            throw new UsageException("'morph bonedelta' needs <edits.json> (--name <name> | --key <key>) --output <new.package>");
        var (name, key) = NameOrKey(args, "bonedelta", "a BOND", BondBlock.TypeId, "BOND", context);
        string output = RequireOutput(args, "bonedelta", "--package");
        // Source (the defaults of the form): legacy_references/TS4MorphMaker/src/Form1.Designer.cs line 1622
        // (BONDRadians_radioButton is checked) and line 1656 (BONDGlobal_radioButton is checked). The file header of
        // MorphCommand.cs states the one difference: the form has a default rig, the command needs --rig.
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
        var rig = CheckRigOptions(args, rigName);
        return new BoneDeltaRequest(p[1], name, key, output, args.Get("--package"), unit, space, rig);
    }

    // ---- shared ----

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

    /// <summary>--name, checked by the rule of a morph name (<see cref="MorphNames.Check"/>). Planned difference from
    /// legacy: MorphMaker refuses only a name that is empty or a space (MakeBGEO.cs line 137, MakeBoneDelta.cs line
    /// 273), and MorphNames gives the reason of the rule.</summary>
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

    /// <summary>--rigs is read only with --rig, and names at least one path. Returns the rig of --rig (a name or a
    /// key, <see cref="PackageSearch.ParseRig"/>), or null without it. Whether each --rigs path exists is a check of
    /// the run (<see cref="PackageSearch.CheckListPaths"/>).</summary>
    /// <exception cref="UsageException">--rigs is given without --rig or names no path, or --rig is empty or a key of
    /// another type.</exception>
    private static RigRef? CheckRigOptions(ParsedArgs args, string? rigName)
    {
        if (args.Get("--rigs") is not null && rigName is null)
            throw new UsageException("--rigs is read only with --rig: no rig is read");
        PackageSearch.CheckListNamesPath(args, "--rigs");
        if (rigName is null)
            return null;
        if (string.IsNullOrWhiteSpace(rigName))
            throw new UsageException("--rig is empty");
        return PackageSearch.ParseRig(rigName);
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
    internal static string LibraryText(Exception ex, CliContext context) =>
        StripParameter(context.Redactor.Redact(ex.Message), (ex as ArgumentException)?.ParamName);

    private static string StripParameter(string text, string? paramName)
    {
        if (paramName is null)
            return text;
        string suffix = $" (Parameter '{paramName}')";
        return text.EndsWith(suffix, StringComparison.Ordinal) ? text[..^suffix.Length] : text;
    }
}
