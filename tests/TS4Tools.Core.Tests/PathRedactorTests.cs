using AwesomeAssertions;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// The path redactor hides the user profile folder in text that users paste into issues (GitHub issue 176).
/// No legacy equivalent: s4pe shows exception text as it is.
/// </summary>
public class PathRedactorTests
{
    private static PathRedactor Unix(string profile = "/home/al", string? documents = null) =>
        new(profile, documents, PathRules.Unix);

    private static PathRedactor Windows(string profile = @"C:\Users\al", string? documents = null) =>
        new(profile, documents, PathRules.Windows);

    [Theory]
    [InlineData("Could not find file '/home/al/Mods/a.package'.", "Could not find file '~/Mods/a.package'.")]
    [InlineData("Access to the path '/home/al' is denied.", "Access to the path '~' is denied.")]
    [InlineData("/home/al", "~")]
    [InlineData("/home/al/", "~/")]
    [InlineData("in /home/al.", "in ~.")]
    [InlineData("\"/home/al/x\" and '/home/al/y'", "\"~/x\" and '~/y'")]
    public void Redact_ReplacesTheProfileAtAPathBoundary(string text, string expected) =>
        Unix().Redact(text).Should().Be(expected);

    [Theory]
    [InlineData("'/home/alice/Mods/a.package'")]
    [InlineData("'/home/al.bak/a.package'")]
    [InlineData("'/home/al_x'")]
    [InlineData("'/mnt/home/al/a.package'")]
    public void Redact_DoesNotMatchInsideAnotherName(string text) =>
        Unix().Redact(text).Should().Be(text);

    [Fact]
    public void Redact_Unix_ComparesWithCase() =>
        Unix().Redact("'/HOME/AL/x' '/home/al/x'").Should().Be("'/HOME/AL/x' '~/x'");

    [Fact]
    public void Redact_MacOS_ComparesWithoutCase() =>
        new PathRedactor("/Users/al", null, PathRules.MacOS).Redact("'/users/AL/x'").Should().Be("'~/x'");

    [Fact]
    public void Redact_Windows_ComparesWithoutCaseAndAcceptsBothSeparators()
    {
        var r = Windows();
        r.Redact(@"'c:\users\AL\Documents\x'").Should().Be(@"'~\Documents\x'");
        r.Redact("'C:/Users/al/Documents/x'").Should().Be("'~/Documents/x'");
        r.Redact(@"'C:\Users\alice\x'").Should().Be(@"'C:\Users\alice\x'");
    }

    [Fact]
    public void Redact_Windows_FolderGivenWithForwardSlashesStillMatches() =>
        new PathRedactor("C:/Users/al/", null, PathRules.Windows).Redact(@"'C:\Users\al\x'").Should().Be(@"'~\x'");

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("/")]
    [InlineData("//")]
    public void EmptyOrRootFolder_IsSkipped_Unix(string? folder)
    {
        var r = new PathRedactor(folder, folder, PathRules.Unix);
        r.Replacements.Should().BeEmpty();
        r.Redact("Could not find file '/home/al/x'.").Should().Be("Could not find file '/home/al/x'.");
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData("C:")]
    [InlineData(@"\")]
    public void RootFolder_IsSkipped_Windows(string folder)
    {
        var r = new PathRedactor(folder, null, PathRules.Windows);
        r.Replacements.Should().BeEmpty();
        r.Redact(@"'C:\Users\al\x'").Should().Be(@"'C:\Users\al\x'");
    }

    [Fact]
    public void Documents_BelowTheProfile_IsCoveredByTheProfile()
    {
        var r = Windows(documents: @"C:\Users\al\Documents");
        r.Replacements.Should().ContainSingle().Which.Should().Be(new PathReplacement(@"C:\Users\al", PathRedactor.ProfileToken));
        r.Redact(@"'C:\Users\al\Documents\Electronic Arts\x'").Should().Be(@"'~\Documents\Electronic Arts\x'");
    }

    [Fact]
    public void Documents_Redirected_GetsTheDocumentsToken()
    {
        var r = Windows(documents: @"D:\Docs\al");
        r.Redact(@"Could not find a part of the path 'D:\Docs\al\Electronic Arts\The Sims 4\Mods'.")
            .Should().Be(@"Could not find a part of the path '{Documents}\Electronic Arts\The Sims 4\Mods'.");
        PathRedactor.DocumentsToken.Should().Be("{Documents}");
    }

    [Fact]
    public void With_LongestPathWins()
    {
        var r = Unix().With([new("/data/Mods", "Mods"), new("/data/Mods/Sub", "Sub"), new("/data/x.package", "x.package")]);
        r.Redact("'/data/Mods/Sub/a.package' '/data/Mods/b.package' '/data/x.package'")
            .Should().Be("'Sub/a.package' 'Mods/b.package' 'x.package'");
        r.Redact("'/home/al/Mods/a.package'").Should().Be("'~/Mods/a.package'");
    }

    [Fact]
    public void With_RootAncestorOfTheProfile_TheProfileWins()
    {
        var r = Unix().With([new("/home", "home")]);
        r.Redact("'/home/al/Mods/a' '/home/bob/a'").Should().Be("'~/Mods/a' 'home/bob/a'");
    }

    [Fact]
    public void Redact_DoesNotRewriteAReplacement()
    {
        // The replacement of one folder must not be matched again by another one.
        var r = Unix().With([new("~", "tilde")]);
        r.Redact("'/home/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void Describe_RedactsTheMessage()
    {
        var ex = new FileNotFoundException("Could not find file '/home/al/Mods/a.package'.");
        Unix().RedactMessage(ex).Should().Be("Could not find file '~/Mods/a.package'.");
        Unix().Describe(ex).Should().Be("FileNotFoundException: Could not find file '~/Mods/a.package'.");
    }

    [Theory]
    [InlineData("/home/al/Mods/a.package", "/home/al", true, "Mods/a.package")]
    [InlineData("/home/al", "/home/al/", true, "")]
    [InlineData("/home/alice/a", "/home/al", false, "")]
    [InlineData("/home/al/a", "/", true, "home/al/a")]
    public void TryGetRelativePath_Unix(string path, string folder, bool expected, string relative)
    {
        PathRules.Unix.TryGetRelativePath(path, folder, out string rest).Should().Be(expected);
        if (expected) rest.Should().Be(relative);
    }

    [Theory]
    [InlineData(@"c:\USERS\al\Mods", @"C:\Users\al", true, "Mods")]
    [InlineData(@"C:\Users\al", @"C:\", true, @"Users\al")]
    [InlineData(@"D:\Users\al", @"C:\", false, "")]
    public void TryGetRelativePath_Windows(string path, string folder, bool expected, string relative)
    {
        PathRules.Windows.TryGetRelativePath(path, folder, out string rest).Should().Be(expected);
        if (expected) rest.Should().Be(relative);
    }

    [Fact]
    public void Default_IsBuiltOnceFromTheEnvironment()
    {
        PathRedactor.Default.Should().BeSameAs(PathRedactor.Default);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 1)
            PathRedactor.Default.Redact($"'{Path.Combine(profile, "x")}'").Should().Be($"'~{Path.DirectorySeparatorChar}x'");
    }

    [Fact]
    public void Redact_NullAndEmpty() => Unix().Redact(null).Should().BeEmpty();
}
