# State machine viewer in TS4Tools.UI: design

The viewer also edits since step 4; see `2026-12-09-asm-editor-design.md`.

Date: 2026-12-09. Status: approved by the owner on 2026-12-09.

## Intent

An animation state machine (resource type `0x02D5DF13`, "ASM") is hard to read as XML. The states and their
connections are far apart in the file, and the selectors that choose which clip plays are nested. A person who is
not a mod author cannot see the shape of a state machine from the text.

The viewer shows one state machine as a picture with details. It is read-only. It is step 3 of the ASM plan:

1. `ts4tools asm graph` (done).
2. Library operations on selector choices (done).
3. A read-only viewer in the UI (this document).
4. Editing in that viewer, with "save as override to my package" as the output (a later document).

Step 4 builds on the window of step 3, so step 3 must not block editing.

## Goals

- A user selects a state machine in the resource list and opens a window that shows its states, its connections,
  the content of each state with its selectors, and the problems that the checker finds.
- The window works for the XML form and for the binary form.
- The user can see which content is shared through a `Reference`, and can go from a reference to its target.
- Each control of the diagram is a normal Avalonia control, so that step 4 can attach drag and menus to it.

## Non-goals

- No edit of any kind: no drag, no rename, no clip change, no undo, no save.
- No playback or preview of a clip.
- No view of the tuning files that name the state machine.
- No change to the text editor, which stays the preview of this resource type.
- No layout quality for large graphs. See "Data that sets the size".

## Anti-goals

- The viewer must not change the package or mark it as changed.
- The viewer must not show a state machine differently from the command line. The diagram and `ts4tools asm graph`
  come from the same `AsmDocument`, and the problems come from the same `AsmValidator`.
- The window must not add a dependency.

## Data that sets the size

In 142 real state machines (49 from a mod and 93 from game packs), the median is 2 states and 90% have 5 or fewer.
The largest has 23 states and 37 connections. The depth is inside the states: selectors nested in selectors, with
content shared through `Reference` elements. So the diagram needs only a simple layout, and the inspector with the
content tree gets the most room.

## Approaches

The owner chose approach 1.

1. **Real controls on a canvas (chosen).** Each state is a normal control and each connection is a drawn line. A
   layout class without UI computes the positions. Selection, focus and tooltips come from the toolkit, and step 4
   attaches drag and menus to the same controls. The cost is a simple layout: a connection that goes backward is a
   curve over the boxes, with no routing around them. That stays readable at 37 connections.
2. **One custom-drawn control.** One control paints all boxes and arrows and finds the box under a click. Selection,
   focus, tooltips and later drag must all be written by hand. Drawing speed does not matter at this size.
3. **A graph layout library (MSAGL with an Avalonia graph control).** Good layout and edge routing for large graphs.
   It adds two dependencies that must pass the licence check, and its controls are harder to extend for editing. No
   real graph is large enough to need it.

The owner also chose a separate window over a view in the preview pane. The pane is narrow for three areas, and the
XML text view stays available this way. The 3D model viewer is the precedent (`ModelViewerWindow`,
`MainWindowViewModel.OpenModelViewer`).

## The window

```
┌ State machine: Test_Wave  (02D5DF13:00000000:0123456789ABCDEF) ───────────────┐
│ [Copy as Mermaid]                                         zoom [−] 100% [+]   │
├──────────────────────────────────────────┬────────────────────────────────────┤
│                                          │ State: Wave        public          │
│  (entry) ──► ┌──────────┐ ──► ┌───────┐  │ Actors: x                          │
│              │ Wave     │     │ Bow   │  │ From: entry      To: Bow           │
│              │ c_wave_x │     │a_bow_x│  │                                    │
│              │ a_wave_x │     └───┬───┘  │ ▼ ParameterSelector x:age  (id 3)  │
│              └──────────┘         ▼      │   ▼ child                          │
│                                (exit)    │       clip c_wave_x  ◆ shared by 1 │
│                                          │   ▼ adult                          │
│                                          │     ▼ RandomSelector  (id 4)       │
│                                          │       ▶ weight 1: clip a_wave_x    │
│                                          │       ▶ weight 2: → reference to 1 │
├──────────────────────────────────────────┴────────────────────────────────────┤
│ ⚠ ASM041  clip 'a_bow_x' was not found                          state Bow     │
│ ⓘ ASM060  the instance ID is not the hash of the name                         │
└───────────────────────────────────────────────────────────────────────────────┘
```

### How it opens

- A menu command "State Machine Viewer..." (renamed "State Machine Editor..." by the editor) next to "3D Model Viewer...".
- The command is active when the selected resource has type `0x02D5DF13` and the application is idle.
- The command shows what the preview shows. When the text editor holds text that is not committed, the viewer
  parses that text. In all other cases it parses the bytes of the resource as the main window holds them (the
  model viewer also reads the wrapper in memory, not the package file). `AsmDocument.Parse` reads both forms.
- The command never commits the editor and never marks the package as changed.
- When the parse fails (for example, text in the middle of an edit that is not valid XML), the application shows
  the error in its normal error dialog and opens no window.
