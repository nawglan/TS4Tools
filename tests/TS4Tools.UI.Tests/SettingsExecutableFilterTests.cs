using AwesomeAssertions;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The file type filters of the picker for the hex editor and the text editor in Settings. A program on macOS and
/// Linux has no <c>.exe</c> extension, and the file dialog of macOS lets the user select no program when a filter
/// names that extension (issue #376).
/// </summary>
public class SettingsExecutableFilterTests
{
    [Fact]
    public void Windows_OffersExeFirstAndAllFiles()
    {
        var types = SettingsWindow.ExecutableFileTypes(isWindows: true);

        types.Select(t => t.Name).Should().Equal("Executable", "All Files");
        types[0].Patterns.Should().Equal("*.exe");
        types[1].Patterns.Should().Equal("*");
    }

    [Fact]
    public void OtherSystems_OfferOnlyAllFiles()
    {
        var types = SettingsWindow.ExecutableFileTypes(isWindows: false);

        types.Select(t => t.Name).Should().Equal("All Files");
        types[0].Patterns.Should().Equal("*");
        types.SelectMany(t => t.Patterns ?? []).Should().NotContain(p => p.EndsWith(".exe", StringComparison.Ordinal));
    }
}
