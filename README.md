# TS4Tools

A modern, cross-platform package editor for [The Sims 4](https://en.wikipedia.org/wiki/The_Sims_4).

## About

TS4Tools is a **greenfield rewrite** of the venerable [s4pe/s4pi (Sims4Tools)](https://github.com/s4ptacle/Sims4Tools) project, rebuilt from the ground up using modern .NET and [Avalonia UI](https://avaloniaui.net/) to provide native cross-platform support for **Windows**, **macOS**, and **Linux**.

The original s4pe (Sims 4 Package Editor), based on the s4pi (Sims 4 Package Interface) library, has been an essential tool for The Sims 4 modding community since the game's release. This rewrite aims to preserve all the functionality that modders depend on while modernizing the codebase for the future.

## Goals

- **Cross-platform**: Native support for Windows, macOS, and Linux
- **Modern .NET**: Built on .NET 10+ with async/await throughout
- **Clean architecture**: Separation of concerns with interfaces, core library, and UI
- **Performance**: Efficient memory usage with Span<T>/Memory<T> and lazy loading
- **Extensibility**: Plugin-friendly resource wrapper system

## Technology Stack

- **.NET 10** - Latest .NET runtime
- **C# 14+** - Modern language features (`LangVersion` preview)
- **Avalonia UI** - Cross-platform XAML UI framework
- **CommunityToolkit.Mvvm** - MVVM framework
- **xUnit + AwesomeAssertions** - Testing

## Current Status

- DBPF package reader/writer (ZLIB + RefPack decode, legacy compression semantics, byte-identical save of untouched resources)
- WrapperDealer-style handler registry: all legacy wrapper types registered, disabled wrappers, plugin DLLs from a `Wrappers` folder
- 80+ resource wrappers (CAS, Catalog, RCOL/Mesh, Jazz, Image/DDS/DST/RLE/Thumbnail, SimData, STBL, NameMap, Text, …), including
  types legacy s4pi never handled (LRLE images, world data, further catalog types, tray items, households, lot blueprints,
  combined tuning, pickled Python data, lot, world, region and household descriptions, CAS presets, pelt presets, color
  timeline data, audio configurations, magalogs, visual effects, blueprint images, MTX catalogs, age/gender maps)
- Validated against a real game install and mod packages: every wrapped resource must parse and re-serialise byte-identically.
  In the latest scan all 156 resource types found in the game are wrapped, with no parse errors or round-trip
  mismatches (`docs/real-data-validation.md`, `docs/unsupported-resources.md`)
- Animation state machines (a TS4Tools addition): `ts4tools asm` lists and checks the state machines of a package or
  an unpack folder (states, connections, actors, parameters, clips, and the tuning that names them), in the XML form and
  in the binary packed XML form, and edits them with their references kept consistent (rename, connect, clone a state,
  add a state, swap a clip, add a selector or a choice so that a state plays another clip for one parameter value, remove a
  state, add or remove an actor or a parameter). `asm to-xml` writes a binary state machine as XML, and `asm graph` writes a
  state machine as a diagram in Mermaid text. `scripts/asm_batch.py` applies a list of edits and checks the result.
  The app edits a state machine in a window (menu command "State Machine Editor..."), with the diagram, the content of
  each state, the problems of the checker, undo, and a save into the package or, for a game state machine, into an
  override package (`docs/agent-guide.md`, "asm")
- Animations in Blender (a TS4Tools addition): `ts4tools blender export` writes an animation clip and its rig as a
  `.blend` file. `blender import` writes a package with the clip replaced by the animation of a `.blend` file.
  `blender export-rig` writes a rig with no animation. Use it as the target when you move a clip to another rig (for
  example adult to child). The clip and the rig come from a package or from the game install, which the tool finds.
  These commands need Blender 4.5 or later, and no other command needs Blender. The `.blend` has bones only, and root
  motion is not exchanged (`docs/agent-guide.md`, "Animations in Blender")
- CAS morphs (a TS4Tools addition): `ts4tools morph` writes GEOMs of a package to an OBJ or MS3D mesh file
  (`export-mesh`), numbers the vertices of a base mesh (`add-ids`), and builds a blend geometry (`bgeo`), the shape and
  normals deformer maps (`dmap`) and a bone delta (`bonedelta`) into a new package. It needs no Blender. A rig comes
  from `--rigs` or from the game install, which the tool finds (`docs/agent-guide.md`, "morph")
- `ts4tools` command-line tool: inspect, list, extract and replace resources, unpack and pack packages, compare packages and
  scan folders for wrapper coverage, without a display. `ts4tools hash` computes the FNV hash of a name, for the id of new
  tuning, a CAS part or a string (`docs/agent-guide.md`)
- s4pe GUI parity: multi-column browser and filter, editors/viewers for every wrapped type, property grid, commit/save workflow,
  import/export/copy/paste, helpers, DDS/RLE/DMAP tools, 3D model viewer
- Text editor XML pretty print (a TS4Tools addition): XML stored on one line opens indented, one element per line. Viewing
  it never changes the stored bytes; an edit made in that view is collapsed back to the single-line form on Apply (an edit
  that leaves the XML malformed is written as typed, and the editor warns about it while you type), and an edit made in the
  as-stored view is written as typed. Toggle it in the editor header; the default is the "Pretty-print single-line XML"
  option in Settings > Display. When a text cannot be pretty-printed, the toggle's tooltip says why. Copy, Save Preview and
  Open in Text Editor use the text as shown: indented with the toggle checked, as stored with it unchecked
- Show or hide the panes (a TS4Tools addition): View > Resource List (F6), Preview Panel (F7) and Package Info and Filter
  (F8) hide a pane with its splitter and give its space to the others. A pane gets its previous size back when shown again,
  and the choice is kept between runs. The resource list and the preview panel cannot both be hidden: hiding the second one
  shows the first again. While the filter strip is hidden and the filter is on, the status bar says so and gives the
  number of resources shown
- Kept edits (a TS4Tools addition): the text editor, the hex editor and the helpers work on a file in the folder
  `TS4Tools/Edits` in your Documents folder. When the application cannot apply the changes in such a file, it keeps the
  file there and the status bar names it. The folder also holds the file of a run that did not end (the window
  closed while the program was open, or the application or the computer stopped), and the file of the hex editor of a
  row of the property grid when the hex editor gave the file to a program that the application could not wait for.
  The application never deletes these files. You can delete them. Tools > Open Kept Edits Folder opens the folder,
  and the status bar says how many files of edits it holds.
  When the system gives no Documents folder, or the application cannot write there, the files go to the temporary
  folder of the system. The files that 0.6.2 and earlier kept stay in the temporary folder, and the application does
  not move them. Tools > Open Kept Edits Folder says when the temporary folder holds such files
- Copy the status (a TS4Tools addition): Edit > Copy Status Line (Ctrl+Shift+L), or Copy in the context menu of the
  status, puts the full status on the clipboard, also when the status bar cuts it
- `TS4Tools.Compatibility`: the s4pi public API (`s4pi.Interfaces`, `s4pi.Package`, `s4pi.WrapperDealer`, …) for recompiled plugins.
  Legacy-style wrapper plugins (`AResourceHandler` + `AResource`) placed in the `Wrappers` folder are used by the app's Value
  view, property grid and commit for resource types no built-in wrapper handles. **Binary compatibility with the original
  s4pi/s4pe DLLs is not provided** (they target .NET Framework and WinForms): plugins must be recompiled against
  `TS4Tools.Compatibility`.
- `TS4Tools.Morphs`: CAS morph tools, ported from TS4 MorphMaker (a TS4Tools addition). It reads and writes OBJ and MS3D
  mesh files, and it builds the deformer map, the blend geometry and the bone delta of a morph from a base mesh and a
  morph mesh. It finds the rig of a species and an age in the game install. `ts4tools morph` uses it (`export-mesh`,
  `add-ids`, `bgeo`, `dmap` and `bonedelta`). It has no user interface yet (`docs/agent-guide.md`, "morph", and "Morph
  builders (deformer map, blend geometry, bone delta)")
- Legacy FNV hashing (FNV-24/32/64/64CLIP), ExtList type tags, catalog tag names, FileTable/GameFolders
- Resource versions newer than the legacy s4pi snapshot are parsed where the layout has been verified against game data (for
  example CASP up to version 0x34); versions with no verified layout are shown raw rather than misparsed

## Downloads

Each tagged release on the GitHub Releases page has two archives per platform (`win-x64`, `linux-x64`, `osx-x64`
and `osx-arm64`). The Windows archives are `.zip` files, and the others are `.tar.gz` files.

| Archive | Contents |
|---|---|
| `TS4Tools-<rid>` | `TS4Tools.UI` (`TS4Tools.UI.exe` on Windows), the GUI package editor, and `ts4tools` |
| `ts4tools-cli-<rid>` | `ts4tools` (`ts4tools.exe` on Windows) only, the headless command-line tool (see `AGENTS.md` and `docs/agent-guide.md`). Use it for scripts, CI and machines with no display. Releases after v0.6.1 have this archive |

Both executables are self-contained single files that need no installed .NET runtime. The `ts4tools` file is the
same in the two archives of a platform.

From v0.2.0 each archive also contains `LICENSE` (GPLv3), `NOTICE` (attribution for the code this project derives from
or uses as a reference) and `THIRD-PARTY-NOTICES.txt` (licences of the bundled .NET runtime, Avalonia and other libraries).

Releases after v0.6.1 also have a `SHA256SUMS` file with the SHA-256 hash of each archive. To make sure that a
download is complete, put the file beside the archive and run `sha256sum --check --ignore-missing SHA256SUMS` (on
macOS, `shasum -a 256 --check --ignore-missing SHA256SUMS`). On Windows, run
`(Get-FileHash <archive> -Algorithm SHA256).Hash` in PowerShell with the name of the archive, and compare the
result with the line of that archive in `SHA256SUMS` (the letter case of the hash can differ). The file comes from the same page as the
archives, so it does not prove who made them.

The macOS executables are not signed with an Apple developer certificate and are not notarized. If macOS refuses to
start a downloaded executable, remove the quarantine mark that the browser set:
`xattr -d com.apple.quarantine ts4tools` (or `TS4Tools.UI`).

Releases v0.1.3 and earlier contain only the GUI; for those, build `ts4tools` from source.

Before you upgrade code or scripts to a new release, read [`CHANGELOG.md`](CHANGELOG.md). It lists the breaking changes
of each release.

## Building

```bash
dotnet build
dotnet test
dotnet run --project src/TS4Tools.UI
```

Building needs the .NET 10 SDK. **On Linux, use Microsoft's build** (`dotnet-install.sh`, or Microsoft's own packages)
rather than a distribution's source-built package such as Ubuntu's `dotnet-sdk-10.0`. Ubuntu's package uses the system
`libunwind`, which has a thread-safety bug that makes `dotnet build`, `dotnet test` and the tools crash intermittently
with `Internal CLR error (0x80131506)`. `AGENTS.md` ("Build and test") has the install commands and a one-line check.

This only concerns building from source. The release executables above are self-contained and need no .NET install.

## Original Project Credits

This project builds upon the foundation laid by the original s4pe/s4pi contributors. Without their pioneering work on Sims modding tools, this project would not exist. The sections below also credit the other projects that TS4Tools uses as a reference.

### Original Contributors

*Roughly in chronological order — [full details here](https://github.com/s4ptacle/Sims4Tools/graphs/contributors)*

- **Peter Jones** - Main author of s3pe/s3pi
- **[Rick](https://gib.me)** - A pioneer in TS4
- **[ChaosMageX](https://github.com/ChaosMageX)** - Initial s4p* setup; work on DATA, RIG and GEOM wrappers
- **[andrewtavera](https://github.com/andrewtavera)** - Mesh parts and other help
- **[granthes](https://github.com/granthes)** - Several contributions pre-release and in the early stages
- **[snaitf](https://github.com/Snaitf)** - Decoding and contributions for CCOL, COBJ, trims as well as bugfixes
- **IngeJones** - A kind lady who doesn't want her name mentioned
- **[Kuree](https://github.com/Kuree)** - Maintained the project in 2014 and 2015
- **[CmarNYC](https://github.com/cmarNYC)** - Continued contributions
- **[pbox](https://github.com/pboxx)** - Continued contributions
- **[Buzzler](https://github.com/BrutalBuzzler)** - Continued contributions

### TS4 MorphMaker

The work on CAS morphs (sliders, presets, deformer maps, blend geometry and bone deltas) uses
[TS4 MorphMaker](https://github.com/CmarNYC-Tools/TS4MorphMaker) as a reference.

- **cmar (CmarNYC)** - Wrote TS4 MorphMaker and the Xmods Data Library code in it
- **[Andrew](https://github.com/andrews4s)** - Maintains the CmarNYC-Tools repository, which holds cmar's last source
  release (version 4.5.2) and later changes

The MorphMaker source credits these people and groups for parts of MorphMaker that concern morphs and their formats:

- **tau534** - The LRLE image code of MorphMaker (`LRLE.cs`), together with cmar
- **EA / SimGuruModSquad** - The description of the deformer map file format, and the code that MorphMaker's deformer
  map code (`DMAP.cs`) comes from
- **Kuree** - The first translation of that deformer map code into C#
- **Peter Jones** - s3pe, which MorphMaker's BoneDelta code (`BOND.cs`) takes the BoneDelta format from
- **R. Potter** - The article "A Vector Type for C#" on codeproject.com. Parts of MorphMaker's `Geometry.cs` are adapted
  from it

TS4Tools takes no game data, binaries or signing key from TS4 MorphMaker. `NOTICE` has the copyright notice, and
`docs/licensing.md` has the licence review.

### Special Thanks

Without Peter Jones' work on s3pe/s3pi, this project would not exist. His philosophy to share and distribute this as an open source project will be carried on.

[Sims4Studio](https://sims4studio.com) names the resource types and fields that legacy s4pi never handled. The wrappers for those types take their type and field names from what Sims4Studio shows.

The visual effect (Swarm) wrappers take their field names from [Gibbed.Sims4](https://github.com/gibbed/Gibbed.Sims4)
by Rick Gibbed and from the Sims 3 s3pi EffectResource wrapper ([s3pi-wrappers](https://github.com/ChaosMageX/s3pi-wrappers)
by ChaosMageX). See `NOTICE`.

## Related Projects

- [s4pe/s4pi (Sims4Tools)](https://github.com/s4ptacle/Sims4Tools) - The original project this is based on
- [s3pi/s3pe](http://s3pi.sourceforge.net/) - The Sims 3 predecessor
- [TS4 MorphMaker](https://github.com/CmarNYC-Tools/TS4MorphMaker) - A reference for CAS morphs

## License

[GNU General Public License v3](http://www.gnu.org/licenses/gpl-3.0.html)

This project is licensed under version 3 of the GNU General Public License, and under no later version
(`GPL-3.0-only`). The original s4pe/s4pi project uses the same licence and also allows a later version.

The licence text is in [`LICENSE`](LICENSE). [`NOTICE`](NOTICE) carries the copyright notices and attribution for the
code this project derives from (s4pi/s4pe and others), and for code it uses as a reference (TS4 MorphMaker and others).
Third-party components and their licences are listed in [`docs/licensing.md`](docs/licensing.md).

### Disclaimer

TS4Tools is a community project. It is not affiliated with or endorsed by Electronic Arts or Maxis.

## Contributing

Contributions are welcome! Please feel free to submit pull requests.
