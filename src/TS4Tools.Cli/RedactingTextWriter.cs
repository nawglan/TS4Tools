// The stderr writer of the ts4tools CLI. No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only
// and shows exception text as it is. Added for GitHub issue 191: every line on stderr hides the user profile folder.

using TS4Tools.Privacy;

namespace TS4Tools.Cli;

/// <summary>
/// A writer that hides the folders of a <see cref="PathRedactor"/> in each line before it writes the line to another
/// writer. The CLI writes all of stderr through it (errors, warnings, progress), so a new line cannot show the account
/// name by accident. Normal output (stdout) does not go through it: scripts read that output.
/// </summary>
/// <remarks>
/// <para>
/// The writer keeps text until a line terminator arrives, then redacts the whole line and writes it, so a path that
/// arrives in two writes is still hidden. Each <c>\r</c> and each <c>\n</c> ends a line: <c>\n</c>, <c>\r\n</c>
/// (the Windows new line) and a lone <c>\r</c> (a progress line that writes over itself) all work. The terminators
/// go to the inner writer unchanged. A complete line goes to the inner writer at once, so the flush setting of the
/// inner writer decides when the line shows (stderr flushes each write).
/// </para>
/// <para>
/// <see cref="Flush"/>, <see cref="FlushAsync()"/>, Dispose and DisposeAsync write a partial line (text without a
/// terminator), redacted. A path that a call to Flush cuts in two can then stay visible. No CLI code flushes in the
/// middle of a line. Text without a line ending shows only at the next line ending, at Flush or at dispose, so a
/// caller writes whole lines (a prompt without a line ending would not show).
/// </para>
/// <para>
/// Some callers redact text before they write it (the text of an exception, which the guard test
/// ErrorTextConventionTests wants redacted where it is read). The writer redacts that text a second time. The tokens
/// stay as they are, and a second pass never shows text that the first pass hid (see the remarks of
/// <see cref="PathRedactor.Redact"/>).
/// </para>
/// <para>
/// The buffer has no size limit. It holds at most the current line, and the caller has already built that text in
/// memory. A limit would cut a long line in two, and a path at the cut could then stay visible.
/// </para>
/// <para>
/// One lock covers the buffer and the write to the inner writer. Each <c>WriteLine</c> call writes its text and its
/// line ending under that lock, so a line that one call writes stays whole. The async methods do their work at once
/// on the calling thread (stderr gets a few short lines) and return a completed task.
/// </para>
/// <para>
/// The buffer of the current line is shared by all threads. Text that a thread writes with <c>Write</c> and no line
/// ending can join the text of another thread, and a path at the join can then stay visible. So code that writes
/// from more than one thread must write each line with one <c>WriteLine</c> call. The buffer is shared on purpose:
/// async code can continue a line on another thread after an <c>await</c>, and a buffer for each thread would cut
/// that line in two.
/// </para>
/// </remarks>
internal sealed class RedactingTextWriter : TextWriter
{
    private readonly TextWriter _inner;
    private readonly bool _ownsInner;
    private readonly StringBuilder _line = new();
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <param name="inner">The writer that gets the redacted text.</param>
    /// <param name="redactor">The folders to hide.</param>
    /// <param name="ownsInner">True to dispose <paramref name="inner"/> with this writer; false to flush it only.</param>
    public RedactingTextWriter(TextWriter inner, PathRedactor redactor, bool ownsInner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(redactor);
        _inner = inner;
        _ownsInner = ownsInner;
        Redactor = redactor;
        // The new line of the inner writer, taken once: WriteLine writes the same terminator as the inner writer.
        NewLine = inner.NewLine;
    }

    /// <summary>The folders this writer hides.</summary>
    public PathRedactor Redactor { get; }

    /// <inheritdoc/>
    public override Encoding Encoding => _inner.Encoding;

    /// <inheritdoc/>
    public override IFormatProvider FormatProvider => _inner.FormatProvider;

    /// <inheritdoc/>
    public override void Write(char value) => WriteCore([value], newLine: false);

