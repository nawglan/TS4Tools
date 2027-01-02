# AGENTS.md

Entry point for AI coding agents working in this repository (humans are welcome too). This is the single file of
project rules; `CLAUDE.md` only imports it.

## What this is

TS4Tools is a greenfield .NET 10 rewrite of the legacy Sims4Tools (s4pi/s4pe): a cross-platform (Windows, macOS, Linux)
library plus Avalonia UI 12 app for reading and editing Sims 4 `.package` (DBPF) files.

- `src/TS4Tools.Interfaces`: public contracts (`IPackage`, `IResource`, `ResourceKey`, exceptions)
- `src/TS4Tools.Core`: DBPF package read/write (`DbpfPackage`), resource handler registry (WrapperDealer), `ExtList`, FileTable
- `src/TS4Tools.Wrappers`: typed resources (STBL, SimData, CASP, catalog, images, ...), one `[ResourceHandler]` factory
  per wrapper, DDS/RLE/DST codecs, FNV hashing
- `src/TS4Tools.Compatibility`: legacy s4pi API compatibility layer (original `s4pi.*` namespaces) for recompiled plugins.
  `LegacyWrapperBridge` registers `AResourceHandler` plugins from the UI's `Wrappers` folder with the TS4Tools registry
  (adapter `LegacyResourceFactory`/`LegacyResourceAdapter`). Source compatibility only: original s4pi DLLs (.NET Framework +
  WinForms) are **not** binary compatible and must be recompiled against TS4Tools.Compatibility.
- `src/TS4Tools.Blender`: the exchange with Blender (the exchange file, the Blender runner and the embedded Python
  script). It is optional at run time: only `ts4tools blender` starts Blender
- `src/TS4Tools.Morphs`: the CAS morph library, a port of parts of TS4 MorphMaker. It has the OBJ and MS3D mesh files
  (read, write, export from a GEOM, import), the vertex-ID tool, the three builders (deformer map, blend geometry and
  bone delta) and the rig lookup (`MorphRigs`). It is a NuGet package. `ts4tools morph` uses it
- `src/TS4Tools.Cli`: headless `ts4tools` command-line tool (inspect, extract/replace, unpack/pack, compare, scan, hash)
- `src/TS4Tools.UI`: Avalonia MVVM app
- `tests/`: xUnit v3 + AwesomeAssertions (all test projects are in `TS4Tools.sln`); `tests/TS4Tools.TestLegacyPlugin` is
  not a test project but the sample legacy plugin the Compatibility tests load
- `tests/TS4Tools.Wrappers.Tests/RealData/`: real game-data round-trip harness (skips when the game is absent; see
  `docs/real-data-validation.md`)
- `legacy_references/Sims4Tools/`: read-only s4pi/s4pe reference code, the starting point for every feature (see
  "Development philosophy"). Never modify it or `git add` it.
- `legacy_references/TS4MorphMaker/`: read-only TS4 MorphMaker reference code at a pinned commit, the reference
  for CAS morphs (see "TS4 MorphMaker is the reference for morphs"). `scripts/get-morphmaker-reference.sh` fetches it.
  Never modify it or `git add` it.

### Technology stack

- .NET 10, C# 14+ (`LangVersion` preview)
- Avalonia UI 12 with MVVM (CommunityToolkit.Mvvm)
- xUnit v3, AwesomeAssertions
- MSBuild with centralized package management (`Directory.Build.props`, `Directory.Packages.props`)

## Build and test

```bash
dotnet restore                               # restore dependencies
dotnet build                                 # must finish with 0 warnings
dotnet test                                  # all test projects
dotnet test tests/TS4Tools.Wrappers.Tests    # or one project
dotnet run --project src/TS4Tools.UI         # the app
scripts/check-format.sh                      # formatting check that CI runs; --fix rewrites the files
```

Tests of `ts4tools blender` need files from outside the repository. Each test that needs one skips when it is absent.
Set `TS4TOOLS_BLENDER` (the Blender executable), `TS4TOOLS_GAME_DIR` (the game folder that holds `Data/` and `Delta/`)
and `TS4TOOLS_S4S_SAMPLES` (the folder with the Sims 4 Studio sample files, default `artifacts/s4s-dumps` under the
repository root). Run them with `dotnet test tests/TS4Tools.Blender.Tests` and
`dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Blender"`.

The tests of the SimData XML conversion (`SimDataXmlRealDataTests`) need the game too (`TS4TOOLS_GAME_DIR`). One of
them also needs `TS4TOOLS_S4S_TUNING`: the folder with the SimData that Sims 4 Studio exported from the game as
`*.SimData.xml` files (subfolders are searched). It skips when the variable does not name a folder. Run them with
`dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~SimDataXmlRealDataTests"`.

`scripts/check-format.sh` runs `dotnet format` on the solution with the rules in `.editorconfig`. It skips files that
`.gitignore` excludes. It exits 1 and prints the file and line of each problem. Run it before you commit.

### Setup requirement on Linux: use Microsoft's .NET build

