using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// The failures inside the fakes of this folder that the product code can hide from a test.
/// </summary>
/// <remarks>
/// <para>
/// A fake runs the hook of a test (for example <see cref="FakeDialogService.WhileCommitPromptIsShown"/>) inside a
/// command of the view model. An exception of the hook goes up through the command, and the command turns it into
/// a status message. The test does not see it: an assertion that failed inside the hook did not fail the test
/// (issue #232).
/// </para>
/// <para>
/// So each fake runs its hooks through this class. It records the exception and throws it again, so the product
/// code behaves as before. <see cref="FailsOnFakeFailureAttribute"/> then fails the test that the record belongs to.
/// </para>
/// <para>
/// Each record holds the test that ran when the hook failed (<see cref="TestContext.Current"/>). A test reports its
/// own records, the records of each test that ended, and the records from outside a test
/// (<see cref="ThrowIfAnyToReportBy"/>). It leaves the records of another test that still runs, so tests that run
/// at the same time do not take the failures of each other. Do not narrow this to the own records of the test: a
/// hook can fail after its test ended, and then only a later test can report the failure.
/// </para>
/// </remarks>
internal static class FakeFailures
{
    private static readonly Lock Gate = new();
    private static readonly List<FakeFailure> Recorded = [];

    /// <summary>The unique ID of each test that ended.</summary>
    private static readonly HashSet<string> EndedTests = [];

    /// <summary>The exceptions that <see cref="OnPurpose{T}"/> marked. The table does not keep them alive.</summary>
    private static readonly ConditionalWeakTable<Exception, object> MarkedOnPurpose = [];

    /// <summary>
    /// Marks <paramref name="error"/> as an exception that a hook throws on purpose, and returns it: the test is
    /// about a dialog that fails. A marked exception is never recorded. A hook writes
    /// <c>throw FakeFailures.OnPurpose(new IOException(...))</c>.
    /// </summary>
    /// <remarks>
    /// Only a hook with <see cref="FakeFailureScope.EveryException"/> needs it. Any exception type can have the mark,
    /// so that a test can make a dialog fail with the type that the product code handles.
    /// </remarks>
    public static T OnPurpose<T>(T error) where T : Exception
    {
        MarkedOnPurpose.AddOrUpdate(error, MarkedOnPurpose);
        return error;
    }

    /// <summary>
    /// Records <paramref name="error"/> for the test that runs now, and returns it, so that a fake can write
    /// <c>throw FakeFailures.Record(...)</c>.
    /// </summary>
    /// <param name="source">The hook or the method of the fake, for the failure text.</param>
    /// <param name="error">The exception that the fake throws into the product code.</param>
    public static Exception Record(string source, Exception error)
    {
        var test = TestContext.Current.Test;
        RecordFor(test?.UniqueID, test?.TestDisplayName, source, error);
        return error;
    }

    /// <summary>
    /// Records <paramref name="error"/> for the test with <paramref name="testId"/>. A null
    /// <paramref name="testId"/> is a failure outside a test.
    /// </summary>
    internal static void RecordFor(string? testId, string? testName, string source, Exception error)
    {
        lock (Gate) Recorded.Add(new FakeFailure(testId, testName, source, error));
    }

    /// <summary>
    /// Awaits <paramref name="hook"/>. An exception that <paramref name="scope"/> covers is recorded. Every exception
    /// is thrown again.
    /// </summary>
    /// <param name="source">The name of the hook, for the failure text.</param>
    /// <param name="hook">The hook of the test.</param>
    /// <param name="scope">Which exceptions are failures of the test.</param>
    public static async Task RunAsync(string source, Func<Task> hook, FakeFailureScope scope = FakeFailureScope.EveryException)
    {
        try
        {
            await hook();
        }
        catch (Exception ex) when (RecordIfCovered(source, ex, scope))
        {
            throw; // never reached: the filter records and returns false, so the stack of the hook stays intact
        }
    }

    /// <summary>The form of <see cref="RunAsync(string, Func{Task}, FakeFailureScope)"/> for a hook with a result.</summary>
    public static async Task<T> RunAsync<T>(string source, Func<Task<T>> hook, FakeFailureScope scope = FakeFailureScope.EveryException)
    {
        try
        {
            return await hook();
        }
        catch (Exception ex) when (RecordIfCovered(source, ex, scope))
        {
            throw; // never reached, see above
        }
    }