    /// <inheritdoc/>
    public override void Write(char[] buffer, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        WriteCore(buffer.AsSpan(index, count), newLine: false);
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<char> buffer) => WriteCore(buffer, newLine: false);

    /// <inheritdoc/>
    public override void Write(string? value) => WriteCore(value, newLine: false);

    /// <inheritdoc/>
    public override void WriteLine() => WriteCore([], newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(char[] buffer, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        WriteCore(buffer.AsSpan(index, count), newLine: true);
    }

    /// <inheritdoc/>
    public override void WriteLine(ReadOnlySpan<char> buffer) => WriteCore(buffer, newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(string? value) => WriteCore(value, newLine: true);

    // The base class writes the text of each overload below with one call and the line ending with a second call.
    // Another thread could write between the two calls. Each override here makes one call.

    /// <inheritdoc/>
    public override void WriteLine(char value) => WriteCore([value], newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(char[]? buffer) => WriteCore(buffer, newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(StringBuilder? value) => WriteCore(value?.ToString(), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(bool value) => WriteCore(value ? "True" : "False", newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(int value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(uint value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(long value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(ulong value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(float value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(double value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override void WriteLine(decimal value) => WriteCore(value.ToString(FormatProvider), newLine: true);

    /// <inheritdoc/>
    public override Task WriteAsync(char value)
    {
        Write(value);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteAsync(string? value)
    {
        Write(value);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteAsync(char[] buffer, int index, int count)
    {
        Write(buffer, index, count);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
        Write(buffer.Span);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync()
    {
        WriteLine();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync(char value)
    {
        WriteLine(value);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync(string? value)
    {
        WriteLine(value);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync(StringBuilder? value, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
        WriteLine(value);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync(char[] buffer, int index, int count)
    {
        WriteLine(buffer, index, count);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
        WriteLine(buffer.Span);
        return Task.CompletedTask;
    }

    /// <summary>Writes the partial line, redacted, and flushes the inner writer.</summary>
    public override void Flush()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            WritePartialLine();
            _inner.Flush();
        }
    }

    /// <summary>Writes the partial line, redacted, and flushes the inner writer.</summary>
    public override Task FlushAsync() => FlushAsync(CancellationToken.None);

    /// <summary>Writes the partial line, redacted, and flushes the inner writer.</summary>
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
        Flush();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Writes the partial line, redacted, then disposes the inner writer when this writer owns it, else flushes it.
    /// DisposeAsync (from <see cref="TextWriter"/>) calls this method.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _disposed = true;
                    try
                    {
                        WritePartialLine();
                        if (!_ownsInner) _inner.Flush();
                    }
                    finally
                    {
                        if (_ownsInner) _inner.Dispose();
                    }
                }
            }
        }
        base.Dispose(disposing);
    }

    private void WriteCore(ReadOnlySpan<char> text, bool newLine)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            StringBuilder? output = null;
            Append(text, ref output);
            if (newLine) Append(CoreNewLine, ref output);
            if (output is not null) _inner.Write(output.ToString());
        }
    }

    /// <summary>Adds <paramref name="text"/> to the line; each line that it completes goes to <paramref name="output"/>, redacted.</summary>
    private void Append(ReadOnlySpan<char> text, ref StringBuilder? output)
    {
        while (!text.IsEmpty)
        {
            int end = text.IndexOfAny('\r', '\n');
            if (end < 0)
            {
                _line.Append(text);
                return;
            }
            _line.Append(text[..end]);
            output ??= new StringBuilder();
            output.Append(TakeLine()).Append(text[end]);
            text = text[(end + 1)..];
        }
    }

    private void WritePartialLine()
    {
        if (_line.Length > 0) _inner.Write(TakeLine());
    }

    /// <summary>The buffered text, redacted; the buffer is then empty.</summary>
    private string TakeLine()
    {
        string line = _line.ToString();
        _line.Clear();
        return line.Length == 0 ? line : Redactor.Redact(line);
    }
}
