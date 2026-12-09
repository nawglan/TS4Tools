# State Machine Viewer Implementation Plan

> **Status: built.** Reviews changed the clip scan after this plan was written: the game lookup, the outcome of
> the scan, its cache and the texts of the note. The design document (section "Clip check") and
> `docs/agent-guide.md` describe the code as it is. Do not build from the scan parts of this plan.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A read-only window in TS4Tools.UI that shows one animation state machine as a diagram, with an inspector for the selected state and the list of problems from the checker.

**Architecture:** The library (`TS4Tools.Wrappers`) gains two small public surfaces: the states of a checker problem, and the lookups for a `Reference`. A layout class without UI types places the nodes. View models turn an `AsmDocument` into nodes, connections, a content tree and problems. A window binds normal Avalonia controls on a `Canvas` to those view models. A command in the main window opens it.

**Tech Stack:** C# / .NET 10, Avalonia, CommunityToolkit.Mvvm (`[RelayCommand]`, `ObservableObject`), xUnit v3, AwesomeAssertions, `System.Xml.Linq`.

**Spec:** `docs/superpowers/specs/2026-12-09-asm-viewer-design.md`. Read it before a task. The plan argues from it.

## Global Constraints

- Work in the worktree `/mnt/ai/code/TS4Tools-asm-viewer` on branch `feat/asm-viewer`. `dotnet` is not on PATH: run `export PATH="$HOME/.dotnet-ms:$PATH"` first.
- `dotnet build` must finish with 0 warnings. `scripts/check-format.sh --no-restore` must print "Formatting is correct."
- The viewer is read-only. No code path of this plan changes the package, commits an editor, or marks the package as changed.
- No new package dependency.
- View models hold no Avalonia control type.
- Each new `.cs` file starts with the `// Source:` comment that AGENTS.md requires ("Legacy first"). Legacy has no counterpart; cite `legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")` and say so, as `src/TS4Tools.Wrappers/AsmResource/AsmGraph.cs` does.
- The number of problems and the text output of `ts4tools asm check` stay as they are.
- A state box shows up to four clip names, then `(+N more)`: the value of `AsmGraphOptions.MaxClipsPerState`.
- Commit after each task. End each commit message with `Co-Authored-By: Claude Fable 5.2 <noreply@anthropic.com>`.

## Decisions of this plan that the spec leaves open

- The clip check needs no clip name from a package. A clip exists when a resource of type `AsmDocument.ClipTypeId` has the instance `FnvHash.Fnv64Lower(name)`, or that value with the top bit set (the rule of `ClipExists` in `src/TS4Tools.Cli/Commands/AsmCommand.cs`, line 460).
- The setting for the game folder is `AppSettings.GameInstallFolder` (a string, empty at the start).
- The pack label of a game clip is the name of the first folder below the game folder on the path of its package (`EP01`, `Data`), or the file name of a package directly in the game folder.
- No user documentation describes the model viewer, so the viewer is documented in `README.md` (the ASM bullet) and in `docs/agent-guide.md` (the `asm` section).
- A box gets its size from its text with fixed numbers (see Task 5), so that the layout needs no font.

## Review Focus

Each line has its test in the task that owns the code.

1. A state machine with no declared state (only `entry` and `exit`, or not even a connection): the window opens and shows the two built-in nodes. (Tasks 3, 5)
2. Two bodies or two declarations with one state name (ASM011): one node, and the tree shows the content of each body. (Task 5)
3. A `Reference` cycle (a reference inside the element that it points at) or a reference with no target: the tree builds, and the node says what it is. (Tasks 2, 5)
4. A very long state or clip name (200 characters): the box has a width limit and the full name is in the tooltip. (Task 5)
5. Text in the editor that is not valid XML when the user runs the command: an error dialog, no window, and the package is not marked as changed. (Task 7)

---

### Task 1: The states of a checker problem

**Files:**
- Modify: `src/TS4Tools.Wrappers/AsmResource/AsmValidator.cs` (`AsmIssue` at line 27, `Report` at line 76, the ASM041 and ASM050 blocks at lines 167-206)
- Modify: `src/TS4Tools.Cli/Commands/AsmCommand.cs` (the JSON of `check`, near line 630)
- Modify: `docs/agent-guide.md` (the `asm check --json` description)
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmValidatorTests.cs`, `tests/TS4Tools.Cli.Tests/AsmCommandTests.cs`

**Interfaces:**
- Produces: `AsmIssue.States`, declared as `public IReadOnlyList<string> States { get; init; } = [];` on the record `AsmIssue(string Rule, AsmSeverity Severity, string Message, int Line, int Column)`. The names are distinct, in document order.
- Produces: `asm check --json` writes `"states": ["Wave", "Bow"]` in a problem object when the list is not empty, after `"line"`.

Rules for the list:
- A report at an element inside a `State` element: the `name` of that state.
- ASM041 (clip not found, reported one time for each clip name): each state with a controller that plays the clip, compared without letter case.
- ASM050 (duplicate `unique_id`, reported at the second element): each state with an element that has the ID.
- A report at a `Connection`, an `Actor`, a `Parameter` or the root: empty.

- [ ] **Step 1: Write the failing tests** in `AsmValidatorTests.cs`

```csharp
[Fact]
public void Validate_GivesTheStateOfAProblemInAState()
{
    // AsmTestData.Wave has state 'Wave' with a ParameterSelector; break its parameter.
    var document = AsmTestData.Parse(AsmTestData.Wave.Replace("parameter=\"x:age\"", "parameter=\"x:nope\"", StringComparison.Ordinal));
    AsmValidator.Validate(document).Single(i => i.Rule == "ASM031").States.Should().Equal("Wave");
}

[Fact]
public void Validate_GivesEachStateThatPlaysAMissingClip_InOneProblem()
{
    var document = AsmTestData.Parse(TwoStatesOneClip);   // a fixture in this file: states 'A' and 'B' both play clip 'gone_x'
    var options = new AsmValidationOptions { ClipExists = _ => false };
    var issue = AsmValidator.Validate(document, options).Single(i => i.Rule == "ASM041");
    issue.States.Should().Equal("A", "B");
}

[Fact]
public void Validate_GivesEachStateOfADuplicateUniqueId()
{
    var document = AsmTestData.Parse(TwoStatesOneId);     // a fixture: a controller in 'A' and one in 'B' with unique_id="7"
    AsmValidator.Validate(document).Single(i => i.Rule == "ASM050").States.Should().Equal("A", "B");
}

