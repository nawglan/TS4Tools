// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 80-82 (UnParse returns the
// stored bytes). Legacy has no writer that runs, so it has no counterpart for a cell edit that is saved (issue #264).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// <c>Data</c> of the SimData of the game: with no edit it is the stored bytes, and an edit of one cell changes the
/// bytes of that cell and no other byte.
/// </summary>
[Trait("Category", "RealData")]
public class SimDataWriterRealDataTests(ITestOutputHelper output)
{
    /// <summary>
    /// ClientDeltaBuild0 holds the largest SimData of the game (830,517 bytes), the one that issue #264 was found on.
    /// </summary>
    [Theory]
    [InlineData("Data/Client/ClientFullBuild0.package")]
    [InlineData("Data/Client/ClientDeltaBuild0.package")]
    public async Task EveryResource_WritesTheStoredBytes_AndACellEditChangesThatCellOnly(string relativePath)
    {
        var path = RealDataCorpus.GamePath(relativePath);
        Assert.SkipUnless(File.Exists(path), $"{relativePath} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var failures = new List<string>();
        int resources = 0, edited = 0, largest = 0;
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == 0x545AC67A).ToList())
        {
            byte[] stored = (await package.GetResourceDataAsync(entry)).ToArray();
            if (stored.Length == 0)
                continue;
            resources++;
            largest = Math.Max(largest, stored.Length);
            var resource = new SimDataResource(entry.Key, stored);
            if (!resource.IsValid)
            {
                failures.Add($"{entry.Key}: not valid");
                continue;
            }

            if (!resource.Data.Span.SequenceEqual(stored))
            {
                failures.Add($"{entry.Key}: with no edit, first difference at 0x{resource.Data.Span.CommonPrefixLength(stored):X}");
                continue;
            }

            if (FirstCell(resource) is not var (table, field))
                continue;
            edited++;
            // The position of the cell comes from the stored bytes, not from the wrapper: the entry of the table
            // holds the offset of its row data at 0x14, relative to the place of that offset, and row 0 starts there.
            int offsetPlace = checked((int)table.Position + 0x14);
            int position = checked((int)(offsetPlace + BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(offsetPlace)) + field.DataOffset));
            uint old = table.GetUInt32(0, field);
            if (BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(position)) != old)
            {
                failures.Add($"{entry.Key}: the cell at 0x{position:X} reads another value than the file holds there");
                continue;
            }

            // The new value is the complement, so each byte of the cell changes, and an edit that is not written fails.
            table.SetUInt32(0, field, ~old);
            var written = resource.Data.Span;
            byte[] expected = (byte[])stored.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(position), ~old);
            if (!written.SequenceEqual(expected))
                failures.Add($"{entry.Key}: after an edit of the cell at 0x{position:X}, first unexpected byte at 0x{written.CommonPrefixLength(expected):X}");

            table.SetUInt32(0, field, old);
            if (!resource.Data.Span.SequenceEqual(stored))
                failures.Add($"{entry.Key}: after the edit was set back, the bytes differ from the stored bytes");
        }

        output.WriteLine($"{relativePath}: {resources} SimData resources, largest {largest} bytes, one cell edited in {edited}, failures {failures.Count}");
        foreach (var f in failures.Take(20))
            output.WriteLine(f);
        failures.Should().BeEmpty();
        resources.Should().BeGreaterThan(0);
        edited.Should().BeGreaterThan(resources / 2, "most SimData resources have a table with a structure and a row");
    }

    /// <summary>The first cell of 4 bytes or more in row 0 of a table.</summary>
    private static (SimDataTable Table, SimDataField Field)? FirstCell(SimDataResource resource)
    {
        foreach (var table in resource.Tables)
        {
            if (table.Schema is not { } schema || table.RowCount == 0)
                continue;
            foreach (var field in schema.Fields)
            {
                if (table.GetFieldBytes(0, field).Length >= 4)
                    return (table, field);
            }
        }

        return null;
    }
}
