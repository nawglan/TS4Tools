// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it tests that the command line and the state machine editor, which legacy
// does not have, say the same thing about the same edit.

using AwesomeAssertions;
using TS4Tools.Cli;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using Xunit;
using FakeDialogs = TS4Tools.UI.Tests.AsmEditorViewModelTests.FakeDialogs;
using FakeSaveTarget = TS4Tools.UI.Tests.AsmEditorViewModelTests.FakeSaveTarget;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Runs one edit through <c>ts4tools asm</c> and through the edit command of the state machine editor, on the same
/// state machine, and compares the two status texts: the <c>&lt;what&gt;</c> of the output line
/// <c>&lt;source&gt;: changed: &lt;what&gt;</c> against <see cref="AsmViewerViewModel.StatusText"/>. Both take the text
/// from <see cref="AsmEditText"/>, so a literal text in one of them shows up here.
/// </summary>
public sealed class AsmEditTextCrossTests : IDisposable
{
    private static readonly ulong Instance = AsmEditorViewModelTests.Instance;

    private static readonly string Tuning = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="asm_key">02D5DF13:00000000:{Instance:X16}</T>
          <L n="begin_states"><T>Wave</T></L>
          <T n="actor_name">x</T>
        </I>
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ts4tools-asm-cross-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    /// <summary>One edit: the command line arguments (after <c>asm</c> and the folder) and the same edit in the editor.</summary>
    /// <param name="Name">The name of the case.</param>
    /// <param name="Cli">The arguments of <c>ts4tools asm &lt;action&gt; &lt;folder&gt;</c>: the action, then what follows the folder.</param>
    /// <param name="Editor">The same edit in the editor.</param>
    /// <param name="Setup">An edit that comes first on both sides (the action and the arguments after the folder, and the same in the editor), or null.</param>
    private sealed record EditCase(string Name, string[] Cli, Func<AsmViewerViewModel, FakeDialogs, Task> Editor,
        string[]? Setup = null, Func<AsmViewerViewModel, FakeDialogs, Task>? EditorSetup = null)
    {
        public override string ToString() => Name;
    }