[Fact]
public void Validate_GivesNoStateForAConnectionProblem()
{
    var document = AsmTestData.Parse(AsmTestData.Wave.Replace("to=\"exit\"", "to=\"Gone\"", StringComparison.Ordinal));
    AsmValidator.Validate(document).Single(i => i.Rule == "ASM010").States.Should().BeEmpty();
}
```

Use the real names of the fixtures and of the option property in `AsmTestData.cs` and `AsmValidationOptions` (read them first). Write the two small fixtures `TwoStatesOneClip` and `TwoStatesOneId` as raw strings in the test file.

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~AsmValidatorTests"`. Expected: the four new tests fail to compile (`States` does not exist).
- [ ] **Step 3: Implement.** Add the property. In `Report`, set `States` from the `State` ancestor of `at` (an `XElement`, or the parent of an `XAttribute`). For ASM041 and ASM050, collect the states while the loop runs and set the list on the one issue (replace the issue in the list after the loop, or build the list before the report).
- [ ] **Step 4: Write the failing CLI test** in `AsmCommandTests.cs`: run `asm check <dir> --json` on a folder with a broken selector parameter, parse the JSON, and assert that the ASM031 problem has `states` equal to `["Wave"]` and that a connection problem has no `states` property. Follow the JSON tests that exist in that file.
- [ ] **Step 5: Implement** the `states` array in the `check` JSON writer. Update the `asm check --json` text in `docs/agent-guide.md`.
- [ ] **Step 6: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~Asm"` and `dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Asm"`. Expected: all pass.
- [ ] **Step 7: Commit** `feat(asm): give the states of a checker problem`.

---

### Task 2: Public lookups for a Reference

**Files:**
- Modify: `src/TS4Tools.Wrappers/AsmResource/AsmDocument.Selectors.cs` (`ResolveReference`, `SharedWith`), `src/TS4Tools.Wrappers/AsmResource/AsmDocument.cs` (`EditorDataElement`, line 114)
- Modify: `docs/agent-guide.md` (the list of library members in the `asm` section)
- Test: `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmSelectorTests.cs`

**Interfaces:**
- Produces: `public IReadOnlyList<XElement> ReferenceTargets(XElement reference)` on `AsmDocument`. The elements that a `Reference` resolves to with the rule of the library: the state of the reference first, then the whole document. Empty for no target or an empty `target`. It throws `ArgumentException` when the element is not a `Reference` of this document.
- Produces: `public IReadOnlyList<XElement> ReferencesTo(XElement element)` on `AsmDocument`. Each `Reference` of the document (not in editor data) whose targets contain `element`, in document order. A reference inside `element` is left out (a cycle is not sharing).
- Produces: `public static bool IsEditorData(XElement element)` on `AsmDocument`: true for the `SwingPrivate` element.

- [ ] **Step 1: Write the failing tests** in `AsmSelectorTests.cs` (the fixture `Machine` has a controller with `unique_id="1"` in choice `child` and `<Reference target="1" />` in the second random choice of `adult`)

```csharp
[Fact]
public void ReferenceTargets_GivesTheElementThatAReferencePointsAt()
{
    var document = AsmTestData.Parse(Machine);
    var reference = document.GameElements().Single(e => e.Name == "Reference");
    document.ReferenceTargets(reference).Should().ContainSingle().Which.Attribute("unique_id")!.Value.Should().Be("1");
}

[Fact]
public void ReferenceTargets_IsEmptyForNoTarget_AndGivesAllForADuplicateId()
{
    var none = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"99\" />", StringComparison.Ordinal));
    none.ReferenceTargets(none.GameElements().Single(e => e.Name == "Reference")).Should().BeEmpty();

    var two = AsmTestData.Parse(Machine.Replace("unique_id=\"2\"", "unique_id=\"1\"", StringComparison.Ordinal));
    two.ReferenceTargets(two.GameElements().Single(e => e.Name == "Reference")).Should().HaveCount(2);
}

[Fact]
public void ReferencesTo_GivesTheReferencesFromOutside_AndNotACycle()
{
    var document = AsmTestData.Parse(Machine);
    var controller = document.GameElements().Single(e => (string?)e.Attribute("unique_id") == "1");
    document.ReferencesTo(controller).Should().ContainSingle();
    document.ReferencesTo(document.GameElements().Single(e => (string?)e.Attribute("unique_id") == "2")).Should().BeEmpty();

    // A Reference inside the selector that it points at is a cycle.
    var cycle = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"4\" />", StringComparison.Ordinal));
    cycle.ReferencesTo(cycle.GameElements().Single(e => (string?)e.Attribute("unique_id") == "4")).Should().BeEmpty();
}

[Fact]
public void ReferenceTargets_RefusesAnElementThatIsNotAReference()
{
    var document = AsmTestData.Parse(Machine);
    FluentActions.Invoking(() => document.ReferenceTargets(document.Root)).Should().Throw<ArgumentException>();
}
```

- [ ] **Step 2: Run** the tests of `AsmSelectorTests`. Expected: compile errors for the new members.
- [ ] **Step 3: Implement.** `ReferenceTargets` wraps the private `ResolveReference`. `ReferencesTo` scans `GameElements()` for `Reference` elements, compares `target` with the `unique_id` of the element first, and then tests `ReferenceTargets(r).Contains(element) && !r.Ancestors().Contains(element)`. `IsEditorData` compares with `EditorDataElement`. Do not change what `SharedWith` returns.
- [ ] **Step 4: Run** `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~Asm"`. Expected: all pass.
- [ ] **Step 5:** Add the three members to the library list in `docs/agent-guide.md`. **Commit** `feat(asm): make the Reference lookups public`.

---

### Task 3: The layout class

**Files:**
- Create: `src/TS4Tools.UI/Services/AsmGraphLayout.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmGraphLayoutTests.cs`

**Interfaces:**
- Produces (namespace `TS4Tools.UI.Services`):

```csharp
public sealed record AsmLayoutNode(string Name, double Width, double Height);
public sealed record AsmLayoutEdge(string From, string To);
public sealed record AsmPlacedNode(string Name, int Column, double X, double Y, double Width, double Height);
public enum AsmEdgeShape { Forward, Backward, Loop }
public sealed record AsmPlacedEdge(string From, string To, AsmEdgeShape Shape, IReadOnlyList<(double X, double Y)> Points);
public sealed record AsmLayoutResult(IReadOnlyList<AsmPlacedNode> Nodes, IReadOnlyList<AsmPlacedEdge> Edges, double Width, double Height);

public static class AsmGraphLayout
{
    public const double ColumnGap = 80, RowGap = 24, Margin = 24;
    public static AsmLayoutResult Compute(IReadOnlyList<AsmLayoutNode> nodes, IReadOnlyList<AsmLayoutEdge> edges,
        string entry = "entry", string exit = "exit");
}
```

Rules, from the spec section "Layout":
- The column of a node is its shortest distance from `entry` along the edges (`entry` is column 0).
- `exit` is alone in the last column, after every other node.
- A node that `entry` does not reach goes into one column after the reached nodes and before `exit`.
- In a column, the nodes keep the order of the `nodes` argument. A column is as wide as its widest node. Nodes of a column are centered on the height of the tallest column.
- `X` and `Y` are the top left corner. The first column starts at `Margin`.
- An edge to a higher column is `Forward`: two points, from the middle of the right side of `From` to the middle of the left side of `To`. An edge to the same or a lower column is `Backward`: four points (start at the top middle of `From`, two control points above both boxes, end at the top middle of `To`), which the view draws as a curve. When the reverse edge also exists, the backward one of the pair uses the bottom middle and control points below. `From == To` is `Loop`: four points on the top right corner of the box.
- An edge that names a node that is not in `nodes` is left out. A node name that occurs twice counts once.
- The same input gives the same output.

