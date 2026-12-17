// Source: legacy_references/Sims4Tools/s4pe/Tools/FNVHashDialog.cs lines 38-44 (btnCalc_Click: the hashes of a text) and
//   lines 51-61 (btnHighBit_Click: the top bit of the 32-bit and the 64-bit hash)
// Planned difference from legacy: the dialog also shows FNV64CLIP.GetHash. This command does not, because the game does
// not use that value: it finds a clip by the FNV-64 hash of the lower-case name (AsmDocument.ClipInstancesOf), which is
// the FNV-64 value here.

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Cli.Commands;

/// <summary>
/// <c>ts4tools hash &lt;text&gt;... [--algorithm a] [--high-bit] [--decimal] [--json]</c>: the FNV hashes of a text, for
/// the id of a new resource or string.
/// </summary>
internal static class HashCommand
{
    private const uint HighBit32 = 1u << 31;
    private const ulong HighBit64 = 1ul << 63;

    public static readonly CommandSpec Spec = new(
        "hash",
        "ts4tools hash <text>... [--json | --algorithm fnv24|fnv32|fnv64 [--high-bit] [--decimal]]",
        "Compute the FNV hashes of a text, for the id of new tuning, a CAS part or a string.",
        """
        Without options, the command prints every hash of each text in hex and in decimal. Tuning XML writes an id in
        decimal (s="..."). Resource keys use hex, and the file names of 'unpack' use hex without 0x. Letter case does
        not change a hash.

        Options:
          --algorithm <a>  Print only this hash, one line for each text: fnv24, fnv32 or fnv64.
          --high-bit       With --algorithm fnv32 or fnv64: set the top bit of the hash to 1.
          --decimal        With --algorithm: print the value in decimal instead of hex.
          --json           Write a JSON array with one object for each text. The values are strings, in hex and in decimal.

        If a text starts with '-', put '--' before it, and put the options before the '--'. Everything after '--' is text.

        Which hash to use:
          Tuning (interaction, aspiration, buff, ...)  fnv64, with or without the high bit. Mods use both.
          Tuning whose id the game keeps in 32 bits    fnv32, with or without the high bit. These are relationship
                                                       bits, bucks perks, household milestones, achievements, the
                                                       objectives of those two, recipes, and the traits that are
                                                       relationship expectations. Other types can have the same limit.
                                                       An fnv32 id is safe for each tuning type, but two names get
                                                       the same fnv32 hash more easily.
          Key of a string in a string table (STBL)     fnv32
          Animation clip                               fnv64 of the clip name as printed, without --high-bit. The game
                                                       finds a clip by this value. If its top bit is 1, keep it.
          CAS part                                     fnv64 of a name that no other mod uses, with the high bit.
          String table (STBL), its instance            fnv64 in hex, with the first two digits after 0x replaced by
                                                       the language code (00 for English). Not the high bit.
          SimData                                      no hash of its own: use the instance of its tuning.

        Put your own name in the text (for example my_name:trait_brave), so that another mod does not get the same id.
        The command does not look for an id that is already in use.

        Examples:
          ts4tools hash my_name:aspiration_baker
          ts4tools hash my_name:aspiration_baker --algorithm fnv64 --high-bit --decimal
        """,
        1, int.MaxValue, ["--high-bit", "--decimal", "--json"], ["--algorithm"]);

    public static Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string? algorithm = args.Get("--algorithm");
        bool highBit = args.Has("--high-bit");
        bool isDecimal = args.Has("--decimal");
        bool json = args.Has("--json");

        if (algorithm is not (null or "fnv24" or "fnv32" or "fnv64"))
            throw new UsageException($"unknown algorithm '{algorithm}' (expected fnv24, fnv32 or fnv64)");
        if (algorithm is null && (highBit || isDecimal))
            throw new UsageException($"option {(highBit ? "--high-bit" : "--decimal")} needs --algorithm");
        if (algorithm is not null && json)
            throw new UsageException("option --json cannot be used with --algorithm: the JSON output holds every hash");
        // Legacy sets the top bit of the 32-bit and the 64-bit hash only.
        if (algorithm == "fnv24" && highBit)
            throw new UsageException("option --high-bit cannot be used with fnv24");
        // The hash of an empty text is a constant, so two resources would get the same id. An unset shell variable
        // gives such a text, or one of only spaces when the quotes hold more than the variable.
        if (args.Positionals.Exists(string.IsNullOrWhiteSpace))
            throw new UsageException("a text to hash is empty or has only spaces");

