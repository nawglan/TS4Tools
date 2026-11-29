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
- `src/TS4Tools.Cli`: headless `ts4tools` command-line tool (inspect, unpack/pack, scan)
- `src/TS4Tools.UI`: Avalonia MVVM app
- `tests/`: xUnit v3 + AwesomeAssertions (all test projects are in `TS4Tools.sln`)
- `tests/TS4Tools.Wrappers.Tests/RealData/`: real game-data round-trip harness (skips when the game is absent; see
  `docs/real-data-validation.md`)
- `legacy_references/Sims4Tools/`: read-only s4pi/s4pe reference code, the **single source of truth**. Never modify it or
  `git add` it.

### Technology stack

- .NET 10, C# 12+ (`LangVersion` preview)
- Avalonia UI 12 with MVVM (CommunityToolkit.Mvvm)
- xUnit v3, AwesomeAssertions
- MSBuild with centralized package management (`Directory.Build.props`, `Directory.Packages.props`)

## Build and test

```bash
dotnet restore                               # restore dependencies
dotnet build                                 # must finish with 0 warnings
dotnet test tests/TS4Tools.Core.Tests        # run test projects one at a time
dotnet test tests/TS4Tools.Wrappers.Tests
dotnet test tests/TS4Tools.Compatibility.Tests
dotnet test tests/TS4Tools.UI.Tests
dotnet test tests/TS4Tools.Cli.Tests
dotnet run --project src/TS4Tools.UI         # the app
```

Run test projects individually. A root-level `dotnet test` can hit an unrelated Ubuntu SDK crash.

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

No checkout or .NET SDK needed: the release archives (`TS4Tools-<rid>.zip`/`.tar.gz`) also ship a self-contained `ts4tools`
(`ts4tools.exe` on Windows) next to the GUI executable; set `T` to that file instead. Releases v0.1.3 and earlier contain only
the GUI.

| Command | Purpose |
|---|---|
| `$T info <package> [--json]` | DBPF header fields and resource count |
| `$T list <package> [--type 0xT[,0xT]] [--json]` | resources in index order (`T G I tag memsize compression`) |
| `$T unpack <package> <dir> [--force]` | write `<dir>/manifest.json` + `<dir>/resources/<T>_<G>_<I>[.<n>]<ext>` (decompressed) |
| `$T pack <dir> <package> [--force] [--no-compress-new]` | rebuild a package from an unpack directory |
| `$T compare <a.package> <b.package>` | resource-for-resource diff; exit 1 if different |
| `$T extract <package> <key> <file>` | write one resource's decompressed bytes |
| `$T replace <package> <key> <file> [--output <new.package>]` | replace one resource (in place unless `--output`) |
| `$T scan <path>... [--roundtrip] [--json f] [--markdown f] [--types 0xT,..]` | report types/versions the wrappers cannot handle |

Keys: `TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII`, `0xT-0xG-0xI`, or the unpack file-name stem. Exit codes: 0 ok, 1 failure / differences / scan issues, 2 usage error.

Edit workflow:

```bash
$T unpack in.package work/            # 1. extract
#                                       2. edit work/resources/* (XML/text as text; STBL etc. via the library,
#                                          see docs/agent-guide.md); add files named <T>_<G>_<I>.<ext> to add
#                                          resources, delete files to drop them
$T pack work/ out.package             # 3. rebuild (header, order and compression restored from manifest.json)
$T compare in.package out.package     # 4. review what changed
$T scan out.package --roundtrip       # 5. every wrapped resource still parses and round-trips
```

Notes:
- Unchanged unpack -> pack is resource-for-resource identical, except RefPack-compressed (0xFFFF) resources, which are re-encoded as ZLIB (0x5A42); `pack` warns and `compare` reports the label change.
- `pack` holds all resource data in memory (~3.5 GB peak for the 750 MB ClientFullBuild0).
- Never point `pack`, `replace` or `--output` at files in the game install or a user's Mods folder; write to a scratch copy.
- `scripts/scan-unsupported.sh [gameDir]` scans a game install read-only and regenerates `docs/unsupported-resources.md` (+ `artifacts/unsupported-resources.json`, gitignored).

## Rules in brief