- [ ] **Step 1: Write the failing tests**

```csharp
private static AsmLayoutNode N(string name, double w = 100, double h = 40) => new(name, w, h);

[Fact]
public void Compute_PutsEachNodeInTheColumnOfItsDistanceFromEntry_AndExitLast()
{
    var result = AsmGraphLayout.Compute(
        [N("entry"), N("A"), N("B"), N("C"), N("exit")],
        [new("entry", "A"), new("A", "B"), new("A", "exit"), new("B", "C"), new("C", "exit")]);
    result.Nodes.ToDictionary(n => n.Name, n => n.Column).Should().Equal(new Dictionary<string, int>
        { ["entry"] = 0, ["A"] = 1, ["B"] = 2, ["C"] = 3, ["exit"] = 4 });
    result.Nodes.Single(n => n.Name == "entry").X.Should().Be(AsmGraphLayout.Margin);
}

[Fact]
public void Compute_PutsANodeThatEntryDoesNotReach_BeforeExit()
{
    var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("Lost"), N("exit")], [new("entry", "A"), new("A", "exit")]);
    var column = result.Nodes.ToDictionary(n => n.Name, n => n.Column);
    column["Lost"].Should().Be(2);
    column["exit"].Should().Be(3);
}

[Fact]
public void Compute_KeepsTheDocumentOrderInAColumn_WithoutOverlap()
{
    var result = AsmGraphLayout.Compute([N("entry"), N("B", h: 60), N("A"), N("exit")], [new("entry", "B"), new("entry", "A")]);
    var b = result.Nodes.Single(n => n.Name == "B");
    var a = result.Nodes.Single(n => n.Name == "A");
    a.Y.Should().BeGreaterThanOrEqualTo(b.Y + b.Height + AsmGraphLayout.RowGap);
    a.X.Should().Be(b.X);
}

[Fact]
public void Compute_GivesTheShapeOfEachEdge()
{
    var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")],
        [new("entry", "A"), new("A", "B"), new("B", "A"), new("A", "A"), new("A", "Gone")]);
    result.Edges.Should().HaveCount(4, "an edge to a node that does not exist is left out");
    result.Edges.Single(e => e is { From: "A", To: "B" }).Shape.Should().Be(AsmEdgeShape.Forward);
    result.Edges.Single(e => e is { From: "B", To: "A" }).Shape.Should().Be(AsmEdgeShape.Backward);
    result.Edges.Single(e => e is { From: "A", To: "A" }).Shape.Should().Be(AsmEdgeShape.Loop);
    result.Edges.Single(e => e.Shape == AsmEdgeShape.Forward && e.From == "A").Points.Should().HaveCount(2);
    result.Edges.Single(e => e.Shape == AsmEdgeShape.Backward).Points.Should().HaveCount(4);
}

[Fact]
public void Compute_WithOnlyEntryAndExit_AndWithNoNode_Works()
{
    AsmGraphLayout.Compute([N("entry"), N("exit")], []).Nodes.Select(n => n.Column).Should().Equal(0, 1);
    AsmGraphLayout.Compute([], []).Nodes.Should().BeEmpty();
}

[Fact]
public void Compute_IsTheSameForTheSameInput_AndTheSizeHoldsAllNodes()
{
    var nodes = new[] { N("entry"), N("A", 150, 80), N("B"), N("exit") };
    var edges = new AsmLayoutEdge[] { new("entry", "A"), new("A", "B"), new("B", "exit") };
    var first = AsmGraphLayout.Compute(nodes, edges);
    first.Should().BeEquivalentTo(AsmGraphLayout.Compute(nodes, edges));
    first.Nodes.Should().OnlyContain(n => n.X + n.Width <= first.Width - AsmGraphLayout.Margin + 0.001 && n.Y + n.Height <= first.Height - AsmGraphLayout.Margin + 0.001);
}
```

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmGraphLayoutTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** `AsmGraphLayout.Compute` with a breadth-first search from `entry`. The file has no `using Avalonia`.
- [ ] **Step 4: Run** the same filter. Expected: 6 pass.
- [ ] **Step 5: Commit** `feat(ui): add the layout of the state machine diagram`.

---

### Task 4: The clip index and the game scan

**Files:**
- Create: `src/TS4Tools.UI/Services/AsmClipIndex.cs`, `src/TS4Tools.UI/Services/AsmGameClipScan.cs`
- Modify: the `AppSettings` class (find it from `src/TS4Tools.UI/Services/SettingsService.cs`) and the settings dialog, if the dialog shows folder settings
- Test: `tests/TS4Tools.UI.Tests/AsmClipIndexTests.cs`

**Interfaces:**
- Produces (namespace `TS4Tools.UI.Services`):

```csharp
public enum AsmClipSource { NotFound, Package, Game }

/// The clips of the open package and, when it was scanned, of the installed game.
public sealed class AsmClipIndex
{
    public AsmClipIndex(IEnumerable<ulong> packageClips, IReadOnlyDictionary<ulong, string>? gameClips = null);
    public bool GameChecked { get; }                                    // gameClips is not null
    public (AsmClipSource Source, string? Pack) Find(string clipName);  // Package wins over Game; Pack is set for Game only
    public AsmClipIndex WithGame(IReadOnlyDictionary<ulong, string>? gameClips);
    public static IEnumerable<ulong> ClipInstances(IEnumerable<ResourceKey> keys);   // the instances of the keys with type AsmDocument.ClipTypeId
}

public static class AsmGameClipScan
{
    /// The package files of the game: all *.package files below settings.GameInstallFolder when it is set and exists;
    /// else the paths of new GameFileTable(new GameFolders()) { FileTableEnabled = true }.GameContent; else empty.
    public static IReadOnlyList<(string Path, string Pack)> GamePackages(AppSettings settings);

    /// Reads the index of each package and gives clip instance -> pack label. A package that cannot be read is skipped.
    /// Null when the list is empty (the game was not found).
    public static Task<IReadOnlyDictionary<ulong, string>?> ScanAsync(IReadOnlyList<(string Path, string Pack)> packages, CancellationToken cancellationToken);

    /// One scan for each run of the application: the first call starts it on a thread pool thread, later calls get the same task.
    public static Task<IReadOnlyDictionary<ulong, string>?> Shared(AppSettings settings);
    internal static void ResetShared();                                 // for tests
}
```

`Find` hashes the name with `FnvHash.Fnv64Lower` and tests the hash and the hash with the bit `0x8000_0000_0000_0000` set, in the package set first and in the game map second.

- [ ] **Step 1: Write the failing tests** in `AsmClipIndexTests.cs`. Build small packages in a temporary folder with the package API that other UI tests use to make a package with given keys (read `tests/TS4Tools.UI.Tests/MainWindowViewModelTests.cs` for the helper).

