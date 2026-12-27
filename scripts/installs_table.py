#!/usr/bin/env python3
"""Insert the "Installs checked" table into docs/unsupported-resources.md after a scan.

One row per system (Linux, macOS, Windows) that ran scripts/scan-unsupported.sh. A run replaces the row of its own
system and keeps the rows of the others, which it reads from the report as it was before the scan (--previous).
tests/TS4Tools.Wrappers.Tests/RealData/InstallsTable.cs writes the same table into docs/real-data-validation.md;
keep the two in step.

Usage: installs_table.py --doc <new report.md> --json <scan report.json> --game-dir <dir> [--previous <old report.md>]
"""

# The annotations below use `str | None` and `list[...]`. This import keeps them as text, so that the script also runs
# on Python 3.7 to 3.9, which cannot evaluate them.
from __future__ import annotations

import argparse
import json
import platform
import re
from pathlib import Path

HEADING = "## Installs checked"
COLUMNS = ["System", "Game version", "Scanned (UTC)", "Packages", "Failed to open", "Resources", "Problems"]


def current_system() -> str:
    return {"Darwin": "macOS", "Linux": "Linux", "Windows": "Windows"}.get(platform.system(), "other")


def game_version(game_dir: Path) -> str:
    """The gameversion line of Game/Bin/Default.ini (Linux, Windows) or Resources/Default.ini (macOS .app/Contents)."""
    for ini in (game_dir / "Game" / "Bin" / "Default.ini", game_dir / "Resources" / "Default.ini"):
        if not ini.is_file():
            continue
        for line in ini.read_text(encoding="utf-8", errors="replace").splitlines():
            key, sep, value = line.partition("=")
            value = value.strip()
            if sep and key.strip().lower() == "gameversion" and 0 < len(value) <= 40:
                return value
    return "unknown"


def read_rows(document: str | None) -> list[list[str]]:
    if document is None:
        return []
    lines = document.replace("\r\n", "\n").split("\n")
    if HEADING not in lines:
        return []
    rows = []
    for line in lines[lines.index(HEADING) + 1:]:
        if line.startswith("## "):
            break
        if line.startswith("|"):
            rows.append([c.strip() for c in line.strip().strip("|").split("|")])
    return rows[2:]  # header and separator


def merge(previous: str | None, report: str, row: list[str]) -> str:
    rows = [r for r in read_rows(previous) if len(r) == len(COLUMNS) and r[0] != row[0]] + [row]
    rows.sort(key=lambda r: r[0])
    nl = "\r\n" if "\r\n" in report else "\n"
    table = [
        HEADING,
        "",
        "Each row is the latest run of this report on one system. A run replaces the row of its own system and",
        f"keeps the others. The sections below come from the latest run: {row[0]}, {row[2]}.",
        "",
        "| " + " | ".join(COLUMNS) + " |",
        "|" + "|".join("---" if i < 3 else "---:" for i in range(len(COLUMNS))) + "|",
        *("| " + " | ".join(r) + " |" for r in rows),
        "",
        "",
    ]
    match = re.search(r"^## ", report, flags=re.MULTILINE)
    if match is None:
        return report.rstrip() + nl + nl + nl.join(table).rstrip() + nl
    return report[:match.start()] + nl.join(table) + report[match.start():]


def read_as_is(path: Path) -> str:
    # newline="" keeps the line ends of the file. Path.read_text turns "\r\n" into "\n", so that merge sees no
    # Windows line end and the report comes back with other line ends than it had. Path.read_text has a newline
    # argument only from Python 3.13.
    with path.open(encoding="utf-8", newline="") as source:
        return source.read()


def main() -> None:
    parser = argparse.ArgumentParser(description='Insert the "Installs checked" table into a scan report.')
    parser.add_argument("--doc", type=Path, required=True)
    parser.add_argument("--json", type=Path, required=True)
    parser.add_argument("--game-dir", type=Path, required=True)
    parser.add_argument("--previous", type=Path)
    args = parser.parse_args()

    scan = json.loads(args.json.read_text(encoding="utf-8"))
    row = [
        current_system(),
        game_version(args.game_dir),
        str(scan["generatedUtc"])[:10],
        f"{scan['packagesScanned']:,}",
        f"{len(scan['failedPackages']):,}",
        f"{scan['resources']:,}",
        f"{scan['problemResources']:,}",
    ]
    previous = read_as_is(args.previous) if args.previous and args.previous.is_file() else None
    report = read_as_is(args.doc)
    # Path.write_text has no newline argument before Python 3.10. newline="" writes the line ends as they are.
    with args.doc.open("w", encoding="utf-8", newline="") as output:
        output.write(merge(previous, report, row))


if __name__ == "__main__":
    main()