- Legacy first: find the legacy implementation, port its algorithm faithfully, cite it in a `// Source: file lines N-M` comment (required for every file in `src/TS4Tools.Wrappers`). If your output differs from legacy for the same input, you are wrong.
- Never add `using System.*` to `.cs` files. Add a `<Using Include="..."/>` to the `.csproj`.
- Validate every count, offset and size read from a package before using it.
- Unsubscribe event handlers you subscribe (track them; no lambdas in loops).
- Never write to the game install or to a user's Mods folder from tests or tools. Use temp directories.
- Dependencies must be under a GPLv3-compatible licence; see `docs/licensing.md`. CI checks this.
- Commits: conventional (`feat|fix|docs|test|...`) with a body that explains WHY.

The sections below give the full text of these rules.

## Development philosophy

### Legacy code is the primary source of truth

The legacy s4pi/s4pe codebase in `legacy_references/Sims4Tools/` is a **working, battle-tested implementation**. It has been used by the Sims modding community for years and correctly handles real-world .package files. When implementing any feature:

- **Trust the legacy code** - It works. If something seems odd, investigate why before assuming it's wrong.
- **Port algorithms faithfully** - The legacy code's algorithms are proven correct. Modernize the syntax, not the logic.
- **Use legacy as test oracle** - If your implementation produces different results than legacy for the same input, your implementation is likely wrong.

### Legacy analysis is MANDATORY

Before implementing ANY feature:

1. **Find the legacy implementation** - Search `legacy_references/Sims4Tools/s4pi/`, `s4pi Wrappers/`, and `s4pe/` for the relevant code
2. **Understand the algorithm** - Read and understand what the legacy code does and why
3. **Document the source** - Add comments referencing the legacy file and line numbers (e.g., `// Source: DSTResource.cs lines 197-270`)
4. **Port with modern patterns** - Rewrite using C# 12+, Span<T>, async/await, but preserve the core logic
5. **Validate against legacy** - Ensure equivalent behavior for the same inputs

### Source references apply to ALL files

Every file in `src/TS4Tools.Wrappers/` must include a `// Source:` comment, including:

- **Resource classes** - Reference the legacy resource implementation
- **Factory classes** - Reference the legacy `AResourceHandler` class (e.g., `// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 423-433`)
- **Helper/Common classes** - Reference the legacy equivalent or parent resource file

This applies even when the modern pattern differs from legacy (e.g., factories vs. handlers). Document what legacy code the modern implementation replaces.

When the legacy file you port from carries a notice that is not the GPL header (for example the zlib-licensed
`RLEResource.cs`), add that notice to `NOTICE`; see `docs/licensing.md`.

### Core principles

- **Legacy-first**: When in doubt, do what the legacy code does
- **No copy-paste**: Understand the "why" and rewrite with modern patterns
- **Test-first from legacy analysis**: Write tests based on s4pi/s4pe behavior, not assumptions
- **Cross-platform**: Must work consistently on Windows, macOS, Linux
- **Plugin compatibility**: Preserve public API signatures for existing plugins
- **Format evolution**: Read all versions, write latest format

### Forbidden practices

- Implementing features without first finding the legacy implementation
- Assuming the legacy code is wrong without thorough investigation
- Writing tests from assumptions instead of legacy analysis
- Using external libraries when legacy code provides a working algorithm
- Referencing s4pi/s4pe code outside of `legacy_references/Sims4Tools/`
- Adding `using System.*` directives to .cs files (use global usings in .csproj instead)

## Code quality

### C# patterns

- Use C# 12+ features (primary constructors, collection expressions)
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
- `System.Collections.ObjectModel` - ObservableCollection
- Common System namespaces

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

## Commit messages

Use conventional commits with a "why" explanation:

```
<type>[scope]: <description>

[body explaining WHY - REQUIRED]
```

Types: feat, fix, docs, style, refactor, perf, test, build, ci, chore

## Docs

- [docs/agent-guide.md](docs/agent-guide.md): how to use the libraries and the headless `ts4tools` CLI to read and edit packages (samples are verified by `tests/TS4Tools.Core.Tests/DocSamplesTests.cs`)
- [docs/real-data-validation.md](docs/real-data-validation.md): validation against real game and mod packages
- [docs/unsupported-resources.md](docs/unsupported-resources.md): generated report of resource types and versions the wrappers do not handle (regenerate with `scripts/scan-unsupported.sh`)
- [docs/licensing.md](docs/licensing.md): licence audit of every dependency and of the code this project derives from