```csharp
private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

[Fact]
public void Find_LooksInThePackageFirst_ThenInTheGame_WithBothFormsOfTheId()
{
    var index = new AsmClipIndex([Id("a_wave_x"), Id("both_x")],
        new Dictionary<ulong, string> { [Id("a_sit_x") | 0x8000_0000_0000_0000UL] = "EP01", [Id("both_x")] = "Data" });
    index.GameChecked.Should().BeTrue();
    index.Find("A_Wave_X").Should().Be((AsmClipSource.Package, (string?)null));
    index.Find("a_sit_x").Should().Be((AsmClipSource.Game, "EP01"));
    index.Find("both_x").Source.Should().Be(AsmClipSource.Package);
    index.Find("gone_x").Should().Be((AsmClipSource.NotFound, (string?)null));
}

[Fact]
public void WithoutAGameScan_GameCheckedIsFalse_AndWithGameAddsIt()
{
    var index = new AsmClipIndex([Id("a_wave_x")]);
    index.GameChecked.Should().BeFalse();
    index.Find("a_sit_x").Source.Should().Be(AsmClipSource.NotFound);
    index.WithGame(new Dictionary<ulong, string> { [Id("a_sit_x")] = "EP01" }).Find("a_sit_x").Source.Should().Be(AsmClipSource.Game);
}

[Fact]
public async Task GamePackages_AndScan_ReadTheClipsOfTheGameFolder_WithThePackLabel()
{
    // <temp>/Data/Client.package holds clip 'a_stand_x'; <temp>/EP01/Clips.package holds 'a_swim_x' and one resource of another type;
    // <temp>/broken.package holds 10 bytes that are not a package.
    var settings = new AppSettings { GameInstallFolder = temp };
    var packages = AsmGameClipScan.GamePackages(settings);
    packages.Select(p => p.Pack).Should().BeEquivalentTo(["Data", "EP01", "broken.package"]);
    var clips = await AsmGameClipScan.ScanAsync(packages, TestContext.Current.CancellationToken);
    clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data", [Id("a_swim_x")] = "EP01" });
}

[Fact]
public async Task Scan_OfNoPackage_IsNull_AndAFolderThatDoesNotExistGivesNoPackageFromTheSetting()
{
    (await AsmGameClipScan.ScanAsync([], TestContext.Current.CancellationToken)).Should().BeNull();
    AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = Path.Combine(temp, "nope") })
        .Should().NotContain(p => p.Path.StartsWith(temp, StringComparison.Ordinal));
}

[Fact]
public async Task Shared_RunsOneScanForEachRun()
{
    AsmGameClipScan.ResetShared();
    var settings = new AppSettings { GameInstallFolder = temp };
    var first = AsmGameClipScan.Shared(settings);
    AsmGameClipScan.Shared(settings).Should().BeSameAs(first);
    (await first).Should().NotBeNull();
    AsmGameClipScan.ResetShared();
}
```

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmClipIndexTests"`. Expected: compile errors.
- [ ] **Step 3: Implement.** Add `GameInstallFolder` to `AppSettings` in the way its neighbor properties are stored. Open each game package read-only with `DbpfPackage.OpenAsync` and read only its index. If the settings dialog has folder settings, add "Game folder" with a browse button in the same style; if it has none, leave the dialog and document the settings key in Task 7.
- [ ] **Step 4: Run** the same filter. Expected: 5 pass.
- [ ] **Step 5: Commit** `feat(ui): add the clip index of the package and the game`.

---

### Task 5: The view models

**Files:**
- Create: `src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.cs`, `AsmNodeViewModel.cs`, `AsmConnectionViewModel.cs`, `AsmTreeItemViewModel.cs`, `AsmProblemViewModel.cs` (same folder)
- Test: `tests/TS4Tools.UI.Tests/AsmViewerViewModelTests.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/RealData/` is not touched. The real-data test of this task lives in `tests/TS4Tools.UI.Tests/AsmViewerRealDataTests.cs` and uses the corpus helper that `tests/TS4Tools.Wrappers.Tests/RealData/AsmRealDataTests.cs` uses. If the UI test project cannot reach that helper, link the helper file into the UI test project in its `.csproj`.

**Interfaces:**
- Consumes: `AsmClipIndex` (Task 4); `AsmIssue.States` (Task 1); `AsmDocument.ReferenceTargets`, `ReferencesTo`, `IsEditorData` (Task 2); `AsmGraphLayout.Compute` and its records (Task 3); `AsmDocument.States`, `Connections`, `ReadController`, `AsmGraph.ToMermaid`, `AsmValidator.Validate`; `IPreviewClipboard.SetTextAsync`.
- Produces (namespace `TS4Tools.UI.ViewModels.Editors.AsmViewer`):

```csharp
public enum AsmNodeKind { Entry, Exit, State, NotDeclared }
public enum AsmNodeMark { None, Warning, Error }

public sealed partial class AsmNodeViewModel : ObservableObject
{
    public string Name { get; }
    public AsmNodeKind Kind { get; }
    public IReadOnlyList<string> Lines { get; }        // the name, then up to 4 clips, then "(+N more)"; each line cut to MaxLineLength with "…"
    [ObservableProperty] private AsmNodeMark _mark;    // changes when the game scan ends
    [ObservableProperty] private string _toolTip;      // the full name, all clips, and the problems of the state; changes with the mark
    public double X { get; }  public double Y { get; }  public double Width { get; }  public double Height { get; }
    [ObservableProperty] private bool _isSelected;
}

public sealed class AsmConnectionViewModel
{
    public string From { get; }  public string To { get; }
    public AsmEdgeShape Shape { get; }
    public IReadOnlyList<(double X, double Y)> Points { get; }
}

public enum AsmTreeItemKind { Selector, Choice, Controller, Reference, Element }

public sealed partial class AsmTreeItemViewModel : ObservableObject
{
    public AsmTreeItemKind Kind { get; }
    public string Text { get; }                         // see "Text of a tree item"
    public string? SharedText { get; }                  // "shared by 2", or null
    [ObservableProperty] private string? _toolTip;      // a controller with a clip name: "in this package", "in the game: EP01", "not found", or "not in this package (the game is not checked)"
    public XElement Element { get; }
    public IReadOnlyList<AsmTreeItemViewModel> Children { get; }
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isSelected;
}

public sealed class AsmProblemViewModel
{
    public AsmSeverity Severity { get; }  public string Rule { get; }  public string Message { get; }
    public IReadOnlyList<string> States { get; }
    public string StateText { get; }                    // "state Wave", "states Wave, Bow", or ""
}

public sealed partial class AsmViewerViewModel : ObservableObject
{
    public const int MaxLineLength = 40;
    public const int FullyOpenLimit = 40;               // a tree with at most this many items opens fully, else to the first level
    public AsmViewerViewModel(AsmDocument document, string title, AsmClipIndex clips, IPreviewClipboard? clipboard = null);
    public void SetGameClips(IReadOnlyDictionary<ulong, string>? gameClips);   // the scan ended (null: game not found); updates Problems, the marks, the tooltips and ProblemsNote
    public bool GameScanEnded { get; }
    public string Title { get; }                        // "State machine: <name>  (<title>)"
    public IReadOnlyList<AsmNodeViewModel> Nodes { get; }
    public IReadOnlyList<AsmConnectionViewModel> Connections { get; }
    public double CanvasWidth { get; }  public double CanvasHeight { get; }
    [ObservableProperty] private IReadOnlyList<AsmProblemViewModel> _problems;
    [ObservableProperty] private string _problemsNote;  // one of the three texts below
    public bool HasNoProblems { get; }                  // raises a change with Problems
    [ObservableProperty] private AsmNodeViewModel? _selectedNode;
    public string StateHeader { get; }                  // "State: Wave   type=public skippable=false", "entry", or "" (changes with the selection)
    public string ActorsText { get; }                   // "Actors: x, y"
    public IReadOnlyList<string> ConnectionsFrom { get; }   // the states that connect to the selected one
    public IReadOnlyList<string> ConnectionsTo { get; }
    public IReadOnlyList<AsmTreeItemViewModel> Tree { get; }
    [ObservableProperty] private double _zoom = 1.0;     // 0.25 to 4.0, step factor 1.25
    [ObservableProperty] private string _statusText = "";
    [RelayCommand] private void SelectState(string? name);          // null clears the selection
    [RelayCommand] private void SelectProblem(AsmProblemViewModel problem);   // selects the first of its states; no state: no change
    [RelayCommand] private void GoToReference(AsmTreeItemViewModel item);     // selects the state of the first target, then the tree item of that target
    [RelayCommand] private void ZoomIn();  [RelayCommand] private void ZoomOut();  [RelayCommand] private void ZoomReset();
    [RelayCommand] private Task CopyMermaidAsync();                  // AsmGraph.ToMermaid(document) to the clipboard; StatusText = "Copied the diagram as Mermaid text."
}
```

