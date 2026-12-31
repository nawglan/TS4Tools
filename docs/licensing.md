# Licensing audit

TS4Tools is licensed under the GNU General Public License version 3 (`PackageLicenseExpression` is `GPL-3.0-only` in
`Directory.Build.props`), with no additional restriction. This page records the licence of everything the project uses,
ships or derives from, and whether it can be combined with and distributed under GPLv3.

Audited on 2026-11-29 for issue #111. This is a technical licence review, not legal advice.

## Result

- Everything **shipped in a release** is under a GPLv3-compatible licence (MIT, BSD-3-Clause, SIL OFL 1.1).
- The **test-only** packages that were not compatible have been replaced: FluentAssertions 8 by AwesomeAssertions
  (#112), and Xunit.SkippableFact with its MS-PL dependency Validation by xUnit v3's built-in skipping (#113).
- The notices those licences require are in place: `LICENSE`, `NOTICE` and a generated `THIRD-PARTY-NOTICES.txt` (#114).

Verdicts: **OK** (compatible), **OK, notice** (compatible; its licence text must accompany binaries, which `THIRD-PARTY-NOTICES.txt` or `NOTICE` does),
**Replace** (incompatible; none at present), **Decide** (allowed either way; needs an owner decision).

## How the package list was produced

`dotnet list TS4Tools.sln package --include-transitive` gave the resolved packages. The licence of each was read from the
`<license>` element of its `.nuspec` in the local NuGet cache, or from the `LICENSE` file inside the package where the
`.nuspec` points to a file. The release column follows `.github/workflows/release.yml`: the full archive (`TS4Tools-<rid>`) holds the two
self-contained single-file executables (`TS4Tools.UI` and `ts4tools`) plus the licence files, so the UI project's dependencies and the .NET
runtime are shipped; test and build packages are not. The CLI archive (`ts4tools-cli-<rid>`) holds `ts4tools` and the
same licence files. Its `THIRD-PARTY-NOTICES.txt` is the file of the full archive, so it also lists the libraries of
the GUI, which the CLI archive does not hold: one file for both archives cannot miss a notice.

## 1. Runtime dependencies (shipped)

| Component | Licence | Read from | Verdict |
|---|---|---|---|
| .NET 10 runtime and base class libraries (bundled by self-contained publish) | MIT, plus bundled third-party components | `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT` in `Microsoft.NETCore.App.Runtime.*` | OK, notice |
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Skia, Avalonia.HarfBuzz, Avalonia.Win32, Avalonia.X11, Avalonia.Native, Avalonia.FreeDesktop, Avalonia.FreeDesktop.AtSpi, Avalonia.Remote.Protocol 12.2.0 | MIT | `.nuspec` | OK, notice |
| Avalonia.Controls.DataGrid 12.1.2 | MIT | `.nuspec` | OK, notice |
| Avalonia.Fonts.Inter 12.2.0 (package) | MIT | `.nuspec` | OK, notice |
| Inter font files inside Avalonia.Fonts.Inter | SIL OFL 1.1 | Upstream Inter project; not restated inside the package | OK, notice. The OFL permits bundling a font with software under any licence. |
| Avalonia.Angle.Windows.Natives 2.1.27548 (ANGLE, Windows only) | BSD-3-Clause | `LICENSE` in the package | OK, notice |
| SkiaSharp 3.119.4 and SkiaSharp.NativeAssets.* (native Skia) | MIT (bindings), BSD-3-Clause and others (Skia and its bundled libraries) | `.nuspec`, `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` in the package | OK, notice |
| HarfBuzzSharp 8.3.1.3 and HarfBuzzSharp.NativeAssets.* (native HarfBuzz) | MIT | `.nuspec`, `LICENSE.txt` | OK, notice |
| CommunityToolkit.Mvvm 8.4.2 | MIT | `.nuspec` | OK, notice |
| MicroCom.Runtime 0.11.7 | MIT | `.nuspec` | OK, notice |
| Tmds.DBus.Protocol 0.94.1 | MIT | `.nuspec` | OK, notice |

`TS4Tools.Cli`, `TS4Tools.Core`, `TS4Tools.Interfaces`, `TS4Tools.Wrappers`, `TS4Tools.Compatibility` and
`TS4Tools.Morphs` have no third-party runtime packages.

The bundled libraries listed in the SkiaSharp and .NET third-party notices were not checked one by one. Both lists are
published by their projects as permissively licensed, and both are reproduced in full in `THIRD-PARTY-NOTICES.txt`.

## 2. Build, test and tooling dependencies (not shipped)

| Component | Licence | Read from | Verdict |
|---|---|---|---|
| AwesomeAssertions 9.6.0 (replaced FluentAssertions 8, which is under the non-commercial Xceed licence; #112) | Apache-2.0 | `.nuspec` | OK |
| xunit.v3.mtp-off 4.0.3 (xunit.v3.assert, xunit.v3.common, xunit.v3.core.mtp-off, xunit.v3.extensibility.core, xunit.v3.runner.common, xunit.v3.runner.inproc.console), xunit.analyzers 2.3.0, xunit.runner.visualstudio 4.0.1 | Apache-2.0 | `.nuspec` | OK (Apache-2.0 is compatible with GPLv3). Replaced xunit 2 and the MS-PL Xunit.SkippableFact and Validation packages in #113. |
| Microsoft.NET.Test.Sdk, Microsoft.CodeCoverage, Microsoft.TestPlatform.* 18.12.0 | MIT | `.nuspec` | OK |
| coverlet.collector 10.1.1 | MIT | `.nuspec` | OK |
| Avalonia.Headless 12.2.0 | MIT | `.nuspec` | OK |
| Avalonia.BuildServices 12.0.0 (build-time only) | MIT | `.nuspec` | OK |
| Microsoft.SourceLink.GitHub, Microsoft.SourceLink.Common, Microsoft.Build.Tasks.Git 11.0.100, System.IO.Hashing 11.0.0 (build-time, `PrivateAssets="All"`) | MIT | `.nuspec` | OK |
| BenchmarkDotNet 0.15.8 | MIT (upstream) | Has a version entry in `Directory.Packages.props` but no project references it | OK; unused entry |
| Blender 5.3.1 (the optional external program that `ts4tools blender` starts) | GPL. `license/license.md` of the install says "GPU-GPL 3.0 or later" (sic; GPL-3.0-or-later), Copyright 2011-2026 Blender Foundation. `copyright.txt` of the same install says GPL version 2 or later. Its bundled libraries have other licences, listed in `license/license.md`. | `license/license.md` and `copyright.txt` in the Blender install | OK. TS4Tools starts Blender as a separate program. It does not link Blender and does not distribute it: no release archive holds Blender, and the user installs it. The embedded script `src/TS4Tools.Blender/Scripts/ts4tools_blender.py` is TS4Tools code (GPLv3). It imports Blender's `bpy` module at run time, inside the Blender process. Not a legal opinion. |
| lxml 5.4.0 (a Python package that `scripts/asm_batch.py` needs; the user installs it with `pip`, and the CI job `scripts-python-37` installs it) | BSD-3-Clause | `METADATA` and `LICENSE.txt` of the installed package. `LICENSES.txt` names parts under the ElementTree licence and a test runner under the GPL | OK. It is not combined with or distributed in the project. |
| The container image `python:3.7.17-bookworm` of Docker Hub (the CI job `scripts-python-37` runs in it): CPython 3.7.17 on Debian 12 | CPython: the PSF licence, `/usr/local/lib/python3.7/LICENSE.txt` of the image. The Debian packages have their own licences, not re-read in this audit | `.github/workflows/ci.yml` | OK. It runs in CI and is not combined with or distributed in the project. |
| GitHub Actions: `actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`, `actions/download-artifact`, `dependabot/fetch-metadata`, `softprops/action-gh-release` | MIT (upstream repositories; not re-read in this audit) | `.github/workflows/` | OK. They run in CI and are not combined with or distributed in the project. |

## 3. Code this project derives from

| Item | Licence | Read from | Verdict |
|---|---|---|---|
| Legacy Sims4Tools (s4pi/s4pe) | GPL "version 3 of the License, or (at your option) any later version" | File headers (for example `s4pi/Package/Package.cs`) and `gpl-3.0.txt` in the legacy tree | OK. Porting into GPLv3 code is permitted. The original copyright notices are carried in `NOTICE`. |
| `TS4Tools.Compatibility` (reproduces the `s4pi.*` namespaces and API signatures) | Same as above | Same | OK; covered by `NOTICE` |
| DDS code (`src/TS4Tools.Wrappers/ImageResource/Dds*.cs`, ported from legacy `s4pi Extras/DDSPanel`) | Legacy code is GPLv3-or-later and is itself derived from Dean Ashton's "DDS File Type Plugin for Paint.NET", MIT | `ViewDDS-Licence.htm` in the legacy tree | OK, notice. The MIT notice is in `NOTICE`. |
| RLE image code (`src/TS4Tools.Wrappers/ImageResource/RleResource.cs`, ported from legacy `s4pi Wrappers/ImageResource/RLEResource.cs`) | zlib licence, Copyright (c) 2014 Rick | Header of the legacy file | OK, notice. The zlib notice is in `NOTICE`, which marks the port as an altered version. |
| DXT compressor (`src/TS4Tools.Wrappers/ImageResource/DxtEncoder.cs`) | MIT, Copyright (c) 2006 Simon Brown. The file is a C# translation of libsquish's `alpha.cpp`, `colourblock.cpp`, `rangefit.cpp` and `maths.cpp` (same function names, variables and expressions), compared against the libsquish source on 2026-11-29. | libsquish source headers | OK, notice. The MIT notice is in `NOTICE`. `DxtDecoder.cs` is written from the format specification and does not follow libsquish's code. |
| RefPack compression (`src/TS4Tools.Core/Compression`) | Ported from legacy `s4pi/Package/Compression.cs`, GPLv3-or-later | `// Source:` comments | OK |
| FNV hashing | Ported from legacy; the FNV algorithm itself is public domain | Legacy code | OK |
| Third-party binaries in the legacy tree (`System.Custom.dll`, `squishinterface_*.dll`) | `System.Custom.dll` is built from the GPLv3 "CS System Classes" folder; libsquish is MIT | Legacy tree | OK. `legacy_references/` is git-ignored: none of it is tracked, built or shipped. The native libsquish DLLs are not called or bundled; see the DXT compressor row for the managed translation. |
| TS4 MorphMaker (the reference for the morph work of epic #137, in `legacy_references/TS4MorphMaker/`) | GPL "version 3 of the License, or (at your option) any later version", Copyright (C) 2014 C. Marinetti (cmar, CmarNYC) | `LICENSE` and the file headers at the pinned commit | OK. Porting into GPLv3 code is permitted. See "TS4 MorphMaker" below for the details, the dependencies and the files that are never copied. |

GPL-3.0-only versus GPL-3.0-or-later: the legacy code allows either. The owner decided on 2026-12-26 that the
project declares `GPL-3.0-only` (`DECISIONS.md` D-0014, issue #328). Four places state it, and they say the same:
`PackageLicenseExpression` in `Directory.Build.props`, the "License" section of `README.md`, the first paragraph of
`NOTICE`, and the License text of the About tab of the Settings window (`SettingsWindow.axaml`). The About tab said
"or (at your option) any later version" in the releases up to 0.7.0. `LicenceStatementTests` in
`tests/TS4Tools.UI.Tests` fails when one of the four places names a later version. The "or later" texts further down
in `NOTICE` are the notices of the legacy code, and they stay as they are.

### Survey of the legacy source headers

All 397 `.cs` files in the legacy tree (outside `bin/` and `obj/`) were searched for copyright and licence notices on
2026-11-29.

| Legacy files | Notice | Ported into TS4Tools? |
|---|---|---|
| 300 files | GPL "version 3 or (at your option) any later version". Holders: Peter L Jones (2009, 2010), Keyi Zhang (2014), Inge Jones (2014, 2016), Snaitf (2014), ChaosMageX (2014), Cmar and Peter Jones (2016), the Sims 4 Tools development team (2009 to 2016) | Yes. All are named in `NOTICE`. |
| `s4pi Wrappers/ImageResource/RLEResource.cs` | zlib licence, Copyright (c) 2014 Rick | Yes. Notice in `NOTICE`. |
| 14 files in `s4pi/Package/Compression/` and `s4pi/Package/SharpZipException/` | SharpZipLib: GPL version 2 or later with a linking exception. Mike Krueger (2001), John Reilly (2004), Free Software Foundation (2001) | No. TS4Tools uses .NET's `ZLibStream`; the `// Source:` comments mention SharpZipLib only to describe what legacy did. |
| `s4pe/DDSPreviewWidget/DDSRenderEngine.cs`, `DDSSurface.xaml.cs` | BSD-style, Copyright (c) 2010 LizardTech | No. No TS4Tools file names them as a source. |
| `s4pe Helpers/ModelViewer/Properties/AssemblyInfo.cs` | "Copyright Microsoft 2010" in a project-template assembly attribute | No. |
| 82 files with no notice | 34 `AssemblyVersion.cs`, 21 designer files, and 27 source files that carry no header | Some of the 27 are ported (for example the ModelViewer window and CAS part helper lists). They are part of the GPLv3-or-later s4pi/s4pe distribution, which ships `gpl-3.0.txt`. |

No further non-GPL code reaches TS4Tools through the legacy tree. The libsquish translation (above) did not come
through legacy source: legacy only called the native DLL.

### TS4 MorphMaker

Reviewed on 2026-12-19 for issue #138 (part of epic #137). The facts below come from the files of the pinned commit,
unless a row says otherwise. Where those files do not give a fact, the table says "not found".

TS4 MorphMaker is a Windows tool to make CAS morphs (sliders, presets, deformer maps, blend geometry, bone deltas).
TS4Tools uses it as a read-only reference: `legacy_references/TS4MorphMaker/`, which `scripts/get-morphmaker-reference.sh`
fetches. AGENTS.md gives the rules.

Origin:

| Fact | Value | Read from |
|---|---|---|
| Upstream repository | https://github.com/CmarNYC-Tools/TS4MorphMaker | `git remote` of a checkout |
| Pinned commit | `a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3` ("Add fairy occult type", 2025-09-06), the upstream head on the review date | `git log`, and a fetch of that commit from GitHub on 2026-12-19 |
| Licence | GNU GPL version 3 | `LICENSE` (the full GPLv3 text) |
| Licence of the code | GPL "version 3 of the License, or (at your option) any later version" | The header of 35 of the 50 `.cs` files in `src/` |
| Copyright holder | "Copyright (C) 2014 C. Marinetti". The header says that the author is user cmarNYC on modthesims.info. | The same 35 headers |
| Other names in the code | `src/LRLE.cs` starts with "by cmarNYC and tau534 on MTS". The header of `src/DMAP.cs` says "with thanks to EA/SimGuruModSquad for file description and code, and Kuree for initial translation into C#". The header of `src/BOND.cs` says "BoneDelta format originally from s3pe by Peter Jones". `src/Geometry.cs` says "Parts adapted from article 'A Vector Type for C#' by R. Potter on codeproject.com" (the source has double quotation marks around the title). `src/DisableButtonColumn.cs` (user interface code, no morph format) says "Taken from Microsoft" with a link to a sample of the .NET documentation. The project file gives `PublisherName` cmarNYC and "Copyright © 2017". `README.md` credits the people and groups that `LRLE.cs`, `DMAP.cs`, `BOND.cs` and `Geometry.cs` name. `NOTICE` names the three that the ported code of `DMAP.cs`, `BOND.cs` and `Geometry.cs` concerns, because the `TS4Tools.Morphs` package carries `NOTICE`. | `src/LRLE.cs` line 1, `src/DMAP.cs` lines 17-18, `src/BOND.cs` line 18, `src/Geometry.cs` line 23, `src/DisableButtonColumn.cs` line 1, `src/TS4MorphMaker.csproj` |
| Files with no notice | 15 `.cs` files: 9 designer files, `DisableButtonColumn.cs`, `GetIDStartNumber.cs`, `LRLE.cs`, `MorphPreview.xaml.cs`, `NameMap.cs`, `Program.cs`. They are part of the same GPLv3 repository. | Search of `src/*.cs` for "copyright" |
| Original author | cmar (CmarNYC) | The headers of the 35 files, and the About text in `src/Form1.cs` line 1028 ("by cmar") |
| Later maintainer | Andrew (GitHub user andrews4s). All 20 commits of the repository, from 2024-04-08 to 2025-09-06, are by this person. The first commit (`de188cd`) adds only `LICENSE` and `README.md`. The second (`dc7ce40`) imports cmar's last source release, `MTS_CmarNYC_1896914_TS4MorphMakerSource_4-19-23` (version 4.5.2). No commit adds a copyright notice. | `git log`, `git shortlog` |

Dependencies of MorphMaker. None of them is ported, called or shipped by TS4Tools:

| Dependency | Licence | Read from | Decision |
|---|---|---|---|
| `s4pi.Interfaces`, `s4pi.Package`, `s4pi.ImageResource`, `s4pi.Settings` (DLLs from `$(S4PI_LIB)`) | Not found in the checkout: it holds no copy of the DLLs. The legacy s4pi source is GPLv3-or-later (section 3 above). | `src/TS4MorphMaker.csproj` and the legacy tree | Not used. TS4Tools has its own code for these parts. |
| `DDSPanel` (DLL from `$(S4PI_LIB)`) | Not found in the checkout. In the legacy tree, `s4pi Extras/DDSPanel` is GPLv3-or-later and derives from Dean Ashton's MIT-licensed Paint.NET DDS plugin (section 3 above). | `src/TS4MorphMaker.csproj` and `ViewDDS-Licence.htm` in the legacy tree | Not used. TS4Tools has its own DDS code. |
| `System.Custom` (DLL from `$(S4PI_LIB)`) | Not found in the checkout. In the legacy tree it is built from "CS System Classes", which is GPLv3-or-later. | `src/TS4MorphMaker.csproj`, and the headers and `gpl-3.0.txt` of `CS System Classes` in the legacy tree | Not used. |
| `squishinterface_Win32.dll`, `squishinterface_x64.dll` (native libsquish for DXT compression) | Not found in the checkout: the DLLs carry no licence text. Each file is byte for byte the same as the copy in the legacy tree (`s4pi Extras/DDSPanel/`, same SHA-256). libsquish is MIT (see the DXT compressor row above). No `.cs` file of MorphMaker calls them. The project copies every `*.dll` to its output, for DDSPanel. | `src/`, `src/TS4MorphMaker.NET.csproj`, `sha256sum` | Never copied or shipped. The builders of phase 5 (#142) make no DXT image and call no DXT code, so TS4Tools needs no replacement for them (DECISIONS.md D-0028). |
| `Ookii.Dialogs.Wpf` 5.0.1 (NuGet) | Not found in the checkout. It gives only the name and the version. | `src/TS4MorphMaker.NET.csproj` | Not used. The Avalonia UI has its own dialogs. Read the licence before any use. |
| `WinForms.DataVisualization` 1.9.2 (NuGet) | Not found in the checkout. It gives only the name and the version. | `src/TS4MorphMaker.NET.csproj` | Not used. Read the licence before any use. |
| `System.IO.Compression` 4.3.0, `System.Resources.Extensions` 5.0.0, `System.Management` 8.0.0 (NuGet) | Not found in the checkout. | `src/TS4MorphMaker.NET.csproj` | Not used. TS4Tools uses the .NET 10 base libraries. |

Files of MorphMaker that are not code:

| Files | Finding | Read from | Decision |
|---|---|---|---|
| `src/TS4MorphMaker_TemporaryKey.pfx` | A signing key. | The file name | Never copied. The fetch script leaves it out. |
| 13 `src/*.grannyrig` files (one rig for each age and species) | Game data. 4 of them (`S4_Adult_RIG`, `S4_Child_RIG`, `S4_AdultFox_RIG`, `S4_Werewolf_RIG`) are byte for byte the same as RIG resources (type `0x8EAF13DE`) of the game install of 2026-12-19 (game version 1.130.60.1030). The other 9 have no byte-for-byte match in that install. They were not checked further. MorphMaker loads them from its own folder (`src/Form1.cs` lines 297-305). | SHA-256 compared with every RIG resource of the install | Never copied or shipped. TS4Tools reads rigs from the game install of the user. |
| `src/Resources/*.simgeom` (110 files), `src/Resources/*.deformermap` (8 files) | Meshes in the game's GEOM format and deformer maps in the game's DMAP format. None is byte for byte the same as a GEOM or DMAP resource of `Data/Client` of the install. MorphMaker embeds them as resources (`src/Properties/Resources.resx`) and uses them as base meshes (for example `src/MakeBGEO.cs` lines 52-103). Where they come from is not found. | The file headers, and SHA-256 compared with the GEOM and DMAP resources of `Data/Client` | Never copied or shipped. TS4Tools reads base meshes from the game install of the user. |
| `src/Resources/*.png`, `*.jpg` (skin textures), `src/Resources/yfRobeBase.obj`, `src/iconMorphs.ico` | Where they come from is not found. | The checkout | Never copied or shipped. |
| `src/DMapList.txt` (293 entries), `src/HotSpotList.txt` (296), `src/ModifierList.txt` (957), `src/PresetList.txt` (24) | Each line is a resource key and a name. Every key is a resource of the game install (1,570 of 1,570). For 293 of 293 DMap names and 947 of 957 modifier names, the instance is the FNV-64 hash of the lower-case name (`FnvHash.Fnv64Lower`), so the names are the game's own resource names. The hotspot and preset instances are small numbers, so their names cannot be checked by hash. So the lists are compiled from game data. Whether a tool or a person wrote the files is not found. | A script that looked up each key in the install and hashed each name | Not copied. A TS4Tools feature that needs such a list builds it from the game install of the user. |

The decisions in the tables follow from the rules of this project: TS4Tools ships no game data, no third-party binary
and no key. `legacy_references/` is git-ignored, so the reference itself is never part of the repository or of a
release.

Questions that only the owner of the repository can decide:

1. Contact with upstream. GPLv3 permits the port without permission. Do we tell the maintainer of CmarNYC-Tools
   (Andrew, andrews4s) about the port, as a courtesy (#137, #138)?
2. Where MorphMaker lives after the port. Option A: it stays its own app in CmarNYC-Tools and uses the TS4Tools
   libraries. Option B: its features move into the TS4Tools app and CLI (#137, phases 6 and 7). This needs an answer
   from the upstream maintainer too.
3. Where the credit to cmar goes in the docs and the UI (#137 asks for `NOTICE`, the docs and the UI). `NOTICE` has
   it now. The text and the place in the app are open.

## 4. Formats, names and data

| Item | Finding | Verdict |
|---|---|---|
| Field and type names observed in Sims4Studio JSON output (#108, #109, #131, the description wrappers of the simulation packages, and the CAS preset, hotspot, pelt, sim preset, timeline events, path, color timeline data and audio configuration wrappers of #133) | No Sims4Studio code or files are used; only names of fields. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
| Factory name of each tuning type (`src/TS4Tools.Cli/S4sFactoryNames.cs`) | Derived from the file names of a Sims4Studio tuning export. No Sims4Studio code or files are used; only names. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
| Swarm visual effect wrappers (`src/TS4Tools.Wrappers/EffectResource/`, types 0x1B192049, 0xEA5118B0 and 0x1B19204A) | Written from a survey of the game files; no code was copied. Field order and names of the container, visual effects, blocks and some particle fields follow Gibbed.Sims4 (`Gibbed.Sims4.SwarmFormats`, zlib licence, Copyright (c) 2014 Rick). Most component field names follow the Sims 3 s3pi EffectResource wrapper (s3pi-wrappers by ChaosMageX, which has no licence file; only names are used). The names of the 0x1B19204A members come from a Sims4Studio export. Third-party format notes without a licence were used only to cross-check the survey, and no name is taken from them alone. | OK, notice. The Gibbed.Sims4 zlib notice and the s3pi credit are in `NOTICE`. Not a legal opinion. |
| Catalog tag table (`src/TS4Tools.Wrappers/CatalogResource/Common/CatalogTagData.cs`, made by `scripts/catalog_tag_table.py`) | The names and numbers of the tag enums of the game (5,611 tags and 73 categories of game version 1.130.87.1020), read from the tag tuning of a game install, and 19 tags and 1 category that the game no longer lists, kept from the legacy s4pi list. Up to 0.7.0 the table held the 1,758 tags and 47 categories of that legacy list, the same kind of data. It holds identifiers and numbers only: no tuning text and no other game content. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
| Reverse-engineered game file formats | Independent implementations for interoperability, as in the legacy project. | No issue identified. Not a legal opinion. |
| S3TC/DXT texture compression | The S3TC patents have expired. | OK |
| VP6 video and EA audio formats | No wrapper decodes them today. | Re-check before adding a decoder. |
| Test fixtures | No binary or game data files are tracked (`git ls-files` shows only source, project, config and Markdown files). | OK |
| `docs/` reports (`real-data-validation.md`, `unsupported-resources.md`) | Contain counts, type IDs and package paths, no game content. | OK |
| `artifacts/` and `legacy_references/` | Both are git-ignored and are not part of the release archives. | OK |

## 5. Assets

No fonts, icons or images are tracked in the repository. The only bundled asset is the Inter font from
Avalonia.Fonts.Inter (section 1).

## 6. Distribution obligations

- **GPLv3 text**: `LICENSE` at the repository root, in every release archive and in every published NuGet package
  (packed from `Directory.Build.props`).
- **Attribution policy**: one `NOTICE` file at the repository root instead of per-file headers. It carries the
  copyright and licence notices of the s4pi/s4pe code and of the non-GPL code that reached this project through it
  (the zlib-licensed RLE code, the MIT-licensed DDS code and the MIT-licensed libsquish translation), and the
  attribution of TS4 MorphMaker. Each ported source file names its legacy origin in a
  `// Source:` comment. `NOTICE` is shipped in the release archives and the NuGet packages. When porting from one of the
  legacy files listed as not ported in section 3 (SharpZipLib, LizardTech), add its notice to `NOTICE` first.
- **Third-party notices**: `scripts/third_party_notices.py notices` writes `THIRD-PARTY-NOTICES.txt` from the restored
  packages of the published projects, for every runtime identifier with a publish profile: the .NET runtime's licence
  and third-party notices, the licence file of each bundled package (or the MIT text with the package's copyright line
  when it ships none), and the Inter font's OFL text from `scripts/licenses/`. The release workflow generates it and
  puts it in every archive. It is not committed, because it changes with every package or runtime version.
- **Keeping it current**: `scripts/third_party_notices.py check` runs in CI and fails when any resolved package, direct
  or transitive, has a licence outside the allow-list in that script. A package that states its licence only as a file
  fails until the file has been read and the package added to `FILE_LICENSES` in the script.

The README no longer describes the project as "for non-commercial use". GPLv3 does not allow adding such a restriction
to the licensed code.

## Adding a dependency

Before adding a package, read its licence from the `.nuspec` (or the licence file in the package) and add a row here.
Run `python3 scripts/third_party_notices.py check` after `dotnet restore`; CI runs the same check.
Acceptable without further review: MIT, BSD-2-Clause, BSD-3-Clause, Apache-2.0, ISC, Zlib, SIL OFL 1.1 (fonts), LGPL,
GPL-3.0. Not acceptable: non-commercial or other use-restricted licences, MS-PL, proprietary licences, GPL-2.0-only.
