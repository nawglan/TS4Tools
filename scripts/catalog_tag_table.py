#!/usr/bin/env python3
"""Write src/TS4Tools.Wrappers/CatalogResource/Common/CatalogTagData.cs from the tag tuning of the game.

Usage: catalog_tag_table.py [--game-dir <dir> | --xml <file>] [--output <file>] [--existing <file>]
                            [--ts4tools <path>] [--game-version <text>]

The game builds its `Tag` and `TagCategory` enums from one SimData: type 0x545AC67A, group 0x006CA304, instance
0xD89CB9186B79ACB7, in Data/Simulation/SimulationPreload.package. Its two instances (`tag.TagCategory` and `tag.Tag`) hold
the list `EnumNameValuePairs` (a `Name` and a `Value` for each tag). That list is the source of the table. The tuning XML
of the same instance, which the legacy s4pi list came from, is not in the game any more. The game does not give another
copy of the SimData in the Delta folder or in a pack. The entry INVALID (value 0) is not written.

The table also keeps the entries of the current CatalogTagData.cs that the game does not list. They come from the legacy
list (or from an earlier run of this script). Presets and catalog resources that were made earlier still hold their
values, for example 0x301F `Occult_Alien`: 462 CAS presets of the game hold it in their older copies (the FullBuild
packages of EP01), while their newer copies in Delta/EP01 hold 0xBBD, the value that the game lists for Occult_Alien. Such a line ends with `// legacy only`. When the game and the table give two names for one value, the game wins.
Two values can have the same name (a legacy-only value and a game value): the table keeps both, because it is a table
from value to name. --existing gives the table whose entries are kept (default: the --output file). The script stops
when that file does not exist, because a table that is made from the game alone loses the legacy-only entries.

--game-dir is the folder that holds Data/ and Delta/ (default: the environment variable TS4TOOLS_GAME_DIR). The script
runs `ts4tools extract <package> <key> --use-s4s-filenames` in a temporary folder to get the SimData as XML, and it
writes the path of the ts4tools that it runs on stderr. --ts4tools gives the command. Without it the script takes
$TS4TOOLS, then the newest build of this checkout (src/TS4Tools.Cli/bin/Release or Debug, by the newest file among the
tool and the libraries beside it), then `ts4tools` on PATH. A build of the checkout comes before PATH, because a released ts4tools on PATH can be older than the checkout. --xml
gives that XML file yourself and needs no game folder. --game-version gives the version for the header (default:
`gameversion` in Game/Bin/Default.ini of the game folder). The script stops when it has no version, for example with
--xml and no game folder: then give --game-version.

After a game patch:
  1. Build the tool:        dotnet build src/TS4Tools.Cli -c Release
  2. Make the table:        python3 scripts/catalog_tag_table.py --game-dir "<game folder>"
  3. Check the result:      git diff --stat
                            TS4TOOLS_GAME_DIR="<game folder>" dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~CatalogTag"
  4. Commit the file with the game version in the message.
CatalogTagRealDataTests fails when the table lacks a tag of the game or gives another name for a value. It prints the
command of step 2. The test finds the game through TS4TOOLS_GAME_DIR and is skipped when it does not find the game: a
skipped test in step 3 means that the table was not checked. The script writes the file in the format that
scripts/check-format.sh wants, so no manual fix is needed.
"""

# The annotations below use `list[...]` and `X | None`. This import keeps them as text, so that the script also runs on
# Python 3.7 to 3.9, which cannot evaluate them.
from __future__ import annotations

import argparse
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
# The input is the SimData that ts4tools wrote from the game package (or a file that you give), not data from a network.
import xml.etree.ElementTree as ET

import installs_table

REPO = pathlib.Path(__file__).resolve().parent.parent
DEFAULT_OUTPUT = REPO / "src" / "TS4Tools.Wrappers" / "CatalogResource" / "Common" / "CatalogTagData.cs"
PACKAGE = pathlib.Path("Data") / "Simulation" / "SimulationPreload.package"
KEY = "545AC67A:006CA304:D89CB9186B79ACB7"
COMMAND = 'python3 scripts/catalog_tag_table.py --game-dir "<game folder>"'