    private static AsmTreeItemViewModel Item(AsmViewerViewModel vm, string text) => Flatten(vm.Tree).Single(i => i.Text == text);

    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    private static readonly EditCase[] Cases =
    [
        new("connect", ["connect", "Bow", "Wave"], (vm, d) => vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"))),
        new("disconnect", ["disconnect", "Wave", "Bow"],
            (vm, d) => vm.RemoveConnectionCommand.ExecuteAsync(vm.Connections.Single(c => c.From == "Wave" && c.To == "Bow"))),
        new("add-state", ["add-state", "Nod", "--actor", "x", "--clip", "a_nod_x"], (vm, d) =>
        {
            d.Answers.Enqueue(new AsmNewState("Nod", "x", "a_nod_x"));
            return vm.AddStateCommand.ExecuteAsync(null);
        }),
        new("clone-state", ["clone-state", "Wave", "Wave2"], (vm, d) =>
        {
            d.Answers.Enqueue(("Wave2", true));
            return vm.CloneStateCommand.ExecuteAsync("Wave");
        }),
        new("rename-state", ["rename-state", "Wave", "Greet"], (vm, d) =>
        {
            d.Answers.Enqueue("Greet");
            return vm.RenameStateCommand.ExecuteAsync("Wave");
        }),
        new("rename-actor", ["rename-actor", "x", "z"], (vm, d) =>
        {
            d.Answers.Enqueue("z");
            return vm.RenameActorCommand.ExecuteAsync("x");
        }),
        new("remove-state", ["remove-state", "Bow"], (vm, d) => vm.RemoveStateCommand.ExecuteAsync("Bow")),
        new("replace-clip", ["replace-clip", "c_wave_x", "a_nod_x"], (vm, d) =>
        {
            d.Answers.Enqueue("c_wave_x");
            d.Answers.Enqueue("a_nod_x");
            return vm.ReplaceClipCommand.ExecuteAsync(null);
        }),
        new("replace-clip in one state", ["replace-clip", "a_bow_x", "a_nod_x", "--state", "Bow"], (vm, d) =>
        {
            d.Answers.Enqueue("a_bow_x");
            d.Answers.Enqueue("a_nod_x");
            return vm.ReplaceClipCommand.ExecuteAsync("Bow");
        }),
        new("add-selector", ["add-selector", "Bow", "x:mood"], (vm, d) =>
        {
            d.Answers.Enqueue(new AsmNewSelector("x:mood", []));
            return vm.AddSelectorCommand.ExecuteAsync("Bow");
        }),
        new("add-choice with a clip", ["add-choice", "Wave", "teen", "--selector", "3", "--like", "child", "--clip", "a_nod_x"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            d.Answers.Enqueue(new AsmNewChoice("teen", "child", "a_nod_x"));
            return vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));
        }),
        new("add-choice without a clip", ["add-choice", "Wave", "teen", "--selector", "3", "--like", "child"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            d.Answers.Enqueue(new AsmNewChoice("teen", "child", null));
            return vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));
        }),
        new("remove-choice", ["remove-choice", "Wave", "#1", "--selector", "4"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            return vm.RemoveChoiceCommand.ExecuteAsync(Item(vm, "weight 1"));
        }),
        new("set-choice-clip with a copy", ["set-choice-clip", "Wave", "child", "--selector", "3", "--clip", "a_nod_x"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            d.Answers.Enqueue("a_nod_x");
            return vm.SetClipCommand.ExecuteAsync(Item(vm, "child"));
        }),
        new("set-choice-clip", ["set-choice-clip", "Wave", "#1", "--selector", "4", "--clip", "a_bow_x"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            d.Answers.Enqueue("a_bow_x");
            return vm.SetClipCommand.ExecuteAsync(Item(vm, "weight 1"));
        }),
        new("set-controller-clip", ["set-controller-clip", "Bow", "5", "--clip", "a_nod_x"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Bow");
            d.Answers.Enqueue("a_nod_x");
            return vm.SetClipCommand.ExecuteAsync(Item(vm, "x: clip a_bow_x"));
        }),
        new("unshare-choice", ["unshare-choice", "Wave", "#2", "--selector", "4"], (vm, d) =>
        {
            vm.SelectStateCommand.Execute("Wave");
            return vm.UnshareChoiceCommand.ExecuteAsync(Item(vm, "weight 2"));
        }),
        new("add-actor", ["add-actor", "y", "Object"], (vm, d) =>
        {
            d.Answers.Enqueue(new AsmNewActor("y", "Object"));
            return vm.AddActorCommand.ExecuteAsync(null);
        }),
        new("remove-actor", ["remove-actor", "y"], (vm, d) => vm.RemoveActorCommand.ExecuteAsync("y"),
            Setup: ["add-actor", "y", "Object"], EditorSetup: (vm, d) =>
            {
                d.Answers.Enqueue(new AsmNewActor("y", "Object"));
                return vm.AddActorCommand.ExecuteAsync(null);
            }),
        new("add-parameter enum", ["add-parameter", "x:size", "enum", "--values", "small,big"], (vm, d) =>
        {
            d.Answers.Enqueue(new AsmNewParameter("x:size", "enum", ["small", "big"], null));
            return vm.AddParameterCommand.ExecuteAsync(null);
        }),
        new("add-parameter bool", ["add-parameter", "x:on", "bool"], (vm, d) =>
        {
            d.Answers.Enqueue(new AsmNewParameter("x:on", "bool", [], null));
            return vm.AddParameterCommand.ExecuteAsync(null);
        }),
        new("remove-parameter", ["remove-parameter", "x:mood"], (vm, d) => vm.RemoveParameterCommand.ExecuteAsync("x:mood")),
    ];

    public static TheoryData<string> CaseNames { get; } = [.. Cases.Select(c => c.Name)];

    private string WriteFolder(bool withTuning, string name)
    {
        string dir = Path.Combine(_root, name);
        string resources = Path.Combine(dir, "resources");
        Directory.CreateDirectory(resources);
        File.WriteAllText(Path.Combine(resources, $"02D5DF13_00000000_{Instance:X16}.jazz"), AsmViewerViewModelTests.Machine);
        if (withTuning)
            File.WriteAllText(Path.Combine(resources, "EE17C6AD_00000000_0000000000000011.xml"), Tuning);
        return dir;
    }

    private static async Task<(int Code, string Out, string Err)> RunCliAsync(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = await CliApp.RunAsync(["asm", .. args], stdout, stderr, PathRedactor.None);
        return (code, stdout.ToString(), stderr.ToString());
    }

    private static (AsmViewerViewModel Vm, FakeDialogs Dialogs) OpenEditor(bool withTuning)
    {
        IReadOnlyList<AsmTuningFile> tuning = withTuning
            ? [AsmTuningFile.TryRead("pkg:tuning", new ResourceKey(0x62E94D38, 0, 0x1234), Encoding.UTF8.GetBytes(Tuning))!]
            : [];
        var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, tuning);
        var dialogs = new FakeDialogs();
        var vm = new AsmViewerViewModel(session, "02D5DF13:00000000:0123456789ABCDEF", AsmEditorViewModelTests.AllClips, dialogs,
            new FakeSaveTarget(AsmPackageKind.Mod), editable: true);
        return (vm, dialogs);
    }

    /// <summary>The <c>&lt;what&gt;</c> of each output line <c>&lt;source&gt;: changed: &lt;what&gt;</c>, in order.</summary>
    private static string[] ChangedTexts(string output) =>
        [.. output.ReplaceLineEndings("\n").Split('\n')
            .Select(line => (Line: line, At: line.IndexOf(": changed: ", StringComparison.Ordinal)))
            .Where(t => t.At >= 0)
            .Select(t => t.Line[(t.At + ": changed: ".Length)..])];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task TheCommandLineAndTheEditor_SayTheSameForTheSameEdit(string name)
    {
        var edit = Cases.Single(c => c.Name == name);
        string dir = WriteFolder(withTuning: false, "cli");
        if (edit.Setup is { } setup)
            (await RunCliAsync([setup[0], dir, .. setup[1..]])).Code.Should().Be(0);

        var run = await RunCliAsync([edit.Cli[0], dir, .. edit.Cli[1..]]);

        run.Code.Should().Be(0, run.Out + run.Err);
        var texts = ChangedTexts(run.Out);
        texts.Should().ContainSingle(run.Out);

        var (vm, dialogs) = OpenEditor(withTuning: false);
        if (edit.EditorSetup is { } editorSetup)
            await editorSetup(vm, dialogs);
        await edit.Editor(vm, dialogs);

        vm.StatusText.Should().Be(texts[0]);
    }

    [Theory]
    [InlineData("rename-state", "Wave", "Greet", "state 'Wave' -> 'Greet' in 4 attribute(s)")]
    [InlineData("rename-actor", "x", "z", "actor 'x' -> 'z' in 7 attribute(s)")]
    public async Task ARenameWithTuning_IsOneLineInTheEditor_AndOneLineForEachTuningFileOnTheCommandLine(
        string action, string from, string to, string document)
    {
        // The documented exception: the editor shows the tuning values at the end of the line of the state machine,
        // and the command line writes one more line for each tuning file.
        string dir = WriteFolder(withTuning: true, "cli");
        var run = await RunCliAsync(action, dir, from, to);
        run.Code.Should().Be(0, run.Out + run.Err);
        var texts = ChangedTexts(run.Out);
        texts.Should().Equal(document, AsmEditText.RenameTuningValues(1, from, to));

        var (vm, dialogs) = OpenEditor(withTuning: true);
        dialogs.Answers.Enqueue(to);
        await (action == "rename-state" ? vm.RenameStateCommand : vm.RenameActorCommand).ExecuteAsync(from);

        vm.StatusText.Should().Be(texts[0] + AsmEditText.TuningValuesSuffix(1));
        vm.StatusText.Should().EndWith(", 1 tuning value(s)");
    }
}
