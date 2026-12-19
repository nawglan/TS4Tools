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

`TS4Tools.Cli`, `TS4Tools.Core`, `TS4Tools.Interfaces`, `TS4Tools.Wrappers` and `TS4Tools.Compatibility` have no
third-party runtime packages.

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

GPL-3.0-only versus GPL-3.0-or-later: the legacy code allows either. The project declares `GPL-3.0-only`
(`PackageLicenseExpression`, README and `NOTICE` all say version 3). **Decide**: switching to "or later" is permitted
and would mean changing those three places.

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

## 4. Formats, names and data

| Item | Finding | Verdict |
|---|---|---|
| Field and type names observed in Sims4Studio JSON output (#108, #109, #131, the description wrappers of the simulation packages, and the CAS preset, hotspot, pelt, sim preset, timeline events, path, color timeline data and audio configuration wrappers of #133) | No Sims4Studio code or files are used; only names of fields. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
| Factory name of each tuning type (`src/TS4Tools.Cli/S4sFactoryNames.cs`) | Derived from the file names of a Sims4Studio tuning export. No Sims4Studio code or files are used; only names. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
| Swarm visual effect wrappers (`src/TS4Tools.Wrappers/EffectResource/`, types 0x1B192049, 0xEA5118B0 and 0x1B19204A) | Written from a survey of the game files; no code was copied. Field order and names of the container, visual effects, blocks and some particle fields follow Gibbed.Sims4 (`Gibbed.Sims4.SwarmFormats`, zlib licence, Copyright (c) 2014 Rick). Most component field names follow the Sims 3 s3pi EffectResource wrapper (s3pi-wrappers by ChaosMageX, which has no licence file; only names are used). The names of the 0x1B19204A members come from a Sims4Studio export. Third-party format notes without a licence were used only to cross-check the survey, and no name is taken from them alone. | OK, notice. The Gibbed.Sims4 zlib notice and the s3pi credit are in `NOTICE`. Not a legal opinion. |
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
  (the zlib-licensed RLE code, the MIT-licensed DDS code and the MIT-licensed libsquish translation). Each ported source file names its legacy origin in a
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
