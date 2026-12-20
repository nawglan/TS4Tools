using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// <see cref="LiveEntryIndex"/> must give what <see cref="DbpfPackage.Find(ResourceKey)"/> gives at every point of a
/// batch (issue #173): the first live entry of a key in the order of the index.
/// </summary>
public sealed class LiveEntryIndexTests
{
    private const uint DataType = 0x00B2D882;

    private static ResourceKey Key(int n) => new(DataType, 0, (ulong)(0x1000 + n));

    private static void ShouldMatchThePackage(LiveEntryIndex index, DbpfPackage package, int keys)
    {
        for (var n = 0; n < keys; n++)
        {
            index.Find(Key(n)).Should().BeSameAs(package.Find(Key(n)), $"key {n}");
        }
    }

    [Fact]
    public void Find_FollowsAddsDeletesAndDuplicates_AsThePackageFindsThem()
    {
        var package = DbpfPackage.CreateNew();
        for (var n = 0; n < 6; n++) package.AddResource(Key(n), new[] { (byte)n });
        package.AddResource(Key(2), new byte[] { 20 }, rejectDuplicates: false);   // a duplicate after the first
        var index = new LiveEntryIndex(package);
        ShouldMatchThePackage(index, package, 8);

        // A replace: the first entry of key 2 is marked deleted, the duplicate is the live one now, then a new one.
        package.DeleteResource(package.Find(Key(2))!);
        ShouldMatchThePackage(index, package, 8);
        index.Added(package.AddResource(Key(2), new byte[] { 21 }, rejectDuplicates: false)!);
        ShouldMatchThePackage(index, package, 8);

        // A new key through the index, and one that the index does not see (a name map of an import).
        index.Added(package.AddResource(Key(6), new byte[] { 6 })!);
        package.AddResource(Key(7), new byte[] { 7 });
        ShouldMatchThePackage(index, package, 8);

        // Every entry of a key deleted.
        foreach (var e in package.FindAll(e => e.Key == Key(2)).ToList()) package.DeleteResource(e);
        ShouldMatchThePackage(index, package, 8);
    }

    [Fact]
    public async Task Find_AfterAnAddAndASaveInPlace_GivesTheEntriesThatThePackageReadAgain()
    {
        // A save reads the index again, and every entry is a new object. When the save drops no deleted entry, the
        // package holds as many entries as before, so a test of the count alone kept the old objects: a Replace after
        // an auto-save of an import then marked the old, unsaved object deleted, and the file kept two live entries.
        var path = Path.Combine(Path.GetTempPath(), "ts4tools-liveentry-" + Guid.NewGuid().ToString("N") + ".package");
        try
        {
            await using (var create = DbpfPackage.CreateNew())
            {
                for (var n = 0; n < 6; n++) create.AddResource(Key(n), new[] { (byte)n });
                await create.SaveAsAsync(path);
            }

            await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
            using var index = new LiveEntryIndex(package);
            index.Added(package.AddResource(Key(6), new byte[] { 6 })!);
            ShouldMatchThePackage(index, package, 7);

            await package.SaveAsync();
            package.Resources.Should().HaveCount(7, "the save dropped no entry, so the count did not change");
            ShouldMatchThePackage(index, package, 7);

            // The replace of an import after its auto-save: the live entry must be the one of the package.
            package.DeleteResource(index.Find(Key(2))!);
            package.Find(Key(2)).Should().BeNull("the one live entry of the key was marked deleted");
            ShouldMatchThePackage(index, package, 7);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Dispose_StopsFollowingThePackage()
    {
        var package = DbpfPackage.CreateNew();
        var index = new LiveEntryIndex(package);

        index.Dispose();
        index.Dispose();

        FluentActions.Invoking(() => index.Find(Key(0))).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void IsFor_IsTrueOnlyForItsPackage()
    {
        var package = DbpfPackage.CreateNew();
        var index = new LiveEntryIndex(package);

        index.IsFor(package).Should().BeTrue();
        index.IsFor(DbpfPackage.CreateNew()).Should().BeFalse();
    }
}
