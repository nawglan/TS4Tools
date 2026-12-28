using AwesomeAssertions;
using TS4Tools.Package;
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
        var r = PathRedactor.ForUser(@"C:\Users\al", @"C:\Users\Documents", null, [@"C:\Users\AppData\Local\Temp"], PathRules.Windows, NoLinks);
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
        var r = PathRedactor.ForUser(@"C:\Users\bob", @"D:\Documents", @"C:\Users\AL~1", [], PathRules.Windows, NoLinks);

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
            [@"C:\Users\JOHNSM~1\AppData\Local\Temp"], PathRules.Windows, NoLinks);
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

    [Theory]
    [InlineData("'/home/jose\u0301/x'")]
    [InlineData("'/home/jose\u0301'")]
    [InlineData("/home/jose\u0301")]
    [InlineData("'/home/jose\u0903/x'")]
    [InlineData("'/home/jose\u20DD/x'")]
    [InlineData("'/home/jose.\u0301/x'")]
    // Above U+FFFF, two char values in the text: a variation selector (Mn), a musical mark (Mc) and a letter.
    [InlineData("'/home/jose\U000E0100/x'")]
    [InlineData("'/home/jose\U0001D165/x'")]
    [InlineData("'/home/jose\U00020BB7/x'")]
    [InlineData("'/home/jose.\U00020BB7/x'")]
    public void Redact_CombiningMarkAfterTheFolder_IsPartOfTheName(string text)
    {
        // /home/jose\u0301 is the folder of another account (josé in decomposed form), not the profile /home/jose
        // with an accent after it. A non-spacing (Mn), a spacing (Mc) and an enclosing (Me) mark count.
        Unix("/home/jose").Redact(text).Should().Be(text);
        new PathRedactor(@"C:\Users\jose", null, PathRules.Windows).Redact(text.Replace("/home/", @"C:\Users\"))
            .Should().Be(text.Replace("/home/", @"C:\Users\"));
    }

    [Theory]
    [InlineData("\U00020BB7/home/jose/x")]
    [InlineData("x\U000E0100/home/jose/x")]
    public void Redact_NameCharacterAboveTheBmpBeforeTheFolder_DoesNotMatch(string text) =>
        // The folder /home/jose below a folder whose name ends in a letter or a mark above U+FFFF, not the profile.
        Unix("/home/jose").Redact(text).Should().Be(text);

    [Theory]
    [InlineData("'/home/jose\U0001F600/x'", "'~\U0001F600/x'")]
    [InlineData("\U0001F600/home/jose/x", "\U0001F600~/x")]
    public void Redact_SymbolAboveTheBmp_IsABoundary(string text, string expected) =>
        // An emoji is a symbol, not a letter or a mark.
        Unix("/home/jose").Redact(text).Should().Be(expected);

    [Fact]
    public void Redact_SurrogateWithoutItsPair_IsABoundary()
    {
        // Built at run time: an attribute argument cannot hold a surrogate without its pair.
        string high = ((char)0xD83D).ToString(), low = ((char)0xDE00).ToString();
        Unix("/home/jose").Redact("/home/jose" + high + "/x").Should().Be("~" + high + "/x");
        Unix("/home/jose").Redact(low + "/home/jose/x").Should().Be(low + "~/x");
    }

    [Fact]
    public void Redact_CombiningMarkInsideTheFolder_StillMatches() =>
        Unix("/home/jose\u0301").Redact("'/home/jose\u0301/x'").Should().Be("'~/x'");

    /// <summary>A resolver that finds no link.</summary>
    private static string? NoLinks(string path) => null;

    /// <summary>A resolver that gives <paramref name="to"/> for <paramref name="from"/> and nothing for any other path.</summary>
    private static Func<string, string?> Link(string from, string to) => path => path == from ? to : null;

    [Fact]
    public void ForUser_ProfileThroughALink_HidesTheResolvedForm()
    {
        // Fedora Silverblue: /home is a link to /var/home, so .NET can write either form into a message.
        var r = PathRedactor.ForUser("/home/al", null, null, [], PathRules.Unix, Link("/home/al", "/var/home/al"));

        r.Redact("'/var/home/al/Mods/x' '/home/al/y'").Should().Be("'~/Mods/x' '~/y'");
        r.Replacements.Should().BeEquivalentTo(
            [new PathReplacement("/home/al", "~"), new PathReplacement("/var/home/al", "~")]);
    }

    [Fact]
    public void ForUser_MacOS_ProfileBelowVar_HidesThePrivateVarForm()
    {
        var r = PathRedactor.ForUser("/var/users/al", null, null, [], PathRules.MacOS,
            Link("/var/users/al", "/private/var/users/al"));

        r.Redact("'/private/var/users/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void ForUser_Windows_ProfileThroughAJunction_HidesTheResolvedForm()
    {
        var r = PathRedactor.ForUser(@"C:\Users\al", null, null, [], PathRules.Windows, Link(@"C:\Users\al", @"D:\Profiles\al"));

        r.Redact(@"'D:\Profiles\al\Mods'").Should().Be(@"'%USERPROFILE%\Mods'");
    }

    [Theory]
    [InlineData("/home/al/Documents", "/var/home/al/Documents")]
    [InlineData("/var/home/al/Documents", null)]
    public void ForUser_DocumentsBelowTheResolvedProfile_GetsNoDocumentsEntry(string documents, string? resolvedDocuments)
    {
        string? Resolve(string path) => path == "/home/al" ? "/var/home/al" : path == documents ? resolvedDocuments : null;
        var r = PathRedactor.ForUser("/home/al", documents, null, [], PathRules.Unix, Resolve);

        r.Replacements.Should().NotContain(x => x.Replacement == PathRedactor.DocumentsToken);
        r.Redact($"'{documents}/x'").Should().Be("'~/Documents/x'");
    }

    [Fact]
    public void ForUser_DocumentsOutsideTheProfileThroughALink_HidesBothForms()
    {
        var r = PathRedactor.ForUser("/home/al", "/data/docs", null, [], PathRules.Unix, Link("/data/docs", "/mnt/data/docs"));

        r.Redact("'/data/docs/x' '/mnt/data/docs/y'").Should().Be("'{Documents}/x' '{Documents}/y'");
    }

    [Fact]
    public void ForUser_DocumentsBelowTheProfileThatLeadsOutside_HidesTheTargetAsDocuments()
    {
        // ~/Documents is a link to a folder on another disk: the file system proves that the target is the Documents
        // folder, and the target is not below the profile.
        var r = PathRedactor.ForUser("/home/al", "/home/al/Documents", null, [], PathRules.Unix,
            Link("/home/al/Documents", "/data/docs"));

        r.Redact("'/home/al/Documents/x' '/data/docs/y'").Should().Be("'~/Documents/x' '{Documents}/y'");
    }

    [Theory]
    [InlineData("/home/al")]
    [InlineData("/home/al/")]
    [InlineData("/")]
    [InlineData("")]
    [InlineData(null)]
    public void ForUser_ResolvedFormThatAddsNothing_GivesNoEntry(string? resolved)
    {
        var r = PathRedactor.ForUser("/home/al", "/data/docs", null, [], PathRules.Unix, _ => resolved);

        r.Replacements.Should().BeEquivalentTo(
            [new PathReplacement("/home/al", "~"), new PathReplacement("/data/docs", PathRedactor.DocumentsToken)]);
    }

    [Fact]
    public void ForUser_ResolvedFormThatDiffersOnlyInCase_GivesNoEntryUnderRulesWithoutCase()
    {
        var r = PathRedactor.ForUser("/Users/al", null, null, [], PathRules.MacOS, _ => "/users/AL");

        r.Replacements.Should().ContainSingle();
    }

    [Fact]
    public void ForUser_ResolverThatThrows_AddsNothingAndDoesNotThrow()
    {
        var r = PathRedactor.ForUser("/home/al", "/data/docs", null, [], PathRules.Unix,
            _ => throw new UnauthorizedAccessException("/home/al"));

        r.Replacements.Should().HaveCount(2);
        r.Redact("'/home/al/x'").Should().Be("'~/x'");
    }

    [Fact]
    public void ForUser_ResolvesOnlyTheProfileAndTheDocumentsFolder()
    {
        // A Windows short form is a name that the redactor cannot prove (GitHub issue 221): it is not resolved.
        var asked = new List<string>();
        PathRedactor.ForUser(@"C:\Users\John Smith", @"D:\Docs", @"C:\Users\JOHNSM~1", [@"C:\Users\JOHNSM~1\AppData\Local\Temp"],
            PathRules.Windows, path => { asked.Add(path); return null; });

        asked.Should().Equal(@"C:\Users\John Smith", @"D:\Docs");
    }

    [Fact]
    public void ForUser_EmptyProfileAndDocuments_AreNotResolved()
    {
        var asked = new List<string>();
        var r = PathRedactor.ForUser("", "/", null, [], PathRules.Unix, path => { asked.Add(path); return "/x"; });

        asked.Should().BeEmpty();
        r.Replacements.Should().BeEmpty();
    }

    [Theory]
    [InlineData("relative/al")]
    [InlineData("//server/share/al")]
    [InlineData(@"\\server\share\al")]
    [InlineData(@"\\?\C:\Users\al")]
    [InlineData(@"\??\UNC\server\share\al")]
    public void ResolvedFolder_NetworkDeviceOrRelativePath_ReadsNoFileSystem(string path)
    {
        // The redactor must not contact a server that the path text names. The test is on the text only.
        var canonicalizer = new PathCanonicalizer(decideCase: false);

        PathRedactor.ResolvedFolder(canonicalizer, path).Should().BeNull();
        canonicalizer.FileSystemCalls.Should().Be(0);
    }

    [Fact]
    public void ForUser_RealLink_HidesTheTargetOfTheProfile()
    {
        // The acceptance rule of GitHub issue 189 with a fake profile: the profile text goes through a real link.
        string scratch = Path.Combine(Path.GetTempPath(), "ts4tools-redactor-" + Guid.NewGuid().ToString("N"));
        try
        {
            string real = Path.Combine(scratch, "realhome");
            Directory.CreateDirectory(Path.Combine(real, "MARKER_ACCOUNT"));
            string link = Path.Combine(scratch, "homelink");
            FileSystemTestSetups.CreateFolderLinkOrSkip(link, real);
            string target = new PathCanonicalizer().Resolve(Path.Combine(real, "MARKER_ACCOUNT"));

            var r = PathRedactor.ForUser(Path.Combine(link, "MARKER_ACCOUNT"), null, null, [], PathRules.Current,
                PathRedactor.FileSystemResolver());

            string sep = Path.DirectorySeparatorChar.ToString();
            r.Redact($"'{Path.Combine(target, "x.package")}'").Should().Be($"'{PathRules.Current.ProfileToken}{sep}x.package'");
            r.Redact($"'{Path.Combine(link, "MARKER_ACCOUNT", "x.package")}'").Should().Be($"'{PathRules.Current.ProfileToken}{sep}x.package'");
        }
        finally
        {
            try { Directory.Delete(scratch, recursive: true); }
            catch (IOException) { /* best effort */ }
        }
    }
}