Box size (fixed numbers, no font): `Width = Math.Min(40, longest line length) * 7.5 + 24`, at least 72. `Height = Lines.Count * 18 + 16`. `entry` and `exit` have the one line of their name.

Nodes: `entry`, each declared state in document order (one node for a name that occurs twice), each state that a connection names and that is not declared (`NotDeclared`), `exit`. A `State` element with the name `entry` or `exit` counts as that built-in node, as in `AsmGraph`.

Mark of a node: `Error` when a problem with severity error lists the state, else `Warning` for a warning, else `None`. A note gives no mark.

Clip check. The view model runs `AsmValidator.Validate` with `ClipExists = name => clips.Find(name).Source != AsmClipSource.NotFound` and maps each ASM041 issue:
- `clips.GameChecked`: severity warning, message `clip '<name>' was not found in this package or in the installed game (a pack that is not installed, or another package of the mod)`.
- else: severity note, message `clip '<name>' is not in this package`.

`ProblemsNote` is one of:
- `Clips are checked in this package and in the installed game.` (after `SetGameClips` with a map)
- `Clips are checked in this package. The check of the installed game is running.` (before `SetGameClips`, when the index has no game)
- `The installed game was not found, so clips are checked in this package only. Set the game folder in the settings.` (after `SetGameClips(null)`)

A view model that gets an index with `GameChecked` true at the start shows the first text and `GameScanEnded` true.

Tree of the selected state: for each body of the state (in document order), walk the children of the body and leave out `description` and editor data (`AsmDocument.IsEditorData`). An element becomes a node when it is a selector, a `Choice`, a `Controller`, a `Reference`, or when it has a `unique_id` or a descendant that becomes a node. With two bodies, each body is one `Element` item ("State body 1", "State body 2") above its content. Do not follow a `Reference` when you build the tree: a reference is a leaf.

Text of a tree item:
- Selector: `ParameterSelector x:age  (id 3)`, `RandomSelector  (id 4)`; without an ID, no parenthesis.
- Choice: its `value`; in a `RandomSelector`, `weight 2`; with neither, `choice`.
- Controller: `<target>: clip <clip>` when `AsmController.HasClipName`, else `<target>: <expression>`; without a target, leave out the prefix.
- Reference, one target: `→ reference to 1 (controller, clip c_wave_x)` or `→ reference to 4 (RandomSelector)`. No target: `→ reference to 99 (target not found)`. Several: `→ reference to 1 (2 targets)`.
- Element: the element name, with `  (id N)` when it has one.
- `SharedText`: `shared by N` when `document.ReferencesTo(element).Count` is N > 0.

- [ ] **Step 1: Write the failing tests** in `AsmViewerViewModelTests.cs`. Copy the fixture `Machine` of `tests/TS4Tools.Wrappers.Tests/AsmResource/AsmSelectorTests.cs` into the test class (states `Wave` and `Bow`; `Wave` has `ParameterSelector x:age` id 3 with `child` → controller id 1 `c_wave_x`, and `adult` → `RandomSelector` id 4 with `weight 1` → controller id 2 `a_wave_x` and `weight 2` → `Reference target="1"`).

