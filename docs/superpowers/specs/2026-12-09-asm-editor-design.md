# Editing in the state machine viewer: design

Date: 2026-12-09. Status: approved by the owner on 2026-12-09.

## Intent

The state machine viewer shows an animation state machine (resource type `0x02D5DF13`). This step lets the user
change it in the same window: without the XML, with a check after each change, and with undo. It is step 4 of the
ASM plan, and the last one:

1. `ts4tools asm graph` (merged).
2. Library operations on selector choices (merged).
3. A read-only viewer in the UI (built on `feat/asm-viewer`, see `2026-12-09-asm-viewer-design.md`).
4. Editing in that viewer (this document).

The owner set a goal: the ASM work is finished before a pull request is opened. This step and step 3 go into one
pull request.

The owner is not a mod author. A typical task is "make this state play another clip for a child", "clone this state
with small changes", or "add a branch". The window must make such a task possible for a person who cannot read the
XML, and it must not let that person break a file without a warning.

## Goals

- Each edit that `ts4tools asm` can do is possible in the window, and a few more (see "Edits").
- The window and the command line behave the same: each edit in the window calls the library operation that the
  command line calls.
- The problems list updates after each edit. A save that adds an error is refused, with a way to save anyway.
- Undo and redo work for each edit.
- A game state machine is never changed in the game. Its edit is saved as an override in a package of the user.
- A state machine of a mod package is updated in that package.

## Non-goals

- No edit of the XML as text in this window. The text editor stays for that.
- No edit of the other attributes of a controller (mask, loop count, timing) and no edit of transitions.
- No edit of tuning in this window, with one exception: a rename of a state or an actor also changes the tuning
  of the open package that names it. See "Tuning".
- No playback of a clip.
- No list of all clip names of the game. See "Clip picker".

## Anti-goals

- The window must not write to the game folder, in any case.
- An edit that fails must leave the document as it was before the edit.
- The window must not lose edits without a question: closing with edits that are not saved asks first.
- The window and the command line must not give different results for the same edit.

## Decisions by the owner

- A game state machine is saved as an override: the edited XML goes into a new package or into an existing mod
  package, under the same key. A state machine of a mod package is updated in that package and gets no override.
- Adding and removing actors and parameters is in scope.
- "Set clip" on one controller changes only that controller.
- The window checks the tuning of the open package, and a rename updates that tuning.
- The way to build it: rebuild the view after each edit, and undo by snapshot (approach 1 below).

## Approaches

1. **Rebuild after each edit, undo by snapshot (chosen).** An edit calls the library operation on the document. The
   window then rebuilds the diagram, the tree and the problems from the document and keeps the selection by name.
   Before each edit the window stores the bytes of the document, and undo loads them again. A state machine is small
   (the largest real one has 23 states), so a rebuild takes milliseconds. Undo is exact for every edit, also for
   the edits that copy shared content, with no code for each kind of edit.
2. **Update only what changed, undo by the opposite edit.** Fast on screen, which nobody would notice at this size.
   It needs an opposite for each of about twenty edits, and several have no clean opposite (`set-choice-clip` can
   replace four references by copies).
3. **Record the XML changes and play them back.** Exact undo on one document object, but the most subtle to get
   right, and the screen still needs a rebuild.

## Where a save goes

The window decides one time, when it opens, which kind of package the state machine is in:

- **A game package:** one of these holds.
  - The file is inside the game folder (the folder of the setting `GameInstallFolder`, or the folder that
    `GameInstallLocator` finds, with the macOS packs folder).
  - A folder above the file holds `Data/Client/ClientFullBuild0.package`, or is the macOS folder
    `The Sims 4 Packs`. This test needs no setting, so a game package is known also when the tool did not find
    the game.
  - The package is open read-only.
- **A mod package:** every other package.

