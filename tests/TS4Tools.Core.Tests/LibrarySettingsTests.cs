using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests that mutate <see cref="LibrarySettings"/> run in a non-parallel collection.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LibrarySettingsGroup
{
    public const string Name = "LibrarySettings";
}

/// <summary>
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Settings/Settings.cs lines 28-52 (all three settings default true)
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 553, 607-620 (CheckHeader only if checking)
/// </summary>
[Collection(LibrarySettingsGroup.Name)]
public class LibrarySettingsTests
{
    [Fact]
    public void Defaults_MatchLegacy()
    {
        LibrarySettings.Checking.Should().BeTrue();
        LibrarySettings.AsBytesWorkaround.Should().BeTrue();
        LibrarySettings.IsTS4.Should().BeTrue();
    }

    [Fact]
    public async Task Checking_GatesHeaderMagicValidation()
    {
        using var package = DbpfPackage.CreateNew();
        using var ms = new MemoryStream();
        await package.SaveToStreamAsync(ms);
        var bytes = ms.ToArray();
        bytes[0] = (byte)'X';

        var act = async () => await DbpfPackage.OpenAsync(new MemoryStream(bytes));
        await act.Should().ThrowAsync<PackageFormatException>();

        LibrarySettings.Checking = false;
        try
        {
            await using var loaded = await DbpfPackage.OpenAsync(new MemoryStream(bytes));
            loaded.Magic.Span[0].Should().Be((byte)'X');
        }
        finally
        {
            LibrarySettings.Checking = true;
        }
    }

    [Fact]
    public async Task Checking_RefusesARefPackSizeThatDiffersFromTheIndex_BeforeTheBuffer()
    {
        // 64 KiB of RefPack data whose header claims 16 MiB (it could hold up to 257 times its bytes), while the index
        // gives 16 bytes. Legacy allocated the 16 MiB (Compression.cs line 104) and then refused the size (lines
        // 83-86). The same text now comes before the allocation (review of issue 268).
        var stored = new byte[64 * 1024];
        stored[0] = 0x10;
        stored[1] = 0xFB;
        stored[2] = 0xFF;          // 3-byte size 0xFFFFFF
        stored[3] = 0xFF;
        stored[4] = 0xFF;
        var key = new ResourceKey(0x03B33DDF, 0, 0x268);
        var bytes = PackageSaveFidelityTests.BuildRawPackage([(key, stored, 16u, (ushort)0xFFFF)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var read = package.GetResourceDataAsync(package.Find(key)!).AsTask();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.Should().BeLessThan(2 * 1024 * 1024, "the 16 MiB buffer is not allocated");
        await read.Invoking(async t => await t).Should().ThrowAsync<PackageFormatException>()
            .WithMessage("Resource data indicates size does not match index at 0x*. Read 0x00FFFFFF. Expected 0x00000010.");
    }

    [Fact]
    public async Task Checking_LeavesANegativeRefPackSizeToTheDecompressor()
    {
        // Review round 8: a 4-byte size with its top bit set is negative. The check before the decompression leaves it
        // to the decompressor, which gives the text of 0.6.0, and not a size mismatch with 16 hex digits.
        var stored = new byte[64];
        stored[0] = 0x80;
        stored[1] = 0xFB;
        stored[2] = 0x80;          // 4-byte size 0x80000000
        var key = new ResourceKey(0x03B33DDF, 0, 0x268);
        var bytes = PackageSaveFidelityTests.BuildRawPackage([(key, stored, 16u, (ushort)0xFFFF)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes));

        LibrarySettings.Checking.Should().BeTrue();
        var read = async () => await package.GetResourceDataAsync(package.Find(key)!);
        await read.Should().ThrowAsync<PackageFormatException>().WithMessage("RefPack uncompressed size -2147483648 exceeds maximum allowed *");
    }
}
