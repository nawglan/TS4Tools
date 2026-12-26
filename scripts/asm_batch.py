#!/usr/bin/env python3
"""Apply a list of edits to the animation state machines of an unpack folder, and check the result.

Usage: see USAGE below, or run with --help.

<folder> is a folder made by `ts4tools unpack` (or its `resources` folder). <edits.json> is a JSON array of
edits, applied in order. Each edit is an object with an "op" and, optionally, "asm": a pattern for the state machine
name with `*` and `?` (default `*`, all state machines). The pattern ignores letter case.

Edits that `ts4tools asm` makes (they keep the references in the file and in the tuning files consistent):

    {"op": "replace-clip", "old": "a_old_x", "new": "a_new_x"}
    {"op": "rename-state", "asm": "My_ASM", "old": "Wave", "new": "Greet"}
    {"op": "rename-actor", "asm": "My_ASM", "old": "x", "new": "y"}
    {"op": "connect",      "asm": "My_ASM", "from": "Wave", "to": "exit"}
    {"op": "disconnect",   "asm": "My_ASM", "from": "Wave", "to": "exit"}
    {"op": "replace-clip", "asm": "My_ASM", "state": "Greet", "old": "a_old_x", "new": "a_new_x"}
    {"op": "clone-state",  "asm": "My_ASM", "source": "Wave", "new": "WaveFast",
     "swap-clips": {"a_wave_x": "a_wave_fast_x"}, "set": {"skippable": "true"}, "connections": true}
    {"op": "add-state",    "asm": "My_ASM", "name": "Bow", "actor": "x", "clip": "a_bow_x",
     "from": ["Wave"], "to": ["exit"]}
    {"op": "add-selector",    "asm": "My_ASM", "state": "Bow", "parameter": "x:age", "values": ["child", "adult"]}
    {"op": "add-choice",      "asm": "My_ASM", "state": "Bow", "value": "teen", "selector": "x:age",
     "like": "adult", "clip": "t_bow_x"}
    {"op": "set-choice-clip", "asm": "My_ASM", "state": "Bow", "choice": "child", "clip": "c_bow_x"}
    {"op": "remove-choice",   "asm": "My_ASM", "state": "Bow", "choice": "teen"}
    {"op": "unshare-choice",  "asm": "My_ASM", "state": "Bow", "choice": "child"}
    {"op": "set-controller-clip", "asm": "My_ASM", "state": "Bow", "controller": "5", "clip": "a_bow_big_x"}
    {"op": "remove-state",    "asm": "My_ASM", "state": "Bow"}
    {"op": "add-actor",       "asm": "My_ASM", "name": "y", "type": "Sim"}
    {"op": "remove-actor",    "asm": "My_ASM", "name": "y"}
    {"op": "add-parameter",   "asm": "My_ASM", "name": "y:mood", "type": "enum", "labels": ["happy", "sad"], "default": "happy"}
    {"op": "remove-parameter", "asm": "My_ASM", "name": "y:mood"}

"clone-state" copies a state with its content and, unless "connections" is false, its connections. "swap-clips"
and "set" change the copy only. After it, a "set-attr" or "remove" with a "select" such as
"./State[@name='WaveFast']//Controller" changes more of the copy. "add-state" adds a state that plays one clip.

A selector is the element of a state that chooses which clip plays. "add-selector" puts the content of a state into
a new selector on a parameter, with one choice for each of "values" (default: each label of the parameter).
"add-choice" copies a choice ("like", default the last) under a new value. "set-choice-clip" plays another clip in
one choice. "unshare-choice" gives a choice its own copy of the content that it shares through a Reference.
"remove-choice" refuses a choice that another choice shares, and names the choice to unshare first. "selector"
names the selector (its parameter, its unique_id, "random" or "#n") and is not needed when the state has one.
"old-clip" names the clip to replace when a choice plays more than one. In "add-choice", the "value" of a choice
in a RandomSelector is its weight, as a number or a text.

"set-controller-clip" plays another clip in one controller of a state. "controller" is its unique_id (the "5" of
the example above is a unique_id, not a position), or "#n" (its number among the controllers of the state, which
`ts4tools asm selectors` prints for the controllers that are not in a selector). A Reference elsewhere that points at the controller, or at a selector that holds it, gets a copy with
the old clip.

"remove-state" removes a state with its declaration, its content and its connections. It refuses "entry", "exit" and
a state that a Reference in another state points at. Tuning that still names the state is an error of the batch (see
"How it works").

"add-actor" takes a "type" of Sim, Object or Prop. "add-parameter" takes a "type" of enum, bool or string; an enum needs
"labels" (a list; "values" is taken as another name for the same key), and "default" is a label (an enum) or "true" or "false" (a bool). The two "remove" edits refuse an
actor or a parameter that something uses.

A number ("#n") is a position, and an edit that adds or removes a choice can change the numbers. In a file with
more than one edit, name a selector by its unique_id and a choice by its value, which do not change. A parameter
names one selector only until an edit copies a shared selector: after that copy, the parameter names two or more,
and the tool refuses the name.
Each of "values" is one label. For a choice with several labels, use "add-choice" with a "value" such as "child,teen".
A posture value that starts with a dash ("-stand-FullBody") needs nothing special here. On the command line of the
tool, put "--" before the path and the names (see docs/agent-guide.md).

Edits that this script makes with lxml ("select" is an XPath expression, relative to the ASM root):

    {"op": "set-attr", "select": ".//Controller[@target='x']", "attr": "mask", "value": "UpperBody"}
    {"op": "set-attr", "select": ".//Controller", "attr": "controller", "pattern": "loop_count=#1", "replace": "loop_count=#2"}
    {"op": "remove",   "select": "./State/description"}

"pattern" is a regular expression and "replace" its replacement (re.sub). A "set-attr" with "value" adds the
attribute when the element does not have it. An edit that selects nothing, or changes nothing, is an error: it is
probably a mistake in the list.

For an edit that needs code, give --edit-module <file.py>. The file defines `edit(asm, name, path)`, called once
per XML state machine after the edits of the list: `asm` is the lxml root element, `name` its name and `path` the
file. Change the tree in place.

How it works: the script copies the state machines and the tuning files that name one to a temporary folder,
applies the edits there and runs `ts4tools asm check` before and after. When the edits add no error, it copies the
changed files back. With --dry-run it copies nothing back. So a failed batch leaves the folder as it was.

The errors of the tuning (ASM071, ASM072: tuning names a state or an actor that the state machine does not have) are
judged one time, for the whole batch, by that check, and --force writes the files also then. So a batch can remove a
state and add it again. For this, the script gives --no-tuning to each `ts4tools asm` edit but the two renames, which
need the tuning files to change them. `ts4tools asm` still refuses an edit that adds an error to the state machine
itself, and stops the batch.

The script edits state machines in the XML form. For one in the binary form (later packs, delta builds), write its
XML first with `ts4tools asm to-xml` and put that file in the folder. lxml is needed: `pip install lxml`.
A file that an lxml edit changes keeps its byte order mark, XML declaration, line ends and the form of each empty
element (`<X/>`, `<X />` or `<X></X>`). lxml writes a changed start tag with one space between attributes and with
double quotes. Files that only `ts4tools asm` changes keep every byte that the edit does not touch.
"""

