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
            // The sum is in 32 bits without a check, as in the reader (an offset can point backwards), and a cell
            // that does not fit in the data is a failure line, not an exception that would end the run.
            const int RowDataOffsetInEntry = 0x14;
            uint offsetPlace = table.Position + RowDataOffsetInEntry;
            long cell = unchecked(offsetPlace + BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan((int)offsetPlace))) + (long)field.DataOffset;
            uint old = table.GetUInt32(0, field);
            if (cell + 4 > stored.Length || BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan((int)cell)) != old)
            {
                failures.Add($"{entry.Key}: the cell at 0x{cell:X} reads another value than the file holds there, or is not inside the data");
                continue;
            }

            int position = (int)cell;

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

    /// <summary>
    /// Each column of the game has a type of the game's type table, lies inside the row of its schema and shares no
    /// byte with another column. An edit of one cell of each type, through the setter of that type, changes the
    /// bytes of that cell and no other byte (issue #289: the legacy type table gave a Boolean 4 bytes, so an edit
    /// wrote over the next 3 bytes).
    /// </summary>
    [Theory]
    [InlineData("Data/Client/ClientFullBuild0.package")]
    [InlineData("Data/Client/ClientDeltaBuild0.package")]
    public async Task EveryColumn_HasTheSizeOfItsGameType_AndAnEditOfEachTypeChangesThatCellOnly(string relativePath)
    {
        var path = RealDataCorpus.GamePath(relativePath);
        Assert.SkipUnless(File.Exists(path), $"{relativePath} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var failures = new List<string>();
        var editsByType = new SortedDictionary<uint, int>();
        int resources = 0, columns = 0;
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == 0x545AC67A).ToList())
        {
            byte[] stored = (await package.GetResourceDataAsync(entry)).ToArray();
            if (stored.Length == 0)
                continue;
            resources++;
            var resource = new SimDataResource(entry.Key, stored);

            foreach (var schema in resource.Schemas)
            {
                long end = 0;
                foreach (var field in schema.Fields.OrderBy(f => f.DataOffset))
                {
                    columns++;
                    if (field.TypeValue > (uint)SimDataType.Variant)
                    {
                        failures.Add($"{entry.Key}: column '{field.Name}' of '{schema.Name}' has the type {field.TypeValue}, which the game's table does not have");
                        continue;
                    }

                    int size = SimDataTypes.Size((SimDataType)field.TypeValue);
                    if (field.DataSize != size)
                        failures.Add($"{entry.Key}: column '{field.Name}' of '{schema.Name}' (type {field.TypeValue}) has the size {field.DataSize}, the game has {size}");
                    if (field.DataOffset < end || field.DataOffset + (long)size > schema.Size)
                        failures.Add($"{entry.Key}: column '{field.Name}' of '{schema.Name}' at {field.DataOffset} shares bytes with another column or ends after the row of {schema.Size} bytes");
                    end = field.DataOffset + (long)size;
                }
            }

            // One edit for each type that the resource has, in the first table that has a column of the type: the last
            // row, where a write that is too long reaches the next table.
            var done = new HashSet<uint>();
            foreach (var table in resource.Tables)
            {
                if (table.Schema is not { } schema || table.RowCount == 0)
                    continue;
                foreach (var field in schema.Fields)
                {
                    if (field.TypeValue > (uint)SimDataType.Variant || !done.Add(field.TypeValue))
                        continue;
                    int size = SimDataTypes.Size((SimDataType)field.TypeValue);
                    int row = table.RowCount - 1;
                    // The position of the cell comes from the stored bytes, as in the test above.
                    const int RowDataOffsetInEntry = 0x14;
                    uint offsetPlace = table.Position + RowDataOffsetInEntry;
                    long cell = unchecked(offsetPlace + BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan((int)offsetPlace)))
                        + ((long)row * schema.Size) + field.DataOffset;
                    if (cell < 0 || cell + size > stored.Length)
                    {
                        failures.Add($"{entry.Key}: the cell of column '{field.Name}' at 0x{cell:X} is not inside the data");
                        continue;
                    }

                    // The new value is the complement, so each byte of the cell changes. A Boolean changes from 0 to
                    // 1 or back.
                    byte[] expected = (byte[])stored.Clone();
                    var expectedCell = expected.AsSpan((int)cell, size);
                    try
                    {
                        if (field.Type == SimDataFieldType.Boolean)
                        {
                            bool old = stored[cell] != 0;
                            expectedCell[0] = old ? (byte)0 : (byte)1;
                            table.SetBoolean(row, field, !old);
                        }
                        else
                        {
                            foreach (ref byte b in expectedCell)
                                b = (byte)~b;
                            switch (size)
                            {
                                case 2:
                                    table.SetInt16(row, field, BinaryPrimitives.ReadInt16LittleEndian(expectedCell));
                                    break;
                                case 4 when field.Type == SimDataFieldType.Single:
                                    table.SetFloat(row, field, BinaryPrimitives.ReadSingleLittleEndian(expectedCell));
                                    break;
                                case 4:
                                    table.SetUInt32(row, field, BinaryPrimitives.ReadUInt32LittleEndian(expectedCell));
                                    break;
                                case 8:
                                    table.SetUInt64(row, field, BinaryPrimitives.ReadUInt64LittleEndian(expectedCell));
                                    break;
                                default:
                                    table.SetFieldBytes(row, field, expectedCell);
                                    break;
                            }
                        }
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                    {
                        failures.Add($"{entry.Key}: the edit of column '{field.Name}' (type {field.TypeValue}) was refused: {ex.Message}");
                        continue;
                    }

                    editsByType[field.TypeValue] = editsByType.GetValueOrDefault(field.TypeValue) + 1;
                    var written = resource.Data.Span;
                    if (!written.SequenceEqual(expected))
                    {
                        int first = written.CommonPrefixLength(expected);
                        failures.Add($"{entry.Key}: after an edit of column '{field.Name}' (type {field.TypeValue}, {size} bytes at 0x{cell:X}), first unexpected byte at 0x{first:X}");
                    }

                    table.SetFieldBytes(row, field, stored.AsSpan((int)cell, size));
                    if (!resource.Data.Span.SequenceEqual(stored))
                        failures.Add($"{entry.Key}: after the edit of column '{field.Name}' was set back, the bytes differ from the stored bytes");
                }
            }
        }

        output.WriteLine($"{relativePath}: {resources} SimData resources, {columns} columns, failures {failures.Count}");
        output.WriteLine("edits by type: " + string.Join(", ", editsByType.Select(p => $"{(SimDataType)p.Key} {p.Value}")));
        foreach (var f in failures.Take(20))
            output.WriteLine(f);
        failures.Should().BeEmpty();
        columns.Should().BeGreaterThan(0);
        editsByType.Keys.Should().Contain([(uint)SimDataType.Boolean, (uint)SimDataType.Int32, (uint)SimDataType.Single],
            "the game has columns of these types");
    }

    /// <summary>The first cell of 4 bytes in row 0 of a table.</summary>
    private static (SimDataTable Table, SimDataField Field)? FirstCell(SimDataResource resource)
    {
        foreach (var table in resource.Tables)
        {
            if (table.Schema is not { } schema || table.RowCount == 0)
                continue;
            foreach (var field in schema.Fields)
            {
                if (table.GetFieldBytes(0, field).Length == 4)
                    return (table, field);
            }
        }

        return null;
    }
}
