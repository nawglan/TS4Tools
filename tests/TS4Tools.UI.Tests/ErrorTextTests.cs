using AwesomeAssertions;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Error text that the UI shows does not hold the user's account name (GitHub issue 176). No legacy counterpart:
/// legacy_references/Sims4Tools/s4pe/MainForm.cs shows exception text as it is. The tests use a fake profile folder
/// in the temp folder, set with <see cref="ErrorText.UseRedactor"/>, so the real profile is not touched. The
/// <see cref="ErrorText.UseFallback"/> tests change process-wide state and restore it.
/// </summary>
public sealed class ErrorTextTests : IDisposable
{
    private readonly string _marker = "ts4t-profile-" + Guid.NewGuid().ToString("N")[..12];
    private readonly string _profile;
    private readonly PathRedactor _redactor;

    public ErrorTextTests()
    {
        _profile = Path.Combine(Path.GetTempPath(), _marker);
        Directory.CreateDirectory(_profile);
        _redactor = new PathRedactor(_profile, null, PathRules.Current);
    }

    public void Dispose()
    {
        try { Directory.Delete(_profile, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
    }

    /// <summary>The text that stands for the profile folder on this system: <c>~</c>, or <c>%USERPROFILE%</c> on Windows.</summary>
    private string Token => _redactor.Redact(_profile);

    /// <summary>A path below the fake profile that does not exist.</summary>
    private string Missing(string name) => Path.Combine(_profile, "Documents", name);

    /// <summary>The exception that .NET throws for a missing file: its message holds the full path.</summary>
    private IOException MissingFileException()
    {
        try
        {
            File.ReadAllBytes(Missing("gone.bin"));
        }
        catch (IOException ex)
        {
            ex.Message.Should().Contain(_marker, "the test needs a message with the full path");
            return ex;
        }
        throw new InvalidOperationException("the file exists");
    }

    private void ShouldBeRedacted(string? text)
    {
        text.Should().NotBeNull();
        text.Should().NotContain(_marker);
        text.Should().Contain(Token + Path.DirectorySeparatorChar + "Documents");
    }

    #region Helper

    [Fact]
    public void Of_ReplacesTheProfileFolderInTheMessage()
    {
        var ex = MissingFileException();
        using (ErrorText.UseRedactor(_redactor))
        {
            ShouldBeRedacted(ErrorText.Of(ex));
            ShouldBeRedacted(ErrorText.Full(ex));
            ShouldBeRedacted(ErrorText.Redact(ex.Message));
        }
    }

    [Fact]
    public void Of_InnerException_IsRedacted()
    {
        var outer = new InvalidOperationException("outer", MissingFileException());
        using (ErrorText.UseRedactor(_redactor))
        {
            ShouldBeRedacted(ErrorText.Of(outer.InnerException, "none"));
            ShouldBeRedacted(ErrorText.Full(outer));
            ErrorText.Of(null, "none").Should().Be("none");
        }
    }

    [Fact]
    public void Fallback_InThisTestAssembly_HidesNothing()
    {
        // TestAssemblySetup sets it, so that error text in the other tests does not change with the machine.
        ErrorText.Fallback.Should().BeSameAs(PathRedactor.None);
        ErrorText.Redactor.Should().BeSameAs(PathRedactor.None);
    }

    [Fact]
    public void UseFallback_Null_UsesTheDefaultUntilTheScopeEnds()
    {
        // The UI test assembly runs its tests one at a time (TestAssembly.cs), so no other test sees this change.
        using (ErrorText.UseFallback(null))
        {
            ErrorText.Fallback.Should().BeSameAs(PathRedactor.Default);
            ErrorText.Redactor.Should().BeSameAs(PathRedactor.Default);
        }
        ErrorText.Fallback.Should().BeSameAs(PathRedactor.None);
        ErrorText.Redactor.Should().BeSameAs(PathRedactor.None);
    }

    [Fact]
    public void UseFallback_ScopesEndOutOfOrder_RestoreTheValueBeforeBoth()
    {
        // Scopes are meant to end in reverse order. When they do not, the fallback must not stay at the value of a
        // scope that has ended: after both end, it is the value from before the first (None, set by TestAssembly.cs).
        var x = new PathRedactor("/x", null, PathRules.Unix);
        var y = new PathRedactor("/y", null, PathRules.Unix);
        var a = ErrorText.UseFallback(x);
        var b = ErrorText.UseFallback(y);
        try
        {
            a.Dispose();
            ErrorText.Fallback.Should().BeSameAs(y, "the scope that is still open keeps its value");
            b.Dispose();

            ErrorText.Fallback.Should().BeSameAs(PathRedactor.None);
        }
        finally
        {
            b.Dispose();
            a.Dispose();
        }
    }

    [Fact]
    public async Task UseFallback_TwoScopesEndOnTwoThreadsAtOnce_RestoreTheValueBeforeBoth()
    {
        var x = new PathRedactor("/x", null, PathRules.Unix);
        var y = new PathRedactor("/y", null, PathRules.Unix);
        for (int i = 0; i < 200; i++)
        {
            var a = ErrorText.UseFallback(x);
            var b = ErrorText.UseFallback(y);
            try
            {
                using var barrier = new Barrier(2);
                var t1 = Task.Run(() => { barrier.SignalAndWait(); b.Dispose(); });
                var t2 = Task.Run(() => { barrier.SignalAndWait(); a.Dispose(); });
                await Task.WhenAll(t1, t2);
                ErrorText.Fallback.Should().BeSameAs(PathRedactor.None, "iteration {0}", i);
            }
            finally
            {
                b.Dispose();
                a.Dispose();
            }
        }
    }

    [Fact]
    public void UseRedactor_RestoresTheFallbackWhenDisposed()
    {
        var ex = MissingFileException();
        ErrorText.Redactor.Should().BeSameAs(ErrorText.Fallback);
        using (ErrorText.UseRedactor(_redactor))
        {
            ErrorText.Redactor.Should().BeSameAs(_redactor);
            using (ErrorText.UseRedactor(PathRedactor.None))
            {
                ErrorText.Of(ex).Should().Contain(_marker);
            }
            ErrorText.Redactor.Should().BeSameAs(_redactor);
        }
        ErrorText.Redactor.Should().BeSameAs(ErrorText.Fallback);
    }

    #endregion

    #region Through the UI

    [Fact]
    public async Task OpenPackage_MissingFile_StatusMessageHidesTheProfile()
    {
        var path = Missing("missing.package");
        var fileSystem = new MockFileSystemService();
        fileSystem.SetupFile(path, []); // the recent-file existence check passes; the real file is missing
        var vm = new MainWindowViewModel(fileSystem, new FakeDialogService(), _ => null)
        {
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
        };

        using (ErrorText.UseRedactor(_redactor))
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(path);
        }

        vm.HasOpenPackage.Should().BeFalse();
        ShouldBeRedacted(vm.StatusMessage);
    }

    [Fact]
    public async Task OpenRecentFile_FileIsGone_StatusHidesTheProfile()
    {
        var path = Missing("gone.package");
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
        };

        using (ErrorText.UseRedactor(_redactor))
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(path);
        }