from __future__ import annotations

import argparse
import difflib
import fnmatch
import importlib.util
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile

USAGE = "python3 scripts/asm_batch.py <folder> <edits.json> [--dry-run] [--diff] [--clips <path>[,..]] [--force]"

REPO = pathlib.Path(__file__).resolve().parent.parent
ASM_TYPE = "02D5DF13"
CLIP_TYPE = "6B20C4F3"
TOOL_OPS = {"replace-clip": ("old", "new"), "rename-state": ("old", "new"), "rename-actor": ("old", "new"),
            "connect": ("from", "to"), "disconnect": ("from", "to"), "clone-state": ("source", "new"),
            "add-state": ("name", "actor", "clip"), "add-selector": ("state", "parameter"),
            "add-choice": ("state", "value"), "remove-choice": ("state", "choice"),
            "set-choice-clip": ("state", "choice", "clip"), "unshare-choice": ("state", "choice"),
            "set-controller-clip": ("state", "controller", "clip"), "remove-state": ("state",),
            "add-actor": ("name", "type"), "remove-actor": ("name",),
            "add-parameter": ("name", "type"), "remove-parameter": ("name",)}
# The options that an edit of a choice takes, as keys of the edit. Each value is a text.
CHOICE_OPTIONS = {"add-choice": ("selector", "like", "clip", "old-clip"), "remove-choice": ("selector",),
                  "set-choice-clip": ("selector", "old-clip"), "unshare-choice": ("selector",)}
