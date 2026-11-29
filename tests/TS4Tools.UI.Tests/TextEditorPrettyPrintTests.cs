using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The text editor's XML pretty-print view (issue #125). No legacy counterpart: s4pe shows text resources verbatim
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl).
/// </summary>
public sealed class TextEditorPrettyPrintTests
{
    private static readonly ResourceKey Key = new(0x28B64675, 0, 0xB57F49A4);

    private const string SingleLine =
        "<?xml version=\"1.0\" ?><I c=\"Aspiration\" n=\"x\" s=\"1\"><T n=\"display_name\">0xE48E6A4E</T><L n=\"objectives\"><T>130817<!--name--></T></L></I>";

    private const string MultiLine = "<?xml version=\"1.0\" ?>\n<I n=\"x\">\n\t<T n=\"a\">1</T>\n</I>\n";

    private static TextResource Resource(string text, bool bom = false)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new TextResource(Key, bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
    }

    private static TextEditorViewModel Open(TextResource resource, bool prettyPrint = true)
    {
        var vm = new TextEditorViewModel();
        vm.LoadResource(resource, prettyPrint);
        return vm;
    }

    [Fact]
    public void SingleLineXml_OpensPrettyPrinted_AndIsNotModified()
    {
        using var vm = Open(Resource(SingleLine));

        vm.IsPrettyPrinted.Should().BeTrue();
        vm.CanPrettyPrint.Should().BeTrue();
        vm.Text.Should().Contain("\n  <T n=\"display_name\">0xE48E6A4E</T>\n");
        vm.LineCount.Should().BeGreaterThan(1);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void OptionOff_ShowsTheStoredText()
    {
        using var vm = Open(Resource(SingleLine), prettyPrint: false);

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanPrettyPrint.Should().BeTrue("the header toggle can still switch it on");
        vm.Text.Should().Be(SingleLine);
    }

    [Fact]
    public void ApplyAndGetData_WithoutAnEdit_LeaveTheBytesIdentical()
    {
        var original = Encoding.UTF8.GetBytes(SingleLine);
        byte[] stored = [0xEF, 0xBB, 0xBF, .. original];
        var resource = new TextResource(Key, stored);
        var changed = 0;
        EventHandler onChanged = (_, _) => changed++;
        resource.Changed += onChanged;
        try
        {
            using var vm = Open(resource);

            vm.ApplyChangesCommand.Execute(null);
            vm.GetData().ToArray().Should().Equal(stored);
            resource.Data.ToArray().Should().Equal(stored);
            changed.Should().Be(0, "nothing was written to the resource");
        }
        finally
        {
            resource.Changed -= onChanged;
        }
    }

    [Fact]
    public void TogglingPrettyPrint_IsNotAnEdit()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);
        var contentChanged = 0;
        EventHandler onContentChanged = (_, _) => contentChanged++;
        vm.ContentChanged += onContentChanged;
        try
        {
            vm.IsPrettyPrinted = false;
            vm.Text.Should().Be(SingleLine);
            vm.IsModified.Should().BeFalse();

            vm.IsPrettyPrinted = true;
            vm.Text.Should().Contain("\n");
            vm.IsModified.Should().BeFalse();

            contentChanged.Should().Be(0);
            vm.GetData().ToArray().Should().Equal(Encoding.UTF8.GetBytes(SingleLine));
        }
        finally
        {
            vm.ContentChanged -= onContentChanged;
        }
    }

    [Fact]
    public void EditInPrettyView_IsWrittenInSingleLineForm()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);

        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal)
            .Replace("<L n=\"objectives\">", "<L n=\"objectives\">\n    <T>  new  </T>", StringComparison.Ordinal);
        vm.IsModified.Should().BeTrue();
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(SingleLine
            .Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal)
            .Replace("<L n=\"objectives\">", "<L n=\"objectives\"><T>  new  </T>", StringComparison.Ordinal));
        resource.Text.Should().NotContain("\n");
        vm.IsModified.Should().BeFalse();
        vm.Text.Should().Contain("\n", "the editor keeps showing what the user typed");
    }

    [Fact]
    public void EditInRawViewOfSingleLineXml_IsAlsoWrittenInSingleLineForm()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource, prettyPrint: false);

        vm.Text = vm.Text.Replace("<L ", "\n<L ", StringComparison.Ordinal);
        vm.GetData();

        resource.Text.Should().Be(SingleLine, "the stored form was single-line, so the added line break is layout");
    }

    [Fact]
    public void MultiLineXml_IsShownAsStored_AndWrittenAsEdited()
    {
        var resource = Resource(MultiLine);
        using var vm = Open(resource);

        vm.CanPrettyPrint.Should().BeFalse();
        vm.IsPrettyPrinted.Should().BeFalse();
        vm.Text.Should().Be(MultiLine);

        var edited = MultiLine.Replace("<T n=\"a\">1</T>", "<T n=\"a\">2</T>\n\n\t<T n=\"b\">3</T>", StringComparison.Ordinal);
        vm.Text = edited;
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(edited);
    }

    [Fact]
    public void TheToggle_CannotSwitchMultiLineXml()
    {
        using var vm = Open(Resource(MultiLine));

        vm.IsPrettyPrinted = true;

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.Text.Should().Be(MultiLine);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TheToggle_IsDisabledWhileThereAreUnappliedEdits()
    {
        using var vm = Open(Resource(SingleLine));
        vm.CanTogglePrettyPrint.Should().BeTrue();

        vm.Text += " ";
        vm.CanTogglePrettyPrint.Should().BeFalse();
        var text = vm.Text;
        vm.IsPrettyPrinted = false;
        vm.IsPrettyPrinted.Should().BeTrue("switching would replace the user's edit");
        vm.Text.Should().Be(text);
    }

    [Theory]
    [InlineData("plain text, not XML")]
    [InlineData("<I><T>unclosed</I>")]
    [InlineData("<I><T>1</T></I><J/>")]
    public void NonXmlAndMalformedXml_AreUnaffected(string text)
    {
        var resource = Resource(text);
        using var vm = Open(resource);

        vm.CanPrettyPrint.Should().BeFalse();
        vm.IsPrettyPrinted.Should().BeFalse();
        vm.Text.Should().Be(text);
        vm.IsModified.Should().BeFalse();

        vm.Text = text + "!";
        vm.ApplyChangesCommand.Execute(null);
        resource.Text.Should().Be(text + "!");
    }

    [Fact]
    public void EditThatBreaksTheXml_IsWrittenAsTyped()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);

        var broken = vm.Text.Replace("</I>", "", StringComparison.Ordinal);
        vm.Text = broken;
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(broken, "text that cannot be collapsed safely is written as the user left it");
        vm.IsPrettyPrinted.Should().BeFalse();
        vm.Text.Should().Be(broken);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void BomChangeOnly_KeepsTheTextExactly()
    {
        var resource = Resource(SingleLine, bom: true);
        using var vm = Open(resource);

        vm.HasBom = false;
        vm.IsModified.Should().BeTrue();
        vm.GetData().ToArray().Should().Equal(Encoding.UTF8.GetBytes(SingleLine));
    }

    [Fact]
    public void Revert_ReturnsToTheStoredTextInTheCurrentView()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);
        var pretty = vm.Text;

        vm.Text = "<changed/>";
        vm.RevertChangesCommand.Execute(null);

        vm.Text.Should().Be(pretty);
        vm.IsModified.Should().BeFalse();
        resource.Text.Should().Be(SingleLine);
    }

    [Fact]
    public void Setting_DefaultsOn_AndIsPersisted()
    {
        new AppSettings().PrettyPrintXml.Should().BeTrue();
        ResourceViewerOptions.From(new AppSettings(), forceHex: false).PrettyPrintXml.Should().BeTrue();
        ResourceViewerOptions.From(new AppSettings { PrettyPrintXml = false }, forceHex: false).PrettyPrintXml.Should().BeFalse();
    }

    [Fact]
    public async Task Setting_SurvivesSaveAndLoad()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ts4tools-prettyprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            var service = SettingsService.CreateForTesting(path);
            service.Settings.PrettyPrintXml = false;
            await service.SaveAsync();

            var reloaded = SettingsService.CreateForTesting(path);
            await reloaded.LoadForTestingAsync();
            reloaded.Settings.PrettyPrintXml.Should().BeFalse();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Factory_UsesTheSetting()
    {
        var on = ResourceViewerFactory.CreateForWrapper(Key, Encoding.UTF8.GetBytes(SingleLine), Resource(SingleLine),
            ResourceViewerOptions.From(new AppSettings(), forceHex: false));
        var off = ResourceViewerFactory.CreateForWrapper(Key, Encoding.UTF8.GetBytes(SingleLine), Resource(SingleLine),
            ResourceViewerOptions.From(new AppSettings { PrettyPrintXml = false }, forceHex: false));

        using var onVm = (TextEditorViewModel)on.EditorViewModel;
        using var offVm = (TextEditorViewModel)off.EditorViewModel;
        onVm.IsPrettyPrinted.Should().BeTrue();
        offVm.IsPrettyPrinted.Should().BeFalse();
    }
}
