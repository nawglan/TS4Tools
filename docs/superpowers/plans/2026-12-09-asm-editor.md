# State Machine Editor Implementation Plan

Status: built (2026-12-09); reviews changed the tuning baselines of the edit session and added an edit hold during a close.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The state machine viewer of TS4Tools.UI can edit a state machine, with undo, a check after each edit, a tuning check with rename, and a save that goes into the mod package or into an override package for a game asset.

**Architecture:** The library (`TS4Tools.Wrappers`) gains the missing edit operations and a shared tuning file type; the command line and the batch script get an action for each. In the UI, an edit session owns the document and the tuning that names it, applies an edit through one place, and keeps undo as stored bytes. The view model rebuilds its view after each edit. A save service decides where a save goes and writes it. The main window opens the window, saves into the open package through its existing outside-change path, and asks before it closes.

**Tech Stack:** C# / .NET 10, Avalonia, CommunityToolkit.Mvvm, xUnit v3, AwesomeAssertions, `System.Xml.Linq`, Python 3 (`scripts/asm_batch.py`, `unittest`).

**Spec:** `docs/superpowers/specs/2026-12-09-asm-editor-design.md`. Read it before a task. It builds on `docs/superpowers/specs/2026-12-09-asm-viewer-design.md`.

## Global Constraints

- Work in the worktree `/mnt/ai/code/TS4Tools-asm-viewer` on branch `feat/asm-viewer`. `dotnet` is not on PATH: run `export PATH="$HOME/.dotnet-ms:$PATH"` first.
- `dotnet build` must finish with 0 warnings. `scripts/check-format.sh --no-restore` must print "Formatting is correct." `python3 -m unittest discover -s scripts/tests` must pass.
- No new package dependency.
- Never add `using System.*` to a `.cs` file (AGENTS.md). Add a `<Using Include="..."/>` to the `.csproj` when a global using is missing.
- Each new `.cs` file starts with the `// Source:` comment that AGENTS.md requires. Legacy has no counterpart; cite `legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")` and say so, as `src/TS4Tools.Wrappers/AsmResource/AsmGraph.cs` does.
- The window must not write to the game folder, in any case.
- An edit that fails must leave the document as it was before the edit.
- The window and the command line must not give different results for the same edit: each edit in the window calls the library operation that the command line calls.
- A new library operation keeps the style of the file (indent, line ends, form of an empty element), throws `AsmEditException` with a message that a user can act on, and leaves the document as it was on a failure.
- View models and services hold no Avalonia control type.
- No test reads the registry, a real game install, the variables of the machine, or the crash log of the user. No test compares pixels. Tests build their packages in a temp folder.
- Undo keeps the last 100 steps.
- Commit after each task. End each commit message with `Co-Authored-By: Claude Fable 5.2 <noreply@anthropic.com>`. Do not push.

## Decisions of this plan that the spec leaves open

- The tuning code of the command line (`ReadTuning`, `Tuning`, `SetDirectText`, `MaxTuningSize` in `src/TS4Tools.Cli/Commands/AsmCommand.cs`) moves to the library as `AsmTuningFile`, and the command line uses it. The window uses the same type.
- `SetControllerClip` returns `AsmChoiceEdit`: `Choice` is the `#n` of the controller, `Controllers` is 0 or 1, `Copies` is the number of copies.
- The view model asks for input through an interface (`IAsmEditorDialogs`) and saves through an interface (`IAsmSaveTarget`), so that its tests need no window and no package.
- Command line shapes: `set-controller-clip <path> <state> <controller> --clip <clip>`; `remove-state <path> <state>`; `add-actor <path> <name> <type>`; `remove-actor <path> <name>`; `add-parameter <path> <name> <type> [--values l1,l2] [--default v]`; `remove-parameter <path> <name>`.

## Review Focus

Each line has its test in the task that owns the code.

1. Undo after a rename that changed tuning: the state machine and the tuning both go back, and a redo brings both again. (Task 6)
2. A save while the resource changed outside the window: the user is asked, and nothing is overwritten in silence. (Task 10)
3. A save into the open package after the user closed that package or opened another one: nothing is written, and "Save as override" is offered. (Task 10)
4. An override file inside the game folder, or the file of the open package: the first is refused, the second does the normal save. (Tasks 7, 10)
5. An edit that the library refuses in the middle (for example `AddChoice` with a clip that fails after the choice was added): the document is the same as before the edit, byte for byte. (Task 6)

---

### Task 1: Set the clip of one controller

**Files:**
- Modify: `src/TS4Tools.Wrappers/AsmResource/AsmDocument.Selectors.cs`
- Modify: `src/TS4Tools.Cli/Commands/AsmCommand.cs` (help text, `ActionOptions`, the action switch, `Selectors` and `SelectorsJson`)
- Modify: `scripts/asm_batch.py` (`TOOL_OPS`), `scripts/tests/test_asm_batch.py`
- Modify: `docs/agent-guide.md`, `AGENTS.md` (command table)
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmSelectorTests.cs`, `tests/TS4Tools.Cli.Tests/AsmCommandTests.cs`

**Interfaces:**
- Produces: `public sealed record AsmStateController(int Index, string? Id, bool InSelector, AsmController Controller, XElement Element);`
- Produces: `public IReadOnlyList<AsmStateController> ControllersOf(string state)` on `AsmDocument`: each controller of the state in document order, `Index` from 1, not the ones in editor data.
- Produces: `public AsmChoiceEdit SetControllerClip(string state, string controller, string newClip)`. `controller` is a `unique_id` or `#n`.

Rules (spec section "New library operations"):
- Only the named controller changes. A `Reference` outside the controller that points at it, or at an element that holds it below the state, is first replaced by a copy that keeps the old clip. Use the private helpers that `SetChoiceClip` uses (`SharedWith`, `ReplaceWithCopy`); do not copy their logic.
- It refuses: a state that does not exist, a controller that is not found (the message lists what the state has), a `unique_id` that several controllers of the state have, an invalid clip name, and a controller that plays no clip name (`AsmController.HasClipName` is false).
- When the controller plays `newClip` already, nothing changes and the result has 0 controllers and 0 copies.
- Command line: `asm set-controller-clip <path> <state> <controller> --clip <clip> [--clips <path>]`. The output line follows `set-choice-clip`: `state 'Wave': controller '#1' plays 'new_x' in 1 controller(s)` plus the copies text.
- `asm selectors` lists, for each state, the controllers that are not in a selector: text line `    controller #1 (unique_id 5): clip a_bow_x`, JSON array `controllers` of the state with `index`, `uniqueId`, `clip` (absent for a controller without a clip name) and `expression`.
- Batch: `{"op": "set-controller-clip", "state": "...", "controller": "...", "clip": "..."}`.