# The instance name in the SimData, and the array of the table that each one fills.
INSTANCES = (("tag.TagCategory", "Categories"), ("tag.Tag", "Tags"))
# Printable ASCII without the quote and the backslash: the table writes a name between quotes with no escape. The
# check uses fullmatch, because `$` would also accept a name that ends with a line break.
NAME = re.compile(r'[ !#-\[\]-~]+')
ENTRY = re.compile(r'\(0x([0-9A-Fa-f]{1,8}), "([^"\\]*)"\)')
MAX_VALUE = 0xFFFFFFFF

HEADER = """\
// Source: legacy_references/Sims4Tools/s4pi.Resource.Commons/S4_03B33DDF_00000000_D89CB9186B79ACB7.xml
// (the Sims 4 "tag" tuning file embedded by CatalogTagRegistry.cs lines 29-70). Legacy has the list as an XML file that
// holds only the tags of 2017. This table is made from the game data instead. That is a planned difference from legacy:
// the legacy list lacks most tags of the current game, and a tag that is not in the table shows as a number in the
// application.
//
// GENERATED by scripts/catalog_tag_table.py. Do not edit by hand.
// Source of the data: the SimData 545AC67A:006CA304:D89CB9186B79ACB7 of Data/Simulation/SimulationPreload.package,
// game version {version}. Its list EnumNameValuePairs gives each (value, name) of the enums Tag and TagCategory.
// {count_note}
// Lines that end with "// legacy only" keep a value that the game does not list now but that older resources still
// hold (for example 0x301F Occult_Alien, held by the older copies of 462 CAS presets of the game). The script keeps
// them from the table that it replaces. When the game gives another name for a value, the game name is used.
// Regenerate with: {command}
// After a game patch: see "After a game patch" in the help of the script (--help).

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Embedded tag and category tables (value to name) made from the tag tuning of the game.
/// </summary>
internal static class CatalogTagData
{
"""


class TableError(Exception):
    pass


def read_pairs(xml_text: str) -> dict:
    """Reads the SimData XML. Returns {"Categories": [(value, name)], "Tags": [(value, name)]} with INVALID left out."""
    try:
        root = ET.fromstring(xml_text)
    except ET.ParseError as error:
        raise TableError("the SimData XML does not parse: {}".format(error))
    instances = root.find("Instances")
    if instances is None:
        raise TableError("the SimData XML has no Instances element")
    result = {}
    for instance_name, array in INSTANCES:
        instance = next((i for i in instances.findall("I") if i.get("name") == instance_name), None)
        if instance is None:
            raise TableError("the SimData has no instance '{}'".format(instance_name))
        pairs = next((l for l in instance.findall("L") if l.get("name") == "EnumNameValuePairs"), None)
        if pairs is None:
            raise TableError("the instance '{}' has no list EnumNameValuePairs".format(instance_name))
        entries = []
        seen_values = {}
        seen_names = {}
        for number, pair in enumerate(pairs.findall("U"), 1):
            fields = dict((t.get("name"), t.text) for t in pair.findall("T"))
            name, text = fields.get("Name"), fields.get("Value")
            where = "'{}' pair {}".format(instance_name, number)
            if name is None or text is None:
                raise TableError("{}: a Name or a Value is missing".format(where))
            try:
                value = int(text)
            except ValueError:
                raise TableError("{}: the value '{}' is not a number".format(where, text))
            if not 0 <= value <= MAX_VALUE:
                raise TableError("{}: the value {} of '{}' does not fit in 32 bits".format(where, value, name))
            if not NAME.fullmatch(name):
                raise TableError("{}: the name '{}' has a character that the table does not write".format(where, name))
            if value == 0 and name == "INVALID":
                continue
            if value in seen_values:
                raise TableError("{}: the value {} has two names, '{}' and '{}'".format(
                    where, value, seen_values[value], name))
            if name.lower() in seen_names:
                raise TableError("{}: the names '{}' and '{}' differ only in letter case".format(
                    where, seen_names[name.lower()], name))
            seen_values[value] = name
            seen_names[name.lower()] = name
            entries.append((value, name))
        if not entries:
            raise TableError("the instance '{}' has no entries".format(instance_name))
        result[array] = entries
    return result


def read_table(text: str) -> dict:
    """Reads the arrays of an existing CatalogTagData.cs. Returns {"Categories": [(value, name)], "Tags": [...]}."""
    result = {}
    for _, array in INSTANCES:
        match = re.search(r"\[\] {} =\s*\[(.*?)\n    \];".format(array), text, re.S)
        if match is None:
            raise TableError("the existing table has no array '{}'".format(array))
        result[array] = [(int(v, 16), n) for v, n in ENTRY.findall(match.group(1))]
        if not result[array]:
            raise TableError("the existing table has no entries in '{}'".format(array))
    return result


