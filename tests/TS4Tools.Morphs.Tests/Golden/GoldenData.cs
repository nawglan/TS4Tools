// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs and MakeBoneDelta.cs: the golden tests compare the code of
// this repository with the output of the original MorphMaker code. See Data/README.md for where the files come from.

using System.IO.Compression;

namespace TS4Tools.Morphs.Tests.Golden;

/// <summary>Reads the files of the Data folder next to the test assembly.</summary>
internal static class GoldenData
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "Golden", "Data", name);

    public static byte[] ReadBytes(string name) => File.ReadAllBytes(Path(name));

    public static byte[] ReadGzip(string name)
    {
        using var file = File.OpenRead(Path(name));
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        var buffer = new MemoryStream();
        gzip.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>The lines of a TSV file, split at tabs; lines that start with # are skipped.</summary>
    public static List<string[]> ReadTsv(string name) =>
        [.. File.ReadAllLines(Path(name))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('\t'))];

    public static float Float(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    public static double Double(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    public static uint Bits(string hex) => uint.Parse(hex.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    public static ulong Bits64(string hex) => ulong.Parse(hex.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>The offset of the first byte that differs, or -1 when the arrays are equal.</summary>
    public static int FirstDifference(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        var common = Math.Min(expected.Length, actual.Length);
        for (var i = 0; i < common; i++)
        {
            if (expected[i] != actual[i])
                return i;
        }
        return expected.Length == actual.Length ? -1 : common;
    }
}
