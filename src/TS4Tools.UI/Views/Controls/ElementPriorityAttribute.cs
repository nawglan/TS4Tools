namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Attribute to specify display priority for a property.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi/Interfaces/AApiVersionedFields.cs ElementPriorityAttribute
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
public class ElementPriorityAttribute(int priority) : Attribute
{
    public int Priority { get; } = priority;
}
