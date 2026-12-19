using System.Reflection;
using TS4Tools.Package;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Makes the in-place save of a package fail at the point where it starts to write over the package file, so that
/// the package keeps the saved data in a recovery file and throws <see cref="PackageSaveDamagedException"/>, as after
/// a real failure of the disk (issue #157).
/// </summary>
/// <remarks>
/// The seam of the package (<c>DbpfPackage.BeforeOverwriteForTesting</c>) is internal to TS4Tools.Core, and that
/// library grants its internals to its own tests and to the command-line tool only. So this class sets the seam
/// through reflection. It throws if the seam is gone, so that a rename cannot turn these tests into tests of
/// nothing.
/// </remarks>
internal static class OverwriteFailure
{
    /// <summary>The text of the simulated failure.</summary>
    public const string Text = "simulated disk failure";

    /// <summary>Makes each later in-place save of <paramref name="package"/> fail while it writes over the file.</summary>
    public static void Arm(DbpfPackage package)
    {
        var seam = typeof(DbpfPackage).GetProperty("BeforeOverwriteForTesting", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("DbpfPackage.BeforeOverwriteForTesting was not found.");
        seam.SetValue(package, (Action)(() => throw new IOException(Text)));
    }
}
