using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The contract of <see cref="IResourceEditorViewModel.GetData"/> for an editor that holds no pending state: the call
/// does not change the wrapper and does not raise <see cref="IResourceEditorViewModel.ContentChanged"/>, and two calls
/// give the same bytes. The main window calls it before a commit prompt that the user can cancel, to compare the data
/// to commit with the stored data (issue #254), and it can call it more than one time.
/// </summary>
/// <remarks>
/// Each built-in editor is held to the rule. The editors that are not buffered (STBL, NameMap, SimData) write each edit
/// into the wrapper at once. The text editor is buffered: it is held to the rule while it holds no pending edits.
/// Legacy has no counterpart: legacy CommitClick (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073) reads
/// the data of the wrapper only to write it.
/// </remarks>
public sealed class GetDataContractTests
{
    /// <summary>
    /// Calls <see cref="IResourceEditorViewModel.GetData"/> two times, and asserts that nothing was raised and that
    /// both calls gave the same bytes.
    /// </summary>
    private static void GetDataChangesNothing(IResourceEditorViewModel editor, IResource wrapper)
    {
        var contentChanged = 0;
        var wrapperChanged = 0;
        void OnContentChanged(object? sender, EventArgs e) => contentChanged++;
        void OnWrapperChanged(object? sender, EventArgs e) => wrapperChanged++;
        editor.ContentChanged += OnContentChanged;
        wrapper.Changed += OnWrapperChanged;
        byte[] first, second;
        try
        {
            first = editor.GetData().ToArray();
            second = editor.GetData().ToArray();
        }
        finally
        {
            editor.ContentChanged -= OnContentChanged;
            wrapper.Changed -= OnWrapperChanged;
        }

        first.Should().NotBeEmpty("the test needs a resource with data");
        contentChanged.Should().Be(0, "GetData is no edit");
        wrapperChanged.Should().Be(0, "GetData does not change the wrapper");
        second.Should().Equal(first, "a second call gives the same data");
    }

    /// <summary>
    /// Every editor that this class holds to the contract, with a factory that loads the editor and gives it and its
    /// wrapper. <see cref="Editor_GetData_ChangesNothing"/> runs for each type here, and
    /// <see cref="EveryEditor_HasAContractTest"/> counts a type as covered only if it is here. So a type is covered
    /// only if the theory runs for it.
    /// </summary>
    private static readonly Dictionary<Type, Func<(IResourceEditorViewModel Editor, IResource Wrapper)>> EditorFactories =
        new()
        {
            [typeof(StblEditorViewModel)] = LoadStblEditor,
            [typeof(NameMapEditorViewModel)] = LoadNameMapEditor,
            [typeof(SimDataViewerViewModel)] = LoadSimDataEditor,
            [typeof(TextEditorViewModel)] = () => LoadTextEditor(prettyPrint: false),
        };

    /// <summary>The editor types of <see cref="EditorFactories"/>, one row each.</summary>
    public static TheoryData<Type> EditorTypes => new(EditorFactories.Keys);

    /// <summary>
    /// The common contract test: each editor, loaded with a resource and with no edits, changes nothing in
    /// <see cref="IResourceEditorViewModel.GetData"/>.
    /// </summary>
    [Theory]
    [MemberData(nameof(EditorTypes))]
    public void Editor_GetData_ChangesNothing(Type editorType)
    {
        var (editor, wrapper) = EditorFactories[editorType]();
        using var disposable = editor as IDisposable;
        editor.Should().BeOfType(editorType, "the factory of a type loads an editor of that type");

        GetDataChangesNothing(editor, wrapper);
    }

    private static (IResourceEditorViewModel Editor, IResource Wrapper) LoadStblEditor()
    {
        var resource = new StblResource(new ResourceKey(0x220557DA, 0, 0x1), ReadOnlyMemory<byte>.Empty);
        resource.Add(1, "Hello");
        resource.Add(2, "World");
        var stbl = new StblResource(resource.Key, resource.Data);
        var editor = new StblEditorViewModel();
        editor.LoadResource(stbl);
        return (editor, stbl);
    }

    private static (IResourceEditorViewModel Editor, IResource Wrapper) LoadNameMapEditor()
    {
        var resource = new NameMapResource(new ResourceKey(0x0166038C, 0, 0x1), ReadOnlyMemory<byte>.Empty);
        resource.Add(7, "seven");
        resource.Add(8, "eight");
        var nameMap = new NameMapResource(resource.Key, resource.Data);
        var editor = new NameMapEditorViewModel();
        editor.LoadResource(nameMap);
        return (editor, nameMap);
    }