For a mod package, the command is **Save**. It puts the edited state machine into the open package, through the
same path as the other editors of the application: the resource is changed in the open package and is marked as
edited, and the application's own Save writes the file. The preview of the main window shows the new content. When
the package of the window is not the open package any more (the user closed it or opened another one), Save says so
and writes nothing. "Save as override" is offered then, so that the edits are not lost.

Save looks at the resource in the open package before it writes. When its bytes are not the bytes that the window
read (at open, or at its last save), something else changed the resource: the text editor, a replace, or another
tool. The window then asks: overwrite, save as override, or cancel. It does not overwrite in silence.

For a game package, the command is **Save as override**. It asks for a package file: a new one, or an existing one.
It refuses a file inside the game folder. It writes the state machine under the same key (type, group, instance).
When the chosen package holds that key already, it asks before it replaces the resource. The window remembers the
chosen package, so that a second save goes to the same file without a question. For a mod package, "Save as override"
is also in the menu, for a user who wants a copy and not a change of the mod. When the chosen file is the package
that is open in the main window, the window does not write to the file under the open package: it says that this is
the open package and does the normal Save.

In both cases the state machine is written as XML. The game reads XML, also for a state machine that was binary.

A window that is closed with edits that are not saved asks: save, discard, or cancel. The same question comes when
the application closes: the main window knows its open state machine windows and asks each one that has edits before
it closes. Cancel stops the close of the application.

One resource has one window for editing. A second "State Machine Viewer..." on the same resource brings the open
window to the front.

### Edits in the main window that are not committed

The main window can hold a change of the same resource that is not committed: text in the text editor, or a change
that an editor applied to the resource and that is not saved to the package yet. The viewer shows the text of the
editor, as in step 3. Two editors of one resource must not overwrite each other, so in each of these cases the
window opens for viewing only, and a line at the top says: commit or revert the change in the main window to edit
here. Otherwise the window opens for editing.

## Edits

Each edit is one library call, or a few. An edit that the library refuses (`AsmEditException`) shows the message of
the library and changes nothing.

| Area | Edit | Library | State |
|---|---|---|---|
| Connections | add, remove | `AddConnection`, `RemoveConnection` | exists |
| States | add (one actor, one clip) | `AddState` | exists |
| States | clone, with or without its connections | `CloneState` | exists |
| States | rename | `RenameState` | exists |
| States | remove | `RemoveState` | new |
| Clips | replace a clip in the whole document or in one state | `ReplaceClip` | exists |
| Clips | set the clip of one choice | `SetChoiceClip` | exists |
| Clips | set the clip of one controller | `SetControllerClip` | new |
| Selectors | put the content of a state into a selector on a parameter | `AddSelector` | exists |
| Selectors | add a choice (a copy of another), remove a choice | `AddChoice`, `RemoveChoice` | exists |
| Selectors | give a choice its own copy of shared content | `UnshareChoice` | exists |
| Actors | rename | `RenameActor` | exists |
| Actors | add, remove | `AddActor`, `RemoveActor` | new |
| Parameters | add, remove | `AddParameter`, `RemoveParameter` | new |

### New library operations

They follow the rules of the operations that exist: they keep the style of the file (indent, line ends, form of an
empty element), they throw `AsmEditException` with a message that a user can act on, and a failure leaves the
document as it was.

- `SetControllerClip(state, controller, newClip)`: sets the clip of one controller and of nothing else. The
  controller is named by its `unique_id`, or by `#n` (its position among the controllers of the state, from 1). It
  uses the rule and the code of `SetChoiceClip` for shared content: a `Reference` outside the controller that
  points at it, or at an element that holds it, is first replaced by a copy that keeps the old clip, so that only
  the named controller changes. It returns the same result type (`AsmChoiceEdit` or a type like it) with the number
  of copies. It refuses a controller that plays no clip name (a clip from a parameter).
- `RemoveState(name)`: removes the declaration and the body (or bodies) of the state and each connection from it or
  to it. It refuses `entry` and `exit`, a state that does not exist, and a state whose content a `Reference` in
  another state points at (the message names that state). It returns the number of connections that it removed.
