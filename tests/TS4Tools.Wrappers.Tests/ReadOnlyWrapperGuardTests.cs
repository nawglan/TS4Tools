using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;
using ReadOnlyAttribute = System.ComponentModel.ReadOnlyAttribute;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// A wrapper whose writer only returns the bytes that it read carries <see cref="ReadOnlyAttribute"/> with
/// <c>true</c>, so that the property grid of the application offers no edit that would never be saved (issue #262
/// point 2). And a wrapper with the attribute has such a writer, except the listed exceptions.
/// </summary>
/// <remarks>
/// <para>
/// The guard reads the IL of the <c>Serialize</c> method that each wrapper type uses, not its source text. A text
/// guard sees only the forms that its pattern names (<c>=&gt; _raw;</c>), and misses a block body
/// (<c>{ return _rawData; }</c>), another field name or a wrapper that inherits the writer. The IL is the same for all
/// of those. The guard accepts only this sequence, with <c>nop</c> skipped: load <c>this</c>, load one field, an
/// optional call of <c>op_Implicit</c> (a <c>byte[]</c> field converted to <c>ReadOnlyMemory&lt;byte&gt;</c>), the
/// optional store, branch and load of a local that a Debug build adds for a block body, and return. Any other
/// instruction means that the writer does more, so the wrapper is not one of this kind.
/// </para>
/// <para>
/// Legacy has no counterpart: the legacy grid decides only by "the property has no setter"
/// (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 194-199 and 286-295).
/// </para>
/// </remarks>
public sealed class ReadOnlyWrapperGuardTests
{
    /// <summary>
    /// Wrappers that carry the attribute although their writer can write from the model, with the reason.
    /// </summary>
    private static readonly Dictionary<Type, string> MarkedWithAModelWriter = new()
    {
        // The writer writes the model only after a cell edit of the viewer (SimDataTable.DataChanged marks the
        // resource changed). The model objects that a property grid reaches have init-only setters that mark
        // nothing, so a grid edit would not be saved.
        [typeof(SimDataResource)] = "a grid edit does not mark the resource changed",
    };

    private static IEnumerable<Type> WrapperTypes() =>
        typeof(SimDataResource).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(TypedResource).IsAssignableFrom(t));

    private static bool IsMarkedReadOnly(Type type) =>
        type.GetCustomAttribute<ReadOnlyAttribute>(inherit: true)?.IsReadOnly == true;

    private static MethodInfo SerializeOf(Type type) =>
        type.GetMethod("Serialize", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)
        ?? throw new InvalidOperationException($"{type.Name} has no Serialize method");

    /// <summary>
    /// Gets whether the IL of <paramref name="method"/> only returns a field of the instance (see the remarks of the
    /// class).
    /// </summary>
    internal static bool OnlyReturnsAField(MethodInfo method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null) return false;

        var ops = new List<(byte Op, int Token)>();
        for (int i = 0; i < il.Length;)
        {
            byte op = il[i++];
            switch (op)
            {
                case 0x00: // nop
                    continue;
                case 0x02: // ldarg.0
                case 0x06: // ldloc.0
                case 0x0A: // stloc.0
                case 0x2A: // ret
                    ops.Add((op, 0));
                    break;
                case 0x2B: // br.s
                    if (i + 1 > il.Length) return false;
                    if (il[i] != 0) return false; // only the branch to the next instruction of a Debug block body
                    i += 1;
                    ops.Add((op, 0));
                    break;
                case 0x7B: // ldfld
                case 0x28: // call
                    if (i + 4 > il.Length) return false;
                    ops.Add((op, BitConverter.ToInt32(il, i)));
                    i += 4;
                    break;
                default:
                    return false;
            }
        }

        int k = 0;
        bool Next(byte op) => k < ops.Count && ops[k].Op == op && ++k > 0;
        if (!Next(0x02) || !Next(0x7B)) return false;
        if (k < ops.Count && ops[k].Op == 0x28)
        {
            if (method.Module.ResolveMethod(ops[k].Token)?.Name != "op_Implicit") return false;
            k++;
        }
        if (k < ops.Count && ops[k].Op == 0x0A && !(Next(0x0A) && Next(0x2B) && Next(0x06))) return false;
        return Next(0x2A) && k == ops.Count;
    }

    [Fact]
    public void Guard_FindsTheStoredBytesWritersAndNotTheModelWriters()
    {
        // So that a decoder that matches nothing (for example after a compiler change) does not pass the guard below.
        OnlyReturnsAField(SerializeOf(typeof(MagalogResource))).Should().BeTrue("its writer is => _raw");
        OnlyReturnsAField(SerializeOf(typeof(ThumbnailResource))).Should().BeTrue("its writer is a block body that returns _rawData");
        OnlyReturnsAField(SerializeOf(typeof(EffectsResource))).Should().BeTrue("it inherits => _raw");
        OnlyReturnsAField(SerializeOf(typeof(StblResource))).Should().BeFalse("it writes its entries");
        OnlyReturnsAField(SerializeOf(typeof(TextResource))).Should().BeFalse("it writes its text after an edit");
        WrapperTypes().Count(t => OnlyReturnsAField(SerializeOf(t))).Should().BeGreaterThan(30);
    }

    /// <summary>
    /// Every wrapper whose writer only returns the stored bytes carries the attribute. If this fails for a new wrapper,
    /// add <c>[ReadOnly(true)]</c> to it with a comment line, or make its writer write from its model.
    /// </summary>
    [Fact]
    public void EveryStoredBytesWriter_IsMarkedReadOnly()
    {
        var unmarked = WrapperTypes()
            .Where(t => OnlyReturnsAField(SerializeOf(t)) && !IsMarkedReadOnly(t))
            .Select(t => t.FullName)
            .ToList();

        unmarked.Should().BeEmpty("a property grid edit of such a wrapper would be shown and never saved");
    }

    /// <summary>
    /// A wrapper with the attribute writes only its stored bytes, or it is a listed exception. If this fails, the
    /// wrapper now writes from its model: remove the attribute, so that the property grid can edit it again.
    /// </summary>
    [Fact]
    public void EveryMarkedWrapper_WritesOnlyTheStoredBytesOrIsAListedException()
    {
        var marked = WrapperTypes().Where(IsMarkedReadOnly).ToList();
        marked.Should().Contain(MarkedWithAModelWriter.Keys);

        var wrong = marked
            .Where(t => !OnlyReturnsAField(SerializeOf(t)) && !MarkedWithAModelWriter.ContainsKey(t))
            .Select(t => t.FullName)
            .ToList();

        wrong.Should().BeEmpty("the attribute takes the property grid away from a wrapper that could save its edits");
    }
}