LXML_OPS = {"set-attr", "remove"}
BOM = b"\xef\xbb\xbf"
EMPTY_SOURCE = re.compile(rb"<([\w:.-]+)(?:\s[^<>]*?)?(/>|></\1>)")
EMPTY_WRITTEN = re.compile(r"<[^<>!?/][^<>]*?/>")
NOT_MARKUP = re.compile(r"<!--.*?-->|<!\[CDATA\[.*?\]\]>", re.S)


class BatchError(Exception):
    """A problem with the edits or the folder, reported without a traceback."""


def find_ts4tools(explicit: str | None) -> list[str]:
    """The command that runs ts4tools: --ts4tools, $TS4TOOLS, PATH, then a build of this checkout."""
    candidates = [explicit, os.environ.get("TS4TOOLS"), shutil.which("ts4tools")]
    candidates += [str(REPO / "src" / "TS4Tools.Cli" / "bin" / config / "net10.0" / "ts4tools") for config in ("Release", "Debug")]
    for candidate in candidates:
        if candidate and pathlib.Path(candidate).is_file():
            return [candidate]
    raise BatchError("ts4tools not found: give --ts4tools <path>, set TS4TOOLS, or build src/TS4Tools.Cli")


def without_bom(data: bytes) -> bytes:
    # bytes.removeprefix needs Python 3.9. The scripts run on the Python version of the game, 3.7 (DECISIONS.md D-0017).
    return data[len(BOM):] if data.startswith(BOM) else data


def is_xml(data: bytes) -> bool:
    return without_bom(data).lstrip()[:1] == b"<"


class XmlFile:
    """An XML file as an lxml tree that is written back with the byte style it was read in."""

    def __init__(self, path: pathlib.Path):
        from lxml import etree

        self.path = path
        raw = path.read_bytes()
        parser = etree.XMLParser(remove_blank_text=False, strip_cdata=False, resolve_entities=False)
        self.root = etree.fromstring(without_bom(raw), parser)
        tag = self.root.tag.encode()
        start = re.search(rb"<" + re.escape(tag) + rb"[\s>/]", raw).start()
        end_tag = b"</" + tag + b">"
        end = raw.rfind(end_tag)
        end = end + len(end_tag) if end != -1 else raw.rfind(b"/>") + 2
        body = raw[start:end]
        self.prefix, self.suffix = raw[:start], raw[end:]
        self.crlf = b"\r\n" in body
        # The form of each empty element in the source, by element: '<X></X>' and '<X/>' parse to the same tree
        # (an empty text makes lxml write the first form again), and lxml writes '<X />' as '<X/>'.
        # A comment or a CDATA section becomes one character: an element that holds one is not empty.
        markup = re.sub(rb"<!--.*?-->|<!\[CDATA\[.*?\]\]>", b"-", body, flags=re.S)
        forms = [m.group(0) for m in EMPTY_SOURCE.finditer(markup)]
        empties = [e for e in self.root.iter() if isinstance(e.tag, str) and len(e) == 0 and not e.text]
        self.spaced_elements = set()
        if len(forms) == len(empties):
            for element, form in zip(empties, forms):
                if not form.endswith(b"/>"):
                    element.text = ""
                elif form[-3:-2].isspace():
                    self.spaced_elements.add(element)
        self.spaced = len(self.spaced_elements) * 2 > len(forms)
        self.known = set(self.root.iter())
        self.pristine = self._body()

    def _body(self) -> str:
        from lxml import etree

        return etree.tostring(self.root, encoding="unicode", with_tail=False)

    @property
    def changed(self) -> bool:
        return self._body() != self.pristine

    def save(self) -> None:
        text = self._body()
        # Each '<X/>' that lxml wrote, in document order, gets the form of its element. An element that the edits
        # added gets the form that the file uses most.
        written = [e for e in self.root.iter() if isinstance(e.tag, str) and len(e) == 0 and e.text is None]
        spans = [m for m in EMPTY_WRITTEN.finditer(NOT_MARKUP.sub(lambda m: " " * len(m.group()), text))]
        if len(spans) == len(written):
            parts, at = [], 0
            for span, element in zip(spans, written):
                spaced = element in self.spaced_elements or (self.spaced and element not in self.known)
                parts.append(text[at:span.end() - 2] + (" />" if spaced else "/>"))
                at = span.end()
            text = "".join(parts) + text[at:]
        if self.crlf:
            text = text.replace("\n", "\r\n")
        self.path.write_bytes(self.prefix + text.encode("utf-8") + self.suffix)


