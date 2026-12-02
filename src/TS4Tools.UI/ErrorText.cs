// Source: no s4pi/s4pe equivalent. Legacy s4pe (legacy_references/Sims4Tools/s4pe/MainForm.cs) shows exception text as
//         it is. Added for GitHub issue 176: users paste error text into issues, and .NET puts full paths, with the
//         account name, into the messages of file exceptions.

using TS4Tools.Privacy;

namespace TS4Tools.UI;

/// <summary>
/// Turns exception text into text that the UI can show (status bar, dialogs, viewer panes, logs): the user profile
/// folder is shown as <c>~</c>. Every place where exception text becomes visible text goes through this class.
/// </summary>
internal static class ErrorText
{
    private static readonly AsyncLocal<PathRedactor?> Override = new();

    /// <summary>The redactor in use: the one of the current <see cref="UseRedactor"/> scope, else <see cref="PathRedactor.Default"/>.</summary>
    internal static PathRedactor Redactor => Override.Value ?? PathRedactor.Default;

    /// <summary>The message of <paramref name="exception"/>, redacted.</summary>
    public static string Of(Exception exception) => Redactor.RedactMessage(exception);

    /// <summary>The message of <paramref name="exception"/>, redacted; <paramref name="ifNull"/> when there is no exception.</summary>
    public static string Of(Exception? exception, string ifNull) =>
        exception is null ? ifNull : Redactor.RedactMessage(exception);

    /// <summary>
    /// <see cref="Exception.ToString"/> of <paramref name="exception"/> (type, message, inner exceptions, stack traces),
    /// redacted. For logs.
    /// </summary>
    public static string Full(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Redactor.Redact(exception.ToString());
    }

    /// <summary>
    /// <paramref name="text"/> with the user profile folder replaced. Use it for text that holds exception text
    /// already (a stored error message), or for a whole error text that mixes a path with an exception message.
    /// </summary>
    public static string Redact(string? text) => Redactor.Redact(text);

    /// <summary>
    /// Uses <paramref name="redactor"/> in this asynchronous flow until the scope is disposed. For tests: they can use a
    /// fake profile folder without changing process-wide state.
    /// </summary>
    internal static IDisposable UseRedactor(PathRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        var previous = Override.Value;
        Override.Value = redactor;
        return new Scope(previous);
    }

    private sealed class Scope(PathRedactor? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Override.Value = previous;
        }
    }
}
