#!/usr/bin/env python3
"""Licence tooling for TS4Tools (see docs/licensing.md).

  third_party_notices.py check
      Fails when any NuGet package resolved by the solution (direct or transitive, tests
      included) has a licence that is not on the GPLv3-compatible allow-list below.
      Needs a restored solution (dotnet restore).

  third_party_notices.py notices -o THIRD-PARTY-NOTICES.txt
      Writes the licence texts of everything bundled into the release executables: the .NET
      runtime and the packages of the published projects, for every runtime identifier that
      has a publish profile. Restores the published projects for each of them.

Standard library only, so it runs on a plain GitHub runner.
"""

import argparse
import html
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOLUTION = ROOT / "TS4Tools.sln"

# Projects published into the release archives (.github/workflows/release.yml).
PUBLISHED_PROJECTS = [ROOT / "src" / "TS4Tools.UI", ROOT / "src" / "TS4Tools.Cli"]

# SPDX identifiers that may be combined with and distributed under GPLv3.
# Not allowed, among others: non-commercial or other use-restricted licences, MS-PL,
# GPL-2.0-only, proprietary licences. Add an identifier only after confirming compatibility.
ALLOWED = {
    "MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "Zlib", "0BSD", "OFL-1.1",
    "LGPL-2.1-or-later", "LGPL-3.0-only", "LGPL-3.0-or-later", "GPL-3.0-only", "GPL-3.0-or-later",
}

# Packages whose .nuspec points at a licence file instead of an SPDX expression. The licence was
# read from that file; re-read it when the package version changes.
FILE_LICENSES = {
    # LICENSE in the package: ANGLE's 3-clause BSD licence (checked for 2.1.27548.20260419).
    "avalonia.angle.windows.natives": "BSD-3-Clause",
}

# Bundled content whose licence is not stated inside its package.
EXTRA_NOTICES = [
    {
        "when_package": "avalonia.fonts.inter",
        "title": "Inter font (bundled by Avalonia.Fonts.Inter)",
        "license": "OFL-1.1",
        "url": "https://github.com/rsms/inter",
        "file": ROOT / "scripts" / "licenses" / "Inter-OFL-1.1.txt",
    },
]

LICENSE_FILE_RE = re.compile(r"^(licen[sc]e|copying|notice|third-?party-?notices)", re.IGNORECASE)

MIT_TEXT = """Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE."""

RULE = "=" * 79


def run(*args):
    result = subprocess.run(args, cwd=ROOT, capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f"{' '.join(str(a) for a in args)} failed:\n{result.stdout}\n{result.stderr}")
    return result.stdout


def packages_folder():
    out = run("dotnet", "nuget", "locals", "global-packages", "--list")
    return Path(out.split(":", 1)[1].strip())


def read_nuspec(folder, package_id, version):
    """Returns (metadata dict, package directory).

    The few fields needed are matched with regular expressions instead of an XML parser: package
    files are third-party input, and the standard-library parsers expand entities.
    """
    directory = folder / package_id.lower() / version.lower()
    nuspecs = list(directory.glob("*.nuspec"))
    if not nuspecs:
        sys.exit(f"{package_id} {version}: no .nuspec in {directory} (is the solution restored?)")
    text = nuspecs[0].read_text(encoding="utf-8-sig", errors="replace")
    metadata = {}
    for tag in ("licenseUrl", "copyright", "authors", "projectUrl"):
        match = re.search(rf"<{tag}>([^<]*)</{tag}>", text)
        if match:
            metadata[tag] = html.unescape(match.group(1)).strip()
    match = re.search(r'<license\s+type="([^"]*)"[^>]*>([^<]*)</license>', text)
    if match:
        metadata["licenseType"] = match.group(1)
        metadata["license"] = html.unescape(match.group(2)).strip()
    return metadata, directory


def license_of(package_id, metadata):
    """The package's SPDX expression, or None when it cannot be determined."""
    if metadata.get("licenseType") == "expression":
        return metadata["license"]
    return FILE_LICENSES.get(package_id.lower())


def is_allowed(expression):
    """True when every licence of at least one OR-alternative is on the allow-list."""
    if expression is None:
        return False
    for alternative in re.split(r"\s+OR\s+", expression.replace("(", " ").replace(")", " ")):
        tokens = [t for t in alternative.split() if t != "AND"]
        if tokens and all(t in ALLOWED for t in tokens):
            return True
    return False


def check():
    listing = json.loads(run("dotnet", "list", str(SOLUTION), "package", "--include-transitive", "--format", "json"))
    packages = set()
    for project in listing.get("projects", []):
        for framework in project.get("frameworks", []):
            for kind in ("topLevelPackages", "transitivePackages"):
                for package in framework.get(kind, []):
                    packages.add((package["id"], package["resolvedVersion"]))
    if not packages:
        sys.exit("No packages found. Run 'dotnet restore' first.")

    folder = packages_folder()
    failures = []
    for package_id, version in sorted(packages, key=lambda p: p[0].lower()):
        metadata, _ = read_nuspec(folder, package_id, version)
        expression = license_of(package_id, metadata)
        ok = is_allowed(expression)
        shown = expression or f"unknown ({metadata.get('licenseUrl') or 'no licence metadata'})"
        print(f"{'ok  ' if ok else 'FAIL'} {package_id} {version}: {shown}")
        if not ok:
            failures.append(f"{package_id} {version}: {shown}")

    if failures:
        print(f"\n{len(failures)} package(s) are not under a licence on the GPLv3-compatible allow-list:", file=sys.stderr)
        for failure in failures:
            print(f"  {failure}", file=sys.stderr)
        print("See 'Adding a dependency' in docs/licensing.md.", file=sys.stderr)
        sys.exit(1)
    print(f"\n{len(packages)} packages, all under an allowed licence.")


