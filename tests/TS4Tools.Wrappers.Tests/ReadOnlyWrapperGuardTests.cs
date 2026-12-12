using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;
using ReadOnlyAttribute = System.ComponentModel.ReadOnlyAttribute;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Guards the <see cref="ReadOnlyAttribute"/> mark of the wrappers. The mark means: no change that a property grid can
/// make to an object of the type reaches the data that the wrapper writes. A property grid changes an object through
/// the public setters of its properties, at any depth, and through list edits in place. So the property grid of the
/// application offers no edit for a marked type, because the edit would be shown and never saved (issue #262 point 2).
/// </summary>
/// <remarks>
/// <para>
/// The mark is not a statement about the writer, and it does not say that the data of the wrapper cannot change. A
/// method that replaces the stored bytes (for example <c>ImageResource.SetImageData</c> or
/// <c>RleResource.ImportToRle</c>) does not count, because a property grid calls no method.
/// </para>
/// <para>
/// The guard cannot test that meaning directly, so it finds candidates by the form of the writer: a writer that only
/// returns a stored field writes nothing of the model, so no property edit reaches its data, unless a setter replaces
/// that field. Each candidate must carry the mark or be listed in <see cref="UnmarkedStoredBytesWriters"/> with the
/// setter that makes a grid edit reach the data. Each marked type must be a candidate or be listed in
/// <see cref="MarkedWithAModelWriter"/> with the reason that a grid edit does not reach the data.
/// </para>
/// <para>
/// The guard reads the IL of the <c>Serialize</c> method that each wrapper type uses, not its source text. A text
/// guard sees only the forms that its pattern names (<c>=&gt; _raw;</c>), and misses a block body
/// (<c>{ return _rawData; }</c>), another field name or a wrapper that inherits the writer. The IL is the same for all
/// of those. The guard accepts only this sequence, with <c>nop</c> skipped: load <c>this</c>, load one field, an
/// optional call of <c>op_Implicit</c> (a <c>byte[]</c> field converted to <c>ReadOnlyMemory&lt;byte&gt;</c>), the
/// optional store, branch and load of a local that a Debug build adds for a block body, and return. Any other
/// instruction means that the writer does more, so the wrapper is not a candidate.
/// </para>
/// <para>
/// What the guard does not find, and the mark cannot state, because the mark is for a type and not for one object:
/// <list type="bullet">
/// <item>A writer that returns the stored bytes for some objects only. <c>RigResource</c> returns them for the two
/// Granny formats and writes its model for the Clear format. Its property grid stays writable, and a grid edit of a
/// Granny rig would not be saved. All 19,244 rigs of the game install that was measured on 2026-12-11 are in the
/// Clear format.</item>
/// <item>A writer that returns the stored bytes when the data did not parse (<c>BoneResource</c>,
/// <c>GeomListResource</c>, <c>ClipResource</c>, <c>StyleLookResource</c>). The model of such an object is empty.</item>
/// <item>A writer that returns the stored bytes through a call that is not <c>op_Implicit</c>, for example
/// <c>=&gt; RawData</c>. No wrapper has that form.</item>
/// </list>
/// If one of these becomes a real case, the property grid needs a signal for one object, not a mark of the type.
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

    /// <summary>
    /// Wrappers whose writer only returns a stored field and that must not carry the attribute, with the reason: a
    /// public property setter replaces that field, so a property grid edit of it is saved. No wrapper is of this kind
    /// today (<c>ImageResource</c>, <c>RleResource</c> and <c>ThumbnailResource</c> replace the field through methods
    /// only). Add a wrapper here when it gets such a setter, and remove its attribute.
    /// </summary>
    private static readonly Dictionary<Type, string> UnmarkedStoredBytesWriters = [];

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
    /// Every wrapper whose writer only returns a stored field carries the attribute, or is listed in
    /// <see cref="UnmarkedStoredBytesWriters"/>.
    /// </summary>
    [Fact]
    public void EveryStoredBytesWriter_IsMarkedReadOnlyOrIsAListedException()
    {
        var unmarked = WrapperTypes()
            .Where(t => OnlyReturnsAField(SerializeOf(t)) && !IsMarkedReadOnly(t)
                && !UnmarkedStoredBytesWriters.ContainsKey(t))
            .Select(t => t.FullName)
            .ToList();

        unmarked.Should().BeEmpty(
            "the writer of such a wrapper writes nothing of its model. If no public property setter of the type "
            + "changes the stored bytes, a property grid edit would be shown and never saved: add [ReadOnly(true)] to "
            + "the type with a comment line. If a public property setter does replace the stored bytes, a grid edit "
            + "of that property is saved: list the type in UnmarkedStoredBytesWriters with that setter as the reason");
    }

    /// <summary>
    /// A wrapper with the attribute has a writer that only returns a stored field, or it is listed in
    /// <see cref="MarkedWithAModelWriter"/>.
    /// </summary>
    [Fact]
    public void EveryMarkedWrapper_WritesOnlyTheStoredBytesOrIsAListedException()
    {
        var wrong = WrapperTypes()
            .Where(t => IsMarkedReadOnly(t) && !OnlyReturnsAField(SerializeOf(t))
                && !MarkedWithAModelWriter.ContainsKey(t))
            .Select(t => t.FullName)
            .ToList();

        wrong.Should().BeEmpty(
            "the writer of such a wrapper writes from its model, so the attribute can take the property grid away "
            + "from edits that would be saved. If a property grid edit now reaches the written data, remove the "
            + "attribute. If it does not (as for SimData), list the type in MarkedWithAModelWriter with the reason");
    }

    /// <summary>
    /// An entry of an exception list that no longer is an exception must go, so that the lists stay true.
    /// </summary>
    [Fact]
    public void TheExceptionLists_HoldOnlyRealExceptions()
    {
        MarkedWithAModelWriter.Keys
            .Where(t => !IsMarkedReadOnly(t) || OnlyReturnsAField(SerializeOf(t)))
            .Select(t => t.FullName)
            .Should().BeEmpty("each entry is a marked wrapper whose writer can write from the model");

        UnmarkedStoredBytesWriters.Keys
            .Where(t => IsMarkedReadOnly(t) || !OnlyReturnsAField(SerializeOf(t)))
            .Select(t => t.FullName)
            .Should().BeEmpty("each entry is an unmarked wrapper whose writer only returns a stored field");
    }
}