- The window is owned by the main window, as the model viewer is. It is not modal. It shows the state machine as it
  was when the window opened. It does not follow a later change of the resource or of the selection.
- The title holds the name of the state machine and its key.

### Diagram

- `entry` is on the left and `exit` is on the right. Both are rounded.
- Each declared state is a box with its name and up to four clip names, then "(+N more)". This is the rule of
  `AsmGraph` (`AsmGraphOptions.MaxClipsPerState`).
- A state that a connection names and that is not declared has a dashed border, as in `asm graph`.
- A state with an error has a red border. A state with a warning and no error has an amber border. A tooltip on the
  box lists its problems. A problem that the checker reports one time for the whole document (a clip that is not
  found, a `unique_id` that two elements have) marks each state that it applies to. See "Library change".
- A connection is a line with an arrow head. Two states with connections in both directions show two lines that do
  not lie on each other. A connection from a state to itself is a loop on the box.
- A click on a state selects it. The selected box is highlighted, and the inspector shows that state. A click on
  empty space clears the selection. `entry` and `exit` can be selected and show only their connections.
- The keyboard can move the selection between states, and a selected state is visible to a screen reader by name.
- The area scrolls. Zoom has three controls (smaller, 100%, larger) and Ctrl with the mouse wheel.

### Layout

A class without UI types computes the layout from the states and the connections. Its input is names and edges, and
its output is a position and a size for each node and the points of each connection.

- A node is in the column of its shortest distance from `entry`. `exit` is in the last column. A node that `entry`
  does not reach goes into a column after the reached nodes and before `exit`.
- In a column, nodes keep the order of the document.
- The size of a box comes from its text. The layout gets the sizes as input, so that the class needs no font.
- The same input gives the same output.

### Inspector

For the selected state:

- Name, and the attributes of the state element (for example `type="public"`, `skippable`).
- The actors that its controllers name.
- The states that connect to it and the states that it connects to. A click on one selects that state.
- The content tree. It is a walk of all game elements below the body of the state (not the editor data), so
  that nothing that plays is hidden. It is not only the list from `AsmDocument.SelectorsOf`:
  - a selector node shows its kind, its parameter, and its `unique_id`;
  - a choice node shows its value, or its weight in a `RandomSelector`;
  - a controller node shows its actor and its clip. A controller whose clip is a parameter or that has no clip
    shows its expression as text;
  - a reference node (see below);
  - any other element with a `unique_id`, or with children that the tree shows, is a plain node with its element
    name. An element without both (for example a transition list) is not shown.
- This covers a state that has a selector and also controllers or references outside it, and a state without a
  selector (its controllers are then the first level of the tree).