- [ ] **Step 1: Write the failing library tests** in `AsmSelectorTests.cs` (fixture `Machine`: state `Bow` has one controller `unique_id="5"`, clip `a_bow_x`; state `Wave` has controller id 1 in choice `child`, and the second random choice of `adult` holds `<Reference target="1" />`)

```csharp
[Fact]
public void ControllersOf_ListsTheControllersOfAState_WithTheirNumbers()
{
    var document = AsmTestData.Parse(Machine);
    document.ControllersOf("Bow").Should().ContainSingle().Which.Should().BeEquivalentTo(new { Index = 1, Id = "5", InSelector = false });
    document.ControllersOf("Wave").Select(c => (c.Index, c.Id, c.InSelector)).Should().Equal((1, "1", true), (2, "2", true));
}

[Fact]
public void SetControllerClip_ChangesOnlyThatController_AndGivesAReferrerACopy()
{
    var document = AsmTestData.Parse(Machine);
    document.SetControllerClip("Wave", "1", "c_wave_big_x").Should().Be(new AsmChoiceEdit(1, 1, 1));
    document.ClipNames.Should().Contain(["c_wave_big_x", "c_wave_x"], "the choice that pointed at the controller keeps the old clip");
    Edited(document).Should().NotContain("<Reference");
    ShouldHaveNoError(document);

    AsmTestData.Parse(Machine).SetControllerClip("Bow", "#1", "a_bow_big_x").Should().Be(new AsmChoiceEdit(1, 1, 0));
}

[Fact]
public void SetControllerClip_Refusals_ChangeNothing()
{
    var document = AsmTestData.Parse(Machine);
    FluentActions.Invoking(() => document.SetControllerClip("Gone", "1", "x")).Should().Throw<AsmEditException>().WithMessage("*state 'Gone' does not exist*");
    FluentActions.Invoking(() => document.SetControllerClip("Bow", "9", "x")).Should().Throw<AsmEditException>().WithMessage("*no controller '9'*#1*");
    FluentActions.Invoking(() => document.SetControllerClip("Bow", "5", "bad name")).Should().Throw<AsmEditException>().WithMessage("*not a valid clip name*");
    document.Xml.IsModified.Should().BeFalse();
    document.SetControllerClip("Bow", "5", "a_bow_x").Should().Be(new AsmChoiceEdit(1, 0, 0));
    document.Xml.IsModified.Should().BeFalse();
}
```

Add one test for a controller whose clip is a parameter (refused with `*plays no clip name*`) and one for a duplicate `unique_id` (`*2 controllers*`).

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~AsmSelectorTests"`. Expected: compile errors for the new members.
- [ ] **Step 3: Implement** the record, `ControllersOf` and `SetControllerClip`.
- [ ] **Step 4: Run** the same filter. Expected: all pass.
- [ ] **Step 5: Write the failing command line tests** in `AsmCommandTests.cs`: `set-controller-clip` on a folder changes the file and prints the line above; `--dry-run` writes nothing; a missing `--clip` is a usage error (exit 2); `asm selectors` prints the controller line for a state without a selector, and `--json` has the `controllers` array. Add the batch test `test_set_controller_clip` to `scripts/tests/test_asm_batch.py`: the built command line is `["asm", "set-controller-clip", "--clip", "new_x", "--asm", <file>, "--", <work>, "Bow", "5"]`.
- [ ] **Step 6: Implement** the action, the selectors output and the batch operation. Update `docs/agent-guide.md` and the `AGENTS.md` table.
- [ ] **Step 7: Run** `dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Asm"` and `python3 -m unittest discover -s scripts/tests`. Expected: all pass.
- [ ] **Step 8: Commit** `feat(asm): set the clip of one controller`.

---

### Task 2: Remove a state

**Files:**
- Modify: `src/TS4Tools.Wrappers/AsmResource/AsmDocument.cs`
- Modify: `src/TS4Tools.Cli/Commands/AsmCommand.cs`, `scripts/asm_batch.py`, `scripts/tests/test_asm_batch.py`, `docs/agent-guide.md`, `AGENTS.md`
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmDocumentTests.cs`, `tests/TS4Tools.Cli.Tests/AsmCommandTests.cs`

**Interfaces:**
- Produces: `public int RemoveState(string name)` on `AsmDocument`: the number of connections that it removed.

Rules:
- Removes each `State` element with the name (the declaration and the body or bodies) and each `Connection` from it or to it, each with the white space before it, so that the file keeps its style.
- Refuses `entry` and `exit` (`'entry' is a built-in state`), a state that does not exist, and a state whose content a `Reference` in another state points at: `state 'Wave' holds content that a Reference in state 'Bow' points at (unique_id '4'); remove that Reference first`. Use `ReferencesTo` for the test.
- Command line: `asm remove-state <path> <state>`, output `removed state 'Wave' with 2 connection(s)`. It takes two positionals, as `add-state` does. Batch: `{"op": "remove-state", "state": "..."}`.

- [ ] **Step 1: Write the failing library tests**: `RemoveState_RemovesTheState_ItsBodies_AndItsConnections` (on `AsmTestData.Valid`: the count, `States` no longer holds the name, no connection names it, no validator error ASM010 or ASM012 for it); `RemoveState_ThenTheSameAsCloneAndRemove_KeepsTheBytes` (clone a state as `Tmp` with its connections, remove `Tmp`: the bytes equal the bytes before the clone); `RemoveState_Refusals_ChangeNothing` (the three refusals with the messages above, `Xml.IsModified` false).
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~AsmDocumentTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** `RemoveState`. Use the private `RemoveWithIndent` helper that `RemoveChoice` uses.
- [ ] **Step 4: Run** the filter. Expected: pass.
- [ ] **Step 5: Command line and batch**: tests first (the action changes the file; a refusal gives exit 1 and its message; a third positional is a usage error; the batch command line is `["asm", "remove-state", "--asm", <file>, "--", <work>, "Wave"]`), then the code, then the documentation.
- [ ] **Step 6: Run** the command line tests and the Python tests. Expected: pass.
- [ ] **Step 7: Commit** `feat(asm): remove a state`.

---

### Task 3: Add and remove actors and parameters

**Files:**
- Modify: `src/TS4Tools.Wrappers/AsmResource/AsmDocument.cs`
- Modify: `src/TS4Tools.Cli/Commands/AsmCommand.cs` (the new value option `--default`), `scripts/asm_batch.py`, `scripts/tests/test_asm_batch.py`, `docs/agent-guide.md`, `AGENTS.md`
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmDocumentTests.cs`, `tests/TS4Tools.Cli.Tests/AsmCommandTests.cs`, `tests/TS4Tools.Wrappers.Tests/RealData/AsmRealDataTests.cs`

**Interfaces:**
- Produces on `AsmDocument`:
  - `public void AddActor(string name, string type)`
  - `public void RemoveActor(string name)`
  - `public void AddParameter(string name, string type, IReadOnlyList<string>? labels = null, string? defaultValue = null)`
  - `public void RemoveParameter(string name)`
  - `public static IReadOnlyList<string> ActorTypes { get; }` = `Sim`, `Object`, `Prop`; `public static IReadOnlyList<string> ParameterTypes { get; }` = `enum`, `bool`, `string`.