Building, testing and running from source need the .NET 10 SDK. On Linux, install **Microsoft's build**, not a
distribution's source-built package (for example Ubuntu's `dotnet-sdk-10.0`):

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
bash dotnet-install.sh --channel 10.0 --install-dir ~/.dotnet-ms
export DOTNET_ROOT=$HOME/.dotnet-ms PATH=$HOME/.dotnet-ms:$PATH      # also add to your shell profile
```

Why: Ubuntu's package links the runtime to the system `libunwind` (`libunwind8` 1.8.3 on Ubuntu 26.04), whose one-time
setup is not thread-safe. When two threads throw their first exception at the same moment, the unwind fails and the
process dies with `Fatal error. Internal CLR error. (0x80131506)`. It is intermittent and gets more likely when the
machine is busy, so it shows up as random crashes of `dotnet build`, `dotnet test` and `ts4tools scan`. Microsoft's
build bundles its own unwinder and does not have the race.

To check an install (prints a line only if it is affected):

```bash
ldd "$(dirname "$(readlink -f "$(command -v dotnet)")")"/shared/Microsoft.NETCore.App/*/libcoreclr.so | grep libunwind
```

If you see `0x80131506`, do not look for the cause in this repository; check which `dotnet` is on `PATH`.

The released `ts4tools` and `TS4Tools.UI` executables are **not** affected and need none of this: they are
self-contained single files that carry Microsoft's runtime, and they run on a machine with no .NET installed at all.
Only code run through an installed runtime (`dotnet build`/`test`/`run`, `bin/Release/net10.0/ts4tools`, library
scripts) depends on which .NET build is installed.

## Headless tool (`ts4tools`)

Use the CLI to inspect or edit packages without writing C#. It never needs a display.

```bash
# Run from source (builds as needed)
dotnet run --project src/TS4Tools.Cli -- --help

# Or build once and call the binary directly
dotnet build src/TS4Tools.Cli -c Release
T=src/TS4Tools.Cli/bin/Release/net10.0/ts4tools      # (or: dotnet .../ts4tools.dll)
$T <command> --help                                   # authoritative options per command
```

No checkout, .NET SDK or .NET runtime needed: each release after v0.6.1 has the archive `ts4tools-cli-<rid>.zip`/`.tar.gz` with
only the self-contained single-file `ts4tools` (`ts4tools.exe` on Windows) and the licence files; set `T` to that file
instead. The full archive (`TS4Tools-<rid>.zip`/`.tar.gz`) holds the same file next to the GUI executable.
Prefer the released `ts4tools` to a build from source when you only need to use the tool: it is not affected by the
Linux setup requirement above. Releases up to v0.6.1 have only the full archive, and releases v0.1.3 and earlier
contain only the GUI.

Keep it that way: the CLI must stay publishable as a self-contained single file (`SelfContained` + `PublishSingleFile` in
`src/TS4Tools.Cli/Properties/PublishProfiles/`). Do not add anything to `TS4Tools.Cli` that needs an installed .NET
runtime or SDK, a display, or files outside the executable at run time. The one exception is the `blender` command,
which needs a Blender install (4.5 or later). No other command may depend on Blender. The `morph` command needs no
Blender. It reads the game install only to get a rig (`--rig`), and it finds the rig in the packages of that install.

| Command | Purpose |
|---|---|
| `$T info <package> [--json]` | DBPF header fields and resource count |
| `$T list <package> [--type 0xT[,0xT]] [--json]` | resources in index order (`T G I tag memsize compression`) |
| `$T unpack <package> <dir> [--type 0xT[,0xT]] [--force] [--parallel N] [--use-s4s-filenames]` | write `<dir>/manifest.json` + `<dir>/resources/<T>_<G>_<I>[.<n>]<ext>` (decompressed); `--type` writes only the files of those types (see below); `--use-s4s-filenames` names tuning and SimData files as the Sims 4 Studio export does (see below) |
| `$T pack <dir> <package> [--source <package>] [--force] [--no-compress-new]` | rebuild a package from an unpack directory, or build a new one from a bare `<dir>/resources/`; file names in both the `_` and the S4S form pack; `--source` gives the new place of the package that `unpack --type` read |
| `$T compare <a.package> <b.package> [--parallel N]` | resource-for-resource diff; exit 1 if different |
| `$T extract <package> <key> [<file>] [--use-s4s-filenames]` | write one resource's decompressed bytes; with `--use-s4s-filenames` `<file>` is optional and the output takes an S4S name in the current directory |
| `$T replace <package> <key> <file> [--output <new.package>] [--force]` | replace one resource (in place unless `--output`) |
| `$T scan <path>... [--roundtrip] [--json f] [--markdown f] [--types 0xT,..] [--parallel N] [--all] [--quiet]` | report types/versions the wrappers cannot handle |
| `$T hash <text>... [--json]` | print the FNV-32, FNV-64 and FNV-24 hashes of each text, in hex and decimal, with and without the high bit |
| `$T hash <text>... --algorithm fnv24\|fnv32\|fnv64 [--high-bit] [--decimal]` | print only that hash, one line for each text, for a script |
| `$T asm list\|check <path>... [--clips <path>[,..]] [--json]` | list the animation state machines (type `0x02D5DF13`, XML or binary form) of a package, an unpack folder or a file, or check their references; `check` exits 1 on an error |
| `$T asm to-xml <path>... --output <folder> [--force]` | write each state machine as XML (decodes the binary form) |
| `$T asm graph <path>... [--asm <name>] [--output <folder> [--force]] [--no-clips]` | write a state machine as a diagram in Mermaid text (states with their clips, connections): to standard output for one, or one `.mmd` file each into `<folder>` |
| `$T asm rename-state\|rename-actor\|replace-clip\|connect\|disconnect\|clone-state <path> <a> <b> [--asm <name>] [--dry-run] [--force]` | edit a state machine in an unpack folder or a file, in place, and keep its references consistent |
| `$T asm add-state <path> <new> --actor <actor> --clip <clip> [--from s,..] [--to s,..]` | add a state that plays one clip |
| `$T asm selectors <path>... [--asm <name>] [--state <state>] [--json]` | list the selectors of each state (the elements that choose which clip plays) with their choices, and the controllers that are not in a selector; `--json` for a script |
| `$T asm add-selector <path> <state> <parameter> [--values v,..]` | put the content of a state into a new `ParameterSelector` with one choice for each value |
| `$T asm add-choice <path> <state> <value> [--selector <selector>] [--like <choice>] [--clip <clip>] [--old-clip <clip>] [--clips <path>[,..]]` | add a choice with a new value (or weight) as a copy of `--like`; `--clip` sets its clip |
| `$T asm set-choice-clip <path> <state> <choice> --clip <clip> [--selector <selector>] [--old-clip <clip>] [--clips <path>[,..]]` | play another clip in one choice only; shared content gets a copy |
| `$T asm remove-choice\|unshare-choice <path> <state> <choice> [--selector <selector>]` | remove a choice, or give a choice its own copy of the content that it shares through a `Reference` |
| `$T asm set-controller-clip <path> <state> <controller> --clip <clip> [--clips <path>[,..]]` | play another clip in one controller (`unique_id` or `#n`); a `Reference` to it gets a copy with the old clip |
| `$T asm remove-state <path> <state>` | remove a state with its connections; refuses `entry`, `exit` and a state that a `Reference` in another state points at |
| `$T asm add-actor <path> <name> <type>` | add an `Actor` (`Sim`, `Object` or `Prop`) after the last one |
| `$T asm remove-actor <path> <name>` | remove an actor; refuses one that a target, manifest, parameter or selector uses |
| `$T asm add-parameter <path> <name> <type> [--values l1,..] [--default v]` | add a parameter (`enum` needs `--values`; `bool`, `string`) |
| `$T asm remove-parameter <path> <name>` | remove a parameter; refuses one that a selector uses or that a controller expression names as `{name}` |
| `$T asm cache [--clear]` | print the folder and the size of the tuning cache, or remove its files |
| `$T simdata check <path>... [--json] [--all]` | list the SimData values that differ from the tuning of the same instance (it only reads, exit 1 on a difference or a path or resource that cannot be read) |
| `$T simdata update <path>... [--output <new.package>] [--dry-run] [--partial] [--key <key>[,<key>..]] [--force] [--json]` | write the tuning values that `simdata check` finds different into the SimData: a package into a copy (`--output`), an unpack folder or files in place; all or nothing unless `--partial` |
| `$T blender check [--blender <path>]` | find Blender and print its version and path |
| `$T blender export [<package>] <clip> <out.blend> [--rig r] [--rigs p,..]` | write a .blend with the rig and the animation of a clip |
| `$T blender export-rig <rig> <out.blend> [--rigs p,..]` | write a .blend with a rig and no animation |
| `$T blender import <in.blend> <package> <clip> --output <new.package> [--base p,..] [--name n] [--keep-ik]` | write a package with the clip replaced by the .blend animation |
| `$T morph export-mesh <package> <out.obj\|out.ms3d> <group>... [--names n,..] [--uv-set n] [--no-vertex-ids] [--rig <name\|key>] [--rigs p,..]` | write GEOMs of a package to an OBJ or MS3D mesh file (a group is a GEOM key, or keys joined with `+`). An MS3D file needs `--rig` |
| `$T morph add-ids <package> <key>... --output <new.package> [--start n]` | give each vertex of the base mesh GEOMs a vertex ID, into a copy of the package |
| `$T morph bgeo <base mesh> <morph mesh> (--name n \| --key k) --output <new.package> [--package p] [--mirror] [--ignore-normals]` | build a blend geometry (BGEO) from a base mesh with vertex IDs and the morph mesh (OBJ or MS3D) |
| `$T morph dmap <base.obj> <morph.obj> (--name n \| --shape-key k --normals-key k) --output <new.package> [--package p] [--robe-base o --robe-morph o] [--species s] [--age-gender f,..] [--physique p] [--size draft\|final] [--ignore-normals] [--no-robe-copy-of-skin] [--no-compress]` | build the shape and normals deformer maps (DMAP) from a base and a morph OBJ mesh |
| `$T morph bonedelta <edits.json> (--name n \| --key k) --output <new.package> [--package p] [--unit degrees\|radians] [--space local\|global] [--rig <name\|key>] [--rigs p,..]` | build a bone delta (BOND) from the bone values of a JSON file. The default global space needs `--rig` |

An `asm` edit that adds an error is not written unless you give `--force`. The errors include ASM071 and ASM072 of the tuning files of the folder: for example, `remove-state` is refused for a state that tuning still names. `--no-tuning` reads no tuning file, so those errors do not count and a rename changes no tuning file. When the added errors come from tuning, the refusal names the tuning files and `--no-tuning`.

`asm check` and the `asm` edits keep what they found in the tuning files in a cache, so that the next run on a folder or package that did not change reads no tuning file. The cache is in the cache folder of the user (`~/.cache/TS4Tools` on Linux, `~/Library/Caches/TS4Tools` on macOS, `%LOCALAPPDATA%\TS4Tools\Cache` on Windows, or the folder that `TS4TOOLS_CACHE_DIR` names), never beside a package or in an unpack folder. It never changes a result: a file that changed is read again, and so is each source after an update of the tool. `TS4TOOLS_CACHE_DIR=off` turns it off, `$T asm cache` shows if it is in use, and `$T asm cache --clear` removes it. See `docs/agent-guide.md`, "The tuning cache".

`simdata check` reads a package, an unpack folder (both file name forms) or files whose names are keys. A folder of packages (a Mods folder) is an error: give each package. For the root of a Sims 4 Studio export, the error says to give a subfolder. A folder that is read by its file names and also holds package files gets a `warning:` line, because its packages are not read. It pairs each SimData with the tuning of the same instance in the same input: a tuning file or the combined tuning of a game package. It compares only the tunables that the tuning states, and it writes one `differ` line on stdout for each value that differs. It does not judge enum values, defaults that the tuning does not state, or a value that it cannot read: it counts them in the summary on stderr, and `--all` lists them as `note:` lines. A list with the same items in another order is no difference. On the game data of December 2026 it found no difference in 208,579 pairs. Nothing that it reports was checked in the game. See `docs/agent-guide.md`, "simdata check".

`simdata update` reads the same paths, pairs by the same rules, and writes each value of a `differ` line that is a scalar of a column of the SimData: a Boolean, a number, a string, a localization key, a reference (a number, or a plain name: then the plain FNV-64 hash of the lower-case name, the one form that the game data holds), or the instance name. In a reference column it refuses a text with the form of a number (`+5`, `1_000`, `1 2`: only digits, signs, `_` and white space, a rule wider than Python's `int()` on purpose), one that starts with `0x`, `0b` or `0o` after an optional `+` or `-`, one with `.`, `/` or `\` or with `:` as its second character, one with white space around it, and one with a character that is not printable ASCII, because the game can read such a text as a number or can hash only a part of it, or because no name of the game data has that form. A number of ASCII digits larger than 64 bits gets `out-of-range`. It writes a value only from one plain text form, so it refuses for example `1` for a Boolean (the game does not read it) or `0x10` for an integer (not the one plain form), which `simdata check` still reads. It refuses, with a `refused` line, a reason code and a sentence, a list with another number of items, the option of a variant, a resource key, a number outside the range of its column and a few other cases. It never writes an enum or a default, because the check does not judge them, and it never makes a SimData. A package must be the only path, and the output goes to `--output`, never to the package (`--force` replaces an existing output). Exit code 0 means that `--output` holds the result, a plain copy when no SimData needed an update, except with `--dry-run`, which writes nothing. An unpack folder or files change in place, and SimData XML stays XML, which `pack` converts. By default one refusal or error writes nothing and gives exit 1. `--partial` writes the rest, `--dry-run` writes nothing, and `--key` limits the update to some SimData. A test changed 4,771 cells of game SimData: the update gave back the bytes of all 4,771 exactly, 329 of them references that the tuning gives as a name. 3 game SimData of that test (2 different ones, 5 resources in all packages of the game) hold rows that no value points at, or a row that two values point at. No XML form can give back their bytes, so the update refuses them (`docs/agent-guide.md`, "simdata update", and `DECISIONS.md` D-0018 give the cause). Tests in the game (#341, #349) showed that the game reads a number, a localization key, an instance name and a reference given as a number that the update wrote. A written reference that the tuning gives as a name was not seen in the game: its value comes from the game data. See `docs/agent-guide.md`, "simdata update".

The `asm` commands follow the same rule for a folder. They also read a folder with no key in a file name when a file in it is, by its content, a state machine or tuning that names one (it has an `asm_key`). Such a folder gets the `warning:` line too when it holds package files. `asm` takes the key of a file from both file name forms.

Keys: `TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII`, `0xT-0xG-0xI`, `'T:0x.. G:0x.. I:0x..'`, an unpack file name (with or
without its extension), or an S4S export file name (`TTTTTTTT!GGGGGGGG!IIIIIIIIIIIIIIII[.<n>][.<name>][.<factory>][.<ext>]`). Put an S4S name in single quotes, because bash gives `!` a special meaning. Leading zeros may be omitted in the first three forms. Exit codes: 0 ok, 1 failure / differences /
scan issues or a closed or unwritable standard output (in a script, send it to a file or `/dev/null`), 2 usage error.

Edit workflow:

```bash
$T unpack in.package work/            # 1. extract
#                                       2. edit work/resources/* (XML/text as text; STBL etc. via the library,
#                                          see "Typed edits" below); add files named <T>_<G>_<I>.<ext> to add
#                                          resources, delete files to drop them
$T pack work/ out.package             # 3. rebuild (header, order and compression restored from manifest.json)
$T compare in.package out.package     # 4. review what changed
$T scan out.package --roundtrip       # 5. every wrapped resource still parses and round-trips
```

`unpack --use-s4s-filenames` names tuning files as the Sims 4 Studio (S4S) export does: `<T>!<G>!<I>[.<n>][.<name>].<factory>.xml`. SimData files
take the same form and are written as S4S XML (`.SimData.xml`) when that XML gives back exactly the same bytes and has at
most 32 bytes of XML for each byte of binary plus 64 KiB, and at most 8 MiB. Other SimData stays binary (`.SimData.data`). `unpack` lists each such file with the reason in `<dir>/binary-simdata.txt`, which `pack` does not read, and a `note:` line on stderr gives the count and names the list. `extract` gives the reason in its `note:` line. Empty SimData (the entries that mark a
deleted resource) also stays as it is and is not in that count. Other types keep the `_` form. `pack` reads both forms
with no flag. `extract --use-s4s-filenames` without `<file>` writes one resource under the same name, and does not
overwrite a file.

`pack` and `replace` convert SimData XML (type `0x545AC67A`) to the binary form that the game reads. `pack` does it for
a file that is new or edited, and for a file that the manifest marks `"form": "simdata-xml"` (one that `unpack` converted).
Such a file must hold SimData XML or binary SimData (it starts with `DATA`); anything else stops `pack` with an error.
Both write a `note:` line with the count. XML that cannot be converted stops the command before it writes a package,
and the error names the file and the line. The XML must keep the elements and attributes that S4S writes, a
name of a schema, a column or an instance has at most 4,096 UTF-8 bytes, and each decimal must fit in a float. The XML that S4S exports has rounded decimals, so a package built from an S4S
export can differ from the game in the last digits. The XML of `unpack` keeps every digit. The library has
`SimDataXml.FromXml`, `ToXml` and `TryToExactXml` in `TS4Tools.Wrappers`.

### Common tasks

| Task | How |
|---|---|
| Dump a package | `$T info p.package`, `$T list p.package [--json]`, then `$T unpack p.package work/` for every resource as a file |
| Read one resource | `$T extract p.package <key> out.bin` |
| Edit a text resource (tuning XML, ...) | `unpack`, edit the file as text (keep UTF-8 and line endings), `pack`; or `extract`, edit, `replace --output` |
| Edit many XML resources at once | `$T unpack p.package work/ --type 0x03B33DDF` (only the types to edit), change the files with an external tool (`xsltproc`, `sed`, Python), `$T pack work/ out.package`, then `compare` and `scan --roundtrip`. Keep the bytes that you do not mean to change: see `docs/agent-guide.md`, "Edit many XML resources at once" |
| Edit SimData as XML text | `$T unpack p.package work/ --use-s4s-filenames`, edit `work/resources/*.SimData.xml` as text, `$T pack work/ out.package`: `pack` converts the XML to binary. A SimData whose XML would not give back the same bytes stays binary (`.SimData.data`) |
| Edit a binary resource (STBL, CASP, images, ...) | through the library, see "Typed edits" below; the CLI only moves raw bytes |
| Replace one resource with a file | `$T replace p.package <key> new.bin --output out.package` |
| Add resources | `unpack`, drop files named `<T>_<G>_<I>.<ext>` (8/8/16 hex digits, any extension) or an S4S name (`<T>!<G>!<I>[.<n>][.<name>][.<factory>].<ext>`) directly into `work/resources/` (`pack` does not read subfolders, and an S4S export has one for each type), `pack`. Added entries go after the manifest's entries and are ZLIB-compressed unless `--no-compress-new` |
| Remove resources | `unpack`, delete the files from `work/resources/`, `pack` (warns `file missing, entry ... dropped`) |
| Change a resource's key | `unpack`, rename the file, `pack`: the old entry is dropped and the renamed file is added |
| Create a package from nothing | put key-named files in `new/resources/` (no `manifest.json`), then `$T pack new/ out.package` |
| Make the id of a new tuning, CAS part or string | `$T hash my_name:aspiration_baker`; `$T hash --help` says which hash to use for which resource |
| Check the result | `$T compare in.package out.package` lists every difference; `$T scan out.package --roundtrip` |
| Find SimData that is older than its tuning | `$T simdata check mymod.package` (or an unpack folder): each `differ` line names the SimData, the column and both values |
| Bring SimData up to date with its tuning | `$T simdata update mymod.package --output fixed.package --dry-run` to see the changes, then without `--dry-run`; in an unpack folder `$T simdata update work/`, then `pack` |
| Check or edit animation state machines | `$T asm check work/ --clips <game folder>`; `$T asm rename-state work/ <old> <new> --asm <name>`; many edits at once: `python3 scripts/asm_batch.py work/ edits.json` (see `docs/agent-guide.md`, "asm") |
| Edit an animation in Blender | `$T blender export <clip> a.blend`, edit in Blender, `$T blender import a.blend <package> <clip> --output out.package`; see "Animations in Blender" |
| Move an animation to another rig (for example adult to child) | `$T blender export-rig cuRig child.blend`, copy the movement onto it in Blender, then `import`; see "Animations in Blender" |
| Make a CAS morph (blend geometry, deformer maps, bone delta) | `$T morph export-mesh`, edit the mesh in a 3D program, then `morph bgeo`, `morph dmap` or `morph bonedelta`. See "CAS morphs" below and `docs/agent-guide.md`, "morph" |

There is no single-resource `add` or `delete` command: use `unpack`/`pack`, or the library. `pack` ignores (with a
warning) files in `resources/` whose names are not keys. `scan` exits 1 when a package holds any type without a wrapper,
which is normal for game data: read its per-class counts (`parse-error` and `roundtrip-mismatch` must be 0; `legacy-normalized` is fine: the file stores a field that the legacy writer always recomputes, and nothing else differs; `repaired-read` means the file has a damaged zlib stream that the reader repaired, so look at the sample before you save that resource) or compare
them with a scan of the original.
Every line on stderr (errors, warnings and progress) of every command, and the output and reports of `scan`, show the
user profile folder as `~` (on Windows `%USERPROFILE%`, also for the short form `C:\Users\JOHNSM~1`), so you can paste
them into an issue. The path that the profile folder leads to through a link gets the same token
(`/var/home/<name>` when `/home` is a link to `/var/home`), and the path that the Documents folder leads to shows as
`{Documents}` when it is outside the profile. A path through another link to the profile (outside `scan`), another
Unicode form of a name on macOS, a relative path, the account name outside the profile and a path in the escaped
form of a JSON file (`\\` for `\`, `\u00E9` for a letter outside ASCII) stay as they are
(`docs/agent-guide.md`, "scan"). Other output on stdout shows paths as they are, because scripts read it. The application does the
same for its error text, and for a path in a status line or dialog that reports a failure. When the tool cannot build
its full list of folders to hide, it writes one `warning:` line on stderr at the start of the run. The line says if that
run hides only the plain form of the profile folder, or no folder. The application shows no such warning. In `scan`
messages, a scanned path shows as its folder name. When two roots have the same name, for example `Mods`, the second one
shows as `Mods#2` (for a root name that ends in `.package`, `x#2.package`). A folder whose name is the token that the
report uses for a hidden folder (`~` on Linux and macOS, `%USERPROFILE%` on Windows, `{Documents}` for a Documents
folder outside the profile) gets a number
(`~#2`). `rootDetails` in the JSON report gives the `pathArguments` of each root and says whether its name has a number.
A position is 1-based among the path arguments, and options do not count. Paths that name the same folder or file are
one root, scanned one time, and `scan` writes a warning line for each other path. The file system decides it (a symbolic
link, letter case on a file system that ignores case, `Mods` and `./Mods`, a Windows short name of an existing folder).
A hard link to a package file counts as another file. A root that is a hidden folder takes the folder's token, also when
the path is a symbolic link to it. A hidden folder below a root that is a symbolic link shows as its token too: with
`/tmp/alias` a link to `/home`, `scan /tmp/alias` gives `~/Mods/x.package`. When one root is below another root, a
package goes to the deepest root that holds it, in any order: `scan /a /a/Mods` shows `/a/Mods/x.package` as
`Mods/x.package`, in its package path and in its messages.
No line that a command writes to stderr holds a raw control character (category Cc, for example CR, LF, TAB or
ESC), a format character (category Cf, for example U+202E or U+200B) other than U+200C and U+200D, U+2028, U+2029 or
a lone surrogate. A name, a path or a value from a file or the command line shows such a character as an escape:
`\r`, `\n`, `\t`, `\uXXXX`, or `\UXXXXXXXX` above U+FFFF. So a name cannot start a false line or drive a terminal.
The lines that can hold such a text are the `error:`, `warning:` and `note:` lines of every command, the `added:` and
`replaced:` lines of `pack`, the tuning line of a refused `asm` edit, the lines of Blender's output that `blender`
shows after an error, the `Extracted` line that `extract` writes to stderr when its file is standard output, and the
`Wrote` line that `simdata update` writes to stderr. The other lines on stderr (for example the help that
`ts4tools` with no argument writes, the line `Run 'ts4tools --help' for usage.`, the progress line of `scan` and the
summary lines of `simdata`) hold only text of the tool and numbers. A backslash, U+200C and U+200D in a name stay as they are in most lines. A message that quotes or checks a
value can show them in escaped form (`\\`, `\u200C`, `\u200D`). Two examples: `error: package not found: a\b`, and
`error: --size must be draft or final: 'a\\b'`. The form is not part of the contract, so a script must not take a
name from a line of stderr: it reads stdout, the `--json` output or the file system.

### Animations in Blender

`ts4tools blender` turns an animation clip and its rig into a Blender `.blend` file and back. Use it to edit a clip in
Blender, or to move a clip to another rig. `$T blender --help` is the authority on options and messages.

What it needs:

- Blender 4.5 or later. The tool looks for it in this order: `--blender <path>`, the environment variable
  `TS4TOOLS_BLENDER`, then `blender` on `PATH`. The first place that is given is the one used.
- Run `$T blender check` first. It writes the version and the path that the tool found on stdout, and exits 1 when
  there is none.
- Blender runs in the background with `--factory-startup` and `--disable-autoexec`. Your Blender settings and add-ons
  are not used. Scripts and Python drivers of the file do not run, and `import` warns when the file has some. No other
  command needs Blender.
- The Blender run of `export`, `export-rig` and `import` has a time limit: `--timeout <seconds>`, 1 to 86400,
  default 600. The version check at the start (and `blender check`) has a fixed limit of 10 seconds.
- A `blender` run that you cancel stops Blender too. Ctrl+C and Ctrl+\ cancel it, and so do SIGTERM and SIGHUP (from
  `timeout`, `kill`, a service manager or a terminal that closes). The run then ends with `error: cancelled` and exit
  code 1. A second Ctrl+C, Ctrl+\ or signal ends the tool at once, also when Blender does not end. A run that is
  killed (SIGKILL) cannot stop Blender. The other commands start no program and behave as before: Ctrl+C and Ctrl+\
  cancel them each time, and SIGTERM or SIGHUP end them at once. On Windows this is not tested.

Where game data comes from:

- The tool finds the game install by `TS4TOOLS_GAME_DIR`, then Steam's library list, then the EA app entry in the
  Windows registry, then the default folders. It prints a `note:` line on stderr with the folder that it used.
- The tool reads the packages of a folder (the game folder, or a folder of `--base` or `--rigs`) in the order of the
  game, from `Data/Client/Resource.cfg`: `ClipHeader.package`, then `*DeltaBuild*.package`, then `*FullBuild*.package`,
  then the others. Every clip of `ClientFullBuild0.package` has a newer copy in `ClientDeltaBuild0-8.package`, and the
  game uses the newer copy, so the tool does too. A package file that you give is read as it is.
- `export` takes the package as an optional first argument. Without it, the tool looks for the clip in the game install.
- The rig of a clip is `--rig`, else the rig of the actor of the clip name. The actor is in the text before the first
  `_`. In a name like `a2c_..`, `a` is the first actor and `c` the second. A name that ends in `_y` takes the second
  actor, any other name the first. `a` and `t` give `auRig`, `c` gives `cuRig`. For other letters, give `--rig`. A
  `note:` line names the rig.
- The tool looks for the rig in `<package>`, then in each `--rigs` path. Without `--rigs`, it then looks in the game
  install. With `--rigs`, it does not look in the game install.
- `import` reads the clip from `<package>`, else from each `--base` path. Without `--base`, it then reads the clip from
  the game install. With `--base`, it does not look in the game install.
- A folder or a package file that the tool cannot read (no permission, or in use by another program) does not stop
  the search. The tool writes one `warning:` line with its path and goes on with the others. A link to a folder is
  followed, and each real folder is read one time, also when a link leads back to a parent folder.
- A package that holds the clip or the rig, but cannot give its data, stops the run with an error. The tool does not
  take the copy of a later package then, because that copy is an older one.
- An empty entry for the clip, the rig or the clip header is the record with which a delta build of the game removes
  a resource. The search of a folder stops at it, a `note:` line names the package and the key, and the resource
  counts as not found there. In a package file that you give (`<package>`, or a file of `--rigs` or `--base`), an
  empty entry counts as "this package does not hold it", with no note, and the search goes on. A file that you give
  and that also lies below a folder of the search is read again there, as a package of that folder.
- Data under the key of the rig that is no rig with bones (a damaged rig, or other data) stops the run with an error
  that names the rig, the package and the size of the data.
- A `--rigs` or `--base` path that does not exist is an error, also when the search does not reach it.

The workflow (each command was run as shown, with the game on Steam):

```bash
$T blender check                                             # 1. is Blender there?
$T blender export a_motive_bladder_idle_dance_x adult.blend  # 2. clip and rig -> .blend (both come from the game install)
$T blender export-rig cuRig child.blend                      # 3. the target rig, to move the clip to another rig
#                                                              4. in Blender (by hand or with a transfer script), put the
#                                                                 movement of adult.blend on the rig of child.blend, and save it
$T blender import child.blend mymod.package a_motive_bladder_idle_dance_x --name c_motive_bladder_idle_dance_x --output out.package  # 5.
$T scan out.package --roundtrip                              # 6. the result still parses and round-trips
```

Step 5 reads the movement from `child.blend`, the file of the child rig, and takes the events and the other data from
the adult clip. To change a clip on its own rig, leave out steps 3 and 4 and `--name`, and import `adult.blend`.

Real output of step 2 and step 5 (the `note:` lines on stderr, paths shortened). For this run, step 4 gave the action
of `adult.blend` to the rig of `child.blend` with no change of its values:

```
note: clip 6B20C4F3:00000000:2200D68D84C323C0 from <game>/Data/Client/ClientDeltaBuild0.package
note: rig auRig (the actor 'a' of the clip name)
note: rig auRig from the game folder <game> (Steam)
Wrote adult.blend: 165 bones, 97 bones with curves, 166 ticks
note: clip 6B20C4F3:00000000:2200D68D84C323C0 from <game>/Data/Client/ClientDeltaBuild0.package in the game folder <game> (Steam)
note: removed 21 IK channels (use --keep-ik to keep them)
Wrote out.package: 6B20C4F3:00000000:777E318A4D1876B2, 166 ticks, 131 bone channels
```

What the `.blend` holds: one armature named `rig` with the game bone names, one action with the clip name, 30 frames
per second, and frame 0 is tick 0. Only a bone that has a channel gets curves. It has no body mesh. The action has no
manual frame range: its keys give the length of the clip. If no channel has a key at the last tick, export adds one key
there with the value that holds. If no channel has a key at tick 0, export adds one key there in the same way. A key
at or after the tick count of the clip is not exported, and a warning counts such keys. A channel whose keys all lie
there keeps the value of its first key. No clip of the game has such a key.

How the packages relate:

- `<package>` receives the clip. It must exist. For a new mod, make an empty one: `$T pack <dir> <package>` with an
  empty `<dir>/resources/` folder.
- `--base` says where the base clip comes from when `<package>` does not hold it. For a mod, that is the game folder.
- `--output` is required. It is a copy of `<package>` with the new clip. The tool never writes to `<package>`.
  `import`, `export` and `export-rig` refuse an output that is a file that the run reads or that its search can read,
  also with `--force`: the `.blend` of `import`, `<package>`, the package that holds the clip, the rig or the clip
  header, each package file of `--rigs` and `--base` and each `*.package` below a folder of them, and each
  `*.package` of the game folder when the run searched it. They do not refuse another path in the game folder or in a
  Mods folder: give the output a scratch path. Add `--force` to replace an existing output file.
- `--name <clip name>` stores the clip under that name and under the instance of that name. If `<package>` holds the
  old clip, the output holds the old clip and the new one. A clip that comes from `--base` or the game is not copied.
  Without `--name`, the clip keeps its key.
- The instance of a clip name is the FNV-64 hash of the lower-case name (`FnvHash.Fnv64Lower`), as the game stores
  its clips and as a state machine finds them. In the example above, the output holds the clip under
  `777E318A4D1876B2`, the instance of the game's own `c_motive_bladder_idle_dance_x`, so the mod replaces that clip.
  The legacy routine `FNV64CLIP.GetHash` gives another value for most names, and the game does not use it.
- If `<package>` holds another clip under the instance of the new name, the output holds the new clip in its place,
  and a warning says so. If that other clip has a clip header and the new clip has none, the output does not hold
  that header, and a second warning says so. If the new name gives the key of the clip itself (the same name in
  another letter case), the clip is replaced.
- The output is written under a temporary name beside it (`<output>.tmp-xxxxxxxx`, with the part of the output name
  cut when the whole name would have more than 255 bytes) and renamed. `export` and `export-rig` write one such file.
  `import` writes two: a copy of `<package>`, and the file that the save of that copy writes beside it (its name is
  cut in the same way). The files exist only after Blender ends. A failed run removes them, and so does a run that
  you cancel (the first Ctrl+C, Ctrl+\, SIGTERM or SIGHUP). A second request to stop, or SIGKILL, can leave them:
  delete them.

What `import` does:

- It reads an armature in pose position. An armature that is set to "Rest Position" shows its rest pose at every
  frame, so import sets pose position for the read and writes a warning.
- A solo NLA track (the star of a track) makes Blender play that track alone and not the action. Import turns solo
  off for the read, so that the action moves the armature, and writes a warning.
- Time stretching of the scene makes a frame show the keys of another frame. Import turns it off for the read and
  writes a warning.
- Import compares the pose with the keys of the action at nine frames of the clip. If they differ, it writes a
  warning with the number of curves and one example. The causes are an NLA strip that Blender blends with the action,
  a driver, or a muted curve. The result holds the pose as Blender shows it.
- An action plays over an NLA strip only for the values that it has curves for. For those values, a strip below an
  action that plays in full changes nothing and gives no warning. A value that only a strip moves is part of the
  result, and import writes a warning with the number of such values and one example.
- It reads the final pose of each frame, with constraints applied. You do not need "Bake Action" in Blender when the
  armature has an action of its own. An armature with no action (moved only by constraints) needs `--action`: import
  assigns that action to the armature for the read, as the Sims 4 Studio tutorial does when it sets the active
  animation, and the constraints then apply on top.
- The keys of the action give the length of the clip: the first key is tick 0 and the last key is the last tick. A
  manual frame range of the action does not change that; a warning says when keys lie outside it. If the tick count
  differs from the base clip, a `note:` gives both counts.
- It keeps the events, the slot assignments and all other data of `<clip>`. It replaces the bone movement. Channels
  that it keeps lose their frames after a new, shorter end. Events after the new end are kept, and a warning counts
  them.
- A bone gets a channel if the clip had one for it, or if it moves away from its rest pose.
- It removes the IK channels and prints their count. Use `--keep-ik` to keep them.
- It updates the clip header of the clip and stores it with the clip. For a clip of `<package>`, that is the header in
  `<package>`. For a clip of a folder (`--base` or the game), it is the header in `<package>` if it holds one, else
  the header of the `ClipHeader.package` files below that folder, else the header in the package of the clip. With no
  header, a warning says that the output has none.
- It reads the only armature of the file, or `--armature`, and the action of the armature, or `--action`.
  The scene must run at 30 frames per second. The armature must be visible in the view layer: import makes an
  armature visible that is disabled in viewports or hidden, and stops when its collection is excluded from the view
  layer.

Limits:

- The `.blend` has bones only, with no body mesh.
- Root motion is not exchanged. Channels whose target is no bone of the armature (the root motion channels of a walk
  clip) keep the values of the base clip, and a warning says so. A walk that you move to another rig keeps the root
  motion of the base clip.
- `export` refuses a clip whose tick is not 1/30 second.
- The feature is tested with Blender 5.3 only. 4.5 is the lowest version that the code accepts, and it is not tested.
- A `.blend` opens only in the Blender version that saved it or a later one.
- The search for the game install is tested on Linux with Steam. The Windows registry and the macOS locations are not
  tested on a real install.
- No clip that this feature wrote was played in the game.
- Run the Blender tests as "Build and test" says.
  `docs/agent-guide.md`, "Animations in Blender", describes the exchange file and the library entry points.

### CAS morphs

`ts4tools morph` makes the files of a CAS morph with the code of `TS4Tools.Morphs`, a port of TS4 MorphMaker. It needs no
display and no Blender. `$T morph --help` is the authority on options and messages. The actions:

- `export-mesh` writes GEOMs of a package to an OBJ or MS3D file that you edit in a 3D program.
- `add-ids` gives each vertex of the base mesh GEOMs a vertex ID. `bgeo` needs these IDs in the base mesh.
- `bgeo` builds a blend geometry from a base mesh and the same mesh with the morph (OBJ or MS3D).
- `dmap` builds the shape map and the normals map from a base and a morph OBJ mesh.
- `bonedelta` builds a bone delta from the values of the bones in a JSON file.

Rules:

- `--output` is always a new package. With `--package`, the output is a copy of it with the new resources. A new
  resource takes the place of the entry with its key, and when the package holds more than one entry with that key,
  the output holds only the new one. A `note:` line says so, with the count of entries when it is more than one.
  Without it, the output holds the new resources only.
- An output that is a file that the run reads, or that its rig search can read, is a usage error, also with
  `--force`: `--package`, the `<package>` of `add-ids` and `export-mesh`, a mesh or bone file, each package file of
  `--rigs` and each `*.package` below a folder of `--rigs`, and each `*.package` of the game folder when the run
  searched it for a rig. So `--package` and the `<package>` of `add-ids` and `export-mesh` are never changed. The
  tool does not refuse another path in the game folder or in a Mods folder (a new file, or `Resource.cfg`): give the
  output a scratch path.
- The output is written under a temporary name beside it and renamed, so a failed or cancelled run writes no file.
  Add `--force` to replace an existing output. The tool looks for an existing output one time, at the start of the run:
  do not give two runs the same output at the same time, because the run that ends last replaces the file of the other.
- `--rig` names the rig by its name (`auRig` for a human teen to elder) or by its key. The rig search is the one of `blender`: each `--rigs`
  path in turn (a package file, or a folder whose packages are read in the order of the game), else the game install
  (`TS4TOOLS_GAME_DIR`, then the Steam library, the EA app entry and the default folder). With `--rigs`, the game
  install is not searched. A `note:` line names the game folder when the rig comes from there. `export-mesh` needs a
  rig for an MS3D file only, and `bonedelta` for global space.
- The defaults are the settings of MorphMaker when it starts, with one exception: `bonedelta` has no default rig. The form
  starts with the adult rig chosen, and the tool carries no rig data, so the rig comes from `--rig`. Two defaults are
  not obvious: `bonedelta` reads rotations in radians (`--unit degrees` changes that), and the values are in global
  space (`--space local` changes that). Global space needs `--rig`, so a call with neither option gives a usage error.
  `dmap --age-gender` follows the species, as the form does. For Human the default is
  `Teen,YoungAdult,Adult,Elder,Female`. For another species it is `Teen,YoungAdult,Adult,Elder,Male,Female`, and
  `Infant` or `Toddler` for that species is a usage error (exit 2).
- A name (`--name`) has only printable ASCII characters. The keys come from it: FNV-64 of the lower-case name with the
  high bit set. `dmap --name` uses `<name>_Shape` and `<name>_Normals`. To replace a resource of the game for a test,
  give its key: `bgeo --key` and `bonedelta --key` in place of `--name`, `dmap --shape-key` and `--normals-key`. The
  key is taken with its group and instance as they are, and its type must fit the action.
- A key of the wrong type, and a `--names` value that the file cannot hold, are usage errors (exit 2), found before
  any file is read.

```bash
K=015A1849:000B79EA:E647B5B6CE7BE6DF                           # a GEOM key of the base mesh (see `$T list`)
$T morph add-ids base.package $K --output numbered.package     # 1. vertex IDs
$T morph export-mesh numbered.package base.obj $K              # 2. the base mesh, with #vid lines
#                                                                 3. copy base.obj to morph.obj and edit the copy
$T morph bgeo base.obj morph.obj --name my_morph --output bgeo.package   # 4. the blend geometry
$T morph bonedelta edits.json --name my_morph --output bond.package --space local   # 5. the bone delta
$T scan bgeo.package --roundtrip                               # 6. the result still parses and round-trips
```

For a deformer map, export a body mesh with `--uv-set 1` and no vertex IDs, edit a copy, and run `morph dmap`.

Limits:

- Tests compare the builders with the code of MorphMaker on made-up meshes. One test in the game (2027-01-01, macOS)
  showed the change of a blend geometry, a pair of deformer maps and a bone delta of scales that this command made
  under keys of game files. A second test that day showed a bone delta with a rotation (the eyes, turned by 38
  degrees). A third test showed a bone delta under a new key, through a Sim modifier under a new key that the chin
  slider of the game names. No MS3D file that the command wrote was opened in MilkShape 3D.
- `docs/agent-guide.md`, "morph", has every option, message and rule, the bone file and the differences from MorphMaker.

### Typed edits (library script)

For anything the CLI cannot do (read or change the fields of a binary resource, add or delete in one step), write a
single-file C# script against the libraries. Keep it outside the repository (so the repo's build rules do not apply to
it) and point `#:project` at your checkout. This script was run as shown:

```csharp
#:project /path/to/TS4Tools/src/TS4Tools.Core/TS4Tools.Core.csproj
#:project /path/to/TS4Tools/src/TS4Tools.Wrappers/TS4Tools.Wrappers.csproj
using TS4Tools;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

// usage: dotnet run edit.cs -- <in.package> <out.package>
File.Copy(args[0], args[1], overwrite: true);                       // never edit the original
await using var package = await DbpfPackage.OpenAsync(args[1], readWrite: true);   // default is read-only

var key = new ResourceKey(0x220557DA, 0, 0x1);                      // add a string table
var stbl = new StblResource(key, ReadOnlyMemory<byte>.Empty);
stbl.Add(FnvHash.Fnv32("Hello"), "Hello");
package.SetCompression(package.AddResource(key, stbl)!, 0x5A42);    // new resources are stored raw unless asked

foreach (var e in package.FindAll(e => e.Key.ResourceType == 0x220557DA).ToList())
{
    var s = (StblResource)await package.GetResourceAsync(e);        // typed read
    foreach (var entry in s.Entries) Console.WriteLine($"{e.Key} 0x{entry.KeyHash:X8} {entry.Value}");
    s[FnvHash.Fnv32("Hello")] = "Hello, edited";                    // typed edit
    package.ReplaceResource(e, s);                                  // required: a wrapper is a snapshot
}

var gone = package.Find(new ResourceKey(0x03B33DDF, 0, 0x2));       // remove a resource
if (gone is not null) package.DeleteResource(gone);
await package.SaveAsync();
```

`dotnet run edit.cs -- in.package out.package` needs only the .NET 10 SDK (on Linux, Microsoft's build; see "Build and
test"). [docs/agent-guide.md](docs/agent-guide.md)
documents the API (opening, finding, each wrapper type, adding, deleting, re-keying, saving, hashing) with samples that
the test suite compiles and runs.

Notes:
- `unpack --type 0xT[,0xT]` writes only the files of those types (the syntax of `list --type`). `manifest.json` still
  lists every resource in index order, marks each one that was not written `"unpacked": false`, and names the source
  package with its path, size and SHA-256 (manifest `formatVersion` 3, which an older `ts4tools` refuses). `pack` copies
  the resources that were not written from that package as they are: the same stored bytes, compression label and
  order. If the package is missing or is not the same file, `pack` stops before it writes anything; give its new place
  with `pack --source <package>`. `pack` does not open a network or device path from the manifest (one that starts
  with two separators, or a separator and `?`, for example a package that was unpacked from a network share), nor a
  path that is not absolute on this system: give it with `--source`. `unpack --type` and a `pack` that copies need the
  package not to be open for writing in another program (a plain unpack does not). Such a resource has no file, so you
  cannot drop it by deleting a file: unpack its type too. A file with the name that a full unpack gives such a resource takes its place (it counts as edited): no `.n` suffix is the first resource with the key in index order, `.1` the second, and so on. A suffix beyond the resources with the key adds a duplicate, and of two files for one resource the first in name order takes the place and the other is added as a duplicate. Added files of other keys pack as usual. A type with no resource in the package gives a
  `note:` line. The manifest holds the absolute path of the source, which can show your account name.
  A resource that was not unpacked is not read: a damaged zlib stream in it gives no warning, is not in
  `repaired-reads.txt`, and is copied as it is.
- Unchanged unpack -> pack is resource-for-resource identical, except RefPack-compressed (0xFFFF) resources, which are re-encoded as ZLIB (0x5A42); `pack` warns and `compare` reports the label change. A ZLIB entry whose zlib stream is as long as its data (some mods) can come back labelled 0x0000 with the same data.
- A resource whose stored zlib stream is damaged (wrong or missing checksum, or shorter than its index size) is read as repaired data. `pack`, a replace and a changed compression label (`SetCompression`) store that data with a correct checksum; a save that does not touch the entry keeps the damaged stream, and so does `pack` for a resource that `unpack --type` did not write. `unpack` and `extract` warn (`unpack` lists every such file in `<dir>/repaired-reads.txt`), `compare` prints a `note:` line and `scan` counts it as `repaired-read`.
- `pack` holds all resource data of the files in memory (~3 GB peak for the 750 MB ClientFullBuild0). A resource that it copies from the source of `unpack --type` is read when it is written, one at a time.
- `pack`, `replace --output` and the `asm` edits write to a temporary file beside the output
  (`<output>.tmp-xxxxxxxx`, the part of the output name cut when the whole name would have more than 255 bytes) and
  rename it. `replace` without `--output` writes such a file beside the package and copies it back over the package.
  If that copy fails, the file is kept and the error names it. `replace --output` writes two: a copy of the package,
  and the file that the save of that copy writes beside it. `simdata update` writes two for a package (the same as
  `replace --output`, or one when the output is an unchanged copy), and one beside each SimData file that it writes in an unpack folder or a list of files. A
  failed run removes the files, and so do Ctrl+C and
  Ctrl+\ (`error: cancelled`, exit 1). SIGTERM, SIGHUP and SIGKILL end the tool at once and can leave them: delete
  them.
- Never point `pack`, `replace` or `--output` at files in the game install or a user's Mods folder; write to a scratch copy.
- `scripts/scan-unsupported.sh [gameDir]` (pass `gameDir`: the default is one machine's Steam path) scans a game install read-only and regenerates `docs/unsupported-resources.md` (+ `artifacts/unsupported-resources.json`, gitignored).

## Rules in brief

- Legacy first: find the legacy implementation, port its algorithm faithfully, cite it in a `// Source: file lines N-M` comment (required for every file in `src/TS4Tools.Wrappers`).
- Legacy is the default, not a hard rule. The current game decides what is correct, and a difference from legacy is right when it is a material benefit to the product. State each planned difference from legacy in a comment, with the reason. Avoid breaking changes in `TS4Tools.Compatibility`, the legacy API for plugins, if possible.
- For CAS morphs and the formats of TS4 MorphMaker, `legacy_references/TS4MorphMaker/` is the second reference, with the same rules (port, cite `// Source:` lines, never modify it). When the two disagree about a package resource and game data shows which one is right, the game decides. Otherwise MorphMaker wins for the formats that it reads or writes: take the MorphMaker reading, and take the s4pi reading only for a file that the MorphMaker reading does not read, so that the file still opens. Resolve the case in the same work, do not leave an open issue for it, and record it in `DECISIONS.md` (D-0024). A setter or a writer never puts a resource into a form (a version, a layout, the width of a field) that no game file has and that MorphMaker does not give to a resource that it makes: such a form is kept only, and is written only for a resource that was loaded with it (D-0026). "TS4 MorphMaker is the reference for morphs" gives the full rule.
- Never add `using System.*` to `.cs` files. Add a `<Using Include="..."/>` to the `.csproj`.
- Run `scripts/check-format.sh` before you commit (`--fix` corrects the files). CI fails on a formatting problem.
- Validate every count, offset and size read from a package before using it.
- A wrapper that returns the bytes it kept from the load until an edit, and then runs a writer, implements `IWriterCheck` (internal, in `TS4Tools.Wrappers`), so that the round-trip checks run that writer.
- Unsubscribe event handlers you subscribe (track them; no lambdas in loops).
- Never write to the game install or to a user's Mods folder from tests or tools. Use temp directories.
- Dependencies must be under a GPLv3-compatible licence; see `docs/licensing.md`. CI checks this
  (`python3 scripts/third_party_notices.py check`).
- A Python script of the `scripts` folder must run on the Python version of the game, now 3.7 (the game install has
  `Game/Bin/python37_x64.dll`). CI runs `python -m unittest discover -s scripts/tests` on that version. The Blender
  scripts (`src/TS4Tools.Blender/Scripts`, `tests/TS4Tools.Blender.Tests/Scripts`) are the exception: they run in
  the Python of Blender and can use what the Blender versions that the tool accepts support. See `DECISIONS.md`
  D-0017.
- Commits: conventional (`feat|fix|docs|test|...`) with a body that explains WHY.

The sections below give the full text of these rules.

## Development philosophy

### Legacy code is the starting point

The legacy s4pi/s4pe code in `legacy_references/Sims4Tools/` is a working implementation. The Sims modding community
used it for years on real `.package` files. It is also more than four years old, and it does not show the current
state of The Sims 4. The game has resource types and versions that legacy does not know, and some legacy behavior is
not the best for a user.

So legacy is the default, not a hard rule:

- Start from legacy. Find its implementation and understand it before you write code. If something in it looks odd,
  find out why before you decide that it is wrong.
- Port its algorithms faithfully where the game still reads and writes the data as legacy does. Modernize the syntax,
  not the logic. For those formats, legacy is the test oracle: if your output differs from legacy for the same input,
  your implementation is probably wrong.
- The current game decides what is correct. When legacy and the game disagree, follow the game. The evidence is real
  game data and mod data (see `docs/real-data-validation.md` and `docs/unsupported-resources.md`).
- Break from legacy when the break is a material benefit to the product. Examples: a resource type or a version that
  legacy cannot read, a legacy behavior that loses the edits of a user, a check that stops a damaged file. "Legacy does
  the same" is not enough reason to keep a behavior that is worse for the user, and it is not enough reason to reject a
  review finding.

### How to break from legacy

1. Read the legacy code first, as for every feature.
2. Write a comment that says what legacy does (file and lines), what this code does, and why it differs. Use the words
   "planned difference from legacy", so that a search finds every such place.
3. Add a test for the new behavior. Where the reason is the current game, test against real game data if you can (see
   `docs/real-data-validation.md`).
4. If the difference changes the API, the CLI or the documented behavior of a release, add an entry to `CHANGELOG.md`
   in the same pull request.

The compatibility layer is different. `TS4Tools.Compatibility` gives recompiled plugins the legacy `s4pi.*` API, and
those plugins belong to other people. Avoid a breaking change there if possible: keep its public signatures and its
behavior as legacy has them, and put a difference from legacy in the other projects. If a break in this layer cannot
be avoided, state it in `CHANGELOG.md`.

### TS4 MorphMaker is the reference for morphs

TS4 MorphMaker (https://github.com/CmarNYC-Tools/TS4MorphMaker, GPLv3, by cmar) makes CAS morphs: sliders, presets,
deformer maps, blend geometry and bone deltas. Epic #137 brings its features into TS4Tools. Its code is the second
reference, next to s4pi.

- Where: `legacy_references/TS4MorphMaker/`, at commit `a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3` (2025-09-06).
  `legacy_references/` is git-ignored, so the folder is not in the repository. Run
  `scripts/get-morphmaker-reference.sh` to get it. The script clones the pinned commit and leaves out `bin/`, `obj/`,
  the signing key (`*.pfx`) and the native DLLs (`*.dll`). `--source <path>` clones from a local checkout.
- What it is the reference for: morph generation (`MakeDMAP.cs`, `MakeBGEO.cs`, `MakeBoneDelta.cs`), and the
  formats that it reads and writes: GEOM, BGEO, DMAP, BOND, SMOD, SIMO, CPRE, SPRE, HOTC, RIG, LRLE, Sculpt, OBJ and
  MS3D. It is the starting point, not the last word: the current game decides what is correct for every format.
  When s4pi also covers a format and the two disagree, the rule below applies.
- The same rules as for s4pi: port, do not copy. Cite the file and the lines in a `// Source:` comment, for example
  `// Source: legacy_references/TS4MorphMaker/src/BGEO.cs lines 126-140`. Never modify the reference.
- When s4pi and MorphMaker disagree about how to read or write one of these formats, the current game decides what
  is correct, as "Legacy code is the starting point" says. When no game data decides, MorphMaker wins. Resolve the case
  in the same work, and do not leave an open issue for it:
  - A reading is the TS4Tools reader with the layout of one reference. It keeps every check of the TS4Tools reader
    (`DECISIONS.md` D-0025), also a check that the tool of that reference does not make. Where that tool writes a
    value that such a check refuses, the reading accepts exactly the value that the tool writes, and no other.
  - A reading reads a file when it passes those checks and ends at the end of the data.
  - Take the MorphMaker reading of a file. A new resource, a default and a written file follow MorphMaker too.
  - Take the s4pi reading only for a file that the MorphMaker reading does not read, so that a file of s4pi still
    opens. A writer refuses data of the s4pi layout that the MorphMaker reading also reads, because the file would
    read back with other values.
  - This also holds where no file is read, for example for an exported image.
  - A value of a form selector (a version, a layout, the width of a field, a flag that changes which fields are
    stored) is allowed when game data has it or when MorphMaker gives it to a resource that it makes. Any other value
    is kept only: a resource that was loaded with it opens, saves and can be edited, but no setter or writer puts
    another resource into it. A new setter for such a property follows this rule (`DECISIONS.md` D-0026).
  - State each such choice as a planned difference from legacy.
  - Record the case in `DECISIONS.md`. D-0024 holds the cases of issue #140.
- Never copy its game data (`*.grannyrig`, `src/Resources/`), its native DLLs or its signing key into the repository
  or a release. `docs/licensing.md`, "TS4 MorphMaker", gives the licence review and the reasons.

The build, the tests, `scripts/check-format.sh` and `scripts/third_party_notices.py` read only `TS4Tools.sln` and the
files that git tracks, so they ignore the folder.

### Legacy analysis is mandatory

Before you implement a feature:

1. Find the legacy implementation. Search `legacy_references/Sims4Tools/s4pi/`, `s4pi Wrappers/`, and `s4pe/` for the
   relevant code.
2. Understand the algorithm: what the legacy code does and why.
3. Document the source. Add comments that give the legacy file and line numbers (for example
   `// Source: DSTResource.cs lines 197-270`).
4. Port with modern patterns. Rewrite with modern C#, `Span<T>` and async/await, but keep the core logic.
5. Validate. For the same input, compare the result with legacy. Where the code differs from legacy on purpose,
   validate the result against real game data.

A feature that legacy does not have (a new resource type, a command of the `ts4tools` CLI) still starts with this
analysis: find the nearest legacy code, and say in the comment that legacy has no counterpart and why.

### Source references apply to all files

Every file in `src/TS4Tools.Wrappers/` must include a `// Source:` comment:

- Resource classes: the legacy resource implementation.
- Factory classes: the legacy `AResourceHandler` class (for example
  `// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 423-433`).
- Helper and common classes: the legacy equivalent or the parent resource file.

This applies also when the modern pattern differs from legacy (for example factories in place of handlers). Document
what legacy code the modern implementation replaces.

When the legacy file you port from carries a notice that is not the GPL header (for example the zlib-licensed
`RLEResource.cs`), add that notice to `NOTICE`; see `docs/licensing.md`.

### Core principles

- Legacy first, and the game decides: start from what the legacy code does, follow the current game where the two
  differ, and break from legacy for a material benefit to the product
- No copy-paste: understand the "why" and rewrite with modern patterns
- Test-first from analysis: write tests from the behavior of s4pi/s4pe or from real game data, not from assumptions
- Cross-platform: must work consistently on Windows, macOS, Linux
- Plugin compatibility: avoid breaking changes in the legacy compatibility layer (`TS4Tools.Compatibility`) if
  possible, so that existing plugins keep working
- Format evolution: read all versions, write the latest format

### Forbidden practices

- Implementing features without first finding the legacy implementation
- Assuming the legacy code is wrong without thorough investigation
- Differing from legacy with no comment that states the difference and its reason
- Writing tests from assumptions instead of legacy analysis or real game data
- Using external libraries when legacy code provides a working algorithm
- Referencing s4pi/s4pe code outside of `legacy_references/Sims4Tools/`, or MorphMaker code outside of
  `legacy_references/TS4MorphMaker/`
- Adding `using System.*` directives to .cs files (use global usings in .csproj instead)

## Code quality

### C# patterns

- Use modern C# features (primary constructors, collection expressions)
- Async/await for all I/O operations
- Nullable reference types with explicit handling
- `Span<T>`/`Memory<T>` for efficient binary processing

### Global usings (CRITICAL)

**NEVER add `using System.*` directives to .cs files.** All common usings are declared as global usings in each project's .csproj file.

Available in `TS4Tools.Wrappers.csproj`:
- `System.Buffers.Binary` - BinaryPrimitives for endian-aware reading
- `System.Collections` - Collection interfaces
- `System.Diagnostics.CodeAnalysis` - Nullability attributes
- `System.Text` - Encoding, StringBuilder

Available in `Directory.Build.props` (all projects):
- `System`, `System.Collections.Generic`, `System.IO`, `System.Linq`, `System.Threading`, `System.Threading.Tasks`

Each project adds its own in its `.csproj` (for example `System.Collections.ObjectModel` in `TS4Tools.UI.csproj`); check
the `<Using>` items of the project you are editing.

```csharp
// BAD - DO NOT DO THIS
using System.Buffers.Binary;
using System.Text;

namespace TS4Tools.Wrappers;
public class MyResource { }

// GOOD - just use the types directly, they're globally available
namespace TS4Tools.Wrappers;
public class MyResource { }
```

If you need a namespace not in global usings, add it to the appropriate .csproj `<Using>` ItemGroup, not to individual .cs files.

### Event subscription management

Always track and unsubscribe event handlers to prevent memory leaks:

```csharp
// BAD - lambda subscriptions in loops are never unsubscribed
foreach (var item in items)
{
    var vm = new ItemViewModel(item);
    vm.PropertyChanged += (s, e) => { /* handle */ };  // Memory leak!
    _viewModels.Add(vm);
}