```csharp
private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

// By default, every clip of the fixture is in the package, so that the clip check adds no problem.
private static readonly AsmClipIndex AllClips = new([Id("c_wave_x"), Id("a_wave_x"), Id("a_bow_x"), Id("a_bow2_x")], new Dictionary<ulong, string>());

private static AsmViewerViewModel Open(string xml, IPreviewClipboard? clipboard = null, AsmClipIndex? clips = null) =>
    new(AsmDocument.Parse(Encoding.UTF8.GetBytes(xml)), "02D5DF13:00000000:0123456789ABCDEF", clips ?? AllClips, clipboard);

[Fact]
public void Nodes_AreEntryTheStatesAndExit_WithTheirClips()
{
    var vm = Open(Machine);
    vm.Title.Should().Be("State machine: Test_Wave  (02D5DF13:00000000:0123456789ABCDEF)");
    vm.Nodes.Select(n => (n.Name, n.Kind)).Should().Equal(
        ("entry", AsmNodeKind.Entry), ("Wave", AsmNodeKind.State), ("Bow", AsmNodeKind.State), ("exit", AsmNodeKind.Exit));
    vm.Nodes[1].Lines.Should().Equal("Wave", "c_wave_x", "a_wave_x");
    vm.Connections.Select(c => (c.From, c.To)).Should().Equal(("entry", "Wave"), ("Wave", "Bow"), ("Bow", "exit"));
    vm.CanvasWidth.Should().BeGreaterThan(vm.Nodes[^1].X);
}

[Fact]
public void SelectState_FillsTheInspector()
{
    var vm = Open(Machine);
    vm.SelectStateCommand.Execute("Wave");
    vm.SelectedNode!.Name.Should().Be("Wave");
    vm.Nodes.Single(n => n.IsSelected).Name.Should().Be("Wave");
    vm.StateHeader.Should().StartWith("State: Wave").And.Contain("type=public");
    vm.ActorsText.Should().Be("Actors: x");
    vm.ConnectionsFrom.Should().Equal("entry");
    vm.ConnectionsTo.Should().Equal("Bow");
    var selector = vm.Tree.Should().ContainSingle().Subject;
    selector.Text.Should().Be("ParameterSelector x:age  (id 3)");
    selector.Children.Select(c => c.Text).Should().Equal("child", "adult");
    var controller = selector.Children[0].Children.Single();
    controller.Text.Should().Be("x: clip c_wave_x");
    controller.SharedText.Should().Be("shared by 1");
    var random = selector.Children[1].Children.Single();
    random.Children.Select(c => c.Text).Should().Equal("weight 1", "weight 2");
    random.Children[1].Children.Single().Text.Should().Be("→ reference to 1 (controller, clip c_wave_x)");

    vm.SelectStateCommand.Execute(null);
    vm.SelectedNode.Should().BeNull();
    vm.Tree.Should().BeEmpty();
}

[Fact]
public void GoToReference_SelectsTheTarget_AlsoInAnotherState()
{
    // 'Bow' gets a Reference to the RandomSelector of 'Wave'.
    var vm = Open(Machine.Replace("<State name=\"Bow\" type=\"public\">", "<State name=\"Bow\" type=\"public\"><Reference target=\"4\" />", StringComparison.Ordinal));
    vm.SelectStateCommand.Execute("Bow");
    var reference = vm.Tree.Single(i => i.Kind == AsmTreeItemKind.Reference);
    reference.Text.Should().Be("→ reference to 4 (RandomSelector)");

    vm.GoToReferenceCommand.Execute(reference);

    vm.SelectedNode!.Name.Should().Be("Wave");
    Flatten(vm.Tree).Single(i => i.IsSelected).Text.Should().Be("RandomSelector  (id 4)");
    Flatten(vm.Tree).Single(i => i.IsSelected).SharedText.Should().Be("shared by 1");
}

[Fact]
public void AReferenceWithNoTarget_OrACycle_IsShownAsSuch()
{
    var none = Open(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"99\" />", StringComparison.Ordinal));
    none.SelectStateCommand.Execute("Wave");
    var missing = Flatten(none.Tree).Single(i => i.Kind == AsmTreeItemKind.Reference);
    missing.Text.Should().Be("→ reference to 99 (target not found)");
    none.GoToReferenceCommand.Execute(missing);
    none.SelectedNode!.Name.Should().Be("Wave", "a click on a reference without a target does nothing");

    var cycle = Open(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"4\" />", StringComparison.Ordinal));
    cycle.SelectStateCommand.Execute("Wave");
    Flatten(cycle.Tree).Single(i => i.Kind == AsmTreeItemKind.Reference).Text.Should().Be("→ reference to 4 (RandomSelector)");
    Flatten(cycle.Tree).Single(i => i.Text.StartsWith("RandomSelector", StringComparison.Ordinal)).SharedText.Should().BeNull("a cycle is not sharing");
}

[Fact]
public void Problems_MarkTheirStates_AndSelectThem()
{
    // An undeclared parameter is an error (ASM031) in 'Wave'; a connection to a missing state is an error with no state.
    var vm = Open(Machine.Replace("parameter=\"x:age\"", "parameter=\"x:nope\"", StringComparison.Ordinal)
        .Replace("<Connection from=\"Bow\" to=\"exit\" />", "<Connection from=\"Bow\" to=\"Gone\" />", StringComparison.Ordinal));
    vm.Nodes.Single(n => n.Name == "Wave").Mark.Should().Be(AsmNodeMark.Error);
    vm.Nodes.Single(n => n.Name == "Bow").Mark.Should().Be(AsmNodeMark.None);
    vm.Nodes.Single(n => n.Name == "Gone").Kind.Should().Be(AsmNodeKind.NotDeclared);
    vm.ProblemsNote.Should().Be("Clips are checked in this package and in the installed game.");
    var inState = vm.Problems.Single(p => p.Rule == "ASM031");
    inState.StateText.Should().Be("state Wave");

    vm.SelectProblemCommand.Execute(inState);
    vm.SelectedNode!.Name.Should().Be("Wave");
    vm.SelectProblemCommand.Execute(vm.Problems.Single(p => p.Rule == "ASM010"));
    vm.SelectedNode!.Name.Should().Be("Wave", "a problem without a state keeps the selection");
    Open(Machine).HasNoProblems.Should().Be(Open(Machine).Problems.Count == 0);
}

[Fact]
public void AStateMachineWithoutAState_ShowsEntryAndExit()
{
    var vm = Open("<?xml version=\"1.0\" encoding=\"utf-8\"?><ASM name=\"Empty\"></ASM>");
    vm.Nodes.Select(n => n.Kind).Should().Equal(AsmNodeKind.Entry, AsmNodeKind.Exit);
    vm.Connections.Should().BeEmpty();
    vm.SelectStateCommand.Execute("entry");
    vm.StateHeader.Should().Be("entry");
    vm.Tree.Should().BeEmpty();
}

[Fact]
public void AStateWithTwoBodies_IsOneNode_WithBothBodiesInTheTree()
{
    var vm = Open(Machine.Replace("</ASM>", "<State name=\"Bow\" type=\"public\"><Controller target=\"x\" controller=\"@ClipController(clip=a_bow2_x)\" unique_id=\"8\" /></State></ASM>", StringComparison.Ordinal));
    vm.Nodes.Count(n => n.Name == "Bow").Should().Be(1);
    vm.SelectStateCommand.Execute("Bow");
    vm.Tree.Select(i => i.Text).Should().Equal("State body 1", "State body 2");
    vm.Tree[1].Children.Single().Text.Should().Be("x: clip a_bow2_x");
}

[Fact]
public void AVeryLongName_IsCutInTheBox_AndFullInTheToolTip()
{
    string name = new('n', 200);
    var vm = Open(Machine.Replace("\"Bow\"", $"\"{name}\"", StringComparison.Ordinal));
    var node = vm.Nodes.Single(n => n.Name == name);
    node.Lines[0].Should().HaveLength(AsmViewerViewModel.MaxLineLength).And.EndWith("…");
    node.Width.Should().BeLessThanOrEqualTo((40 * 7.5) + 24);
    node.ToolTip.Should().Contain(name);
}

[Fact]
public void AControllerWithoutAClipName_ShowsItsExpression()
{
    var vm = Open(Machine.Replace("@ClipController(clip=a_bow_x, loop_count=#1)", "@ClipController(clip={x:clipParam})", StringComparison.Ordinal));
    vm.SelectStateCommand.Execute("Bow");
    vm.Tree.Single().Text.Should().Be("x: @ClipController(clip={x:clipParam})");
}

[Fact]
public async Task CopyMermaid_PutsTheGraphTextOnTheClipboard_AndZoomHasLimits()
{
    var clipboard = new FakeClipboard();                 // a private class in the test file that records the text
    var vm = Open(Machine, clipboard);
    await vm.CopyMermaidCommand.ExecuteAsync(null);
    clipboard.Text.Should().Be(AsmGraph.ToMermaid(AsmDocument.Parse(Encoding.UTF8.GetBytes(Machine))));
    vm.StatusText.Should().Be("Copied the diagram as Mermaid text.");

    vm.ZoomInCommand.Execute(null);
    vm.Zoom.Should().Be(1.25);
    vm.ZoomResetCommand.Execute(null);
    vm.Zoom.Should().Be(1.0);
    for (int i = 0; i < 40; i++) vm.ZoomOutCommand.Execute(null);
    vm.Zoom.Should().Be(0.25);
}
```