Rules (spec section "New library operations"):
- `AddActor`: after the last `Actor` (before the first `Parameter` or `State` when the file has no actor). The element has `name`, `type`, and each of `virtual` and `master` that another actor of the file has, with the value `false`; a file without an actor gets `virtual="false"`. Refuses a name that an actor has, an empty name, a name with a colon or white space, and a type that is not in `ActorTypes`.
- `RemoveActor`: refuses an actor that does not exist and an actor that is used. The uses are the places that `RenameActor` changes; share the search with it (one private method that lists the uses), do not write it a second time. Message: `actor 'x' is used in 3 place(s), first by a controller in state 'Wave'`.
- `AddParameter`: after the last `Parameter` (after the last `Actor` when the file has none). `enum`: at least one label, no empty label, no label two times, and the default (the first label when it is null) is one of the labels; the element has `name`, `type`, `labels` (joined with commas) and `default`. `bool`: `labels="true,false"` and a default of `true` or `false` (`false` when null). `string`: `name` and `type` only; labels or a default are refused. Refuses a name that a parameter has and a type that is not in `ParameterTypes`.
- `RemoveParameter`: refuses a parameter that does not exist and one that a selector uses: `parameter 'x:age' is used by 2 selector(s), first in state 'Wave'`.
- Command line: `add-actor <path> <name> <type>`, `remove-actor <path> <name>`, `add-parameter <path> <name> <type> [--values l1,l2] [--default v]`, `remove-parameter <path> <name>`. Output lines: `added actor 'y' (Sim)`, `removed actor 'y'`, `added parameter 'x:mood' (enum: happy, sad; default happy)`, `removed parameter 'x:mood'`. Batch operations with the same names and the keys `name`, `type`, `labels` (a list), `default`.

- [ ] **Step 1: Write the failing library tests**, one test for each operation's result and one for its refusals. Pin these: the text of the new `Actor` element in a file whose actors have `master` and `virtual`; the text of a new `enum` parameter (`<Parameter name="x:mood" type="enum" labels="happy,sad" default="happy" />` in the style of the file); `add` then `remove` keeps the bytes for both pairs; every refusal leaves `Xml.IsModified` false.
- [ ] **Step 2: Run** the `AsmDocumentTests` filter. Expected: compile errors.
- [ ] **Step 3: Implement** the four operations and the two lists.
- [ ] **Step 4: Run** the filter. Expected: pass.
- [ ] **Step 5: Real-data test** in `AsmRealDataTests.cs`: for each state machine of the corpus that the selector test uses, add an actor and a parameter with names that the file does not have, check that the validator has no new error, remove them, and for the XML form check that the bytes are the bytes at the start. Also remove and add nothing else. Run it. Expected: pass or skip.
- [ ] **Step 6: Command line and batch**: tests first (each action, `--default` only for `add-parameter`, `--values` for `add-parameter` and `add-selector`, the batch command lines), then the code, then the documentation.
- [ ] **Step 7: Run** the command line tests and the Python tests. Expected: pass.
- [ ] **Step 8: Commit** `feat(asm): add and remove actors and parameters`.

---

### Task 4: One tuning file type for the command line and the window

**Files:**
- Create: `src/TS4Tools.Wrappers/AsmResource/AsmTuningFile.cs`
- Modify: `src/TS4Tools.Cli/Commands/AsmCommand.cs` (remove its private tuning code and use the new type), `docs/agent-guide.md` (library members)
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmTuningFileTests.cs`

**Interfaces:**
- Produces (namespace `TS4Tools.Wrappers`):

```csharp
/// One tuning resource or file that can name state machines.
public sealed class AsmTuningFile
{
    public const int MaxSize = 4 * 1024 * 1024;
    /// Null when the data is larger than MaxSize or is not a tuning document that the command line reads.
    public static AsmTuningFile? TryRead(string source, ResourceKey? key, ReadOnlyMemory<byte> data);
    public string Source { get; }
    public ResourceKey? Key { get; }
    public StyledXml Xml { get; }
    public IReadOnlyList<AsmTuningReference> References { get; }                    // read again after an edit
    public IReadOnlyList<AsmTuningReference> ReferencesTo(ulong asmInstance);       // the references to one state machine
    public int RenameState(ulong asmInstance, string oldName, string newName);      // the number of values that changed
    public int RenameActor(ulong asmInstance, string oldName, string newName);
    public IReadOnlyList<AsmIssue> Validate(AsmDocument target, ulong asmInstance); // ASM071 and ASM072, the message starts with Source
    public bool IsModified { get; }
    public byte[] ToBytes();
}
```

Rules: the behavior is the behavior of the command line today. Read `ReadTuning`, the class `Tuning`, `SetDirectText` and the two places that use them in `AsmCommand.cs` (the check near line 579 and the rename near line 1063), move that logic into the new type, and make the command line call it. The command line output must not change: the existing tests in `tests/TS4Tools.Cli.Tests/AsmCommandTests.cs` for `asm check` with tuning and for `rename-state` with tuning are the proof, and they must pass without a change.

- [ ] **Step 1: Write the failing tests** in `AsmTuningFileTests.cs`, with a tuning fixture copied from the command line tests that rename with tuning:

```csharp
[Fact]
public void TryRead_FindsTheReferences_AndRefusesWhatIsNotTuning()
{
    var file = AsmTuningFile.TryRead("tuning.xml", null, Encoding.UTF8.GetBytes(Tuning))!;
    file.ReferencesTo(AsmInstance).Should().ContainSingle();
    file.ReferencesTo(0x1).Should().BeEmpty();
    AsmTuningFile.TryRead("x", null, new byte[] { 1, 2, 3 }).Should().BeNull();
    AsmTuningFile.TryRead("big", null, new byte[AsmTuningFile.MaxSize + 1]).Should().BeNull();
}

[Fact]
public void RenameState_ChangesTheValues_AndKeepsTheRestOfTheBytes()
{
    var file = AsmTuningFile.TryRead("tuning.xml", null, Encoding.UTF8.GetBytes(Tuning))!;
    file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);
    file.IsModified.Should().BeTrue();
    Encoding.UTF8.GetString(file.ToBytes()).Should().Be(Tuning.Replace(">Wave<", ">Greet<", StringComparison.Ordinal));
    file.RenameState(AsmInstance, "Nope", "X").Should().Be(0);
}

