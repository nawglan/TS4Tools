using AwesomeAssertions;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Every line that the CLI writes to stderr goes through one redacting writer, so a new error line cannot show the
/// account name by accident (GitHub issue 191). No legacy equivalent: s4pe has no CLI.
/// </summary>
public class RedactingStderrTests
{
    /// <summary>A profile folder that the tests hide, under rules that do not depend on the system.</summary>
    private static readonly PathRedactor Redactor = new("/home/al", "/data/docs", PathRules.Unix);

    private static (RedactingTextWriter Writer, StringWriter Inner) Create(bool ownsInner = false)
    {
        var inner = new StringWriter { NewLine = "\n" };
        return (new RedactingTextWriter(inner, Redactor, ownsInner), inner);
    }

    [Fact]
    public void CompleteLine_IsRedactedAndWrittenAtOnce()
    {
        var (w, inner) = Create();

        w.WriteLine("error: '/home/al/Mods/a.package' not found");

        inner.ToString().Should().Be("error: '~/Mods/a.package' not found\n");
    }

    [Fact]
    public void PathSplitOverTwoWrites_IsRedacted()
    {
        var (w, inner) = Create();

        w.Write("error: '/home/a");
        inner.ToString().Should().BeEmpty("a line without a terminator stays in the buffer");
        w.Write("l/x'");
        w.WriteLine();

        inner.ToString().Should().Be("error: '~/x'\n");
    }

    [Theory]
    [InlineData("a /home/al\n", "a ~\n")]
    [InlineData("a /home/al\r\n", "a ~\r\n")]
    [InlineData("a /home/al\rb /home/al\r", "a ~\rb ~\r")]
    [InlineData("a /home/al\n\nb /home/al\r\n", "a ~\n\nb ~\r\n")]
    public void LineTerminators_EndALineAndPassUnchanged(string text, string expected)
    {
        var (w, inner) = Create();

        w.Write(text);

        inner.ToString().Should().Be(expected);
    }

    [Fact]
    public void CarriageReturnAndLineFeedInTwoWrites_PassUnchanged()
    {
        var (w, inner) = Create();

        w.Write("scan: /home/al\r");
        w.Write("\n");

        inner.ToString().Should().Be("scan: ~\r\n");
    }

    [Fact]
    public void WriteLine_UsesTheNewLineOfTheInnerWriter()
    {
        var inner = new StringWriter { NewLine = "\r\n" };
        var w = new RedactingTextWriter(inner, Redactor, ownsInner: false);

        w.WriteLine("/home/al/x");

        w.NewLine.Should().Be("\r\n");
        inner.ToString().Should().Be("~/x\r\n");
    }

    public enum Ending { Flush, FlushAsync, Dispose, DisposeAsync }

    [Theory]
    [InlineData(Ending.Flush)]
    [InlineData(Ending.FlushAsync)]
    [InlineData(Ending.Dispose)]
    [InlineData(Ending.DisposeAsync)]
    public async Task PartialLine_IsWrittenRedacted_OnFlushAndDispose(Ending ending)
    {
        var (w, inner) = Create();
        w.Write("error: /home/al/x");

        switch (ending)
        {
            case Ending.Flush: w.Flush(); break;
            case Ending.FlushAsync: await w.FlushAsync(TestContext.Current.CancellationToken); break;
            case Ending.Dispose: w.Dispose(); break;
            case Ending.DisposeAsync: await w.DisposeAsync(); break;
        }

        inner.ToString().Should().Be("error: ~/x");
    }

    [Fact]
    public void Flush_WritesThePartialLineOnce()
    {
        var (w, inner) = Create();
        w.Write("a /home/al");

        w.Flush();
        w.Flush();
        w.Dispose();

        inner.ToString().Should().Be("a ~");
    }

    [Fact]
    public void RedactedText_IsWrittenUnchanged()
    {
        var (w, inner) = Create();

        // Some callers redact the text of an exception first. The tokens of that pass stay as they are.
        w.WriteLine("'~/Mods/a.package' '{Documents}/x'");

        inner.ToString().Should().Be("'~/Mods/a.package' '{Documents}/x'\n");
    }

    [Fact]
    public async Task EveryWriteOverload_GoesThroughTheRedaction()
    {
        var (w, inner) = Create();
        var ct = TestContext.Current.CancellationToken;

        foreach (char c in "1 /home/al\n") w.Write(c);
        w.Write("2 /home/al\n".ToCharArray(), 0, 11);
        w.Write("3 /home/al\n".ToCharArray());
        w.Write("4 /home/al\n".AsSpan());
        w.Write(new StringBuilder("5 /home/al\n"));
        w.Write("{0} {1}\n", 6, "/home/al");
        w.WriteLine("7 /home/al".AsSpan());
        w.WriteLine(new StringBuilder("8 /home/al"));
        w.WriteLine((object)"9 /home/al");
        await w.WriteAsync("10 /home/al\n");
        await w.WriteAsync('\n');
        await w.WriteAsync("11 /home/al\n".AsMemory(), ct);
        await w.WriteLineAsync("12 /home/al");
        await w.WriteLineAsync("13 /home/al".AsMemory(), ct);
        await w.WriteLineAsync("14 /home/al".ToCharArray());
        await w.WriteLineAsync();
        w.WriteLine("15 /home/al".ToCharArray());
        await w.WriteLineAsync(new StringBuilder("16 /home/al"), ct);

        inner.ToString().Split('\n').Where(l => l.Length > 0)
            .Should().Equal(Enumerable.Range(1, 16).Select(i => $"{i} ~"));
    }