def stage(resources: pathlib.Path, work: pathlib.Path) -> tuple[list[pathlib.Path], list[str]]:
    """Copies the XML state machines and the tuning files that name one. Returns the state machines and all names."""
    machines, names = [], []
    for path in sorted(resources.iterdir()):
        if not path.is_file():
            continue
        is_machine = path.name.upper().startswith(ASM_TYPE + "_")
        if not is_machine and (path.name.upper().startswith(CLIP_TYPE + "_") or path.stat().st_size > 4 * 1024 * 1024):
            continue
        data = path.read_bytes()
        if not is_xml(data):
            continue
        if is_machine or b"<ASM" in data[:512] or b"asm_key" in data:
            # With its write time (copy2): the tuning cache records only a file that did not change for two
            # seconds, so a copy with the time of now would get no record in the first check of the batch.
            shutil.copy2(path, work / path.name)
            names.append(path.name)
            if is_machine or b"<ASM" in data[:512]:
                machines.append(work / path.name)
    return machines, names


def machine_name(path: pathlib.Path) -> str:
    match = re.search(rb"<ASM\b[^>]*?\bname\s*=\s*[\"']([^\"']*)[\"']", path.read_bytes()[:4096])
    return match.group(1).decode("utf-8", "replace") if match else ""


def tuning_option(op: str) -> list[str]:
    """The option that keeps `ts4tools asm` from judging the tuning errors of one edit.

    The check at the end of the batch judges them for the whole batch, and --force applies there. A rename gets no
    option: it needs the tuning files, to change them, and it adds no tuning error.
    """
    return [] if op in ("rename-state", "rename-actor") else ["--no-tuning"]


def tool_env(temp: pathlib.Path) -> dict[str, str]:
    """The environment of each ts4tools run of a batch: the tuning cache folder is `<temp>/cache` (TS4TOOLS_CACHE_DIR).

    The batch works on a copy of the folder in a temporary folder. In the cache folder of the user, the records of
    that copy would stay after the copy is gone. In the temporary folder they go with it, and the runs of one batch
    still gain from them: the check after the edits reads only the tuning files that the edits changed.
    """
    return {**os.environ, "TS4TOOLS_CACHE_DIR": str((temp / "cache").resolve())}


def run_tool(tool: list[str], *args: str, env: dict[str, str] | None = None) -> subprocess.CompletedProcess:
    """Runs ts4tools. `env` is the environment of the run (see tool_env); None is the environment of this process."""
    return subprocess.run([*tool, *args], capture_output=True, text=True, check=False, env=env)


def check(tool: list[str], folder: pathlib.Path, clips: str | None,
          env: dict[str, str] | None = None) -> tuple[set[tuple[str, str, str, str]], dict]:
    """The errors of `ts4tools asm check` as (file name, rule, message, state machine file name), and the summary.

    The state machine is that of a tuning error (ASM071, ASM072): the file that the tuning was checked against. Two
    state machine files can have one instance, and the tuning is then checked against each. For every other rule it
    is the empty text.
    """
    args = ["asm", "check", str(folder), "--json"]
    if clips:
        args += ["--clips", clips]
    result = run_tool(tool, *args, env=env)
    if result.returncode not in (0, 1) or not result.stdout.strip():
        raise BatchError(f"ts4tools asm check failed (exit {result.returncode}): {result.stderr.strip()}")
    report = json.loads(result.stdout)
    # A clip that is not found (ASM041) is a warning of the tool. For a batch it counts as a problem too.
    issues = {(pathlib.Path(i["source"]).name, i["rule"], i["message"], pathlib.Path(i.get("stateMachine", "")).name)
              for i in report["issues"] if i["severity"] == "error" or i["rule"] == "ASM041"}
    return issues, report["summary"]