// GOOD - track subscriptions for cleanup
private readonly List<(ItemViewModel VM, PropertyChangedEventHandler Handler)> _subscriptions = [];

private void LoadItems()
{
    ClearSubscriptions();  // Clean up previous subscriptions
    foreach (var item in items)
    {
        var vm = new ItemViewModel(item);
        PropertyChangedEventHandler handler = (s, e) => { /* handle */ };
        vm.PropertyChanged += handler;
        _subscriptions.Add((vm, handler));
        _viewModels.Add(vm);
    }
}

private void ClearSubscriptions()
{
    foreach (var (vm, handler) in _subscriptions)
        vm.PropertyChanged -= handler;
    _subscriptions.Clear();
}
```

This pattern is critical in MVVM ViewModels where child ViewModels are created dynamically.

### Security for .package parsing

Never trust file values without validation:

```csharp
// BAD
var count = reader.ReadInt32();
for (int i = 0; i < count; i++) { /* process */ }

// GOOD
var count = reader.ReadInt32();
if (count < 0 || count > MaxReasonableResourceCount)
    throw new PackageFormatException($"Invalid resource count: {count}");
for (int i = 0; i < count; i++) { /* process */ }
```

Validate: array bounds, string lengths, file offsets, resource counts, loop counters.

### Writers that a round-trip check does not run

`ts4tools scan --roundtrip` and the real-data tests compare `Data` of a loaded wrapper with the loaded bytes. That
runs the writer of most wrappers. It does not run the writer of a wrapper that returns the bytes it kept from the
load until an edit (`TextResource` until the text is set, `RcolResource` for a resource with no chunk). An edit of
such a resource then runs code that no check ran on real data (issue #264).

- Such a wrapper implements the internal interface `IWriterCheck` (`src/TS4Tools.Wrappers/IWriterCheck.cs`). Both
  checks call it through `WriterCheck.RunWriter` and compare the result with the loaded bytes.
- `TryWriteFromState` returns false in two cases only: a read of `Data` runs the writer in the current state, or the
  wrapper has no writer for the current state. In the second case each setter and each list command must refuse the
  edit with an exception. A setter that takes the value and writes the stored bytes loses the edit of the user.
- A wrapper whose `Data` always returns the stored bytes has no writer and needs no interface. When no property
  setter changes what it writes, it carries `[ReadOnly(true)]`, so that the property grid offers no edit
  (`ReadOnlyWrapperGuardTests` makes sure of that).
- A wrapper that builds its output at each read of `Data` needs no interface: the plain comparison runs its writer.

## Commit messages

Use conventional commits with a "why" explanation:

```
<type>[scope]: <description>

