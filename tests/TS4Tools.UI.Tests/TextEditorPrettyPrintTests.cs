using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;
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
        vm.Text.Should().Be(Pretty(resource.Text), "the editor shows the stored result, pretty-printed again");
    }

    [Fact]
    public void EditInTheAsStoredView_IsWrittenExactlyAsTyped()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource, prettyPrint: false);

        var edited = vm.Text.Replace("<L ", "\n<L ", StringComparison.Ordinal);
        vm.Text = edited;
        vm.GetData();

        resource.Text.Should().Be(edited, "a layout the user typed in the as-stored view is theirs to keep");
    }

    // The three edits the review found stored with the formatter's indentation as content.
    [Theory]
    [InlineData("<I><U><T>x</T></U></I>", "<T>x</T>", "hello", "<I><U>hello</U></I>")]
    [InlineData("<I><L><T>x</T></L></I>", "    <T>x</T>", "    ", "<I><L></L></I>")]
    [InlineData("<I><L><T>x</T></L></I>", "\n    <T>x</T>", "", "<I><L></L></I>")]
    [InlineData("<I><T><!--c--><U/></T></I>", "\n    <U/>", "5", "<I><T><!--c-->5</T></I>")]
    // Spaces typed on one line and line breaks inside a value are content.
    [InlineData("<I><U><T>x</T></U></I>", "<T>x</T>", "<T>  x  </T>", "<I><U><T>  x  </T></U></I>")]
    [InlineData("<I><U><T>x</T></U></I>", "<T>x</T>", "<T>a\nb</T>", "<I><U><T>a\nb</T></U></I>")]
    public void EditInThePrettyView_DropsTheFormattersIndentation(string stored, string find, string replace, string expected)
    {
        var resource = Resource(stored);
        using var vm = Open(resource);
        vm.IsPrettyPrinted.Should().BeTrue();
        vm.Text.Should().Contain(find);

        vm.Text = vm.Text.Replace(find, replace, StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(expected);
    }

    [Fact]
    public void StoredTextWithALineBreakAtATextEdge_IsShownAsStored()
    {
        const string stored = "<I><T>value\n</T><U/></I>";
        using var vm = Open(Resource(stored));

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanPrettyPrint.Should().BeFalse();
        vm.Text.Should().Be(stored);
    }

    [Fact]
    public void AfterApply_ToggleOff_ShowsExactlyTheStoredText()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);

        // An edit that also changes the layout: the stored result has none of it.
        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal)
            .Replace("\n  <L ", "\n\n        <L ", StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);
        resource.Text.Should().NotContain("\n");
        vm.Text.Should().Be(Pretty(resource.Text), "the pretty view is derived from what was stored");

        vm.IsPrettyPrinted = false;
        vm.Text.Should().Be(resource.Text);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void ApplyEditApply_WritesBothEdits()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);

        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);
        vm.Text = vm.Text.Replace("130817", "42", StringComparison.Ordinal);
        vm.IsModified.Should().BeTrue();
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(SingleLine.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal)
            .Replace("130817", "42", StringComparison.Ordinal));
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RevertAfterApply_ReturnsToTheAppliedText()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);

        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);
        var applied = vm.Text;
        vm.Text = "<broken";
        vm.RevertChangesCommand.Execute(null);

        vm.Text.Should().Be(applied);
        vm.IsModified.Should().BeFalse();
        resource.Text.Should().Contain("0x1");
    }

    [Fact]
    public void ApplyInTheAsStoredView_ShowsTheStoredText()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource, prettyPrint: false);

        vm.Text = SingleLine.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);

        vm.Text.Should().Be(resource.Text);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void GetData_WhileModifiedInThePrettyView_ReturnsWhatApplyWouldStore()
    {
        var resource = Resource(SingleLine, bom: false);
        using var vm = Open(resource);

        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        vm.HasBom = true;
        var data = vm.GetData().ToArray();

        byte[] expected = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(SingleLine.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal))];
        data.Should().Equal(expected);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void NothingToFormat_DisablesTheToggle()
    {
        using var vm = Open(Resource("<a>x</a>"));

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanPrettyPrint.Should().BeFalse();
        vm.CanTogglePrettyPrint.Should().BeFalse();
        vm.Text.Should().Be("<a>x</a>");
    }

    [Fact]
    public void OptionOff_ComputesThePrettyTextOnlyWhenToggled()
    {
        // Too large to pretty-print; with the option off this is only found out when the user asks for it.
        var sb = new StringBuilder();
        for (var d = 0; d < 250; d++) sb.Append("<a>");
        for (var l = 0; l < 200_000; l++) sb.Append("<b/>");
        for (var d = 0; d < 250; d++) sb.Append("</a>");
        var stored = sb.ToString();
        using var vm = Open(Resource(stored), prettyPrint: false);
        vm.CanPrettyPrint.Should().BeTrue("not computed yet");

        vm.IsPrettyPrinted = true;

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanPrettyPrint.Should().BeFalse();
        vm.Text.Should().Be(stored);
        vm.IsModified.Should().BeFalse();
    }

    private static string Pretty(string text)
    {
        XmlLayout.TryPrettyPrint(text, out var pretty).Should().BeTrue();
        return pretty;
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

    /// <summary>
    /// The property grid edits the same wrapper (MainWindowViewModel.UpdatePropertyGrid), so Revert must show the
    /// resource's current text, not the text the editor loaded.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Revert_AfterTheResourceChangedElsewhere_ShowsTheResourceText(bool prettyPrint)
    {
        const string elsewhere = "<I n=\"y\"><T n=\"a\">2</T></I>";
        var resource = Resource(SingleLine);
        using var vm = Open(resource, prettyPrint);

        vm.Text = "<changed/>";
        resource.Text = elsewhere;
        vm.RevertChangesCommand.Execute(null);

        vm.IsModified.Should().BeFalse();
        vm.IsPrettyPrinted.Should().Be(prettyPrint);
        vm.Text.Should().Be(prettyPrint ? "<I n=\"y\">\n  <T n=\"a\">2</T>\n</I>" : elsewhere);

        // A later edit is based on that text: applying it keeps the change made elsewhere.
        vm.Text = vm.Text.Replace(">2<", ">3<", StringComparison.Ordinal);
        vm.ApplyChangesCommand.Execute(null);
        resource.Text.Should().Be("<I n=\"y\"><T n=\"a\">3</T></I>");
    }

    /// <summary>Switching the view shows the resource's current text too (the property grid may have changed it).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Toggle_AfterTheResourceChangedElsewhere_ShowsTheResourceText(bool startPretty)
    {
        const string elsewhere = "<I n=\"y\"><T n=\"a\">2</T></I>";
        const string elsewherePretty = "<I n=\"y\">\n  <T n=\"a\">2</T>\n</I>";
        var resource = Resource(SingleLine);
        using var vm = Open(resource, startPretty);

        resource.Text = elsewhere;
        resource.HasBom = true;
        vm.IsPrettyPrinted = !startPretty;

        vm.IsPrettyPrinted.Should().Be(!startPretty);
        vm.Text.Should().Be(startPretty ? elsewhere : elsewherePretty);
        vm.HasBom.Should().BeTrue();
        vm.IsModified.Should().BeFalse("showing the resource is not an edit");
    }

    [Fact]
    public void Toggle_AfterTheResourceChangedElsewhereToTextWithNoPrettyForm_StaysAsStored()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource, prettyPrint: false);

        resource.Text = MultiLine;
        vm.IsPrettyPrinted = true;

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanPrettyPrint.Should().BeFalse();
        vm.Text.Should().Be(MultiLine);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void JoiningTwoLinesInThePrettyView_StoresNoIndentation_AndStaysPretty()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);
        var pretty = vm.Text;

        // Delete the line break after the first child: its line now ends with the next line's indentation.
        vm.Text = pretty.Replace("</T>\n  <L", "</T>  <L", StringComparison.Ordinal);
        vm.Text.Should().NotBe(pretty);
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(SingleLine);
        vm.IsPrettyPrinted.Should().BeTrue();
        vm.Text.Should().Be(pretty);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("a", 1)]
    [InlineData("a\nb", 2)]
    [InlineData("a\r\nb\r\n", 3)]
    [InlineData("a\rb", 1)]
    public void LineCount_CountsLfAndCrLfLines(string text, int lines)
    {
        using var vm = Open(Resource(text), prettyPrint: false);

        vm.LineCount.Should().Be(lines);
        vm.CharacterCount.Should().Be(text.Length);
    }

    // ---- Why a text is shown as stored ----

    [Fact]
    public void TextWithAPrettyForm_HasNoReason()
    {
        using var vm = Open(Resource(SingleLine));

        vm.PrettyPrintUnavailableReason.Should().BeNull();
        vm.PrettyPrintToolTip.Should().StartWith("Show the XML indented").And.NotContain("Not pretty-printed");
    }

    [Fact]
    public void TextTheFormatterRefuses_SaysWhy_InTheToggleToolTip()
    {
        using var vm = Open(Resource(MultiLine));

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.CanTogglePrettyPrint.Should().BeFalse();
        vm.PrettyPrintUnavailableReason.Should().Be("Not pretty-printed: it already has whitespace between elements.");
        vm.PrettyPrintToolTip.Should().EndWith(vm.PrettyPrintUnavailableReason);
    }

    [Fact]
    public void OptionOff_TheReasonIsKnownOnceTheToggleIsTried()
    {
        using var vm = Open(Resource(MultiLine), prettyPrint: false);
        vm.PrettyPrintUnavailableReason.Should().BeNull("the pretty form is computed only when asked for");
        var notified = new List<string?>();
        PropertyChangedEventHandler onChanged = (_, e) => notified.Add(e.PropertyName);
        vm.PropertyChanged += onChanged;
        try
        {
            vm.IsPrettyPrinted = true;
        }
        finally
        {
            vm.PropertyChanged -= onChanged;
        }

        vm.IsPrettyPrinted.Should().BeFalse();
        vm.PrettyPrintUnavailableReason.Should().Be("Not pretty-printed: it already has whitespace between elements.");
        notified.Should().Contain(nameof(TextEditorViewModel.PrettyPrintToolTip));
    }

    [Fact]
    public void TextTooLongToFormat_SaysSo_WithoutBeingAsked()
    {
        var text = "<a>" + new string('x', XmlLayout.MaxInputLength) + "</a>";
        using var vm = Open(Resource(text), prettyPrint: false);

        vm.CanPrettyPrint.Should().BeFalse();
        vm.PrettyPrintUnavailableReason.Should().StartWith("Not pretty-printed: the text is longer than");
    }

    [Fact]
    public void UnappliedEdits_AreTheToolTipsReason_WhileTheTextHasAPrettyForm()
    {
        using var vm = Open(Resource(SingleLine));

        vm.Text = vm.Text.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);

        vm.CanTogglePrettyPrint.Should().BeFalse();
        vm.PrettyPrintToolTip.Should().EndWith("Unavailable while edits are not applied.");
    }

    [Fact]
    public void TheReasonFollowsTheStoredText()
    {
        var resource = Resource(MultiLine);
        using var vm = Open(resource);
        vm.PrettyPrintUnavailableReason.Should().NotBeNull();

        resource.Text = SingleLine;
        vm.RevertChangesCommand.Execute(null);

        vm.PrettyPrintUnavailableReason.Should().BeNull();
        vm.IsPrettyPrinted.Should().BeFalse("the view the user had is kept");
        vm.CanTogglePrettyPrint.Should().BeTrue();
    }

    // ---- Warning before a malformed edit is stored ----

    [Fact]
    public void MalformedEditInThePrettyView_WarnsBeforeApply_AndWritesNothing()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);
        vm.MalformedWarning.Should().BeNull();

        vm.Text = vm.Text.Replace("</L>", "</X>", StringComparison.Ordinal);

        vm.MalformedWarning.Should().StartWith("This edit cannot be written back in single-line form: the XML is not well-formed (")
            .And.EndWith("Apply or Commit will store the text as typed, with this view's line breaks and indentation.");
        resource.Text.Should().Be(SingleLine, "the warning comes before anything is written");
    }

    [Fact]
    public void MalformedWarning_ClearsWhenTheEditIsWellFormedAgain()
    {
        using var vm = Open(Resource(SingleLine));
        var pretty = vm.Text;

        vm.Text = pretty.Replace("</L>", "</X>", StringComparison.Ordinal);
        vm.MalformedWarning.Should().NotBeNull();

        vm.Text = pretty.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        vm.MalformedWarning.Should().BeNull();
        vm.IsModified.Should().BeTrue();
    }

    [Fact]
    public void MalformedWarning_ClearsOnRevert()
    {
        using var vm = Open(Resource(SingleLine));

        vm.Text = vm.Text.Replace("</L>", "</X>", StringComparison.Ordinal);
        vm.RevertChangesCommand.Execute(null);

        vm.MalformedWarning.Should().BeNull();
    }

    [Fact]
    public void MalformedEdit_Applied_IsStoredAsTyped_AndTheReasonSaysWhyItIsShownAsStored()
    {
        var resource = Resource(SingleLine);
        using var vm = Open(resource);
        var malformed = vm.Text.Replace("</L>", "</X>", StringComparison.Ordinal);

        vm.Text = malformed;
        vm.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(malformed);
        vm.MalformedWarning.Should().BeNull("nothing is pending any more");
        vm.IsPrettyPrinted.Should().BeFalse();
        vm.PrettyPrintUnavailableReason.Should().StartWith("Not pretty-printed: the XML is not well-formed (");
    }

    [Fact]
    public void MalformedEditInTheAsStoredView_DoesNotWarn()
    {
        using var vm = Open(Resource(SingleLine), prettyPrint: false);

        vm.Text = SingleLine.Replace("</L>", "</X>", StringComparison.Ordinal);

        vm.IsModified.Should().BeTrue();
        vm.MalformedWarning.Should().BeNull("that view is written as typed either way; no layout is added to it");
    }

    [Fact]
    public void BomOnlyEditInThePrettyView_DoesNotWarn()
    {
        using var vm = Open(Resource(SingleLine));

        vm.HasBom = true;

        vm.IsModified.Should().BeTrue();
        vm.MalformedWarning.Should().BeNull();
    }

    // ---- Copy, Save Preview and Open in Text Editor ----

    [Fact]
    public void PreviewText_IsTheTextAsShown_PrettyWhenChecked_StoredWhenUnchecked()
    {
        using var vm = Open(Resource(SingleLine));
        var pretty = vm.Text;
        pretty.Should().NotBe(SingleLine);

        MainWindowViewModel.GetPreviewTextFor(vm).Should().Be(pretty);

        vm.IsPrettyPrinted = false;
        MainWindowViewModel.GetPreviewTextFor(vm).Should().Be(SingleLine);

        vm.IsPrettyPrinted = true;
        MainWindowViewModel.GetPreviewTextFor(vm).Should().Be(pretty);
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