[Fact]
public void Validate_ReportsAStateOrAnActorThatTheStateMachineDoesNotHave()
{
    var file = AsmTuningFile.TryRead("tuning.xml", null, Encoding.UTF8.GetBytes(Tuning))!;
    var document = AsmTestData.Parse(AsmTestData.Valid);
    file.Validate(document, AsmInstance).Should().BeEmpty();
    document.RenameState("Wave", "Greet");
    file.Validate(document, AsmInstance).Should().ContainSingle().Which.Should().BeEquivalentTo(new { Rule = "ASM071", Severity = AsmSeverity.Error });
}
```

Use the real fixture names and the real state names of the fixtures. Add `RenameActor` and ASM072 in the same way.

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~AsmTuningFileTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** `AsmTuningFile` and change the command line to use it.
- [ ] **Step 4: Run** the new filter and `dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Asm"`. Expected: all pass, with no change to an existing command line test.
- [ ] **Step 5: Commit** `refactor(asm): share the tuning file code between the command line and the library`.

---

### Task 5: Where a save goes

**Files:**
- Create: `src/TS4Tools.UI/Services/AsmSaveRules.cs`, `src/TS4Tools.UI/Services/AsmOverrideWriter.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmSaveRulesTests.cs`

**Interfaces:**
- Consumes: `GameInstall`, `GameInstallLocator` (`TS4Tools.FileTable`), `AppSettings.GameInstallFolder`, `DbpfPackage`.
- Produces (namespace `TS4Tools.UI.Services`):

```csharp
public enum AsmPackageKind { Mod, Game }

public static class AsmSaveRules
{
    /// The kind of the package that holds the state machine (spec section "Where a save goes").
    public static AsmPackageKind KindOf(string? packagePath, bool readOnly, AppSettings settings) =>
        KindOf(packagePath, readOnly, settings, GameInstallLocator.Find);
    internal static AsmPackageKind KindOf(string? packagePath, bool readOnly, AppSettings settings, Func<GameInstall?> findGame);
    /// True when the path is inside a game folder: below the folder of the settings or of the found game (with the
    /// macOS packs folder), or below a folder that holds Data/Client/ClientFullBuild0.package, or below a folder
    /// named "The Sims 4 Packs".
    internal static bool IsInGameFolder(string path, AppSettings settings, Func<GameInstall?> findGame);
}

public enum AsmOverrideOutcome { Written, RefusedGameFolder, Cancelled }

public static class AsmOverrideWriter
{
    /// Writes the resources into the package file: a new file, or an existing one whose other resources stay.
    /// confirmReplace gets the keys that the file holds already and returns false to cancel. All resources are
    /// written, or none: the write goes to a temporary file beside the target, then a rename.
    public static Task<AsmOverrideOutcome> WriteAsync(string targetPath, IReadOnlyList<(ResourceKey Key, byte[] Data)> resources,
        AppSettings settings, Func<IReadOnlyList<ResourceKey>, Task<bool>> confirmReplace, CancellationToken cancellationToken);
    internal static Task<AsmOverrideOutcome> WriteAsync(string targetPath, IReadOnlyList<(ResourceKey Key, byte[] Data)> resources,
        AppSettings settings, Func<GameInstall?> findGame, Func<IReadOnlyList<ResourceKey>, Task<bool>> confirmReplace, CancellationToken cancellationToken);
}
```

Rules: a null or empty package path (a package that was never saved) is `Mod`. A lookup that throws counts as "no game found". Read how the application saves a package safely (`MainWindowViewModel.Saving.cs`) and reuse its way to write a package file if it is reachable; if it is not, save the package to a temporary file in the same folder and move it over the target.

- [ ] **Step 1: Write the failing tests** in `AsmSaveRulesTests.cs` (each test builds its folders in a temp folder):
  - `KindOf_IsGame_BelowTheGameFolderOfTheSettings_OfTheLookup_AndOfTheMacPacksFolder`
  - `KindOf_IsGame_BelowAFolderWithTheBasePackage_AlsoWhenNoGameIsKnown` (settings empty, lookup gives null)
  - `KindOf_IsGame_ForAReadOnlyPackage`, `KindOf_IsMod_ForAPackageInAModsFolder_AndForNoPath`
  - `KindOf_WithALookupThatThrows_IsModOutsideAGameLayout`
  - `Write_MakesANewPackage_WithEachResource`
  - `Write_IntoAnExistingPackage_KeepsItsOtherResources_AndAsksBeforeItReplacesAKey` (the callback gets exactly the keys that exist; `false` gives `Cancelled` and the file bytes are unchanged)
  - `Write_IntoAGameFolder_IsRefused_AndWritesNothing`
  - `Write_ThatFails_LeavesTheTargetAsItWas` (a target folder that does not exist: the task throws `IOException` or `DirectoryNotFoundException`, and no temporary file is left)
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmSaveRulesTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** both files.
- [ ] **Step 4: Run** the filter. Expected: 9 pass.
- [ ] **Step 5: Commit** `feat(ui): decide where a state machine is saved, and write an override package`.

---

### Task 6: The edit session

**Files:**
- Create: `src/TS4Tools.UI/Services/AsmEditSession.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmEditSessionTests.cs`

**Interfaces:**
- Consumes: `AsmDocument`, `AsmValidator`, `AsmValidationOptions`, `AsmTuningFile` (Task 4), `AsmEditException`.
- Produces (namespace `TS4Tools.UI.Services`):

```csharp
/// What an edit did, for the status line. Ok is false for an edit that the library refused.
public sealed record AsmEditOutcome(bool Ok, string Message);

/// One document with the tuning that names it, an undo history, and the errors that it had when it was opened.
public sealed class AsmEditSession
{
    public const int MaxSteps = 100;
    public AsmEditSession(ReadOnlyMemory<byte> documentBytes, ulong? instance, IReadOnlyList<AsmTuningFile>? tuning = null);
    public AsmDocument Document { get; }                       // a new object after Undo, Redo and a refused edit
    public ulong? Instance { get; }
    public IReadOnlyList<AsmTuningFile> Tuning { get; }        // only the files that name this state machine
    public bool TuningRead { get; }                            // false until SetTuning
    public void SetTuning(IReadOnlyList<AsmTuningFile> tuning);  // the background read ended; allowed one time, before a tuning edit
    public bool CanUndo { get; }  public bool CanRedo { get; }
    public bool IsModified { get; }                            // the bytes differ from the bytes at open or at the last MarkSaved
    public event EventHandler? Changed;                        // after Apply, Undo, Redo, SetTuning, MarkSaved
    /// Stores the bytes, runs the edit, and on an AsmEditException restores the stored bytes. The edit returns the
    /// status text. The edit gets the tuning to change it (a rename).
    public AsmEditOutcome Apply(Func<AsmDocument, IReadOnlyList<AsmTuningFile>, string> edit);
    public void Undo();  public void Redo();
    /// The findings of the checker for the document, with ASM071 and ASM072 of the tuning.
    public IReadOnlyList<AsmIssue> Validate(Func<string, bool>? clipExists);
    /// The errors (rule and message) that the document has now and did not have when it was opened.
    public IReadOnlyList<string> NewErrors(Func<string, bool>? clipExists);
    public byte[] DocumentBytes();
    public IReadOnlyList<(ResourceKey Key, byte[] Data)> ChangedTuning();   // tuning with a key whose bytes differ from the bytes at open or at the last MarkSaved
    public void MarkSaved();
}
```

