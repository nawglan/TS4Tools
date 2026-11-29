# Licensing audit

TS4Tools is licensed under the GNU General Public License version 3 (`PackageLicenseExpression` is `GPL-3.0-only` in
`Directory.Build.props`), with no additional restriction. This page records the licence of everything the project uses,
ships or derives from, and whether it can be combined with and distributed under GPLv3.

Audited on 2026-11-29 for issue #111. This is a technical licence review, not legal advice.

## Result

- Everything **shipped in a release** is under a GPLv3-compatible licence (MIT, BSD-3-Clause, SIL OFL 1.1).
- Two **test-only** packages are not compatible and must be replaced:
  FluentAssertions 8 (#112) and Xunit.SkippableFact with its dependency Validation (#113).
- The licences are compatible, but the **notices they require are missing** from the repository and the release archives (#114).

Verdicts: **OK** (compatible), **OK, notice** (compatible; its licence text must accompany binaries, tracked in #114),
**Replace** (incompatible), **Decide** (allowed either way; needs an owner decision).

## How the package list was produced

`dotnet list TS4Tools.sln package --include-transitive` gave the resolved packages. The licence of each was read from the
`<license>` element of its `.nuspec` in the local NuGet cache, or from the `LICENSE` file inside the package where the
`.nuspec` points to a file. The release column follows `.github/workflows/release.yml`: an archive holds the two
self-contained single-file executables (`TS4Tools.UI` and `ts4tools`), so the UI project's dependencies and the .NET
runtime are shipped; test and build packages are not.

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
published by their projects as permissively licensed; the generated notices file in #114 will enumerate them.

## 2. Build, test and tooling dependencies (not shipped)

| Component | Licence | Read from | Verdict |
|---|---|---|---|
| FluentAssertions 8.11.0 | Xceed Community License (non-commercial use only; not a free-software licence) | `LICENSE` in the package | **Replace** with AwesomeAssertions (Apache-2.0). Plan in #112. |
| Xunit.SkippableFact 1.5.85 | MS-PL | `.nuspec` | **Replace**. The FSF lists MS-PL as incompatible with the GPL. #113 |
| Validation 2.6.68 (dependency of Xunit.SkippableFact) | MS-PL | `.nuspec` | **Replace**; goes away with #113 |
| xunit 2.9.3, xunit.core, xunit.assert, xunit.analyzers, xunit.extensibility.*, xunit.runner.visualstudio 4.0.1 | Apache-2.0 | `.nuspec` | OK (Apache-2.0 is compatible with GPLv3) |
| xunit.abstractions 2.0.3 | Apache-2.0 | licence URL in `.nuspec` (xunit `license.txt`) | OK |
| Microsoft.NET.Test.Sdk, Microsoft.CodeCoverage, Microsoft.TestPlatform.* 18.12.0 | MIT | `.nuspec` | OK |
| coverlet.collector 10.1.1 | MIT | `.nuspec` | OK |
| Avalonia.Headless 12.2.0 | MIT | `.nuspec` | OK |
| Avalonia.BuildServices 12.0.0 (build-time only) | MIT | `.nuspec` | OK |
| Microsoft.SourceLink.GitHub, Microsoft.SourceLink.Common, Microsoft.Build.Tasks.Git 11.0.100, System.IO.Hashing 11.0.0 (build-time, `PrivateAssets="All"`) | MIT | `.nuspec` | OK |
| BenchmarkDotNet 0.15.8 | MIT (upstream) | Has a version entry in `Directory.Packages.props` but no project references it | OK; unused entry |
| GitHub Actions: `actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`, `actions/download-artifact`, `dependabot/fetch-metadata`, `softprops/action-gh-release` | MIT (upstream repositories; not re-read in this audit) | `.github/workflows/` | OK. They run in CI and are not combined with or distributed in the project. |

The two packages marked Replace are used only by test projects, so no released binary or published NuGet package
contains them. They are still a problem: a GPLv3 licensee who uses the code commercially may not use FluentAssertions 8
to run the tests, and the test assemblies link MS-PL code that cannot be relicensed under the GPL.

## 3. Code this project derives from

| Item | Licence | Read from | Verdict |
|---|---|---|---|
| Legacy Sims4Tools (s4pi/s4pe) | GPL "version 3 of the License, or (at your option) any later version" | File headers (for example `s4pi/Package/Package.cs`) and `gpl-3.0.txt` in the legacy tree | OK. Porting into GPLv3 code is permitted. The original copyright notices are not yet carried over: #114 |
| `TS4Tools.Compatibility` (reproduces the `s4pi.*` namespaces and API signatures) | Same as above | Same | OK; same attribution action, #114 |
| DDS code (`src/TS4Tools.Wrappers/ImageResource/Dds*.cs`, ported from legacy `s4pi Extras/DDSPanel`) | Legacy code is GPLv3-or-later and is itself derived from Dean Ashton's "DDS File Type Plugin for Paint.NET", MIT | `ViewDDS-Licence.htm` in the legacy tree | OK, notice. The MIT notice must be kept: #114 |
| RefPack compression (`src/TS4Tools.Core/Compression`) | Ported from legacy `s4pi/Package/Compression.cs`, GPLv3-or-later | `// Source:` comments | OK |
| FNV hashing | Ported from legacy; the FNV algorithm itself is public domain | Legacy code | OK |
| Third-party binaries in the legacy tree (`System.Custom.dll`, `squishinterface_*.dll`) | `System.Custom.dll` is built from the GPLv3 "CS System Classes" folder; libsquish is MIT | Legacy tree | OK. `legacy_references/` is git-ignored: none of it is tracked, built or shipped. No squish code is used by TS4Tools. |

GPL-3.0-only versus GPL-3.0-or-later: the legacy code allows either. The project currently declares `GPL-3.0-only`.
**Decide** and make the README, package metadata and headers agree (#114).

## 4. Formats, names and data

| Item | Finding | Verdict |
|---|---|---|
| Field and type names observed in Sims4Studio JSON output (#108, #109) | No Sims4Studio code or files are used; only names of fields. No licence was found that covers such names. | No issue identified. Not a legal opinion. |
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

All tracked in #114:

- No `LICENSE`/`COPYING` file with the GPLv3 text exists at the repository root, in the release archives or in the published NuGet packages.
- Release archives contain only the two executables, with no third-party notices.
- No policy yet for carrying the s4pi/s4pe copyright notices into ported files.
- No CI check that fails when a package with a licence outside an allowed list is added.

The README no longer describes the project as "for non-commercial use". GPLv3 does not allow adding such a restriction
to the licensed code.

## Adding a dependency

Before adding a package, read its licence from the `.nuspec` (or the licence file in the package) and add a row here.
Acceptable without further review: MIT, BSD-2-Clause, BSD-3-Clause, Apache-2.0, ISC, Zlib, SIL OFL 1.1 (fonts), LGPL,
GPL-3.0. Not acceptable: non-commercial or other use-restricted licences, MS-PL, proprietary licences, GPL-2.0-only.