    [Fact]
    public void WriteLineOverloads_WriteTheValueAndTheLineEnding()
    {
        var (w, inner) = Create();

        w.Write("a /home/al ");
        w.WriteLine('x');
        w.Write("b /home/al ");
        w.WriteLine(42);
        w.Write("c /home/al ");
        w.WriteLine(true);
        w.Write("d /home/al ");
        w.WriteLine(7UL);
        w.WriteLine((char[]?)null);
        w.WriteLine((StringBuilder?)null);

        inner.ToString().Should().Be("a ~ x\nb ~ 42\nc ~ True\nd ~ 7\n\n\n");
    }

    [Fact]
    public void ManyThreads_LinesOfEveryOverloadStayWhole()
    {
        var (w, inner) = Create();
        const int threads = 16, lines = 4000;

        Parallel.For(0, threads, t =>
        {
            for (int i = 0; i < lines; i++)
            {
                switch (i % 4)
                {
                    case 0: w.WriteLine(new StringBuilder($"sb{t} /home/al/{i}")); break;
                    case 1: w.WriteLine($"ca{t} /home/al/{i}".ToCharArray()); break;
                    case 2: w.WriteLine(1000000 + t * 10000 + i); break;
                    default: w.WriteLine((char)('A' + t)); break;
                }
            }
        });

        var written = inner.ToString().Split('\n');
        written[^1].Should().BeEmpty("the text ends with a line ending");
        var all = written[..^1];
        all.Should().HaveCount(threads * lines);
        all.Should().AllSatisfy(l => l.Should().MatchRegex(@"^(sb\d+ ~/\d+|ca\d+ ~/\d+|\d+|[A-P])$"));
        all.Count(l => l.StartsWith("sb", StringComparison.Ordinal)).Should().Be(threads * lines / 4);
        all.Count(l => l.StartsWith("ca", StringComparison.Ordinal)).Should().Be(threads * lines / 4);
        all.Count(l => l.Length == 1).Should().Be(threads * lines / 4);
    }

    [Fact]
    public void ManyThreads_LinesStayWhole()
    {
        var (w, inner) = Create();
        const int threads = 8, lines = 500;

        Parallel.For(0, threads, t =>
        {
            for (int i = 0; i < lines; i++)
            {
                if (i % 2 == 0) w.WriteLine($"t{t} /home/al/{i}");
                else w.WriteLine("t{0} /home/al/{1}", t, i);
            }
        });

        var written = inner.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        written.Should().HaveCount(threads * lines);
        written.Should().AllSatisfy(l => l.Should().MatchRegex(@"^t\d ~/\d+$"));
    }

    [Fact]
    public void LongLineWithoutTerminator_IsKeptWholeAndRedactedOnFlush()
    {
        // No cap: the buffer never cuts a line, so a path at the end of a long line is still hidden.
        var (w, inner) = Create();
        string filler = new('x', 1 << 20);

        w.Write(filler);
        w.Write(" /home/al");
        w.Flush();

        inner.ToString().Should().Be(filler + " ~");
    }

    [Fact]
    public void Properties_FollowTheInnerWriter()
    {
        var inner = new StreamWriter(new MemoryStream(), new UTF8Encoding(false)) { NewLine = "\r\n" };
        var w = new RedactingTextWriter(inner, Redactor, ownsInner: true);

        w.Encoding.Should().BeSameAs(inner.Encoding);
        w.NewLine.Should().Be("\r\n");
        w.FormatProvider.Should().BeSameAs(inner.FormatProvider);
        w.Redactor.Should().BeSameAs(Redactor);
        w.Dispose();
    }

    [Fact]
    public void Dispose_WithoutOwnership_LeavesTheInnerWriterOpen()
    {
        var (w, inner) = Create(ownsInner: false);
        w.Write("a /home/al");

        w.Dispose();
        inner.Write("|b");

        inner.ToString().Should().Be("a ~|b");
    }