Rules:
- A step of the history holds the bytes of the document and the bytes of each tuning file. Undo and redo load them with `AsmDocument.Parse` and `AsmTuningFile.TryRead`, so `Document` and `Tuning` are new objects after them.
- An edit that returns without a change of the bytes adds no step.
- A new edit clears redo. More than `MaxSteps` steps drop the oldest.
- An exception that is not an `AsmEditException` also restores the stored bytes, and then goes on to the caller.
- `Validate` passes `Instance` and `clipExists` to `AsmValidationOptions`, as `AsmViewerViewModel` does today.

- [ ] **Step 1: Write the failing tests** in `AsmEditSessionTests.cs` (fixtures: the `Machine` of `AsmViewerViewModelTests`, which is internal, and a tuning text that names it):

```csharp
[Fact]
public void Apply_ChangesTheDocument_AndUndoAndRedoGiveTheExactBytes()
{
    var session = New();
    byte[] start = session.DocumentBytes();
    session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "added"; }).Should().Be(new AsmEditOutcome(true, "added"));
    byte[] edited = session.DocumentBytes();
    session.IsModified.Should().BeTrue();
    session.Undo();
    session.DocumentBytes().Should().Equal(start);
    session.IsModified.Should().BeFalse();
    session.Redo();
    session.DocumentBytes().Should().Equal(edited);
}

[Fact]
public void Apply_OfAnEditThatTheLibraryRefusesInTheMiddle_LeavesTheBytesAsTheyWere()
{
    var session = New();
    byte[] start = session.DocumentBytes();
    // AddChoice adds the choice and then fails on the clip (the choice plays two clips and none is named).
    var outcome = session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); throw new AsmEditException("no"); });
    outcome.Should().Be(new AsmEditOutcome(false, "no"));
    session.DocumentBytes().Should().Equal(start);
    session.CanUndo.Should().BeFalse();
}

[Fact]
public void ARenameWithTuning_IsOneStep_AndUndoTakesBothBack()
{
    var session = New(withTuning: true);
    session.Apply((d, tuning) =>
    {
        d.RenameState("Wave", "Greet");
        int values = tuning.Sum(t => t.RenameState(Instance, "Wave", "Greet"));
        return $"renamed, {values} tuning value(s)";
    }).Ok.Should().BeTrue();
    session.ChangedTuning().Should().ContainSingle();
    session.Validate(null).Should().NotContain(i => i.Rule == "ASM071");
    session.Undo();
    session.ChangedTuning().Should().BeEmpty();
    session.Document.States.Select(s => s.Name).Should().Contain("Wave");
    session.Redo();
    session.ChangedTuning().Should().ContainSingle();
}
```

More tests, each with the assertions that its name states: `ARemoveOfAStateThatTuningNames_AddsASM071_AsANewError`; `NewErrors_LeavesOutTheErrorsThatTheDocumentHadWhenItWasOpened`; `AnEditWithoutAChange_AddsNoStep`; `ANewEdit_ClearsRedo`; `TheHistory_KeepsTheLast100Steps` (101 edits, 100 undos, then `CanUndo` false and the bytes are the bytes after the first edit); `MarkSaved_MakesTheCurrentBytesTheSavedOnes_AlsoForTuning`; `SetTuning_AfterTheRead_AddsTheTuningCheck_AndIsRefusedASecondTime`; `Changed_IsRaisedAfterEachChange`; `AnErrorThatIsNotAnEditError_RestoresTheBytes_AndGoesOn`.

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmEditSessionTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** `AsmEditSession`.
- [ ] **Step 4: Run** the filter. Expected: 12 pass.
- [ ] **Step 5: Commit** `feat(ui): add the edit session of the state machine editor`.

---

### Task 7: The view model rebuilds after an edit, and edits connections and states

**Files:**
- Create: `src/TS4Tools.UI/ViewModels/Editors/AsmViewer/IAsmEditorDialogs.cs`, `IAsmSaveTarget.cs`
- Modify: `src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.cs` (split it: put the edit commands into a new partial file `AsmViewerViewModel.Editing.cs`)
- Test: `tests/TS4Tools.UI.Tests/AsmEditorViewModelTests.cs`

**Interfaces:**
- Consumes: `AsmEditSession` (Task 6), `AsmPackageKind` (Task 5), the library operations.
- Produces (namespace `TS4Tools.UI.ViewModels.Editors.AsmViewer`):

```csharp
public sealed record AsmNewState(string Name, string Actor, string Clip);
public sealed record AsmNewSelector(string Parameter, IReadOnlyList<string> Values);
public sealed record AsmNewChoice(string Value, string? Like, string? Clip);
public sealed record AsmNewActor(string Name, string Type);
public sealed record AsmNewParameter(string Name, string Type, IReadOnlyList<string> Labels, string? Default);
public enum AsmCloseAnswer { Save, Discard, Cancel }
public enum AsmConflictAnswer { Overwrite, SaveAsOverride, Cancel }

/// The questions of the editor. The window gives dialogs; a test gives fixed answers. Null means that the user cancelled.
public interface IAsmEditorDialogs
{
    Task<string?> AskNameAsync(string title, string label, string initial);
    Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors);
    Task<(string Name, bool WithConnections)?> AskCloneAsync(string source);
    Task<string?> AskStateAsync(string title, IReadOnlyList<string> states);          // "Connect to…"
    Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters);
    Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector);
    Task<string?> PickClipAsync(string? current);
    Task<AsmNewActor?> AskNewActorAsync();
    Task<AsmNewParameter?> AskNewParameterAsync();
    Task<bool> ConfirmAsync(string text);
    Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors);          // true: save anyway
    Task<AsmCloseAnswer> AskCloseAsync();
    Task<AsmConflictAnswer> AskConflictAsync();
    Task<string?> PickOverridePackageAsync();
    Task ShowMessageAsync(string text);
}

public enum AsmSaveResult { Saved, Cancelled, PackageGone, ChangedOutside, RefusedGameFolder }

/// Where the editor saves. The main window gives it; a test gives a fake.
public interface IAsmSaveTarget
{
    AsmPackageKind Kind { get; }
    /// Into the open package. overwrite is false for the first try and true after the user chose to overwrite.
    Task<AsmSaveResult> SaveAsync(byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning, bool overwrite);
    Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning);
}
```