    /// <summary>The form of <see cref="RunAsync(string, Func{Task}, FakeFailureScope)"/> for a hook that does not await.</summary>
    public static void Run(string source, Action hook, FakeFailureScope scope = FakeFailureScope.EveryException)
    {
        try
        {
            hook();
        }
        catch (Exception ex) when (RecordIfCovered(source, ex, scope))
        {
            throw; // never reached, see above
        }
    }

    /// <summary>The form of <see cref="Run(string, Action, FakeFailureScope)"/> for a hook with a result.</summary>
    public static T Run<T>(string source, Func<T> hook, FakeFailureScope scope = FakeFailureScope.EveryException)
    {
        try
        {
            return hook();
        }
        catch (Exception ex) when (RecordIfCovered(source, ex, scope))
        {
            throw; // never reached, see above
        }
    }

    /// <summary>Records <paramref name="error"/> if <paramref name="scope"/> covers it. Always returns false.</summary>
    private static bool RecordIfCovered(string source, Exception error, FakeFailureScope scope)
    {
        if (MarkedOnPurpose.TryGetValue(error, out _)) return false;
        if (scope == FakeFailureScope.EveryException || IsAssertionFailure(error)) Record(source, error);
        return false;
    }

    /// <summary>
    /// Whether <paramref name="error"/> is a failed assertion, alone or inside an <see cref="AggregateException"/>.
    /// The assertions of xUnit and of AwesomeAssertions both throw an <see cref="IAssertionException"/>.
    /// </summary>
    private static bool IsAssertionFailure(Exception error) => error switch
    {
        IAssertionException => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsAssertionFailure),
        _ => false,
    };

    /// <summary>
    /// Fails if a failure is recorded that the test with <paramref name="testId"/> must report, and removes those
    /// records. They are the records of that test, the records of a test that ended, and the records from outside
    /// a test. The records of another test that still runs stay.
    /// </summary>
    /// <param name="testId">The unique ID of the test.</param>
    /// <exception cref="FakeFailureException">Such a failure was recorded.</exception>
    public static void ThrowIfAnyToReportBy(string testId) => Throw(testId, Take(failure =>
        failure.TestId == null || failure.TestId == testId || EndedTests.Contains(failure.TestId)));

    /// <summary>
    /// Fails if a failure is recorded for the test with <paramref name="testId"/>, and removes those records only.
    /// For a test that looks at the failures that it made itself: it must not take a failure of an earlier test
    /// away from the report of <see cref="ThrowIfAnyToReportBy"/>.
    /// </summary>
    /// <exception cref="FakeFailureException">Such a failure was recorded.</exception>
    internal static void ThrowIfAnyRecordedBy(string testId) => Throw(testId, Take(failure => failure.TestId == testId));

    /// <summary>
    /// Says that the test with <paramref name="testId"/> ended. A failure that is recorded for it from now on is
    /// reported by the next test (see <see cref="ThrowIfAnyToReportBy"/>).
    /// </summary>
    public static void EndTest(string testId)
    {
        lock (Gate) EndedTests.Add(testId);
    }

    /// <summary>Fails if any failure is still recorded, and removes the records. For the end of the test run.</summary>
    /// <exception cref="FakeFailureException">A failure was recorded.</exception>
    public static void ThrowIfAnyLeft() => Throw(reportingTestId: null, Take(_ => true));

    /// <summary>
    /// Removes the records that <paramref name="wanted"/> selects and returns them, oldest first, each with the
    /// answer to: did its test end before now?
    /// </summary>
    private static List<(FakeFailure Failure, bool TestEnded)> Take(Predicate<FakeFailure> wanted)
    {
        lock (Gate)
        {
            var taken = Recorded.FindAll(wanted)
                .ConvertAll(failure => (failure, failure.TestId != null && EndedTests.Contains(failure.TestId)));
            Recorded.RemoveAll(wanted);
            return taken;
        }
    }

    /// <summary>
    /// Throws for <paramref name="failures"/>, if there is one. The text gives each failure with the stack of the
    /// place where it was thrown. For a failure that is not of the test that reports it, the text names the test
    /// that it belongs to, or says that it came from outside a test: the reporter did not cause it.
    /// </summary>
    /// <param name="reportingTestId">The unique ID of the test that reports, or null at the end of the run.</param>
    /// <param name="failures">The failures, each with the answer to: did its test end?</param>
    private static void Throw(string? reportingTestId, List<(FakeFailure Failure, bool TestEnded)> failures)
    {
        if (failures.Count == 0) return;

        var text = new StringBuilder()
            .Append(failures.Count == 1 ? "A hook of a fake failed" : $"{failures.Count} hooks of a fake failed")
            .AppendLine(" inside the product code, which caught the exception:");
        foreach (var (failure, testEnded) in failures)
        {
            text.AppendLine().Append(failure.Source);
            if (failure.TestId == null)
            {
                text.Append(" (recorded outside a test)");
            }
            else if (testEnded)
            {
                text.Append(" (recorded for the test ").Append(failure.TestName)
                    .Append(" after it ended: in the cleanup of its class, or in work that it left running)");
            }
            else if (failure.TestId != reportingTestId)
            {
                text.Append(" (recorded for the test ").Append(failure.TestName).Append(')');
            }
            text.Append(": ").AppendLine(failure.Error.ToString());
        }
        throw new FakeFailureException(text.ToString());
    }

    /// <summary>One recorded failure.</summary>
    /// <param name="TestId">The unique ID of the test that ran, or null outside a test.</param>
    /// <param name="TestName">The display name of that test, for the failure text.</param>
    /// <param name="Source">The hook or the method of the fake.</param>
    /// <param name="Error">The exception.</param>
    private sealed record FakeFailure(string? TestId, string? TestName, string Source, Exception Error);
}

