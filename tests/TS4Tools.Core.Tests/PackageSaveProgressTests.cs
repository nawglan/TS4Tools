using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for the progress reported by <see cref="DbpfPackage"/> saves (issue #155).
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy s4pi saves without reporting progress
/// (legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 54-174). These tests check that progress is purely
/// additive: the same bytes are written with and without it, and a failing reporter cannot leave the package file
/// half-written.
/// </remarks>
public sealed class PackageSaveProgressTests : IDisposable
{
    private const uint TypeA = 0x220557DA;
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));

    public PackageSaveProgressTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Records every report synchronously, on the thread doing the save.</summary>
    private sealed class Recorder(Func<PackageSaveProgress, bool>? throwWhen = null) : IProgress<PackageSaveProgress>
    {
        public List<PackageSaveProgress> Reports { get; } = [];

        public void Report(PackageSaveProgress value)
        {
            Reports.Add(value);
            if (throwWhen?.Invoke(value) == true)
                throw new InvalidOperationException("progress reporter failed");
        }

        public List<PackageSaveProgress> Of(PackageSavePhase phase) => Reports.Where(r => r.Phase == phase).ToList();
    }

    private static byte[] Data(int seed, int length)
    {
        var data = new byte[length];
        for (int i = 0; i < length; i++)
            data[i] = (byte)('A' + ((i / 16 + seed) % 26));
        return data;
    }

    /// <summary>
    /// Reads a file that a package still holds open for writing. On Windows, File.ReadAllBytes refuses that file
    /// because it does not share write access.
    /// </summary>
    private static async Task<byte[]> ReadWhileOpenAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, TestContext.Current.CancellationToken);
        return bytes;
    }

    private static DbpfPackage CreatePackage(int count)
    {
        var package = DbpfPackage.CreateNew();
        for (int i = 0; i < count; i++)
            package.AddResource(new ResourceKey(TypeA, 0, (ulong)i + 1), Data(i, 500 + i));
        return package;
    }

    private async Task<string> CreatePackageFileAsync(int count)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".package");
        using var package = CreatePackage(count);
        await package.SaveAsAsync(path);
        return path;
    }

    private static void ShouldBeCompletePhase(List<PackageSaveProgress> reports, long total)
    {
        reports.Should().NotBeEmpty();
        reports[0].Completed.Should().Be(0, "a phase starts with a report of 0");
        reports.Should().AllSatisfy(r => r.Total.Should().Be(total));
        reports.Select(r => r.Completed).Should().BeInAscendingOrder();
        reports[^1].Completed.Should().Be(total, "the last report of a phase completes it");
    }

    [Fact]
    public async Task SaveToStreamAsync_ReportsEveryResourceWritten()
    {
        using var package = CreatePackage(5);
        var recorder = new Recorder();

        await package.SaveToStreamAsync(new MemoryStream(), recorder);

        recorder.Reports.Should().AllSatisfy(r => r.Phase.Should().Be(PackageSavePhase.WritingResources));
        ShouldBeCompletePhase(recorder.Reports, 5);
        recorder.Reports.Select(r => r.Completed).Should().Equal(0, 1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task SaveToStreamAsync_TotalExcludesDeletedEntries()
    {
        using var package = CreatePackage(5);
        package.DeleteResource(package.Find(new ResourceKey(TypeA, 0, 2))!);
        package.DeleteResource(package.Find(new ResourceKey(TypeA, 0, 4))!);
        var recorder = new Recorder();

        await package.SaveToStreamAsync(new MemoryStream(), recorder);

        ShouldBeCompletePhase(recorder.Reports, 3);
    }

    [Fact]
    public async Task SaveToStreamAsync_EmptyPackage_ReportsZeroOfZero()
    {
        using var package = DbpfPackage.CreateNew();
        var recorder = new Recorder();

        await package.SaveToStreamAsync(new MemoryStream(), recorder);

        recorder.Reports.Should().Equal(new PackageSaveProgress(PackageSavePhase.WritingResources, 0, 0));
    }

    [Fact]
    public async Task SaveToStreamAsync_ManyResources_ThinsOutReportsButEndsAtTotal()
    {
        const int count = 5000;
        using var package = CreatePackage(count);
        var recorder = new Recorder();

        await package.SaveToStreamAsync(new MemoryStream(), recorder);

        ShouldBeCompletePhase(recorder.Reports, count);
        recorder.Reports.Count.Should().BeLessThanOrEqualTo(1001, "reports are limited to about one per 0.1 %");
        recorder.Reports.Count.Should().BeGreaterThan(100, "the reports still move in small steps");
    }

    [Fact]
    public async Task SaveAsync_InPlace_ReportsWritingThenReplacingFile()
    {
        var path = await CreatePackageFileAsync(4);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 1))!, Data(99, 3000));
        var recorder = new Recorder();

        await package.SaveAsync(recorder);

        var writing = recorder.Of(PackageSavePhase.WritingResources);
        var replacing = recorder.Of(PackageSavePhase.ReplacingFile);
        ShouldBeCompletePhase(writing, 4);
        ShouldBeCompletePhase(replacing, new FileInfo(path).Length);
        recorder.Reports.IndexOf(replacing[0]).Should().BeGreaterThan(recorder.Reports.IndexOf(writing[^1]),
            "the file is replaced after all resources are written");
        package.IsDirty.Should().BeFalse();
    }

    [Fact]
    public async Task SaveAsAsync_NewFile_ReportsWritingOnly()
    {
        using var package = CreatePackage(3);
        var path = Path.Combine(_tempDir, "new.package");
        var recorder = new Recorder();

        await package.SaveAsAsync(path, recorder);

        recorder.Reports.Should().AllSatisfy(r => r.Phase.Should().Be(PackageSavePhase.WritingResources));
        ShouldBeCompletePhase(recorder.Reports, 3);
    }

    [Fact]
    public async Task SaveAsAsync_OwnFile_ReportsReplacingFileToo()
    {
        var path = await CreatePackageFileAsync(3);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var recorder = new Recorder();

        await package.SaveAsAsync(path, recorder);

        ShouldBeCompletePhase(recorder.Of(PackageSavePhase.WritingResources), 3);
        ShouldBeCompletePhase(recorder.Of(PackageSavePhase.ReplacingFile), new FileInfo(path).Length);
    }

    [Fact]
    public async Task Saves_WithNullProgress_Work()
    {
        var path = await CreatePackageFileAsync(3);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 2))!, Data(7, 900));

        await package.SaveToStreamAsync(new MemoryStream(), null);
        await package.SaveAsAsync(Path.Combine(_tempDir, "copy.package"), null);
        await package.SaveAsync(null);

        package.IsDirty.Should().BeFalse();
        (await package.GetResourceDataAsync(package.Find(new ResourceKey(TypeA, 0, 2))!)).ToArray().Should().Equal(Data(7, 900));
    }

    [Fact]
    public async Task SaveToStreamAsync_WithAndWithoutProgress_WritesSameBytes()
    {
        using var package = CreatePackage(50);
        package.DeleteResource(package.Find(new ResourceKey(TypeA, 0, 10))!);

        var without = new MemoryStream();
        await package.SaveToStreamAsync(without);
        var with = new MemoryStream();
        await package.SaveToStreamAsync(with, new Recorder());

        with.ToArray().Should().Equal(without.ToArray());
    }

    [Fact]
    public async Task SaveAsync_InPlace_WithAndWithoutProgress_WritesSameBytes()
    {
        var original = await CreatePackageFileAsync(20);
        var pathA = Path.Combine(_tempDir, "a.package");
        var pathB = Path.Combine(_tempDir, "b.package");
        File.Copy(original, pathA);
        File.Copy(original, pathB);

        foreach (var (path, progress) in new[] { (pathA, (IProgress<PackageSaveProgress>?)null), (pathB, new Recorder()) })
        {
            await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
            package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 5))!, Data(42, 7000));
            package.DeleteResource(package.Find(new ResourceKey(TypeA, 0, 6))!);
            package.AddResource(new ResourceKey(TypeA, 0, 100), Data(43, 1200));
            if (progress == null)
                await package.SaveAsync();
            else
                await package.SaveAsync(progress);
        }

        (await File.ReadAllBytesAsync(pathB)).Should().Equal(await File.ReadAllBytesAsync(pathA));
    }

    [Fact]
    public async Task SaveAsync_ReporterThrowsWhileWritingResources_LeavesOriginalUntouched()
    {
        var path = await CreatePackageFileAsync(5);
        var before = await File.ReadAllBytesAsync(path);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 1))!, Data(5, 4000));
        var recorder = new Recorder(r => r.Phase == PackageSavePhase.WritingResources && r.Completed == 2);

        var save = async () => await package.SaveAsync(recorder);

        await save.Should().ThrowAsync<InvalidOperationException>();
        (await ReadWhileOpenAsync(path)).Should().Equal(before);
        Directory.GetFiles(_tempDir, "*.tmp-*").Should().BeEmpty("the temporary file is removed");
        package.IsDirty.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsAsync_ReporterThrows_KeepsExistingTargetAndLeavesNoTemporaryFile()
    {
        var target = await CreatePackageFileAsync(2);
        var before = await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
        using var package = CreatePackage(5);
        var recorder = new Recorder(r => r.Phase == PackageSavePhase.WritingResources && r.Completed == 2);

        var save = async () => await package.SaveAsAsync(target, recorder, TestContext.Current.CancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>();
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
        Directory.GetFiles(_tempDir, "*.tmp-*").Should().BeEmpty("the temporary file is removed");
    }

    [Fact]
    public async Task SaveAsync_WithACancelledToken_MakesNoReport_AndChangesNothing()
    {
        // The application stops waiting for a save whose open of the temporary file blocks, and cancels the token
        // (GitHub issue 316). When the open returns at last, the save runs with a cancelled token. The contract
        // that the application relies on: no report, no change of the package or of its file, and no temporary file
        // left. This test guards that contract. It does not show that the check of the token after the open is
        // what keeps it: without that check the first write to the temporary file ends the save in the same way.
        var path = await CreatePackageFileAsync(5);
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 1))!, Data(5, 4000));
        var recorder = new Recorder();

        var save = async () => await package.SaveAsync(recorder, new CancellationToken(canceled: true));

        await save.Should().ThrowAsync<OperationCanceledException>();
        recorder.Reports.Should().BeEmpty("the save ends before it writes the first resource");
        (await ReadWhileOpenAsync(path)).Should().Equal(before);
        Directory.GetFiles(_tempDir, "*.tmp-*").Should().BeEmpty("the temporary file is removed");
        package.IsDirty.Should().BeTrue();
        (await package.GetResourceDataAsync(package.Find(new ResourceKey(TypeA, 0, 1))!)).ToArray().Should().Equal(Data(5, 4000));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsAsync_WithACancelledToken_MakesNoReport_AndWritesNoTarget(bool targetExists)
    {
        // As above, for a save to another file: an existing target stays as it was, and no new target appears. It
        // guards the contract too, and not the check of the token after the open alone.
        var target = targetExists ? await CreatePackageFileAsync(2) : Path.Combine(_tempDir, "new.package");
        var before = targetExists ? await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken) : null;
        using var package = CreatePackage(5);
        var recorder = new Recorder();

        var save = async () => await package.SaveAsAsync(target, recorder, new CancellationToken(canceled: true));

        await save.Should().ThrowAsync<OperationCanceledException>();
        recorder.Reports.Should().BeEmpty("the save ends before it writes the first resource");
        if (before != null) (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
        else File.Exists(target).Should().BeFalse();
        Directory.GetFiles(_tempDir, "*.tmp-*").Should().BeEmpty("the temporary file is removed");
        package.IsDirty.Should().BeTrue();
    }

    [Fact]
    public async Task SaveToStreamAsync_ReporterThrows_PassesTheExceptionOn()
    {
        using var package = CreatePackage(5);
        var recorder = new Recorder(r => r.Completed == 2);

        var save = async () => await package.SaveToStreamAsync(new MemoryStream(), recorder, TestContext.Current.CancellationToken);

        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("progress reporter failed");
        recorder.Reports.Should().NotContain(r => r.Completed == r.Total, "a save that fails sends no last report");
    }

    [Fact]
    public async Task SaveAsync_FailsAfterTheLastReportOfTheResources_TheCompletePhaseDoesNotMeanASaveThatWorked()
    {
        // The contract of PackageSaveProgress: a save can fail after a phase reported Completed == Total, and an
        // exception does not always mean that the file is as it was. Here the write over the file fails.
        var path = await CreatePackageFileAsync(5);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var replacement = Data(8, 5000);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 3))!, replacement);
        package.BeforeOverwriteForTesting = () => throw new IOException("simulated disk failure");
        var recorder = new Recorder();

        var save = async () => await package.SaveAsync(recorder);

        var failure = (await save.Should().ThrowAsync<PackageSaveDamagedException>()).Which;
        ShouldBeCompletePhase(recorder.Of(PackageSavePhase.WritingResources), 5);
        recorder.Of(PackageSavePhase.ReplacingFile).Should().BeEmpty("the write over the file failed before its first report");
        package.IsDirty.Should().BeTrue("the save did not work");
        await using var recovered = await DbpfPackage.OpenAsync(failure.RecoveryPath);
        (await recovered.GetResourceDataAsync(recovered.Find(new ResourceKey(TypeA, 0, 3))!)).ToArray().Should().Equal(replacement);
    }

    [Fact]
    public async Task SaveAsync_ReporterThrowsWhileReplacingFile_SaveStillCompletes()
    {
        var path = await CreatePackageFileAsync(5);
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var replacement = Data(8, 5000);
        package.ReplaceResource(package.Find(new ResourceKey(TypeA, 0, 3))!, replacement);
        var recorder = new Recorder(r => r.Phase == PackageSavePhase.ReplacingFile);

        await package.SaveAsync(recorder);

        recorder.Of(PackageSavePhase.ReplacingFile).Should().ContainSingle("reporting stops after the reporter failed");
        package.IsDirty.Should().BeFalse();
        Directory.GetFiles(_tempDir, "*.tmp-*").Should().BeEmpty();
        await using var reopened = await DbpfPackage.OpenAsync(path);
        reopened.ResourceCount.Should().Be(5);
        (await reopened.GetResourceDataAsync(reopened.Find(new ResourceKey(TypeA, 0, 3))!)).ToArray().Should().Equal(replacement);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task SaveAsAsync_FolderDoesNotAllowNewFiles_ThrowsAndKeepsExistingTarget()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        Assert.SkipWhen(Environment.UserName == "root", "root can create files in a read-only folder");

        var folder = Path.Combine(_tempDir, "no-new-files");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, "target.package");
        var existing = new byte[] { 1, 2, 3, 4, 5 };
        await File.WriteAllBytesAsync(target, existing, TestContext.Current.CancellationToken);
        using var package = CreatePackage(5);

        // The folder refuses new files, but the target file itself is still writable.
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var act = async () => await package.SaveAsAsync(target, TestContext.Current.CancellationToken);

            (await act.Should().ThrowAsync<UnauthorizedAccessException>())
                .WithMessage("*does not allow new files*Nothing was written*");
            (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(existing);
            Directory.GetFiles(folder).Should().Equal(target);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
