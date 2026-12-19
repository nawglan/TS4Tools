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
        r.Redact(@"'c:\users\AL\Documents\x'").Should().Be(@"'%USERPROFILE%\Documents\x'");
        r.Redact("'C:/Users/al/Documents/x'").Should().Be("'%USERPROFILE%/Documents/x'");
        r.Redact(@"'C:\Users\alice\x'").Should().Be(@"'C:\Users\alice\x'");
    }

    [Fact]
    public void Redact_Windows_FolderGivenWithForwardSlashesStillMatches() =>
        new PathRedactor("C:/Users/al/", null, PathRules.Windows).Redact(@"'C:\Users\al\x'").Should().Be(@"'%USERPROFILE%\x'");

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
        r.Replacements.Should().ContainSingle().Which.Should().Be(new PathReplacement(@"C:\Users\al", "%USERPROFILE%"));
        r.Redact(@"'C:\Users\al\Documents\Electronic Arts\x'").Should().Be(@"'%USERPROFILE%\Documents\Electronic Arts\x'");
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
    public void With_ExtraEntryForAHiddenFolder_WinsOverTheHiddenFolder()
    {
        // A scan root that is the profile folder can have a name such as "~#2" (GitHub issue 188).
        var r = Unix().With([new("/home/al", "~#2")]);
        r.Redact("'/home/al/Mods/a.package'").Should().Be("'~#2/Mods/a.package'");
        var w = Windows().With([new(@"C:\Users\al\", "%USERPROFILE%#2")]);
        w.Redact(@"'C:\Users\al\Mods\a.package'").Should().Be(@"'%USERPROFILE%#2\Mods\a.package'");
    }

    [Fact]
    public void Redact_DoesNotRewriteAReplacement()
    {
        // The replacement of one folder must not be matched again by another one.
        var r = Unix().With([new("~", "tilde")]);
        r.Redact("'/home/al/x'").Should().Be("'~/x'");
    }

    [Theory]
    [InlineData("Could not find file '/home/al/Mods/a.package'.")]
    [InlineData("'/home/al' and '/home/al/' and /home/al.")]
    [InlineData("'~/Mods/a.package' '{Documents}/x'")]
    [InlineData("'/home/al/backup/home/al/x'")]
    [InlineData("'/data/docs/x' '/home/al/x'")]
    public void Redact_Twice_GivesTheSameTextAsOnce_Unix(string text)
    {
        // The CLI writes every stderr line through a redacting writer, and some lines are redacted before (GitHub
        // issue 191). The tokens ~ and {Documents} must stay as they are.
        var r = Unix(documents: "/data/docs");
        string once = r.Redact(text);
        r.Redact(once).Should().Be(once);
    }

    [Theory]
    [InlineData(@"Could not find file 'C:\Users\al\Mods\a.package'.")]
    [InlineData(@"'%USERPROFILE%\Mods' '{Documents}\x'")]
    [InlineData(@"'D:\Docs\al\x' 'C:\Users\al\x'")]
    public void Redact_Twice_GivesTheSameTextAsOnce_Windows(string text)
    {
        var r = new PathRedactor(@"\\nas\home\al", @"D:\Docs\al", PathRules.Windows)
            .With([new(@"C:\Users\al", "%USERPROFILE%")]);
        string once = r.Redact(text);
        r.Redact(once).Should().Be(once);
    }

    [Theory]
    [InlineData("'/home/al/home/al/x'", "'~/home/al/x'", "'~~/x'")]
    [InlineData("'/home/al/data/docs/x'", "'~/data/docs/x'", "'~{Documents}/x'")]
    public void Redact_Twice_HidesAPathThatFollowsAHiddenPath(string text, string once, string twice)
    {
        // The one case where a second pass changes the text: a hidden path right after another hidden path. The
        // first pass keeps the second path, because a name character comes before it. The second pass finds it
        // after the token. A second pass can hide more text, and it never shows text that the first pass hid.
        var r = Unix(documents: "/data/docs");
        r.Redact(text).Should().Be(once);
        r.Redact(once).Should().Be(twice);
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
            PathRedactor.Default.Redact($"'{Path.Combine(profile, "x")}'")
                .Should().Be($"'{PathRules.Current.ProfileToken}{Path.DirectorySeparatorChar}x'");
    }

    [Fact]
    public void ProfileToken_DependsOnTheRules()
    {
        PathRules.Windows.ProfileToken.Should().Be("%USERPROFILE%");
        PathRules.MacOS.ProfileToken.Should().Be("~");
        PathRules.Unix.ProfileToken.Should().Be("~");
        new PathRedactor("/home/al", null, PathRules.Unix).Rules.ProfileToken.Should().Be("~");
    }

    /// <summary>The two builders of <see cref="PathRedactor.Default"/>, with fakes in their place.</summary>
    private static (PathRedactor Redactor, PathRedactorFallback Fallback) WithFallback(
        Func<PathRedactor> full, Func<PathRedactor> profileOnly) =>
        PathRedactor.CreateWithFallback((full, PathRedactorFallback.None), (profileOnly, PathRedactorFallback.ProfileOnly));

    [Fact]
    public void CreateWithFallback_FirstBuilderWorks_GivesNone()
    {
        var (redactor, fallback) = WithFallback(() => Unix(), () => throw new InvalidOperationException("alias"));
        fallback.Should().Be(PathRedactorFallback.None);
        redactor.Redact("'/home/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void CreateWithFallback_FirstBuilderThrows_GivesProfileOnly()
    {
        var (redactor, fallback) = WithFallback(() => throw new InvalidOperationException("alias"), () => Unix());
        fallback.Should().Be(PathRedactorFallback.ProfileOnly);
        redactor.Redact("'/home/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void CreateWithFallback_AllBuildersThrow_GivesHidesNothingAndNone()
    {
        var (redactor, fallback) = WithFallback(
            () => throw new InvalidOperationException("alias"), () => throw new PlatformNotSupportedException());
        fallback.Should().Be(PathRedactorFallback.HidesNothing);
        redactor.Should().BeSameAs(PathRedactor.None);
        redactor.Redact("'/home/al/x'").Should().Be("'/home/al/x'");
    }

    [Fact]
    public void CreateWithFallback_FirstBuilderThrowsAndSecondHidesNothing_GivesHidesNothing()
    {
        // A profile folder that is a file system root (HOME=/) gives a redactor with no folder to hide.
        var (redactor, fallback) = WithFallback(() => throw new InvalidOperationException("alias"), () => Unix("/"));
        fallback.Should().Be(PathRedactorFallback.HidesNothing);
        redactor.Replacements.Should().BeEmpty();
    }

    [Fact]
    public void CreateWithFallback_FirstBuilderHidesNothing_GivesNone()
    {
        // HOME=/ with the full builder: nothing to hide, and nothing lost.
        var (redactor, fallback) = WithFallback(() => Unix("/"), () => throw new InvalidOperationException("alias"));
        fallback.Should().Be(PathRedactorFallback.None);
        redactor.Replacements.Should().BeEmpty();
    }

    [Fact]
    public void Redact_TextWithoutASeparator_IsTheSameInstance()
    {
        string text = "IOException: the file is locked";
        Unix().Redact(text).Should().BeSameAs(text);
        Windows().Redact(text).Should().BeSameAs(text);
        Unix().With([new("/data/Mods", "Mods")]).Redact(text).Should().BeSameAs(text);
    }

    [Fact]
    public void Redact_Windows_DriveRelativeText_IsHandledAsBefore()
    {
        var r = Windows();
        r.Redact("C:").Should().Be("C:");
        r.Redact("C:al").Should().Be("C:al");
        r.Redact(@"'C:Users\al\x' 'C:/Users/al/x'").Should().Be(@"'C:Users\al\x' '%USERPROFILE%/x'");
    }

    [Fact]
    public void Redact_ReplacementWithoutASeparator_StillMatches()
    {
        // With accepts a path without a separator; the fast path for text without a separator must not skip it.
        var r = Unix().With([new("Mods", "M")]);
        r.Redact("in Mods now").Should().Be("in M now");
    }

    [Theory]
    [InlineData(@"C:\Users\JOHNSM~1\AppData\Local\Temp\2")]
    [InlineData(@"C:\Users\JOHNSM~1\AppData\Local\Temp\Low\")]
    [InlineData(@"c:\users\johnsm~1\appdata\LOCAL\temp")]
    [InlineData("C:/Users/JOHNSM~1/AppData/Local/Temp/2")]
    public void ProfileAliases_TempWithASubfolder_IsAnAlias(string temp)
    {
        var aliases = PathRedactor.ProfileAliases(@"C:\Users\John Smith", null, [temp], PathRules.Windows);
        aliases.Should().ContainSingle();
        PathRules.Windows.PathEquals(aliases[0], @"C:\Users\JOHNSM~1").Should().BeTrue(aliases[0]);
    }

    [Fact]
    public void ProfileAliases_TempNameThatOnlyStartsWithTemp_GivesNoAlias() =>
        PathRedactor.ProfileAliases(@"C:\Users\John Smith", null, [@"C:\Users\JOHNSM~1\AppData\Local\Temporary"], PathRules.Windows)
            .Should().BeEmpty();

    [Theory]
    [InlineData(null, @"D:\Build\AppData\Local\Temp")]
    [InlineData(null, @"C:\Users\AppData\Local\Temp")]
    [InlineData(null, @"C:\Users\al\scratch\AppData\Local\Temp")]
    [InlineData(@"C:\Users", null)]
    [InlineData(@"C:\Users\al\scratch", null)]
    [InlineData(@"D:\al", null)]
    public void ProfileAliases_OtherFolder_IsNotAnAlias(string? profileVariable, string? temp) =>
        PathRedactor.ProfileAliases(@"C:\Users\al", profileVariable, [temp], PathRules.Windows).Should().BeEmpty();

    [Fact]
    public void ProfileAliases_SiblingName_IsAnAlias() =>
        PathRedactor.ProfileAliases(@"C:\Users\John Smith", @"c:/USERS/JOHNSM~1/", [], PathRules.Windows)
            .Should().Equal("c:/USERS/JOHNSM~1");

    [Fact]
    public void ProfileAliases_ShortFormOfEverySegment_IsAnAlias() =>
        // A profile below a folder with a space: Windows writes both segments in short form in the temp folder.
        PathRedactor.ProfileAliases(@"E:\User Data\John Smith", null, [@"E:\USERDA~1\JOHNSM~1\AppData\Local\Temp"], PathRules.Windows)
            .Should().Equal(@"E:\USERDA~1\JOHNSM~1");

    [Fact]
    public void ProfileAliases_ShortFormOfTheLastSegment_IsAnAlias() =>
        PathRedactor.ProfileAliases(@"C:\Users\John Smith", @"C:\Users\JOHNSM~1", [], PathRules.Windows)
            .Should().Equal(@"C:\Users\JOHNSM~1");

    [Fact]
    public void ProfileAliases_OtherAccountWithoutAShortName_IsNotAnAlias() =>
        // runas /env /user:bob: the profile is bob's, while TEMP and USERPROFILE still name al's folder.
        PathRedactor.ProfileAliases(@"C:\Users\bob", @"C:\Users\al", [@"C:\Users\al\AppData\Local\Temp"], PathRules.Windows)
            .Should().BeEmpty();

    [Fact]
    public void ProfileAliases_OtherAccountWithAShortName_IsAnAlias_AcceptedLimit() =>
        // Without the file system, a short name cannot be told from the short name of another account: AL~1 is
        // taken as a short form of bob. This is an accepted limit of the rule.
        PathRedactor.ProfileAliases(@"C:\Users\bob", @"C:\Users\AL~1", [], PathRules.Windows)
            .Should().Equal(@"C:\Users\AL~1");

    [Theory]
    [InlineData(@"C:\JOHNSM~1")]
    [InlineData(@"C:\Users\JOHNSM~1\X")]
    [InlineData(@"C:\Users\Other\JOHNSM~1")]
    [InlineData(@"D:\Users\JOHNSM~1")]
    [InlineData(@"C:\Other\JOHNSM~1")]
    [InlineData(@"C:\Other\John Smith")]
    public void ProfileAliases_OtherDepthOrOtherDrive_IsNotAnAlias(string candidate) =>
        PathRedactor.ProfileAliases(@"C:\Users\John Smith", candidate, [], PathRules.Windows).Should().BeEmpty();

    [Fact]
    public void ForUser_TempAboveTheProfile_DoesNotHideOtherAccounts()
    {
        var r = PathRedactor.ForUser(@"C:\Users\al", @"C:\Users\Documents", null, [@"C:\Users\AppData\Local\Temp"], PathRules.Windows);
        r.Redact(@"'C:\Users\bob\x'").Should().Be(@"'C:\Users\bob\x'");
        r.Redact(@"'C:\Users\Documents\x'").Should().Be(@"'{Documents}\x'");
    }

    [Fact]
    public void Replacements_CannotBeChanged()
    {
        var r = Unix();
        var list = r.Replacements;
        list.Should().NotBeAssignableTo<PathReplacement[]>();
        ((ICollection<PathReplacement>)list).IsReadOnly.Should().BeTrue();
        FluentActions.Invoking(() => ((IList<PathReplacement>)list)[0] = new("/", "x")).Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void DescribeShort_NegativeLength_Throws() =>
        FluentActions.Invoking(() => Unix().DescribeShort(new IOException("x"), -1)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void ProfileAliases_ShortFormOfTheTempFolder_IsAnAlias()
    {
        var aliases = PathRedactor.ProfileAliases(@"C:\Users\John Smith", @"C:\Users\John Smith",
            [@"C:\Users\JOHNSM~1\AppData\Local\Temp", @"C:\Users\JOHNSM~1\AppData\Local\Temp\", null], PathRules.Windows);
        aliases.Should().Equal(@"C:\Users\JOHNSM~1");
    }

    [Fact]
    public void ProfileAliases_TempNotBelowAProfile_GivesNoAlias() =>
        PathRedactor.ProfileAliases(@"C:\Users\al", null, [@"D:\Temp", @"D:\Temp\", "", @"C:\AppData\Local\Temp"], PathRules.Windows)
            .Should().BeEmpty();

    [Fact]
    public void ProfileAliases_SameAsTheProfile_GivesNoDuplicate() =>
        PathRedactor.ProfileAliases(@"C:\Users\al", @"c:\users\AL\",
            [@"C:\Users\al\AppData\Local\Temp", @"C:/Users/al/AppData/Local/Temp/"], PathRules.Windows)
            .Should().BeEmpty();

    [Fact]
    public void ProfileAliases_RawUserProfileVariableThatDiffers_IsAnAlias() =>
        PathRedactor.ProfileAliases(@"C:\Users\John Smith", @"C:\Users\JOHNSM~1",
            [@"C:\Users\JOHNSM~1\AppData\Local\Temp"], PathRules.Windows)
            .Should().Equal(@"C:\Users\JOHNSM~1");

    [Fact]
    public void ProfileAliases_OtherRules_GiveNothing()
    {
        PathRedactor.ProfileAliases("/home/al", "/home/AL", ["/home/AL/AppData/Local/Temp"], PathRules.Unix).Should().BeEmpty();
        PathRedactor.ProfileAliases("/Users/al", "/Users/x", ["/Users/x/AppData/Local/Temp"], PathRules.MacOS).Should().BeEmpty();
    }

    /// <summary>
    /// A short form is marked as a second name of the profile, and the profile and the Documents folder are not
    /// (GitHub issue 221): code that resolves a hidden folder through the file system needs to know which entry the
    /// redactor could not prove. The mark stays when a redactor gets more folders.
    /// </summary>
    [Fact]
    public void ForUser_Windows_MarksOnlyTheShortFormAsAProfileAlias()
    {
        var r = PathRedactor.ForUser(@"C:\Users\bob", @"D:\Documents", @"C:\Users\AL~1", [], PathRules.Windows);

        r.Replacements.Should().BeEquivalentTo(
        [
            new PathReplacement(@"C:\Users\bob", "%USERPROFILE%"),
            new PathReplacement(@"C:\Users\AL~1", "%USERPROFILE%", IsProfileAlias: true),
            new PathReplacement(@"D:\Documents", "{Documents}"),
        ]);
        r.With([new PathReplacement(@"E:\Mods", "Mods")]).Replacements
            .Should().ContainSingle(x => x.IsProfileAlias).Which.Path.Should().Be(@"C:\Users\AL~1");
        // The text of the short form is still hidden.
        r.Redact(@"C:\Users\AL~1\Mods").Should().Be(@"%USERPROFILE%\Mods");
    }

    [Fact]
    public void ForUser_Windows_ShortFormOfTheProfile_ShowsAsTheProfile()
    {
        var r = PathRedactor.ForUser(@"C:\Users\John Smith", @"C:\Users\JOHNSM~1\Documents", null,
            [@"C:\Users\JOHNSM~1\AppData\Local\Temp"], PathRules.Windows);
        r.Redact(@"kept at C:\Users\JOHNSM~1\AppData\Local\Temp\tmpX.tmp.")
            .Should().Be(@"kept at %USERPROFILE%\AppData\Local\Temp\tmpX.tmp.");
        r.Redact(@"'C:\Users\John Smith\Mods'").Should().Be(@"'%USERPROFILE%\Mods'");
        // The Documents folder is below the short form, so it does not get a token of its own.
        r.Replacements.Should().NotContain(x => x.Replacement == "{Documents}");
    }

    [Theory]
    [InlineData("/home/al!", "~!")]
    [InlineData("/home/al?", "~?")]
    [InlineData("x=/home/al=y", "x=~=y")]
    [InlineData("\u201C/home/al\u201D", "\u201C~\u201D")]
    [InlineData("\u201E/home/al\u201C", "\u201E~\u201C")]
    [InlineData("\u00AB/home/al\u00BB", "\u00AB~\u00BB")]
    [InlineData("(see /home/al.)", "(see ~.)")]
    [InlineData("/home/al.", "~.")]
    [InlineData("/home/al. Next", "~. Next")]
    public void Redact_EndsAtAnyCharacterThatIsNotANameCharacter(string text, string expected) =>
        Unix().Redact(text).Should().Be(expected);

    [Fact]
    public void Redact_Windows_ShowsTheProfileAsUserProfileVariable()
    {
        Windows().Redact(@"The complete saved package was kept at C:\Users\al\AppData\Local\Temp\tmpX.tmp.")
            .Should().Be(@"The complete saved package was kept at %USERPROFILE%\AppData\Local\Temp\tmpX.tmp.");
        new PathRedactor("/Users/al", null, PathRules.MacOS).Redact("'/Users/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void Redact_NullAndEmpty() => Unix().Redact(null).Should().BeEmpty();
}