def merge(game: dict, existing: dict) -> tuple:
    """The entries for each array, the legacy-only values, and the changes of a name.

    Returns (merged, legacy_only, changed): merged[array] is [(value, name, legacy_only)] sorted by value;
    legacy_only[array] and changed[array] are lists ([(value, name)] and [(value, old name, new name)]).
    """
    merged, legacy_only, changed = {}, {}, {}
    for array in (a for _, a in INSTANCES):
        names = dict(game[array])
        rows = [(v, n, False) for v, n in game[array]]
        legacy_only[array], changed[array] = [], []
        for value, old in existing[array]:
            if value not in names:
                rows.append((value, old, True))
                legacy_only[array].append((value, old))
            elif names[value] != old:
                changed[array].append((value, old, names[value]))
        rows.sort(key=lambda r: r[0])
        merged[array] = rows
    return merged, legacy_only, changed


def render(merged: dict, version: str) -> str:
    tags, categories = merged["Tags"], merged["Categories"]
    legacy = sum(1 for _, _, old in tags + categories if old)
    note = "{} tags and {} categories, {} of them legacy only.".format(len(tags), len(categories), legacy)
    out = [HEADER.replace("{version}", version).replace("{command}", COMMAND).replace("{count_note}", note)]
    for index, (_, array) in enumerate(INSTANCES):
        if index:
            out.append("\n")
        out.append("    internal static readonly (uint Index, string Value)[] {} =\n    [\n".format(array))
        for value, name, old in merged[array]:
            out.append('        (0x{:X}, "{}"),{}\n'.format(value, name, " // legacy only" if old else ""))
        out.append("    ];\n")
    out.append("}\n")
    return "".join(out)


def read_utf8(path: pathlib.Path, what: str) -> str:
    try:
        return path.read_text(encoding="utf-8")
    except UnicodeDecodeError as error:
        raise TableError("{} {} is not UTF-8 text: {}".format(what, path, error))
    except OSError as error:
        raise TableError("cannot read {} {}: {}".format(what, path, error))


def build_time(tool: pathlib.Path) -> float:
    """The time of the newest file of a build: the tool or a library beside it.

    A build that changes only a library (TS4Tools.Wrappers.dll) does not write the tool file again, so the time of the
    tool file alone can make an older build look like the newer one.
    """
    times = [tool.stat().st_mtime]
    for library in tool.parent.glob("*.dll"):
        try:
            times.append(library.stat().st_mtime)
        except OSError:
            pass
    return max(times)


def find_ts4tools(explicit: str | None) -> str:
    # A path that the user gave must be right: a silent fall back to another ts4tools could make the table with an
    # older build.
    for source, given in (("--ts4tools", explicit), ("the variable TS4TOOLS", os.environ.get("TS4TOOLS"))):
        if given:
            if not os.path.isfile(given):
                raise TableError("{} names {}, which is not a file".format(source, given))
            return os.path.abspath(given)
    # A build on Windows writes ts4tools.exe. The newest build of the checkout comes before PATH: the steps of the help
    # build it, and a released ts4tools on PATH can be too old for `extract --use-s4s-filenames`.
    builds = [REPO / "src" / "TS4Tools.Cli" / "bin" / c / "net10.0" / n
              for c in ("Release", "Debug") for n in ("ts4tools", "ts4tools.exe")]
    builds = [b for b in builds if b.is_file()]
    if builds:
        return os.path.abspath(str(max(builds, key=build_time)))
    on_path = shutil.which("ts4tools")
    if on_path:
        return os.path.abspath(on_path)
    raise TableError("ts4tools not found: give --ts4tools <path>, set TS4TOOLS, or build src/TS4Tools.Cli -c Release")


