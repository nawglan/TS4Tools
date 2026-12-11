// Source: no legacy counterpart (test helper).

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Finds the files that Sims 4 Studio wrote and that tests compare with game data. They are not part of the repository:
/// the folder is <c>TS4TOOLS_S4S_SAMPLES</c>, or <c>artifacts/s4s-dumps</c> under the folder that holds <c>TS4Tools.sln</c>.
/// </summary>
internal static class S4sSamples
{
    /// <summary>The full path of the sample file, or null when it does not exist.</summary>
    public static string? Path(string fileName)
    {
        var folder = Environment.GetEnvironmentVariable("TS4TOOLS_S4S_SAMPLES");
        if (string.IsNullOrWhiteSpace(folder))
        {
            var root = RepositoryRoot();
            if (root is null)
                return null;
            folder = System.IO.Path.Combine(root, "artifacts", "s4s-dumps");
        }

        var path = System.IO.Path.Combine(folder, fileName);
        return File.Exists(path) ? path : null;
    }

    private static string? RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "TS4Tools.sln")))
                return dir.FullName;
        }
        return null;
    }
}