def as_list(value, where: str, key: str) -> list[str]:
    if isinstance(value, str):
        return [value]
    if isinstance(value, list) and all(isinstance(item, str) for item in value):
        return value
    raise BatchError(f"{where}: \"{key}\" is a name or an array of names")


def apply_edit(index: int, edit: dict, machines: list[pathlib.Path], work: pathlib.Path, tool: list[str], log: list[str],
               env: dict[str, str] | None = None) -> None:
    where = f"edit {index + 1}"
    if not isinstance(edit, dict) or "op" not in edit:
        raise BatchError(f"{where}: an edit is an object with an \"op\"")
    op = edit["op"]
    pattern = edit.get("asm", "*")
    targets = [m for m in machines if fnmatch.fnmatchcase(machine_name(m).lower(), pattern.lower())]
    if not targets:
        raise BatchError(f"{where} ({op}): no XML state machine has a name that matches '{pattern}'")

    if op in TOOL_OPS:
        values = [edit.get(key) for key in TOOL_OPS[op]]
        if op == "add-choice" and isinstance(values[1], int) and not isinstance(values[1], bool):
            values[1] = str(values[1])  # The weight of a choice in a RandomSelector is a number.
        if not all(isinstance(value, str) and value for value in values):
            raise BatchError(f"{where} ({op}): needs " + ", ".join(f'"{key}"' for key in TOOL_OPS[op]) + ", each as a text")
        first = values[0]
        if op == "add-state":
            names, arguments = [first], ["--actor", values[1], "--clip", values[2]]
            for key in ("from", "to"):
                if edit.get(key):
                    arguments += [f"--{key}", ",".join(as_list(edit[key], where, key))]
        elif op in ("remove-state", "remove-actor", "remove-parameter"):
            names, arguments = [first], []
        else:
            names, arguments = [first, values[1]], []
        if op == "clone-state":
            if edit.get("connections", True) is False:
                arguments.append("--no-connections")
            for key, option in (("swap-clips", "--swap-clip"), ("set", "--set")):
                pairs = edit.get(key) or {}
                if not isinstance(pairs, dict):
                    raise BatchError(f"{where} ({op}): \"{key}\" is an object of old and new values")
                if pairs:
                    arguments += [option, ",".join(f"{old}={new}" for old, new in pairs.items())]
        if op in ("set-choice-clip", "set-controller-clip"):
            arguments += ["--clip", values[2]]
        if op == "add-selector" and edit.get("values"):
            # The tool splits --values at each comma, so a value with a comma would become two choices.
            choice_values = as_list(edit["values"], where, "values")
            if any("," in value for value in choice_values):
                raise BatchError(f"{where} ({op}): a value in \"values\" has a comma; add-selector makes one choice "
                                 "for each label (use add-choice for a choice with several labels)")
            arguments += ["--values", ",".join(choice_values)]
        if op == "add-parameter":
            # "values" is the name of the command line option and of the key of add-selector, so it is taken too.
            if edit.get("labels") and edit.get("values"):
                raise BatchError(f"{where} ({op}): give \"labels\" or \"values\", not both")
            labels_key = "values" if edit.get("values") else "labels"
            if edit.get(labels_key):
                labels = as_list(edit[labels_key], where, labels_key)
                if any("," in label for label in labels):
                    raise BatchError(f"{where} ({op}): a label in \"{labels_key}\" has a comma")
                arguments += ["--values", ",".join(labels)]
            if edit.get("default") is not None:
                if not isinstance(edit["default"], str) or not edit["default"]:
                    raise BatchError(f"{where} ({op}): \"default\" is a text (for a bool, write \"true\" or \"false\")")
                arguments += ["--default", edit["default"]]
        for key in CHOICE_OPTIONS.get(op, ()):
            if edit.get(key) is None:
                continue
            if not isinstance(edit[key], str) or not edit[key]:
                raise BatchError(f"{where} ({op}): \"{key}\" is a text (for a number, write it in quotes: \"#2\")")
            arguments += [f"--{key}", edit[key]]
        if op == "replace-clip" and edit.get("state"):
            arguments += ["--state", str(edit["state"])]
        changed = 0
        for machine in targets:
            if op == "replace-clip" and not re.search(rb"clip=" + re.escape(first.encode()) + rb"[,)\s]", machine.read_bytes(), re.I):
                continue  # A clip swap over '*' names all state machines; most do not play the clip.
            # The names come after "--": a posture value such as "-stand-FullBody" starts with a dash, and the tool
            # reads a word with a dash as an option unless it comes after "--".
            result = run_tool(tool, "asm", op, *arguments, *tuning_option(op), "--asm", machine.name, "--", str(work), *names,
                              env=env)
            if result.returncode != 0:
                message = result.stderr.strip() or result.stdout.strip()
                if "option --no-tuning is not used by" in message:
                    # An older ts4tools takes --no-tuning only for the two renames.
                    message += (f"\n{tool[0]} is older than this script. Build src/TS4Tools.Cli of this checkout, and "
                                "give it with --ts4tools <path> or TS4TOOLS (a ts4tools on PATH is found first).")
                raise BatchError(f"{where} ({op}) on '{machine_name(machine)}': {message}")
            if ": changed:" in result.stdout:
                changed += 1
                log.extend(f"{where}: {line.split(': changed: ', 1)[-1]} [{pathlib.Path(line.split(': changed: ', 1)[0]).name}]"
                           for line in result.stdout.splitlines() if ": changed: " in line)
        if changed == 0:
            raise BatchError(f"{where} ({op}): changed nothing in {len(targets)} state machine(s)")
        return

    if op not in LXML_OPS:
        raise BatchError(f"{where}: unknown op '{op}' (known: {', '.join(sorted([*TOOL_OPS, *LXML_OPS]))})")
    select = edit.get("select")
    if not isinstance(select, str):
        raise BatchError(f"{where} ({op}): needs \"select\", an XPath expression")
    total = 0
    for machine in targets:
        xml = XmlFile(machine)
        try:
            found = xml.root.xpath(select)
        except Exception as ex:  # lxml raises XPathEvalError and XPathSyntaxError, both without a common public base here
            raise BatchError(f"{where} ({op}): bad XPath '{select}': {ex}") from ex
        elements = [e for e in found if hasattr(e, "tag") and isinstance(e.tag, str)]
        if any(any(a.tag == "SwingPrivate" for a in e.iterancestors()) for e in elements):
            raise BatchError(f"{where} ({op}): '{select}' selects editor data (SwingPrivate), which the game does not read")
        count = 0
        for element in elements:
            if op == "remove":
                parent = element.getparent()
                if parent is None:
                    raise BatchError(f"{where} (remove): the root cannot be removed")
                previous = element.getprevious()
                # Drop the element with the white space before it; keep the text after it.
                tail = element.tail if (element.tail or "").strip() else None
                if previous is not None:
                    previous.tail = (previous.tail or "").rstrip(" \t\r\n") + ((element.tail or "") if tail is None else tail)
                else:
                    parent.text = (parent.text or "").rstrip(" \t\r\n") + ((element.tail or "") if tail is None else tail)
                parent.remove(element)
                count += 1
            else:
                attr = edit.get("attr")
                if not isinstance(attr, str):
                    raise BatchError(f"{where} (set-attr): needs \"attr\"")
                old = element.get(attr)
                if "value" in edit:
                    new = str(edit["value"])
                elif "pattern" in edit and "replace" in edit:
                    if old is None:
                        continue
                    new = re.sub(edit["pattern"], edit["replace"], old)
                else:
                    raise BatchError(f"{where} (set-attr): needs \"value\", or \"pattern\" and \"replace\"")
                if new != old:
                    element.set(attr, new)
                    count += 1
        if xml.changed:
            xml.save()
            total += count
            log.append(f"{where}: {op} on {count} element(s) [{machine.name}]")
    if total == 0:
        raise BatchError(f"{where} ({op}): '{select}' changed nothing in {len(targets)} state machine(s)")