- `AddActor(name, type)`: adds an `Actor` after the last one. The type is `Sim`, `Object` or `Prop`, the three
  types of the real files. The new element gets the attributes that the other actors of the file have (`virtual`,
  and `master` when the file uses it), with the value `false`. It refuses a name that an actor has already.
- `RemoveActor(name)`: refuses an actor that is still used: a controller targets it, a parameter name starts with
  its name and a colon (`x:age`), a posture selector uses `name:posture`, or another element names it (the same
  places that `RenameActor` changes). The message names the first user and the number of users.
- `AddParameter(name, type, labels, default)`: adds a `Parameter` after the last one. The type is `enum`, `bool` or
  `string`. An `enum` needs at least one label, and its default must be one of the labels. It refuses a name that
  a parameter has already. It warns nothing about the prefix: the checker does that (ASM034).
- `RemoveParameter(name)`: refuses a parameter that a selector uses. The message names the state of the first
  selector and the number of selectors.

The command line gets one action for each new operation (`set-controller-clip`, `remove-state`, `add-actor`,
`remove-actor`, `add-parameter`, `remove-parameter`), and `scripts/asm_batch.py` accepts them, so that the window
and the command line stay the same. `asm selectors` (text and `--json`) also lists the controllers of a state that
are not in a selector, with their `unique_id` and `#n`, so that a script can name one.

### Tuning

Tuning files name a state machine with its states and actors. A rename or a remove in the state machine can break
them. The library already finds these references (`AsmTuningReference.Find`) and checks them
(`AsmTuningReference.Validate`): ASM071 for a state that the state machine does not have, ASM072 for an actor.

- **Reading.** When the window opens, it reads the tuning of the open package in the background: each tuning
  resource that the command line would read (the same forms and the same size limit), and of those the ones that
  name this state machine. The window is usable at once. Until the read ends, a line says that tuning is being
  read, and a rename waits for it.
- **Checking.** After each edit the window checks those references against the document. ASM071 and ASM072 are in
  the problems list like the other errors, with the tuning resource in the message. A remove of a state that tuning
  names therefore adds an error, and the save is refused unless the user chooses "Save anyway".
- **Rename.** A rename of a state or an actor also changes the references in the tuning that was read, in the same
  way as `ts4tools asm rename-state` and `rename-actor` do for a folder. The status line gives the number of tuning
  values that changed. The tuning is part of the edit: undo takes the rename back in the state machine and in the
  tuning together.
- **Saving.** Save writes the state machine and each tuning resource that a rename changed, as one step: all of
  them or none. The check for a change from outside (see "Where a save goes") covers these tuning resources too.
  "Save as override" writes the changed tuning resources into the chosen package as well, under their own keys,
  so that the override package is complete.
- **A game package.** The tuning of a game state machine is in other game packages, and the window does not read
  them. A line says that the tuning of the game is not checked. A rename or a remove of a state or an actor in a
  game state machine asks first, and says that game tuning that names it will not follow.
- The window changes tuning only through a rename. It has no other tuning edit.

## The window

The window of step 3 stays, with these additions.

```
┌ State machine: Test_Wave  (02D5DF13:…)  *                                            ┐
│ [Save] [Undo] [Redo] │ [+ State] [+ Actor] [+ Parameter] │ [Copy as Mermaid]  zoom … │
├──────────────────────────────────────────┬───────────────────────────────────────────┤
│                                          │ State: Wave   public   [Rename] [Clone] [Remove] │
│  (entry) ──► ┌──────────┐ ──► ┌───────┐  │ Actors: x                                  │
│              │ Wave    ●│     │ Bow   │  │ From: entry      To: Bow  [+ Connection]   │
│              │ c_wave_x │     │a_bow_x│  │                                            │
│              └──────────┘     └───┬───┘  │ ▼ ParameterSelector x:age   [+ Choice]     │
│                                   ▼      │   ▼ child                    [Remove]      │
│                                (exit)    │       clip c_wave_x  ◆ shared by 1 [Set clip] │
│                                          │   ▼ adult                                  │
├──────────────────────────────────────────┴───────────────────────────────────────────┤
│ Actors: x (Sim) [Rename] [Remove]     Parameters: x:age (enum: child, teen, adult) [Remove] │
├───────────────────────────────────────────────────────────────────────────────────────┤
│ ⚠ ASM041  clip 'a_bow_x' was not found …                                 state Bow    │
└───────────────────────────────────────────────────────────────────────────────────────┘
```