- Produces on `AsmViewerViewModel`:
  - a second constructor `AsmViewerViewModel(AsmEditSession session, string title, AsmClipIndex clips, IAsmEditorDialogs dialogs, IAsmSaveTarget? saveTarget, bool editable, IPreviewClipboard? clipboard = null)`; the constructor of step 3 stays and makes a view-only view model
  - `public bool IsEditable { get; }`, `public string? ViewOnlyReason { get; }` (`Commit or revert the change in the main window to edit here.` when a save target exists and `editable` is false)
  - `Nodes`, `Connections`, `CanvasWidth`, `CanvasHeight` change after an edit and raise a change notification
  - `[ObservableProperty] bool IsModified`; `public bool CanUndo`, `CanRedo` with notifications; `Title` ends with ` *` when modified
  - `[ObservableProperty] AsmConnectionViewModel? SelectedConnection`
  - commands: `UndoCommand`, `RedoCommand`, `AddConnectionCommand(string? from)` (asks for the target), `ConnectCommand((string From, string To))` (for a drag), `RemoveConnectionCommand(AsmConnectionViewModel)`, `AddStateCommand`, `CloneStateCommand(string)`, `RenameStateCommand(string)`, `RemoveStateCommand(string)`, `DeleteSelectionCommand` (the selected connection, else the selected state after `ConfirmAsync`)

Rules:
- Each edit command runs `session.Apply(...)` with one library call (or the few of the spec), sets `StatusText` to the outcome message, and on success rebuilds the view. A refused edit shows its message with `ShowMessageAsync` and changes nothing.
- Status texts are the words of the command line (read the `what = ...` lines in `AsmCommand.cs` and use the same texts without the file prefix). Pin these in the tests: `added connection 'Bow' -> 'Wave'`, `removed 1 connection(s) 'Wave' -> 'Bow'`, `state 'Wave' -> 'Greet' in 3 attribute(s)` (with `, 1 tuning value(s)` when tuning changed), `cloned state 'Wave' as 'Wave2' with 2 connection(s), 0 clip(s) swapped, 0 attribute(s) set`, `added state 'Nod' (actor 'x', clip 'a_nod_x') with 0 connection(s)`, `removed state 'Bow' with 2 connection(s)`.
- After a rebuild: the selected state stays selected by name. After a rename the new name is selected, after a clone or an add the new state, after a remove nothing. The tree keeps its expanded items and its selected item when the element still exists (match by `unique_id`, else by the place of the element in the state).
- `RenameStateCommand` waits for `session.TuningRead` (a rename before the read ends shows `The tuning of the package is still being read. Try again in a moment.`), then renames in the document and in each tuning file. For `saveTarget.Kind == Game`, a rename and a remove of a state first ask with `ConfirmAsync`: `The tuning of the game is not read. Game tuning that names 'Wave' will not follow. Go on?`
- In a view-only view model every edit command is disabled (`CanExecute` false).
- The checker runs through `session.Validate`; the ASM041 mapping, the marks and the tooltips of step 3 stay.

- [ ] **Step 1: Write the failing tests** in `AsmEditorViewModelTests.cs` with a `FakeDialogs` (a queue of answers, and a list of the texts that it was asked) and a `FakeSaveTarget`. One test for each command above with the status text and the view after it (the nodes, the connections, the selection), plus: `ARefusedEdit_ShowsTheMessage_AndChangesNothing`; `UndoAndRedo_RebuildTheView`; `AfterAnEdit_TheTreeKeepsItsOpenAndSelectedItems`; `AViewOnlyViewModel_HasNoEditCommandThatCanRun`; `RenameState_WithTuning_ChangesBoth_AndAddsNoASM071`; `RenameState_BeforeTheTuningIsRead_Waits`; `RenameState_InAGamePackage_AsksFirst_AndCancelChangesNothing`; `TheTitle_HasAStar_WhileTheDocumentIsModified`; `DeleteSelection_RemovesTheSelectedConnection_ElseAsksAndRemovesTheState`.
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmEditorViewModelTests"`. Expected: compile errors.
- [ ] **Step 3: Implement.** Keep the build of the view in one method that the constructor and each edit call.
- [ ] **Step 4: Run** the filter and `--filter "FullyQualifiedName~AsmViewer"` (the tests of step 3 must still pass). Expected: all pass.
- [ ] **Step 5: Commit** `feat(ui): edit connections and states in the state machine view model`.

---

### Task 8: Clips, selectors, actors and parameters, and the save commands

**Files:**
- Create: `src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmClipPickerViewModel.cs`, `AsmNamedItemViewModel.cs` (one row of the actors and parameters list)
- Modify: `src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.Editing.cs`, `AsmTreeItemViewModel.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmEditorViewModelTests.cs`, `tests/TS4Tools.UI.Tests/AsmClipPickerViewModelTests.cs`

**Interfaces:**
- Consumes: Task 7, `AsmClipIndex.Find`.
- Produces:
  - commands on the view model: `SetClipCommand(AsmTreeItemViewModel)` (a choice item: `SetChoiceClip`; a controller item outside a choice: `SetControllerClip`), `AddSelectorCommand(string state)`, `AddChoiceCommand(AsmTreeItemViewModel selector)`, `RemoveChoiceCommand(AsmTreeItemViewModel choice)`, `UnshareChoiceCommand(AsmTreeItemViewModel choice)`, `AddActorCommand`, `RenameActorCommand(string)`, `RemoveActorCommand(string)`, `AddParameterCommand`, `RemoveParameterCommand(string)`, `SaveCommand`, `SaveAsOverrideCommand`, and `Task<bool> ConfirmCloseAsync()` (false: stay open)
  - `public IReadOnlyList<AsmNamedItemViewModel> Actors`, `Parameters` (they change after an edit); `AsmNamedItemViewModel(string Name, string Detail)` with `Detail` `Sim` for an actor and `enum: child, teen, adult` for a parameter
  - on `AsmTreeItemViewModel`: `bool CanSetClip`, `bool CanRemove`, `bool CanUnshare`, `bool CanAddChoice` (which commands the item offers)
  - `AsmClipPickerViewModel(IReadOnlyList<string> knownClips, AsmClipIndex clips, string? current)` with `string Search`, `IReadOnlyList<string> Matches` (the known clips that contain the search text, without letter case, in the order of their names), `string Typed`, `string FoundText` (`in this package`, `in the game: EP01`, `not found in this package or in the game`, or `not a valid clip name`), `bool CanAccept`
  - `public Func<Task<IReadOnlyList<string>>>? PackageClipNames { get; init; }` on the view model: the main window gives the clip names of the open package (Task 10); the picker's known clips are the clips of the document plus these