/// <summary>Which exceptions of a hook count as a failure of the test.</summary>
internal enum FakeFailureScope
{
    /// <summary>
    /// Every exception but one that <see cref="FakeFailures.OnPurpose{T}"/> marked. For the hooks of the dialogs: a
    /// test that makes a dialog fail on purpose says so with that mark.
    /// </summary>
    EveryException,

    /// <summary>
    /// Only a failed assertion. For a hook that a test also uses to make a call fail on purpose, for example a read
    /// of a file that throws an <see cref="IOException"/>.
    /// </summary>
    AssertionsOnly,
}

/// <summary>
/// A hook of a fake failed inside the product code (see <see cref="FakeFailures"/>).
/// </summary>
internal sealed class FakeFailureException(string message) : XunitException(message);

/// <summary>
/// Fails a test when a hook of a fake failed while the test ran (see <see cref="FakeFailures"/>). It is on the
/// assembly, so it holds for every test with no code in the test.
/// </summary>
/// <remarks>
/// <para>
/// xUnit calls <see cref="After"/> before it disposes the test class. A hook can fail later than that: in the
/// cleanup of the class, where the product code also catches the exception, or in work that the test left running.
/// The next test then reports the failure after it ran, and the text names the test that the failure belongs to.
/// After the last test of a run, <see cref="FakeFailuresAtTheEndOfTheRun"/> reports it.
/// </para>
/// <para>
/// The check is in <see cref="After"/> only, on purpose. When <c>Before</c> of an attribute throws, xUnit does not
/// call its <see cref="After"/>, but it still disposes the test class. A check in <c>Before</c> then left a test
/// that never ended, and no later test reported a failure of its cleanup.
/// </para>
/// <para>
/// xUnit also calls no <see cref="After"/> for a test whose constructor threw. Such a test never ends for
/// <see cref="FakeFailures"/>: its records stay until the end of the run, and the fixture reports them with the
/// name of the test.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class FailsOnFakeFailureAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        try
        {
            FakeFailures.ThrowIfAnyToReportBy(test.UniqueID);
        }
        finally
        {
            FakeFailures.EndTest(test.UniqueID);
        }
    }
}

/// <summary>
/// An assembly fixture: xUnit disposes it after the last test of the run. It reports a failure that a hook of a fake
/// recorded after the last test ended (see <see cref="FailsOnFakeFailureAttribute"/>).
/// </summary>
/// <remarks>
/// The test runner prints an exception of this method as "Test Assembly Cleanup Failure". It does not count it as a
/// failed test, and the run still passes. No later test exists that can report the failure, so the printed text is
/// what there is.
/// </remarks>
public sealed class FakeFailuresAtTheEndOfTheRun : IDisposable
{
    public void Dispose() => FakeFailures.ThrowIfAnyLeft();
}