        vm.StatusMessage.Should().StartWith("File not found: ");
        ShouldBeRedacted(vm.StatusMessage);
    }

    [Fact]
    public void ValueViewer_LoadError_StackTraceHidesTheProfile()
    {
        // A build from a checkout below the profile puts source paths with the account name into the stack trace.
        var ex = new TracedException(Path.Combine(_profile, "Documents", "src", "Reader.cs"));
        var viewer = new ValueViewerViewModel();

        using (ErrorText.UseRedactor(_redactor))
        {
            viewer.LoadError("T:0x1 G:0x0 I:0x2", ex);
        }

        viewer.Text.Should().Contain("Stack trace:").And.Contain("Reader.cs:line 7");
        ShouldBeRedacted(viewer.Text);
    }

    /// <summary>An exception whose stack trace names a source file, as a debug build from a checkout does.</summary>
    private sealed class TracedException(string sourceFile) : Exception("cannot read")
    {
        public override string StackTrace => $"   at Reader.Read() in {sourceFile}:line 7";
    }

    [Fact]
    public async Task ReplaceResource_FileCannotBeRead_DialogHidesTheProfileInPathAndMessage()
    {
        var ops = new FakeResourceOpsDialogService();
        var vm = new MainWindowViewModel(FileSystemService.Instance, new FakeDialogService(), _ => null)
        {
            ResourceOpsDialogs = ops,
        };
        var package = Package.DbpfPackage.CreateNew();
        package.AddResource(new ResourceKey(0x03B33DDF, 0, 0x2222), new byte[] { 1 });
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        ops.ReplaceFiles.Enqueue(Missing("replacement.bin"));

        using (ErrorText.UseRedactor(_redactor))
        {
            await vm.ReplaceResourceCommand.ExecuteAsync(null);
        }

        var message = ops.Messages.Should().ContainSingle().Subject;
        ShouldBeRedacted(message);
        message.Should().Contain("Could not open file");
    }

    [Fact]
    public void ValueViewer_LoadError_HidesTheProfileAndKeepsTheStackTrace()
    {
        var ex = new InvalidDataException("cannot read", MissingFileException());
        var viewer = new ValueViewerViewModel();

        using (ErrorText.UseRedactor(_redactor))
        {
            viewer.LoadError("T:0x1 G:0x0 I:0x2", ex);
        }

        ShouldBeRedacted(viewer.Text);
        viewer.Text.Should().Contain("Stack trace:");
    }

    [Fact]
    public void WrapperLoadErrors_SummaryHidesTheProfile()
    {
        var ex = MissingFileException();
        var errors = new[] { new WrapperLoadError(Missing("plugin.dll"), null, ex.Message, ex, false) };

        using (ErrorText.UseRedactor(_redactor))
        {
            ShouldBeRedacted(WrapperRegistryService.DescribeLoadErrors(errors));
        }
    }

    [Fact]
    public void CrashLog_EntryHidesTheProfile()
    {
        var ex = MissingFileException();
        using (ErrorText.UseRedactor(_redactor))
        {
            ShouldBeRedacted(CrashLog.Format("test", ex, terminating: false));
        }
    }

    #endregion
}