- **Title:** a star after the title when the document has edits that are not saved.
- **Top row:** Save (or "Save as override" for a game package), Undo, Redo, the three "add" commands, and what the
  viewer had. Undo is Ctrl+Z, redo is Ctrl+Y and Ctrl+Shift+Z, save is Ctrl+S.
- **Diagram:** a right-click menu on a state has Rename, Clone, Remove, "Connect to…", and "Add selector…". A
  right-click on a connection line has Remove. A small handle on the right side of a state box starts a drag: when
  the user drops it on another box, the window adds a connection from the first state to the second. A drop on empty
  space does nothing. Delete removes the selected connection, or asks before it removes the selected state.
- **Inspector:** the same commands as buttons beside the thing that they change. A tree item for a choice has
  Remove, "Set clip…" and "Own copy" (unshare, shown when the choice plays content through a `Reference`). A
  selector has "+ Choice". A controller outside a choice has "Set clip…". The right-click menu of a tree item has
  the same commands.
- **Actors and parameters:** a new row between the upper area and the problems lists the actors with their type
  and the parameters with their type and labels, each with its commands.
- **Dialogs:** a small dialog asks for what an edit needs (a name; an actor and a clip for a new state; a parameter
  and values for a selector; a value and the choice to copy for a new choice; a type, labels and a default for a
  parameter). A dialog checks its input as far as it can and says what is wrong beside the field. The final check
  is the library.