```csharp
[Fact]
public void TheClipCheck_IsANoteUntilTheGameScanEnds_ThenAWarningOrNoProblem()
{
    // The package holds c_wave_x only. a_wave_x is in the game (EP01). a_bow_x is nowhere.
    var vm = Open(Machine, clips: new AsmClipIndex([Id("c_wave_x")]));
    vm.GameScanEnded.Should().BeFalse();
    vm.ProblemsNote.Should().Be("Clips are checked in this package. The check of the installed game is running.");
    vm.Problems.Where(p => p.Rule == "ASM041").Should().HaveCount(2).And.OnlyContain(p => p.Severity == AsmSeverity.Note);
    vm.Problems.Single(p => p.Message.Contains("a_bow_x", StringComparison.Ordinal)).Message.Should().Be("clip 'a_bow_x' is not in this package");
    vm.Nodes.Should().OnlyContain(n => n.Mark == AsmNodeMark.None);

    vm.SetGameClips(new Dictionary<ulong, string> { [Id("a_wave_x")] = "EP01" });

    vm.GameScanEnded.Should().BeTrue();
    vm.ProblemsNote.Should().Be("Clips are checked in this package and in the installed game.");
    var missing = vm.Problems.Single(p => p.Rule == "ASM041");
    missing.Severity.Should().Be(AsmSeverity.Warning);
    missing.Message.Should().Be("clip 'a_bow_x' was not found in this package or in the installed game (a pack that is not installed, or another package of the mod)");
    missing.States.Should().Equal("Bow");
    vm.Nodes.Single(n => n.Name == "Bow").Mark.Should().Be(AsmNodeMark.Warning);
    vm.Nodes.Single(n => n.Name == "Wave").Mark.Should().Be(AsmNodeMark.None);

    vm.SelectStateCommand.Execute("Wave");
    Flatten(vm.Tree).Single(i => i.Text == "x: clip a_wave_x").ToolTip.Should().Be("in the game: EP01");
    Flatten(vm.Tree).Single(i => i.Text == "x: clip c_wave_x").ToolTip.Should().Be("in this package");
}

[Fact]
public void WhenTheGameIsNotFound_TheNoteSaysSo_AndTheClipStaysANote()
{
    var vm = Open(Machine, clips: new AsmClipIndex([Id("c_wave_x"), Id("a_wave_x")]));
    vm.SetGameClips(null);
    vm.ProblemsNote.Should().Be("The installed game was not found, so clips are checked in this package only. Set the game folder in the settings.");
    vm.Problems.Single(p => p.Rule == "ASM041").Severity.Should().Be(AsmSeverity.Note);
    vm.Nodes.Should().OnlyContain(n => n.Mark == AsmNodeMark.None);
}
```

`Flatten` is a private helper in the test file that gives an item and all items below it.

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmViewerViewModelTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** the five view model files. The view model keeps the `AsmDocument` and never changes it. Build the layout input from the nodes and the connections, call `AsmGraphLayout.Compute`, and copy the positions. If the clipboard is null, `CopyMermaidAsync` sets `StatusText` to `No clipboard is available.`
- [ ] **Step 4: Run** the same filter. Expected: 12 pass.
- [ ] **Step 5: Write the real-data test** `AsmViewerRealDataTests.cs`: for each state machine of the corpus (skip when the corpus is not there, as `AsmRealDataTests` does), build the view model with an empty `AsmClipIndex`, select each node, call `SetGameClips(null)`, and assert that no exception occurs and that `Nodes.Count >= 2`. Run it. Expected: pass or skip.
- [ ] **Step 6: Commit** `feat(ui): add the view models of the state machine viewer`.

---

### Task 6: The window

**Files:**
- Create: `src/TS4Tools.UI/Views/Viewers/AsmViewerWindow.axaml`, `AsmViewerWindow.axaml.cs`
- Test: `tests/TS4Tools.UI.Tests/AsmViewerWindowTests.cs`

**Interfaces:**
- Consumes: everything that Task 5 produces.
- Produces: `public partial class AsmViewerWindow : Window` with `AsmViewerWindow()` and `AsmViewerWindow(AsmViewerViewModel viewModel)` (sets `DataContext`), in namespace `TS4Tools.UI.Views.Viewers`, as `ModelViewerWindow` is built.

Layout of the window (spec section "The window"): a top row with the button `Copy as Mermaid` and the zoom controls (`−`, the zoom in percent as a button that resets, `+`); below it a `Grid` with the diagram on the left, a `GridSplitter`, and the inspector on the right, with the star widths 2 and 3 (the inspector is wider); below that, after a second splitter, the problems list; at the bottom a status line bound to `StatusText`. Start size 1200 by 760. `Title` bound to `Title`.

Diagram: a `ScrollViewer` with a `Canvas` of `CanvasWidth` by `CanvasHeight` under a `LayoutTransformControl` that scales by `Zoom`. Two `ItemsControl`s with a `Canvas` panel share the area: the connections below, the nodes above.
- A node is a `Button` (so that it has focus, keyboard activation and a name for a screen reader) placed with `Canvas.Left` and `Canvas.Top` from `X` and `Y`, with `Width` and `Height`, the `Lines` as stacked text, `ToolTip.Tip` from `ToolTip`, `AutomationProperties.Name` from `Name`, and `Command` = `SelectStateCommand` with the name as parameter. `Entry` and `Exit` have a large corner radius. `NotDeclared` has a dashed border. `Mark` gives a red (`Error`) or amber (`Warning`) border, 2 thick. `IsSelected` gives the accent border of the theme, 3 thick. Use classes set from the view model values and styles in the window, with brushes of the theme where one fits.
- A connection is a `Path`. The code-behind (or a value converter in the same folder) builds its geometry from `Shape` and `Points`: a straight line for `Forward`, a cubic Bézier curve through the four points for `Backward` and `Loop`, and an arrow head at the last point.
- A click on the empty canvas runs `SelectStateCommand` with null. Ctrl with the mouse wheel over the diagram runs `ZoomInCommand` or `ZoomOutCommand`.

Inspector: `StateHeader`, `ActorsText`, two wrap lists of buttons for `ConnectionsFrom` and `ConnectionsTo` (each runs `SelectStateCommand`), and a `TreeView` on `Tree` with `Children`, `IsExpanded` and `IsSelected` bound. An item shows `Text` and, when not null, `SharedText` with a `◆` before it, and has `ToolTip` as its tooltip when not null. A double click or Enter on a `Reference` item runs `GoToReferenceCommand`. With no selection, the inspector shows `Select a state to see its content.`

Problems: the `ProblemsNote` line, then a `ListBox` on `Problems` with the severity (as the word error, warning or note), `Rule`, `Message` and `StateText`. Selecting an item runs `SelectProblemCommand`. With `HasNoProblems`, show `No problems found`.

- [ ] **Step 1: Write the failing test** `AsmViewerWindowTests.cs`. Use `HeadlessSession.RunAsync` as the other window tests in `tests/TS4Tools.UI.Tests` do (read one that opens a `Window` first and follow it). The test opens the window two times: with the fixture `Machine` as XML, and with the same document in binary form (take the binary bytes the way `tests/TS4Tools.Wrappers.Tests/AsmResource` gets a binary state machine; if only the CLI can make one, use `AsmDocument.Parse` on a binary fixture file of the wrapper tests). Assertions for each:

```csharp
// viewModel = new AsmViewerViewModel(document, "key", new AsmClipIndex([]), clipboard: null);
window.Show();
// after one layout pass:
var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is AsmNodeViewModel).ToList();
buttons.Should().HaveCount(4);                         // entry, Wave, Bow, exit
window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count(p => p.DataContext is AsmConnectionViewModel).Should().Be(3);
buttons.Single(b => ((AsmNodeViewModel)b.DataContext!).Name == "Wave").Command!.Execute("Wave");
// after one layout pass:
window.GetVisualDescendants().OfType<TreeViewItem>().Should().NotBeEmpty();
viewModel.SelectedNode!.Name.Should().Be("Wave");
```

- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmViewerWindowTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** the window.
- [ ] **Step 4: Run** the same filter. Expected: pass.
- [ ] **Step 5: Look at it.** Run the application (`dotnet run --project src/TS4Tools.UI`) only if a display is available. If not, say in the task report that the window was not seen by a person.
- [ ] **Step 6: Commit** `feat(ui): add the state machine viewer window`.

---

### Task 7: The command, the menu and the documentation

**Files:**
- Modify: `src/TS4Tools.UI/ViewModels/MainWindowViewModel.Viewers.cs` (beside `OpenModelViewer`, line 185, and `CanOpenModelViewer`, line 134, with its `OnPropertyChanged` at line 149)
- Modify: `src/TS4Tools.UI/Views/MainWindow.axaml` (the menu item after `_3D Model Viewer...`, line 131)
- Modify: `README.md` (the ASM bullet, lines 38-42), `docs/agent-guide.md` (the `asm` section), `AGENTS.md` only if it lists UI features
- Test: `tests/TS4Tools.UI.Tests/AsmViewerCommandTests.cs`

**Interfaces:**
- Consumes: `AsmViewerViewModel`, `AsmViewerWindow` (Tasks 5 and 6); `AsmClipIndex` and `AsmGameClipScan` (Task 4); `AsmDocument.TypeId`, `AsmDocument.Parse`; in `MainWindowViewModel`: `SelectedResource`, `_currentEditor` (`IResourceEditorViewModel.GetData()`), `IBufferedEditorViewModel.HasPendingEdits`, `ShowOwned`, `IsIdle`, the error dialog call that neighbor commands use.
- Produces: `public bool CanOpenAsmViewer` (the selected resource has type `AsmDocument.TypeId`); `OpenAsmViewerCommand`; a seam for tests, as the neighbor commands have one for their windows (if `OpenModelViewer` has none, add `internal Func<AsmViewerViewModel, bool>? AsmViewerOpener`, which the command calls in place of `ShowOwned` when it is set).

Which bytes the command parses (spec section "How it opens"):
1. When `_currentEditor` is set, the data of the editor (`GetData()`), which holds text that is not committed.
2. Else the bytes of the selected resource as the main window holds them for the preview.

Clips: the command builds `new AsmClipIndex(AsmClipIndex.ClipInstances(<the keys of the open package>))`, opens the window, and then awaits `AsmGameClipScan.Shared(<the current settings>)` without blocking the UI thread and calls `SetGameClips` with its result on the UI thread. If the scan throws, the command calls `SetGameClips(null)`. A test seam replaces the scan: `internal Func<Task<IReadOnlyDictionary<ulong, string>?>>? AsmGameClipsSource`.

The command does not call a commit method, does not set the dirty state, and does not change `SelectedResource`. A parse failure (`ResourceFormatException` or `XmlException`, the exceptions that `AsmDocument.Parse` documents) goes to the normal error dialog with the text `The state machine cannot be shown: <message>`, and no window opens. The title argument of the view model is `SelectedResource.DisplayKey`.

- [ ] **Step 1: Write the failing tests** in `AsmViewerCommandTests.cs`. Build the main view model with a package that holds one XML state machine, the way `tests/TS4Tools.UI.Tests/MainWindowViewModelTests.cs` and `EditorStateAfterAwaitTests.cs` build one (read them first; use their helpers). Tests:
  - `CanOpenAsmViewer_IsTrueOnlyForAStateMachine`: select the state machine: true. Select a resource of another type: false.
  - `OpenAsmViewer_ShowsTheStateMachine`: the opener seam gets a view model whose `Nodes` hold the states of the fixture.
  - `OpenAsmViewer_UsesTextThatIsNotCommitted_AndDoesNotCommit`: change the text in the text editor view model (rename state `Bow` to `Bend` in the text) without a commit. Run the command. The view model has a node `Bend`. The package is not marked as changed beyond the state it had before the command (compare the dirty flag before and after), and the bytes of the entry in the package are the same as before.
  - `OpenAsmViewer_ChecksTheClipsOfThePackage_AndTakesTheGameClipsWhenTheScanEnds`: the package also holds a clip resource with the instance of `c_wave_x`. The scan seam is a `TaskCompletionSource`. After the command, the view model has `GameScanEnded` false and no ASM041 problem for `c_wave_x`. Complete the source with a map that holds `a_wave_x` under `EP01`; then `GameScanEnded` is true and `ProblemsNote` is `Clips are checked in this package and in the installed game.` A second case completes the source with an exception; then `ProblemsNote` starts with `The installed game was not found`.
  - `OpenAsmViewer_WithTextThatDoesNotParse_ShowsAnError_AndOpensNoWindow`: set the editor text to `<ASM name="x"><State` and run the command. The opener is not called. The dialog service fake records one error whose text starts with `The state machine cannot be shown:`. The dirty flag is the same as before.
- [ ] **Step 2: Run** `dotnet test tests/TS4Tools.UI.Tests --filter "FullyQualifiedName~AsmViewerCommandTests"`. Expected: compile errors.
- [ ] **Step 3: Implement** the property, the command and the menu item `<MenuItem Header="State _Machine Viewer..." Command="{Binding OpenAsmViewerCommand}" IsEnabled="{Binding CanOpenAsmViewer}" />`. Raise `OnPropertyChanged(nameof(CanOpenAsmViewer))` where `CanOpenModelViewer` is raised. Make sure that the access key `M` is free in that menu; pick another letter if it is not.
- [ ] **Step 4: Run** the same filter. Expected: 5 pass.
- [ ] **Step 5: Documentation.** In `README.md`, add one sentence to the ASM bullet: the UI shows a state machine in a read-only viewer (menu command "State Machine Viewer..."), with the diagram, the content of each state and the problems of the checker. In `docs/agent-guide.md`, add a short paragraph to the `asm` section with the same facts, and say that the viewer checks clips in the open package and in the installed game (setting `GameInstallFolder`, or the game install that the tool finds), that a clip in neither is a warning, and that the viewer shows text that is not committed.
- [ ] **Step 6: Run everything.** `dotnet build` (0 warnings), `dotnet test` (all pass), `scripts/check-format.sh --no-restore` ("Formatting is correct."), `python3 -m unittest discover -s scripts/tests` (OK).
- [ ] **Step 7: Commit** `feat(ui): open the state machine viewer from the menu`.