- A reference node shows the `unique_id` that it points at and what that element is (for example "controller, clip
  c_wave_x" or "RandomSelector"), with the rule of the library for the target: the state of the reference first,
  then the whole document.
  - One target: a click selects the target in the tree. When the target is in another state, the click selects
    that state first. Each element with a `unique_id` is a node, so the target is always in a tree.
  - No target: the node says "target not found" and a click does nothing.
  - Several targets (mods that work in the game have duplicate IDs): the node says "N targets" and a click
    selects the first one.
- Content that a `Reference` outside it points at carries the mark "shared by N", where N is the number of
  references that resolve to it. This includes a selector that other choices play through a reference.
- The tree opens fully for a small state and opens to the first level for a large one. The builder picks the limit.

The inspector is wider than the diagram at the start. A splitter between them can be moved.

### Problems

- The list shows each result of `AsmValidator.Validate`: severity, rule, message, and the state when the problem
  belongs to one.
- A click on a problem with a state selects that state.
- The clip check (ASM041) is described in "Clip check".
- An empty list shows "No problems found".

### Clip check

A state machine holds only the name of a clip. The game finds the clip resource (type `0x6B20C4F3`) whose instance
ID is the FNV-64 hash of the lower-case name, sometimes with the top bit set. Nothing in the name or the ID says
if the clip is of the game, of a pack or of a mod. So the viewer tests each name against two sets of clip IDs:

1. The clips of the open package (from its index).
2. The clips of the installed game (from the indexes of its packages).

The results:

- Found in this package, or found in the installed game: no problem. The content tree says where the clip was
  found, with the pack folder for a game clip (for example `EP01`).
- Found in neither: a warning, "not found in this package or in the installed game". The cause is a pack that
  is not installed, or a clip in another package of the same mod. The message names both.

The scan of the game reads package indexes only. It runs in the background. The window opens at once with the
result of the open package, and the problems and the marks update when the scan ends.

The scan has an explicit outcome, and a line above the list shows it:

- Found: the game folder, the number of package files and the number of clips.
- Not found: no folder is set and the tool found no game.
- Not a game folder: the folder that the user named has no `Data/Client/ClientFullBuild0.package` (the same test
  as `GameInstallLocator` in `TS4Tools.Core`, which finds the game when no folder is set). The name is in the
  setting or in the variable `TS4TOOLS_GAME_DIR`, and the line says which. The tool does not use another folder in
  silence. A folder of the setting that is not a full path is refused too, and the line says that.
- Failed: the reason, and the game folder when one is known. A scan that reads no clip is a failed scan, not a
  check of the game. An error also gets one entry in the crash log of the application.

The scan follows a link to a folder, because a pack can be on another disk behind a link. It reads each folder one
time, so a link back into the game folder does not repeat files.

Until the scan ends, and in each case but "found", a clip that is not in the package is a note and marks no state.
A scan that found the game and read each package file is kept, and the next viewer windows use it. Each other
outcome is not kept, so the next viewer window scans again. A change of the game folder in the settings starts a new scan for the next viewer window.

The game folder comes from a new setting (not set at the start). A folder that ends in `.app` stands for its
`Contents` folder. When the setting is empty, the tool looks for The Sims 4 with `GameInstallLocator.Find()` in
`TS4Tools.Core`: the variable `TS4TOOLS_GAME_DIR`, the Steam libraries, the EA app entry in the Windows registry,
and the default folders. On macOS the scan also reads the packs folder beside the app. The viewer never writes to
the game folder.

### Copy as Mermaid

One button puts the text of `AsmGraph.ToMermaid` on the clipboard and reports it in the status line of the window.

## Library change

`AsmIssue` gets the names of the states that the problem applies to, as a list that can be empty. For most rules
the list holds the `State` ancestor of the reported element. Two rules report one time for the whole document: a
clip that is not found (ASM041, reported at the first controller that plays it) and a `unique_id` that two
elements have (ASM050, reported at the second element). For these, the list holds each state with a controller
that plays the clip, or each state with an element that has the ID. The number of problems and the text output
of `asm check` stay as they are. `ts4tools asm check --json` gains the array `states` for a problem that has at
least one. For a problem about a connection the list is empty, because the message names the states already.

The viewer needs to tell what a `Reference` points at and which references point at an element. The library has
this logic in private members (`ResolveReference`, `SharedWith`). The builder makes it public in `AsmDocument`
in the smallest form, with tests, and does not copy the logic into the UI. The form is: the list of the elements
that a reference resolves to (zero, one or several), and the references that resolve to a given element. Step 4
uses the same members.

## Structure

- `TS4Tools.UI/Views/Viewers/AsmViewerWindow.axaml`: the window.
- `TS4Tools.UI/ViewModels/Editors/AsmViewerViewModel.cs` and small view models for a node, a connection, a tree
  item and a problem. The view models hold no Avalonia control.
- `TS4Tools.UI/Services/` (or a folder beside the view models): the layout class.
- The command lives in `MainWindowViewModel.Viewers.cs` beside `OpenModelViewer`.
- New files carry the `// Source:` comment that the repository requires. Legacy has no counterpart: it shows this
  type as text (`TextResources.txt` line 4).

## Tests

- Layout: unit tests on columns, order, `exit` last, unreachable nodes, a loop, two-way connections, and that the
  same input gives the same output.
- View model: from a fixture document, the nodes, the connections, the problem marks, selection from a node, from
  a connection target and from a problem, the content tree with a reference target and a "shared by" count, and
  the Mermaid text.
- Library: the states of an issue (also for a clip that three states play and for a duplicate ID), the
  `asm check --json` field, and the new reference queries (no target, one, several).
- The command: it reads text that is not committed, it does not commit, and it reports text that does not parse.
- Window: one headless test that the window opens for an XML and for a binary state machine and shows a box for
  each state, in the style of the tests in `tests/TS4Tools.UI.Tests/Headless`.
- Clip check: a clip in the package, a clip in the game with its pack, a clip in neither, the note while the
  game is not checked, and the update when the scan ends. The tests use small packages that they build, not
  the game.
- No test compares pixels.
- Real data: the view model builds without an exception for each state machine of the real-data corpus that the
  existing ASM real-data test uses.

## Documentation

- The user documentation of the UI gets a short section on the viewer, where the model viewer is described.
- `docs/agent-guide.md` gets the new `states` field of `asm check --json` and the new library members.

## Left to the builder

- The look of the boxes, the colors (from the theme of the application), the icons, and the exact text of labels.
- The curve of a backward connection and where a line meets a box.
- The sizes and limits (window size, splitter position, zoom steps, when the tree opens fully).
- The names of the new library members.
- The name of the setting for the game folder and where the settings dialog shows it.

## Decisions by the owner

- A separate window, not the preview pane.
- Real controls on a canvas, with a layout of our own.
- The three areas: diagram, inspector, problems.

## Calls by the author (not decided by the owner)

- The menu command beside the model viewer, and no button in the text editor.
- The window does not follow later changes of the resource.
- "Copy as Mermaid" is in this step.
- The clip check uses the open package and the installed game (the owner agreed on 2026-12-09). The game scan
  runs in the background, and a new setting names the game folder.
- `AsmIssue` gets the names of its states, and `asm check --json` gets the field `states`. A problem that is
  reported one time marks each state that it applies to.
- The viewer shows text of the editor that is not committed, and never commits it.
- The content tree shows all game elements below a state, not only the selectors.
- A reference with no target or with several targets is shown as such, and is not an error of the viewer.