[body explaining WHY - REQUIRED]
```

Types: feat, fix, docs, style, refactor, perf, test, build, ci, chore

## Docs

- [docs/agent-guide.md](docs/agent-guide.md): how to use the libraries and the headless `ts4tools` CLI to read and edit packages (samples are verified by `tests/TS4Tools.Core.Tests/DocSamplesTests.cs`, and those of the morph builders by `tests/TS4Tools.Morphs.Tests/DocSamplesTests.cs`)
- [docs/real-data-validation.md](docs/real-data-validation.md): validation against real game and mod packages
- [docs/unsupported-resources.md](docs/unsupported-resources.md): generated report of resource types and versions the wrappers do not handle (regenerate with `scripts/scan-unsupported.sh`)
- [docs/licensing.md](docs/licensing.md): licence audit of every dependency and of the code this project derives from
- [CHANGELOG.md](CHANGELOG.md): breaking changes of each release (API, behavior, CLI). Add an entry in the same pull request as a breaking change
- [DECISIONS.md](DECISIONS.md): the decisions that changed a contract, a rule or the direction of the project, each with its reason and the options that were not taken. Add an entry in the same pull request as such a change, when the reason of the change is not clear from the code alone. Read the entries before you change one of those decisions. The file gives the format and the rules of an entry