        foreach (string text in args.Positionals)
        {
            // The hash uses the lower-case text (FNVHash.cs line 50), and the lower case of a few characters is ASCII.
            if (!Ascii.IsValid(text.ToLowerInvariant()))
                context.Warn($"'{Printable(text)}' has characters that are not ASCII. The hash uses '?' in their place, so another text can have the same hash.");
            // For example the carriage return of a name from a Windows file, or a list of names in one argument.
            if (text.Any(char.IsControl))
                context.Warn($"'{Printable(text)}' has a line end, a tab or another control character. The hash includes it. To hash several names, give each name as its own argument.");
            else if (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1]))
                context.Warn($"'{Printable(text)}' has a space at its start or end. The hash includes it, so the result is not the hash of the name alone.");
        }

        if (json)
            WriteJson(args.Positionals, context.Out);
        else if (algorithm is not null)
            foreach (string text in args.Positionals)
                context.Out.WriteLine(ValueOf(text, algorithm, highBit, isDecimal));
        else
            foreach (string text in args.Positionals)
                WriteTable(text, context.Out);
        return Task.FromResult(ExitCodes.Success);
    }

    private static string ValueOf(string text, string algorithm, bool highBit, bool isDecimal)
    {
        ulong value = algorithm switch
        {
            "fnv24" => FnvHash.Fnv24(text),
            "fnv32" => FnvHash.Fnv32(text) | (highBit ? HighBit32 : 0),
            _ => FnvHash.Fnv64(text) | (highBit ? HighBit64 : 0),
        };
        if (isDecimal)
            return value.ToString(CultureInfo.InvariantCulture);
        return algorithm switch
        {
            "fnv24" => Hex24((uint)value),
            "fnv32" => KeyFormat.Hex32((uint)value),
            _ => KeyFormat.Hex64(value),
        };
    }

    private static void WriteTable(string text, TextWriter output)
    {
        uint fnv24 = FnvHash.Fnv24(text);
        uint fnv32 = FnvHash.Fnv32(text);
        ulong fnv64 = FnvHash.Fnv64(text);

        output.WriteLine(text);
        Row("FNV-32", KeyFormat.Hex32(fnv32), fnv32);
        Row("FNV-32, high bit", KeyFormat.Hex32(fnv32 | HighBit32), fnv32 | HighBit32);
        Row("FNV-64", KeyFormat.Hex64(fnv64), fnv64);
        Row("FNV-64, high bit", KeyFormat.Hex64(fnv64 | HighBit64), fnv64 | HighBit64);
        Row("FNV-24", Hex24(fnv24), fnv24);

        void Row(string name, string hex, ulong value) =>
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {name,-16}  {hex,-18}  {value}"));
    }

    private static void WriteJson(IEnumerable<string> texts, TextWriter output)
    {
        using var json = new JsonOutput(output);
        var w = json.Writer;
        w.WriteStartArray();
        foreach (string text in texts)
        {
            uint fnv24 = FnvHash.Fnv24(text);
            uint fnv32 = FnvHash.Fnv32(text);
            ulong fnv64 = FnvHash.Fnv64(text);
            w.WriteStartObject();
            w.WriteString("text", text);
            Value("fnv32", KeyFormat.Hex32(fnv32), fnv32);
            Value("fnv32HighBit", KeyFormat.Hex32(fnv32 | HighBit32), fnv32 | HighBit32);
            Value("fnv64", KeyFormat.Hex64(fnv64), fnv64);
            Value("fnv64HighBit", KeyFormat.Hex64(fnv64 | HighBit64), fnv64 | HighBit64);
            Value("fnv24", Hex24(fnv24), fnv24);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        // Strings, not numbers: many JSON readers keep 53 bits of a number only. For the same reason such a reader
        // cannot turn the hex value into the decimal one, which tuning XML needs.
        void Value(string name, string hex, ulong value)
        {
            w.WriteString(name, hex);
            w.WriteString(name + "Decimal", value.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The text for a message: a control character shows as an escape, for example <c>\r</c>.</summary>
    private static string Printable(string text) => string.Concat(text.Select(c => c switch
    {
        '\r' => @"\r",
        '\n' => @"\n",
        '\t' => @"\t",
        _ when char.IsControl(c) => string.Create(CultureInfo.InvariantCulture, $@"\u{(int)c:X4}"),
        _ => c.ToString(),
    }));

    private static string Hex24(uint value) => "0x" + value.ToString("X6", CultureInfo.InvariantCulture);
}