Rules:
- A selector is named to the library by its `unique_id` when it has one that no other selector of the state has, else by `#n`, read again from `SelectorsOf` before each call. A choice is named by its value when no other choice of the selector has it, else by `#n`.
- Status texts are the words of the command line, with the copies text (`, 1 Reference(s) replaced by a copy of the shared content`).
- `RemoveActorCommand` and a rename of an actor in a game package ask first, as for a state. `RenameActorCommand` changes the tuning, as a rename of a state does.
- `SaveCommand` (spec sections "Where a save goes" and "Edit session"): when `session.NewErrors` is not empty, `ConfirmSaveWithErrorsAsync`; then `saveTarget.SaveAsync(doc, tuning, overwrite: false)`. `ChangedOutside` asks `AskConflictAsync` (overwrite: save again with `overwrite: true`; save as override: run that command; cancel). `PackageGone` shows `The package of this state machine is not open any more. Use "Save as override" to keep the edits.` After `Saved`: `session.MarkSaved()` and the status `Saved.` For `saveTarget.Kind == Game`, `SaveCommand` runs `SaveAsOverrideCommand`.
- `SaveAsOverrideCommand`: the package path is the remembered one, else `PickOverridePackageAsync`; `RefusedGameFolder` shows `A package in the game folder cannot be written. Choose another file.` and forgets the path. After `Saved`: remember the path, `MarkSaved`, status `Saved as an override in <file name>.`
- `ConfirmCloseAsync`: not modified gives true. Else `AskCloseAsync`: Save runs `SaveCommand` and gives true only when it saved; Discard gives true; Cancel gives false.

- [ ] **Step 1: Write the failing tests**: one for each command (status text and view), and `Save_WithNewErrors_AsksFirst`, `Save_WhenTheResourceChangedOutside_Asks_AndOverwritesOnlyOnThatAnswer`, `Save_WhenThePackageIsGone_SaysSo_AndKeepsTheEdits`, `Save_ForAGamePackage_SavesAsAnOverride`, `SaveAsOverride_RemembersThePackage_AndAsksOneTime`, `SaveAsOverride_IntoTheGameFolder_IsRefused`, `ASave_WritesTheChangedTuningWithTheDocument`, `ConfirmClose_AsksOnlyWhenModified_AndStaysOpenOnCancel`, `SetClip_OnAChoice_AndOnAController_CallTheRightOperation`, `TheActorsAndParameters_FollowAnEdit`, and for the picker `Matches_FilterTheKnownClips`, `FoundText_SaysWhereATypedNameIs`, `ANameThatIsNotValid_CannotBeAccepted`.
- [ ] **Step 2: Run** the two filters. Expected: compile errors.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~Asm"`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(ui): edit clips, selectors, actors and parameters, and save`.

---

### Task 9: The window

