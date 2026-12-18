// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs (the legacy grid). Legacy has no
// counterpart of this class: its grid is the WinForms PropertyGrid, which reads the value of the property again after
// each edit, also after a setter that throws.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Makes a cell control of the property grid show the value of its row again after the row refused a write
/// (issue #282). Set <c>IsEnabled="True"</c> on a <see cref="CheckBox"/>, <see cref="TextBox"/> or
/// <see cref="ComboBox"/> whose value property is bound two-way to a <see cref="PropertyItem"/>.
/// </summary>
/// <remarks>
/// <para>
/// Why the cell needs it: a binding expression of Avalonia keeps the last value that it gave to the control
/// (<c>UntypedBindingExpressionBase.PublishValue</c>), and a write from the control to the row does not change that
/// value. When the setter of the property refuses the write, the row keeps its value, so a change signal of the row
/// gives the binding a value that is equal to the one that it keeps, and the binding does not give it to the control.
/// The control keeps the refused value. <c>BindingExpressionBase.UpdateTarget</c> gives the value to the control in all
/// cases, so this class calls it.
/// </para>
/// <para>
/// When to call it: a refused write raises no change of the value of the row (the grid would report it as an edit), but
/// it raises <see cref="PropertyItem.WriteError"/>, and so does a text that does not parse. The row raises it inside
/// the write of the binding, while the control still sets its own property, so the reset is posted to the dispatcher.
/// A row above a refusing row raises the error too, and its cell is reset then: that reads the value that it already
/// shows, so it changes nothing.
/// </para>
/// <para>
/// The handler is on the row only while the control is in the visual tree (<see cref="RowChangeSubscription"/>).
/// </para>
/// </remarks>
public sealed class RefusedWriteReset
{
    /// <summary>Whether the control is reset after a refused write of its row.</summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<RefusedWriteReset, Control, bool>("IsEnabled");

    private static readonly AttachedProperty<RefusedWriteReset?> StateProperty =
        AvaloniaProperty.RegisterAttached<RefusedWriteReset, Control, RefusedWriteReset?>("State");

    private readonly Control _control;
    private readonly AvaloniaProperty _valueProperty;
    private readonly RowChangeSubscription _subscription;

    static RefusedWriteReset()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>(OnIsEnabledChanged);
    }

    private RefusedWriteReset(Control control, AvaloniaProperty valueProperty)
    {
        _control = control;
        _valueProperty = valueProperty;
        _subscription = new RowChangeSubscription(OnRowChanged);
    }

    public static bool GetIsEnabled(Control control) => control.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Control control, bool value) => control.SetValue(IsEnabledProperty, value);

    /// <summary>Whether the handler of <paramref name="control"/> is on its row now (for tests).</summary>
    internal static bool IsListening(Control control) => control.GetValue(StateProperty)?._subscription.SubscribedRow != null;

    /// <summary>The property of <paramref name="control"/> that shows the value of the row.</summary>
    private static AvaloniaProperty? ValuePropertyOf(Control control) => control switch
    {
        CheckBox => CheckBox.IsCheckedProperty,
        TextBox => TextBox.TextProperty,
        ComboBox => ComboBox.SelectedItemProperty,
        _ => null,
    };

    private static void OnIsEnabledChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.GetValue(StateProperty)?.Stop();
        control.ClearValue(StateProperty);
        if (e.NewValue is not true) return;
        var valueProperty = ValuePropertyOf(control)
            ?? throw new NotSupportedException($"{nameof(RefusedWriteReset)} does not support a {control.GetType().Name}.");
        var state = new RefusedWriteReset(control, valueProperty);
        control.SetValue(StateProperty, state);
        state.Start();
    }

    private void Start()
    {
        _control.AttachedToVisualTree += OnAttachedToVisualTree;
        _control.DetachedFromVisualTree += OnDetachedFromVisualTree;
        _control.DataContextChanged += OnDataContextChanged;
        _subscription.SetRow(_control.DataContext as PropertyItem);
        _subscription.SetAttached(TopLevel.GetTopLevel(_control) != null);
    }

    private void Stop()
    {
        _control.AttachedToVisualTree -= OnAttachedToVisualTree;
        _control.DetachedFromVisualTree -= OnDetachedFromVisualTree;
        _control.DataContextChanged -= OnDataContextChanged;
        _subscription.SetAttached(false);
        _subscription.SetRow(null);
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e) => _subscription.SetAttached(true);

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e) => _subscription.SetAttached(false);

    private void OnDataContextChanged(object? sender, EventArgs e) => _subscription.SetRow(_control.DataContext as PropertyItem);

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PropertyItem.WriteError) || sender is not PropertyItem { WriteError: not null } row) return;
        Dispatcher.UIThread.Post(() => Reset(row));
    }

    private void Reset(PropertyItem row)
    {
        // The cell may show another row by now, or none: then its binding is right already.
        if (!ReferenceEquals(_subscription.SubscribedRow, row)) return;
        BindingOperations.GetBindingExpressionBase(_control, _valueProperty)?.UpdateTarget();
    }
}