    private static (IResourceEditorViewModel Editor, IResource Wrapper) LoadSimDataEditor()
    {
        var simData = new SimDataResource(new ResourceKey(0x545AC67A, 0, 0x1), OneRowSimData());
        simData.IsValid.Should().BeTrue("the test needs a resource that parses");
        var editor = new SimDataViewerViewModel();
        editor.LoadResource(simData);
        editor.Tables.Should().ContainSingle();
        return (editor, simData);
    }

    private static (TextEditorViewModel Editor, TextResource Wrapper) LoadTextEditor(bool prettyPrint)
    {
        var key = new ResourceKey(0x03B33DDF, 0, 0x1);
        var text = new TextResource(key, ReadOnlyMemory<byte>.Empty)
        {
            Text = "<I c=\"Aspiration\" n=\"x\" s=\"1\"><T n=\"display_name\">0xE48E6A4E</T></I>",
            HasBom = true,
        };
        var resource = new TextResource(key, text.Data);
        var editor = new TextEditorViewModel();
        editor.LoadResource(resource, prettyPrint);
        editor.IsPrettyPrinted.Should().Be(prettyPrint);
        return (editor, resource);
    }

    /// <summary>
    /// The cases of the text editor that the common theory does not run: both views, and an edit that the user typed
    /// and deleted.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextEditor_WithNoPendingEdits_GetData_ChangesNothing(bool prettyPrint)
    {
        var (editor, resource) = LoadTextEditor(prettyPrint);
        using var ownedEditor = editor;

        // An edit that the user undid by hand leaves no pending edits either.
        editor.Text += "x";
        editor.Text = editor.Text[..^1];
        editor.HasPendingEdits.Should().BeFalse();

        GetDataChangesNothing(editor, resource);
        editor.HasPendingEdits.Should().BeFalse();
    }

    /// <summary>
    /// Every concrete editor of the application is covered by the contract theory of this class, so that a new editor
    /// cannot skip the contract. The covered set is the data of that theory (<see cref="EditorFactories"/>).
    /// </summary>
    [Fact]
    public void EveryEditor_HasAContractTest()
    {
        var editors = typeof(IResourceEditorViewModel).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IResourceEditorViewModel).IsAssignableFrom(t))
            .ToList();
        editors.Should().NotBeEmpty("the application has editors");

        var uncovered = editors.Except(EditorFactories.Keys).Select(t => t.FullName).ToList();
        uncovered.Should().BeEmpty(
            "every editor needs a factory in EditorFactories, so that Editor_GetData_ChangesNothing holds its GetData "
            + "to the contract (a buffered editor with no pending edits)");
    }

    /// <summary>
    /// One table (1 row of a 4-byte schema with one FloatValue field at offset 0) laid out as
    /// header (0x00) | data entry (0x18) | row data (0x34) | structure entry (0x38) | field entry (0x50).
    /// Offsets are relative to the position they are read from (legacy_references/Sims4Tools/s4pi Wrappers/
    /// DataResource/DataResource.cs). The same layout as in SimDataResourceTests.
    /// </summary>
    internal static byte[] OneRowSimData()
    {
        const uint Null = 0x80000000;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        // Header
        w.Write(SimDataResource.Magic);
        w.Write(0x100u);
        w.Write(0x18u - 0x08u); // data table at 0x18
        w.Write(1u);
        w.Write(0x38u - 0x10u); // structure table at 0x38
        w.Write(1u);
        // 0x18: data entry
        w.Write(Null); // name
        w.Write(0u); // name hash
        w.Write(0x38u - 0x20u); // structure at 0x38
        w.Write(0u);
        w.Write(0u);
        w.Write(0x34u - 0x2Cu); // row data at 0x34
        w.Write(1u); // row count
        // 0x34: row data
        w.Write(0x3F800000u);
        // 0x38: structure entry
        w.Write(Null);
        w.Write(0u);
        w.Write(0u);
        w.Write(4u); // row size
        w.Write(0x50u - 0x48u); // field table at 0x50
        w.Write(1u); // field count
        // 0x50: field entry
        w.Write(Null);
        w.Write(0u);
        w.Write((uint)SimDataFieldType.FloatValue);
        w.Write(0u); // data offset
        w.Write(Null);
        return ms.ToArray();
    }
}
