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
/// The record is one list for the process. That is correct because the tests of this assembly run one at a time
/// (see TestAssembly.cs).
/// </para>
/// </remarks>
internal static class FakeFailures
{
    private static readonly Lock Gate = new();
    private static readonly List<(string Source, Exception Error)> Recorded = [];

    /// <summary>
    /// Records <paramref name="error"/> and returns it, so that a fake can write <c>throw FakeFailures.Record(...)</c>.
    /// </summary>
    /// <param name="source">The hook or the method of the fake, for the failure text.</param>
    /// <param name="error">The exception that the fake throws into the product code.</param>
    public static Exception Record(string source, Exception error)
    {
        lock (Gate) Recorded.Add((source, error));
        return error;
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
        if (error is DeliberateFailureException) return false;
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

    /// <summary>Removes the recorded failures and returns them, oldest first.</summary>
    public static IReadOnlyList<(string Source, Exception Error)> Take()
    {
        lock (Gate)
        {
            (string Source, Exception Error)[] taken = [.. Recorded];
            Recorded.Clear();
            return taken;
        }
    }

    /// <summary>
    /// Fails if a failure was recorded, and removes the record. The text gives each failure with the stack of the
    /// place where it was thrown.
    /// </summary>
    /// <exception cref="FakeFailureException">A failure was recorded.</exception>
    public static void ThrowIfAny()
    {
        var failures = Take();
        if (failures.Count == 0) return;

        var text = new StringBuilder()
            .Append(failures.Count == 1 ? "A hook of a fake failed" : $"{failures.Count} hooks of a fake failed")
            .AppendLine(" inside the product code, which caught the exception:");
        foreach (var (source, error) in failures)
        {
            text.AppendLine().Append(source).Append(": ").AppendLine(error.ToString());
        }
        throw new FakeFailureException(text.ToString());
    }
}

/// <summary>Which exceptions of a hook count as a failure of the test.</summary>
internal enum FakeFailureScope
{
    /// <summary>
    /// Every exception but a <see cref="DeliberateFailureException"/>. For the hooks of the dialogs: a test that
    /// makes a dialog fail on purpose says so with that exception.
    /// </summary>
    EveryException,

    /// <summary>
    /// Only a failed assertion. For a hook that a test also uses to make a call fail on purpose, for example a read
    /// of a file that throws an <see cref="IOException"/>.
    /// </summary>
    AssertionsOnly,
}

/// <summary>
/// What a hook throws to make the call of its fake fail on purpose: the test is about a dialog that fails. It is
/// never recorded as a failure of the test (see <see cref="FakeFailures"/>).
/// </summary>
/// <remarks>
/// It is an <see cref="InvalidOperationException"/>, so the product code handles it as it handles that type.
/// </remarks>
internal sealed class DeliberateFailureException(string message) : InvalidOperationException(message);

/// <summary>
/// A hook of a fake failed inside the product code (see <see cref="FakeFailures"/>).
/// </summary>
internal sealed class FakeFailureException(string message) : XunitException(message);

/// <summary>
/// Fails a test when a hook of a fake failed while the test ran (see <see cref="FakeFailures"/>). It is on the
/// assembly, so it holds for every test with no code in the test.
/// </summary>
/// <remarks>
/// It does not clear the record before a test. A failure that comes in after its own test ended (from work that the
/// test left running) then fails the next test, and is not lost.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class FailsOnFakeFailureAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test) => FakeFailures.ThrowIfAny();
}