**Files:**
- Create: `src/TS4Tools.UI/Views/Viewers/AsmEditorDialogs.cs` (the window's `IAsmEditorDialogs`), `AsmInputDialog.axaml(.cs)` (one small dialog that shows a list of labelled fields), `AsmClipPickerDialog.axaml(.cs)`
- Modify: `src/TS4Tools.UI/Views/Viewers/AsmViewerWindow.axaml`, `AsmViewerWindow.axaml.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmEditorWindowTests.cs`

**Interfaces:**
- Consumes: Tasks 7 and 8.
- Produces: `AsmViewerWindow(AsmViewerViewModel viewModel)` as before; the window makes an `AsmEditorDialogs` for itself when the view model has none (the main window passes the dialogs object to the view model through a setter `AsmViewerViewModel.Dialogs`, which Task 7 defines as settable until the first use: add it there if it is missing).

The window (spec section "The window"):
- Title bound to `Title`. Top row: `Save` (text `Save as override` when the save target is a game package), `Undo`, `Redo`, `+ State`, `+ Actor`, `+ Parameter`, then the buttons of step 3. Keys: Ctrl+S, Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, Delete (`DeleteSelectionCommand`).
- A view-only window shows `ViewOnlyReason` in a line at the top and no edit control.
- Diagram: a right-click menu on a state box with `Rename…`, `Clone…`, `Remove`, `Connect to…`, `Add selector…`. A connection line can be selected with a click (bound to `SelectedConnection`, drawn thicker) and has a right-click menu with `Remove`. A small round handle on the right side of a state box starts a drag; while the drag runs, a line follows the pointer; a drop on another state box runs `ConnectCommand((from, to))`; a drop elsewhere does nothing. `entry` has a handle; `exit` has none.
- Inspector: buttons beside the state header (`Rename`, `Clone`, `Remove`), `+ Connection` beside the "To" list, and on a tree item the buttons that its `Can…` members allow (`Set clip…`, `Remove`, `Own copy`, `+ Choice`), with the same commands in the right-click menu of the item.
- A new row between the upper area and the problems: the actors and the parameters, each with its buttons.
- Closing the window calls `ConfirmCloseAsync` and stays open when it gives false. The close must work when the question is asked from the `Closing` event: cancel the close, ask, and close again when the answer allows it.
- `AsmInputDialog` checks what it can beside the field (an empty name, a name that exists, a label two times) and enables OK only without such a problem.

- [ ] **Step 1: Write the failing headless tests** in `AsmEditorWindowTests.cs`, in the style of `AsmViewerWindowTests.cs` (same session helper, same fixture):
  - `TheEditControls_AreShownForAnEditableDocument_AndNotForAViewOnlyOne`
  - `CtrlZ_UndoesAnEdit_AndCtrlY_RedoesIt` (run `AddConnectionCommand` through the view model with fake dialogs, then send the keys to the window)
  - `ADragFromTheHandleOfAState_ToAnotherState_AddsAConnection` (pointer press on the handle of `Bow`, move, release over `Wave`; the view model has the connection `Bow -> Wave`)
  - `ADragThatEndsOnEmptySpace_AddsNothing`
  - `TheMenuOfAState_RunsItsCommands` (open the context menu of the `Wave` box and invoke `Remove`; the fake dialogs confirm)
  - `Delete_RemovesTheSelectedConnection`
  - `ClosingAModifiedWindow_Asks_AndCancelKeepsItOpen` and `ClosingAfterDiscard_Closes`
  - `TheInputDialog_RefusesAnEmptyName_AndANameThatExists`
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmEditorWindowTests"`. Expected: compile errors or failures.
- [ ] **Step 3: Implement** the window changes and the dialogs.
- [ ] **Step 4: Run** the filter and `--filter "FullyQualifiedName~AsmViewerWindowTests"`. Expected: all pass.
- [ ] **Step 5: Render a picture.** Add the editor state to the picture test of `AsmViewerWindowTests.cs` (the test that writes a PNG only when `TS4TOOLS_ASM_VIEWER_PNG` is set): an editable document with state `Wave` selected. Run it one time with the variable set to `/mnt/ai/code/TS4Tools-asm-viewer/.superpowers/sdd/asm-editor.png` and say in the report what the picture shows. Do not start the application on the display.
- [ ] **Step 6: Commit** `feat(ui): edit a state machine in the viewer window`.

---

### Task 10: The main window: open for editing, save, tuning, and close

**Files:**
- Create: `src/TS4Tools.UI/ViewModels/MainWindowViewModel.AsmEditor.cs` (a new partial file: the save target, the list of open state machine windows, the tuning read)
- Modify: `src/TS4Tools.UI/ViewModels/MainWindowViewModel.Viewers.cs` (the command `OpenAsmViewer`), the close flow in `src/TS4Tools.UI/ViewModels/MainWindowViewModel.cs` (`PrepareWindowCloseAsync` and the package close)
- Test: `tests/TS4Tools.UI.Tests/AsmEditorCommandTests.cs`

**Interfaces:**
- Consumes: Tasks 5 to 9; in the main view model: `ChangeFromOutsideEditorAsync` and `ReplaceInPlace` (`MainWindowViewModel.OutsideChange.cs`; read their remarks first, they list rules that the compiler does not enforce), `_package`, `_entryData`, the edit state members (`IsResourceDirty`, the pending edits of an `IBufferedEditorViewModel`), `ShowOwned`, `ShellSettings`.
- Produces: the command opens an editable or a view-only window; `internal IReadOnlyList<AsmViewerViewModel> OpenAsmEditors`; the test seams `AsmViewerOpener` (exists) and `AsmTuningSource` (`internal Func<Task<IReadOnlyList<AsmTuningFile>>>?`, in place of the read of the package).

Rules (spec sections "Where a save goes", "Edits in the main window that are not committed", "Tuning"):
- **Open.** The window is editable when the main window holds no uncommitted change of the resource: no pending text in the editor and the resource is not marked as edited. Else it is view-only with the reason text. One resource has one editable window: a second command for the same key (in the same package) activates the open window. The seam `AsmViewerOpener` still gets the view model.
- **Kind.** `AsmSaveRules.KindOf(path of the open package, _package.IsReadOnly, ShellSettings)`, one time at open.
- **Tuning read.** After the window is shown, read the tuning of the open package on a thread pool thread: each resource that is not a state machine or a clip, with a size up to `AsmTuningFile.MaxSize`, through `AsmTuningFile.TryRead`; keep the files with a reference to the instance of this state machine; then `session.SetTuning` on the UI thread. For a game package, skip the read and call `SetTuning([])`. A read that fails gives `SetTuning([])` and a status line. The clip names for the picker come from the same pass: for each clip resource of the package, its `ClipResource.ClipName` (skip a clip that does not parse).
- **Save into the open package** (`IAsmSaveTarget.SaveAsync`): `PackageGone` when `_package` is not the package of the window, or the entry is deleted. `ChangedOutside` when `overwrite` is false and the bytes of the entry (or of one of the tuning entries) are not the bytes that the window read at open or wrote at its last save. Else write the document and each tuning resource through the outside-change path, so that the dirty state, the preview and the list follow. All resources or none: read every entry and check every condition before the first write. A state machine that was binary is written as XML (`session.DocumentBytes()` is XML).
- **Save as override** (`SaveAsOverrideAsync`): when the chosen file is the file of the open package, do `SaveAsync`. Else `AsmOverrideWriter.WriteAsync` with the document and the changed tuning, and a `confirmReplace` that asks the user.
- **Close.** Closing the package or the application asks each open editor with edits (`ConfirmCloseAsync`), in the order in which they were opened; a `false` stops the close. A window that the user closes leaves the list. Closing the package leaves the windows open (their save then gives `PackageGone`), as the spec says.

- [ ] **Step 1: Write the failing tests** in `AsmEditorCommandTests.cs`, built like `AsmViewerCommandTests.cs` (same helpers, a package in a temp folder with one XML state machine, one tuning resource that names it, and one clip):
  - `Open_IsEditable_ForACleanResource_AndViewOnly_WithPendingTextOrAnAppliedEdit`
  - `ASecondOpen_OfTheSameResource_GivesTheSameWindow`
  - `Open_ReadsTheTuningAndTheClipNames_InTheBackground`
  - `Save_PutsTheDocumentIntoThePackage_MarksItEdited_AndThePreviewShowsIt`
  - `Save_AfterARename_WritesTheTuningToo_AndBothOrNothing` (make the tuning entry change outside: nothing is written and the result is `ChangedOutside`)
  - `Save_WhenTheEntryChangedOutside_IsChangedOutside_AndOverwriteWritesIt`
  - `Save_AfterThePackageWasClosed_IsPackageGone`
  - `SaveAsOverride_WritesANewPackage_WithTheDocumentAndTheChangedTuning`
  - `SaveAsOverride_IntoTheFileOfTheOpenPackage_DoesTheNormalSave`
  - `ABinaryStateMachine_IsSavedAsXml`
  - `APackageBelowAGameLayout_GetsTheGameKind_AndSaveGoesToAnOverride`
  - `ClosingTheApplication_AsksEachModifiedEditor_AndCancelStopsIt`
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmEditorCommandTests"`. Expected: compile errors or failures.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filter, then `--filter "FullyQualifiedName~Asm"`, then the tests of the main window that cover commit, close and outside changes (`MainWindowCommitTests`, `EditorStateAfterAwaitTests`, `ExternalChangesQuestionTests`, `BusyStateTests`). Expected: all pass.
- [ ] **Step 5: Commit** `feat(ui): open, save and close the state machine editor from the main window`.

---

### Task 11: Documentation and the full checks

**Files:**
- Modify: `README.md` (the ASM bullet), `docs/agent-guide.md` (the `asm` section: the editor, where a save goes, the tuning check and rename, the new actions and library members), `AGENTS.md` (command table: every new action), `docs/superpowers/specs/2026-12-09-asm-viewer-design.md` (one line at the top: the viewer also edits since step 4, see the editor design)
- Modify: the menu text in `src/TS4Tools.UI/Views/MainWindow.axaml`: `State _Machine Viewer...` becomes `State _Machine Editor...` (check the tests that name the text)

- [ ] **Step 1: Write the documentation** in the plain short sentences that AGENTS.md asks for. Cover: what the window can edit; that a game state machine is saved as an override and a mod state machine in its package; the tuning check (ASM071, ASM072), that a rename changes the tuning of the open package, and that the tuning of the game is not read; the clip picker and its limit; undo; the six new command line actions with one example each; the new library members (`ControllersOf`, `SetControllerClip`, `RemoveState`, `AddActor`, `RemoveActor`, `AddParameter`, `RemoveParameter`, `AsmTuningFile`).
- [ ] **Step 2: Check the documentation against the code**: run each example command of the guide on a copy of a sample file (`/mnt/ai/sims_mods/WickedWhimsMod/dump/resources`, copied to a temp folder) with the built CLI (`src/TS4Tools.Cli/bin/Debug/net10.0/ts4tools` after `dotnet build`, with `DOTNET_ROOT=$HOME/.dotnet-ms`), and correct what does not match.
- [ ] **Step 3: Run everything.** `dotnet build` (0 warnings), `dotnet test` (all pass), `scripts/check-format.sh --no-restore` ("Formatting is correct."), `python3 -m unittest discover -s scripts/tests` (OK).
- [ ] **Step 4: Commit** `docs: the state machine editor, the new asm actions and the tuning check`.