    [Fact]
    public async Task Dispose_WithOwnership_ClosesTheInnerWriter()
    {
        var stream = new MemoryStream();
        var inner = new StreamWriter(stream, new UTF8Encoding(false));
        var w = new RedactingTextWriter(inner, Redactor, ownsInner: true);
        w.Write("a /home/al");

        await w.DisposeAsync();

        stream.ToArray().Should().Equal(Encoding.UTF8.GetBytes("a ~"));
        FluentActions.Invoking(() => inner.Write('x')).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Context_ErrWrittenDirectly_HidesTheProfile()
    {
        // GitHub issue 191: a new line written to context.Err directly, not through Warn, must not show the account.
        using var scratch = new Scratch();
        string profile = scratch.PathOf("MARKER_ACCOUNT");
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var context = CliApp.CreateContext(stdout, stderr, redactor, TestContext.Current.CancellationToken);
        context.Err.WriteLine($"error: {Path.Combine(profile, "a.package")}: failed");
        context.Out.WriteLine(Path.Combine(profile, "a.package"));
        context.Err.Flush();

        string sep = Path.DirectorySeparatorChar.ToString();
        stderr.ToString().Should().Be($"error: {PathRules.Current.ProfileToken}{sep}a.package: failed{Environment.NewLine}");
        stdout.ToString().Should().Be(Path.Combine(profile, "a.package") + Environment.NewLine,
            "normal output is not redacted: scripts read it");
    }

    [Fact]
    public void Context_StderrIsAlreadyRedactingWithTheSameRedactor_IsNotWrappedAgain()
    {
        var (w, _) = Create();

        CliApp.CreateContext(TextWriter.Null, w, Redactor, default).Err.Should().BeSameAs(w);
        CliApp.CreateContext(TextWriter.Null, w, PathRedactor.None, default).Err.Should().NotBeSameAs(w);
    }

    [Fact]
    public async Task RunAsync_UsageErrorAndHelpGoThroughTheWriter()
    {
        // The usage error no longer redacts its own text: the writer does it.
        var run = await CliRunner.RunAsync(Redactor, "/home/al/a.package");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Be($"error: unknown command '~/a.package'{Environment.NewLine}Run 'ts4tools --help' for usage.{Environment.NewLine}");
        run.Out.Should().BeEmpty();
    }

    [Fact]
    public void RedactorFallbackWarning_None_GivesNullAndWritesNothing()
    {
        CliApp.RedactorFallbackWarning(PathRedactorFallback.None).Should().BeNull();
        var writer = new StringWriter();

        CliApp.WriteRedactorFallbackWarning(writer, PathRedactorFallback.None);

        writer.ToString().Should().BeEmpty();
    }

    [Fact]
    public void WriteRedactorFallbackWarning_HidesNothing_WritesOneWarningLine() =>
        AssertOneWarningLine(PathRedactorFallback.HidesNothing);

    [Fact]
    public void WriteRedactorFallbackWarning_ProfileOnly_WritesOneWarningLine() =>
        AssertOneWarningLine(PathRedactorFallback.ProfileOnly);

    private static void AssertOneWarningLine(PathRedactorFallback fallback)
    {
        var writer = new StringWriter();

        CliApp.WriteRedactorFallbackWarning(writer, fallback);

        var text = writer.ToString();
        // CHANGELOG.md tells scripts that the line starts with "warning: this run".
        text.Should().StartWith("warning: this run ").And.EndWith(Environment.NewLine);
        text.TrimEnd().Should().NotContain("\n");
        // Each text ends with the request to report the warning.
        text.TrimEnd().Should().EndWith("Report this warning in an issue of the project, because it shows a defect in the tool.");
    }

    [Fact]
    public void RedactorFallbackWarning_EveryLevelButNone_GivesAWarningLine()
    {
        // PathRedactorFallback is internal, so a [Theory] cannot take it as a parameter.
        foreach (var fallback in Enum.GetValues<PathRedactorFallback>())
        {
            if (fallback == PathRedactorFallback.None)
                CliApp.RedactorFallbackWarning(fallback).Should().BeNull();
            else
                AssertOneWarningLine(fallback);
        }
    }

    [Fact]
    public void RedactorFallbackWarning_LevelWithoutItsOwnText_GivesTheGeneralWarning() =>
        CliApp.RedactorFallbackWarning((PathRedactorFallback)99).Should().StartWith("this run can show the user profile folder");

    [Fact]
    public void RedactorFallbackWarning_TheTwoLevelsHaveDifferentText() =>
        CliApp.RedactorFallbackWarning(PathRedactorFallback.HidesNothing)
            .Should().NotBe(CliApp.RedactorFallbackWarning(PathRedactorFallback.ProfileOnly));

    [Fact]
    public void WriteRedactorFallbackWarning_WriterThrowsIOException_DoesNotThrow() =>
        FluentActions.Invoking(() => CliApp.WriteRedactorFallbackWarning(new ThrowingWriter(), PathRedactorFallback.HidesNothing))
            .Should().NotThrow();

    private sealed class ThrowingWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => throw new IOException("closed");

        public override void Write(string? value) => throw new IOException("closed");

        public override void WriteLine(string? value) => throw new IOException("closed");
    }
}