def apply_module(module_path: str, machines: list[pathlib.Path], log: list[str]) -> None:
    spec = importlib.util.spec_from_file_location("asm_batch_edit", module_path)
    if spec is None or spec.loader is None:
        raise BatchError(f"--edit-module: cannot load '{module_path}'")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    if not callable(getattr(module, "edit", None)):
        raise BatchError(f"--edit-module: '{module_path}' defines no function edit(asm, name, path)")
    for machine in machines:
        xml = XmlFile(machine)
        module.edit(xml.root, xml.root.get("name") or "", machine)
        if xml.changed:
            xml.save()
            log.append(f"edit module: changed [{machine.name}]")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(usage=USAGE, description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", help="unpack folder (or its resources folder); changed in place")
    parser.add_argument("edits", nargs="?", help="JSON file with the array of edits")
    parser.add_argument("--edit-module", help="Python file that defines edit(asm, name, path)")
    parser.add_argument("--dry-run", action="store_true", help="report the changes and copy nothing back")
    parser.add_argument("--diff", action="store_true", help="print a unified diff of each changed file")
    parser.add_argument("--clips", help="packages or folders with clips (for example the game folder): a clip that the edits add and that is in none of them is an error")
    parser.add_argument("--force", action="store_true", help="copy the files back also when the edits add an error")
    parser.add_argument("--ts4tools", help="path of the ts4tools executable")
    args = parser.parse_args(argv)

    try:
        if not args.edits and not args.edit_module:
            raise BatchError("give <edits.json>, --edit-module, or both")
        try:
            import lxml  # noqa: F401
        except ImportError as ex:
            raise BatchError("lxml is not installed: pip install lxml") from ex
        tool = find_ts4tools(args.ts4tools)
        folder = pathlib.Path(args.folder)
        resources = folder / "resources" if (folder / "resources").is_dir() else folder
        if not resources.is_dir():
            raise BatchError(f"folder not found: {folder}")
        edits = []
        if args.edits:
            try:
                edits = json.loads(pathlib.Path(args.edits).read_text(encoding="utf-8"))
            except (OSError, json.JSONDecodeError) as ex:
                raise BatchError(f"cannot read the edits: {ex}") from ex
            if not isinstance(edits, list):
                raise BatchError("the edits file holds a JSON array")

        with tempfile.TemporaryDirectory(prefix="asm_batch_") as temp:
            env = tool_env(pathlib.Path(temp))
            work = pathlib.Path(temp) / "resources"
            work.mkdir()
            machines, names = stage(resources, work)
            if not machines:
                raise BatchError(f"no XML state machine in {resources}")
            # The clips of the folder itself count as found, as for 'ts4tools asm check <folder>'.
            clips = ",".join([str(resources), args.clips]) if args.clips else None
            before, _ = check(tool, work, clips, env)

            log: list[str] = []
            for index, edit in enumerate(edits):
                apply_edit(index, edit, machines, work, tool, log, env)
            if args.edit_module:
                apply_module(args.edit_module, machines, log)

            after, summary = check(tool, work, clips, env)
            changed = [name for name in names if (work / name).read_bytes() != (resources / name).read_bytes()]
            for line in log:
                print(line)
            if args.diff:
                for name in changed:
                    old = (resources / name).read_text(encoding="utf-8", errors="replace").splitlines(keepends=True)
                    new = (work / name).read_text(encoding="utf-8", errors="replace").splitlines(keepends=True)
                    sys.stdout.writelines(difflib.unified_diff(old, new, f"a/{name}", f"b/{name}", n=1))

            added = sorted(after - before)
            for name, rule, message, machine in added:
                of = f" (state machine {machine})" if machine else ""
                print(f"error: the edits add: {name}: {rule}: {message}{of}", file=sys.stderr)
            print(f"State machines: {summary['xml']} XML, {summary['binary']} binary (not edited). "
                  f"Errors before: {len(before)}, after: {len(after)}.")
            if added and not args.force:
                print(f"error: {len(added)} new problem(s); no file was changed (--force writes them)", file=sys.stderr)
                return 1
            if args.dry_run:
                print(f"Dry run: {len(changed)} file(s) would change.")
                return 0
            for name in changed:
                shutil.copyfile(work / name, resources / name)
            print(f"Changed {len(changed)} file(s) in {resources}.")
            return 0
    except BatchError as ex:
        print(f"error: {ex}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