- **After an edit:** the status line says what changed, in the words of the command line (for example "state
  'Wave': choice 'child' plays 'c_wave_big_x' in 1 controller, 1 Reference replaced by a copy of the shared
  content"). The copies need no question first, because undo takes them back.
- **View only:** in a window that is opened for viewing only, the edit commands are not shown.

### Clip picker

"Set clip…" and the clip field of a new state open the picker. It has a search field and a list. The list holds the
clip names that the tool knows without a long read: the clips that this state machine plays, and the clips of the
open package (their names are read from the clip resources of the package). The user can also type a name that is
not in the list. Beside the field, the picker says where the typed name was found: in this package, in the game with
its pack, or nowhere. It uses the clip check of step 3 for that. A name that is found nowhere can still be used: the
checker then reports it as it does today.

The picker does not list the clips of the game. The game has about 50,000, and their names are inside the clip
resources, which would have to be read one by one.

## Edit session, undo and the checker

- The window owns one document and the tuning that names it. An edit goes through one place: it stores the bytes
  of the document (and of the tuning, for a rename), runs the library operation, and on success rebuilds the view. On an `AsmEditException` it shows the message. The library
  leaves the document as it was in that case; the window still loads the stored bytes again, so that a fault in one
  operation cannot leave a half edit.
- Undo and redo hold bytes: of the document, and of each tuning resource that the step changed. The window keeps
  the last 100 steps. A new edit clears redo.
- After a rebuild the window selects the same state by name. When that state is gone, or was renamed, it selects
  what the edit made (the new name, the clone, the new state) or nothing. The tree keeps the open and the selected
  item when the element still exists (by its `unique_id` or its place).
- The diagram is laid out again after each edit. The layout is the same for the same input, so boxes move only
  when the structure changes.
- The checker runs after each edit. The window keeps the errors that the document had when it was opened. A save
  compares: when the document has an error that it did not have then, the save is refused with the list of the new
  errors and a button "Save anyway". This is the rule of the command line (`--force`).
- The clip check of step 3 stays: it uses the open package and the scan of the game.

## Structure

- `TS4Tools.Wrappers`: the five new operations in `AsmDocument`, with tests in the style of the operations that
  exist, and a real-data test (add and remove on the real corpus must add no error and, for the XML form, an add
  followed by a remove must leave the bytes as they were).
- `TS4Tools.Cli` and `scripts/asm_batch.py`: the five new actions, with tests and documentation.
- `TS4Tools.UI`: an edit session class without Avalonia types (document, undo, redo, the errors at open, "is
  modified"); the view model gets commands for the edits and members that change after an edit; small view models
  for the dialogs; the window gets the menus, the buttons, the drag and the new row; the save code in
  `MainWindowViewModel` beside the command that opens the viewer.
- New `.cs` files carry the `// Source:` comment that the repository requires. Legacy has no counterpart.

## Tests

- Library: each new operation (what it does, each refusal with its message, the style of the file, no change on a
  failure), and the real-data test above.
- Command line and batch script: each new action.
- Edit session: an edit, a refused edit, undo and redo to the exact bytes (also of tuning after a rename), the limit
  of 100, the errors at open against new errors.
- Tuning: the references of a package are found, ASM071 and ASM072 appear after a remove, a rename changes the
  tuning and the errors do not appear, undo restores both, a save writes the state machine and the changed tuning
  or nothing, and an override package gets the changed tuning too.
- View model: each command on a fixture, the view after it (nodes, connections, tree, problems, selection, status
  text), the view-only mode, and the save rule for both kinds of package with a fake of the save target.
- Save: into the open package (the resource changes, the package is marked as edited, the preview shows the new
  content, a package that is not open any more is refused), and as an override (a new package, an existing package
  with and without the key, a file inside the game folder is refused, binary is written as XML). The tests use
  packages that they build in a temp folder.
- Window: headless tests for the menus, the dialogs, the drag that adds a connection, Ctrl+Z, and the question on
  close. No test compares pixels.

## Documentation

- `README.md` and `docs/agent-guide.md`: the window edits; where a save goes; the new actions of `ts4tools asm` and
  of the batch script; the new library members.
- `AGENTS.md`: the new actions in the command table.

## Left to the builder

- The look of the buttons, menus and dialogs, and the exact texts of labels and messages.
- The shape of the handle for a new connection and how the drag is drawn.
- The names of the new types and members in the UI.
- How the tree keeps its open items across a rebuild.
- The order of the work. The plan splits it into tasks.

## Calls by the author (not decided by the owner)

- The command line and the batch script get the five new actions.
- A window for a resource whose text is not committed in the text editor opens for viewing only.
- For a game package, a rename or a remove asks first, because the window does not read the tuning of the game.
- A save writes the state machine and the changed tuning as one step. An override package gets the changed tuning
  too.
- `SetControllerClip` names a controller by its `unique_id` or by `#n`, and `asm selectors` lists the controllers
  outside a selector so that a script can name one.
- The clip picker lists the clips of this state machine and of the open package. It does not list the clips of the
  game, but it checks a typed name against the game.
- "Save as override" is also offered for a mod package.
- Undo keeps 100 steps.
- The copies that an edit makes are reported after the edit, with no question before it.
- `AddActor` gives a new actor the attributes that the other actors of the file have, with the value `false`.
- The kind of a package (game or mod) is decided one time, when the window opens. A package below a folder with
  the base package of the game is a game package also when the tool did not find the game.
- Save asks before it overwrites a resource that changed outside the window. The application asks about windows
  with edits before it closes. One resource has one window for editing.
- "Save as override" into the package that is open does the normal Save.
- A remove of a state or an actor that tuning names shows as an error of the checker (ASM071, ASM072), not as a
  question.