def extract_xml(game_dir: pathlib.Path, ts4tools: str) -> str:
    # ts4tools runs in a temporary folder, so a relative game folder must become absolute first.
    package = pathlib.Path(os.path.abspath(str(game_dir / PACKAGE)))
    if not package.is_file():
        raise TableError("{} not found: --game-dir must be the folder that holds Data/ and Delta/".format(package))
    with tempfile.TemporaryDirectory() as work:
        sys.stderr.write("note: ts4tools is {}\n".format(ts4tools))
        try:
            # ts4tools writes UTF-8 on every system. The locale encoding of Python (cp1252 on Windows) cannot decode
            # every UTF-8 byte, so the encoding is given, and a byte that is not UTF-8 becomes U+FFFD.
            run = subprocess.run([ts4tools, "extract", str(package), KEY, "--use-s4s-filenames"], cwd=work,
                                 stdout=subprocess.PIPE, stderr=subprocess.PIPE, encoding="utf-8", errors="replace")
        except OSError as error:
            raise TableError("cannot run the ts4tools command {}: {}".format(ts4tools, error))
        if run.returncode != 0:
            raise TableError("{} extract failed (exit {}): {}".format(ts4tools, run.returncode, run.stderr.strip()))
        files = sorted(pathlib.Path(work).glob("*.SimData.xml"))
        if len(files) != 1:
            raise TableError("{} extract did not write one .SimData.xml file (the SimData would not give XML "
                             "that gives back its bytes): {}".format(ts4tools, run.stderr.strip()))
        return read_utf8(files[0], "the SimData XML that ts4tools wrote,")


def write_atomic(output: pathlib.Path, text: str) -> None:
    """Writes the table beside the output and renames it, so that a failed write keeps the old table."""
    temporary = pathlib.Path(str(output) + ".tmp")
    try:
        with open(str(temporary), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)
        os.replace(str(temporary), str(output))
    except OSError as error:
        if temporary.is_file():
            temporary.unlink()
        raise TableError("cannot write the table {}: {}".format(output, error))


def report(merged: dict, legacy_only: dict, changed: dict, stream) -> None:
    for _, array in INSTANCES:
        stream.write("{}: {} in the table, {} legacy only, {} names changed\n".format(
            array, len(merged[array]), len(legacy_only[array]), len(changed[array])))
        for value, old, new in changed[array][:3]:
            stream.write("  changed: 0x{:X} {} -> {}\n".format(value, old, new))
        for value, name in legacy_only[array][:3]:
            stream.write("  legacy only: 0x{:X} {}\n".format(value, name))


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--game-dir", help="the game folder (default: $TS4TOOLS_GAME_DIR)")
    parser.add_argument("--xml", help="the SimData as XML, instead of --game-dir")
    parser.add_argument("--output", default=str(DEFAULT_OUTPUT), help="the file to write (default: CatalogTagData.cs)")
    parser.add_argument("--existing", help="the table whose legacy-only entries are kept (default: the --output file)")
    parser.add_argument("--ts4tools", help="the ts4tools command")
    parser.add_argument("--game-version", help="the game version for the header")
    args = parser.parse_args(argv)
    try:
        game_dir = args.game_dir or os.environ.get("TS4TOOLS_GAME_DIR")
        if args.xml:
            xml_text = read_utf8(pathlib.Path(args.xml), "the --xml file")
        elif game_dir:
            xml_text = extract_xml(pathlib.Path(game_dir), find_ts4tools(args.ts4tools))
        else:
            raise TableError("give --game-dir (or set TS4TOOLS_GAME_DIR) or --xml")
        version = args.game_version or (installs_table.game_version(pathlib.Path(game_dir)) if game_dir else "unknown")
        if version == "unknown":
            # The header is the only record of the game version that the table came from.
            raise TableError("the game version is not known ({}): give --game-version <text>".format(
                "no gameversion line in Default.ini of {}".format(game_dir) if game_dir else "--xml with no game folder"))
        output = pathlib.Path(args.output)
        existing_path = pathlib.Path(args.existing) if args.existing else output
        if not existing_path.is_file():
            raise TableError(
                "the existing table {} is not a file: the script keeps its legacy-only entries, so give --existing "
                "<file> with the current CatalogTagData.cs".format(existing_path))
        existing = read_table(read_utf8(existing_path, "the existing table"))
        game = read_pairs(xml_text)
        merged, legacy_only, changed = merge(game, existing)
        text = render(merged, version)
        write_atomic(output, text)
    except (TableError, OSError) as error:
        sys.stderr.write("error: {}\n".format(error))
        return 1
    report(merged, legacy_only, changed, sys.stderr)
    sys.stderr.write("Wrote {}\n".format(output))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
