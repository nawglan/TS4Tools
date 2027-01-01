// No legacy equivalent: TS4 MorphMaker (legacy_references/TS4MorphMaker/) is a WinForms program with no command line.
// This is the first phase of 'morph' (see MorphCommand.RunAsync): it parses and checks the whole command line of an
// action and touches no file, so that a usage error (exit 2) comes before every check of the file system. The file
// header of MorphCommand.cs gives the MorphMaker source of each default and each planned difference from legacy.
//
// Rule of this file: no code here looks at a file or a folder of the command line (File, Directory, FileStream,
// OutputFiles, PackageFiles, DbpfPackage, FileIdentity, LimitedFile, PackageSearch.CheckListPaths, an await). The text
// of a library message goes through the path redactor of the context (LibraryText), as every line of stderr does.
// MorphUsageOrderTests checks the rule on the text of this file, and checks the order on a table of command lines.

using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using MessageText = TS4Tools.Wrappers.MessageText;

namespace TS4Tools.Cli.Commands;

internal static partial class MorphCommand
{
    /// <summary>The command line of one action, parsed and checked. Made by <see cref="Parse"/>, which touches no
    /// file.</summary>
    internal abstract record Request;

    /// <summary>export-mesh.</summary>
    private sealed record ExportMeshRequest(string Package, string Output, bool Ms3d, RigRef? Rig,
        List<IReadOnlyList<ResourceKey>> GroupKeys, string[] Names, int UvSet, bool VertexIds) : Request;

    /// <summary>add-ids.</summary>
    private sealed record AddIdsRequest(string Package, List<ResourceKey> Keys, string Output, int Start) : Request;

    /// <summary>bgeo.</summary>
    private sealed record BlendGeometryRequest(string BaseMesh, string MorphMesh, string? Name, ResourceKey? Key,
        string Output, string? Package, bool Mirror, bool IgnoreNormals) : Request;

    /// <summary>dmap.</summary>
    private sealed record DeformerMapRequest(string BaseObj, string MorphObj, ResourceKey ShapeKey, ResourceKey NormalsKey,
        string Output, string? Package, string? RobeBase, string? RobeMorph, Species Species, AgeGenderFlags AgeGender,
        Physiques Physique, DeformerMapSize Size, bool RobeIsCopyOfSkin, bool IgnoreNormals, bool Compress) : Request;

    /// <summary>bonedelta.</summary>
    private sealed record BoneDeltaRequest(string Edits, string? Name, ResourceKey? Key, string Output, string? Package,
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
        if (!ActionOptions.TryGetValue(action, out var allowed))
            throw new UsageException($"unknown action '{Printable(action)}' for 'morph' ({string.Join(", ", ActionOptions.Keys)})");
        foreach (var option in Spec.Flags.Concat(Spec.ValueOptions))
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
        var species = ParseName(args.Get("--species"), "--species", MapSpecies, Species.Human);
        var ageGender = ParseAgeGender(args.Get("--age-gender"));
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

    // ---- bonedelta ----

    private static BoneDeltaRequest ParseBoneDelta(ParsedArgs args, CliContext context)
    {
        var p = args.Positionals;
        if (p.Count != 2)
            throw new UsageException("'morph bonedelta' needs <edits.json> (--name <name> | --key <key>) --output <new.package>");
        var (name, key) = NameOrKey(args, "bonedelta", "a BOND", BondBlock.TypeId, "BOND", context);
        string output = RequireOutput(args, "bonedelta", "--package");
        // The defaults are the ones of MorphMaker: radians and global space (see the file header of MorphCommand.cs).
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