def runtime_identifiers():
    rids = set()
    for project in PUBLISHED_PROJECTS:
        rids.update(p.stem for p in (project / "Properties" / "PublishProfiles").glob("*.pubxml"))
    if not rids:
        sys.exit("No publish profiles found.")
    return sorted(rids)


def shipped(library):
    """True when the package contributes managed or native files to the published output."""
    return any(
        not path.endswith("_._")
        for group in ("runtime", "native", "runtimeTargets")
        for path in library.get(group, {})
    )


def collect():
    """Returns ({(id, version): set of rids}, {runtime version: set of rids}, packages folder)."""
    packages, runtimes, folder = {}, {}, None
    for rid in runtime_identifiers():
        for project in PUBLISHED_PROJECTS:
            run("dotnet", "restore", str(project), "-r", rid, "-p:SelfContained=true")
            assets = json.loads((project / "obj" / "project.assets.json").read_text(encoding="utf-8"))
            folder = Path(next(iter(assets["packageFolders"])))
            target = next(v for k, v in assets["targets"].items() if k.endswith("/" + rid))
            for key, library in target.items():
                if library.get("type") == "package" and shipped(library):
                    packages.setdefault(tuple(key.split("/", 1)), set()).add(rid)
            for framework in assets["project"]["frameworks"].values():
                for download in framework.get("downloadDependencies", []):
                    if download["name"].lower() == f"microsoft.netcore.app.runtime.{rid}":
                        runtimes.setdefault(download["version"].strip("[]").split(",")[0], set()).add(rid)
    return packages, runtimes, folder


def read_text(path):
    return path.read_text(encoding="utf-8-sig", errors="replace").replace("\r\n", "\n").strip()


def notices(output):
    packages, runtimes, folder = collect()
    all_rids = runtime_identifiers()

    def platforms(rids):
        return "all platforms" if sorted(rids) == all_rids else ", ".join(sorted(rids))

    sections = []

    for version, rids in sorted(runtimes.items()):
        directory = folder / f"microsoft.netcore.app.runtime.{sorted(rids)[0]}" / version
        texts = [read_text(directory / name) for name in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT")]
        sections.append((f".NET Runtime {version} ({platforms(rids)})",
                         ["Licence: MIT", "Project: https://github.com/dotnet/runtime"], texts))

    # Packages with the same licence, copyright and licence files share one section.
    groups = {}
    problems = []
    for (package_id, version), rids in sorted(packages.items(), key=lambda p: p[0][0].lower()):
        metadata, directory = read_nuspec(folder, package_id, version)
        expression = license_of(package_id, metadata)
        if not is_allowed(expression):
            problems.append(f"{package_id} {version}: licence {expression or 'unknown'} is not on the allow-list")
            continue
        copyright_line = metadata.get("copyright") or metadata.get("authors") or package_id
        if not re.search(r"copyright|\(c\)|\u00a9", copyright_line, re.IGNORECASE):
            copyright_line = f"Copyright (c) {copyright_line}"
        files = sorted(p for p in directory.iterdir() if p.is_file() and LICENSE_FILE_RE.match(p.name))
        texts = tuple(read_text(p) for p in files)
        if not texts:
            if expression != "MIT":
                problems.append(f"{package_id} {version}: {expression} but no licence file in the package")
                continue
            texts = (f"{copyright_line}\n\n{MIT_TEXT}",)
        key = (expression, copyright_line, metadata.get("projectUrl", "").split("?")[0], texts)
        groups.setdefault(key, []).append(f"{package_id} {version} ({platforms(rids)})")

    if problems:
        sys.exit("Cannot write the notices:\n  " + "\n  ".join(problems))

    for (expression, copyright_line, url, texts), names in groups.items():
        header = [f"Licence: {expression}", f"Copyright: {copyright_line}"]
        if url:
            header.append(f"Project: {url}")
        sections.append(("\n".join(names), header, list(texts)))

    shipped_ids = {package_id.lower() for package_id, _ in packages}
    for extra in EXTRA_NOTICES:
        if extra["when_package"] in shipped_ids:
            sections.append((extra["title"], [f"Licence: {extra['license']}", f"Project: {extra['url']}"],
                             [read_text(extra["file"])]))

    lines = [
        "TS4Tools third-party notices",
        "",
        "The TS4Tools release executables bundle the components listed below. TS4Tools itself is",
        "licensed under the GNU General Public License version 3 (see LICENSE and NOTICE).",
        "Generated by scripts/third_party_notices.py from the restored packages.",
    ]
    for title, header, texts in sections:
        lines += ["", RULE, title, RULE, "", *header]
        for text in texts:
            lines += ["", text]
    with open(output, "w", encoding="utf-8", newline="\n") as stream:
        stream.write("\n".join(lines) + "\n")
    print(f"Wrote {output}: {len(sections)} sections, {len(packages)} packages, runtime {', '.join(sorted(runtimes))}.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("check", help="fail on a package licence that is not on the allow-list")
    write = commands.add_parser("notices", help="write the third-party notices for the release archives")
    write.add_argument("-o", "--output", required=True)
    args = parser.parse_args()
    if args.command == "check":
        check()
    else:
        notices(args.output)


if __name__ == "__main__":
    main()
