// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs (the legacy grid). Legacy has no
// counterpart of this class: its grid is the WinForms PropertyGrid, which reads the value of the property again after
// each edit, also after a setter that throws.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Makes a cell control of the property grid show the value of its row again (issue #282). It does that at two times:
/// after the row refused a write (each control), and each time a <see cref="TextBox"/> loses the focus, so that a text
/// that the row took shows in the form of the grid (<c>1</c> becomes <c>0x00000001</c>). Set <c>IsEnabled="True"</c>
/// on a <see cref="CheckBox"/>, <see cref="TextBox"/> or <see cref="ComboBox"/> whose value property is bound two-way
/// to a <see cref="PropertyItem"/>.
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
/// A row above a refusing row raises the error too, and its cell is reset then: that reads the value of its row again.
/// </para>
/// <para>
/// A text box is also reset each time it loses the focus, after its binding wrote the text (the binding writes on
/// LostFocus). That covers a text that the row takes but shows in another form: a uint cell that shows
/// <c>0x00000001</c> takes <c>1</c>, its value does not change, so the binding does not give the shown text back and
/// the box would keep <c>1</c>. A text box that has the keyboard focus is never reset: it can hold text that the user
/// typed and did not commit yet, and an error that climbs from a row below, a refused list command or a late
/// asynchronous write must not replace it. Its own refused write comes after LostFocus, so that one still resets it.
/// An open context menu of the text box (Cut, Copy, Paste) counts as the focus: it takes the focus while the user
/// still edits, the binding writes the text at that moment, and a reset would replace the text that the paste goes
/// into. The next loss of the focus after the menu closed resets the box.
/// </para>
/// <para>
/// The handler is on the row only while the control is in the visual tree (<see cref="RowChangeSubscription"/>).
/// </para>
/// <para>
/// The other cell templates of the grid do not use it: the read-only <see cref="TextBlock"/> writes nothing, and
/// <see cref="TgiBlockSelectorControl"/> and <see cref="BinaryPropertyEditorControl"/> are not bound two-way to the
/// row; they listen to the row themselves and read its value again on each change.
/// </para>
/// </remarks>
public sealed class RefusedWriteReset
{
    /// <summary>
    /// Whether the control shows the value of its row again after the row refused a write, and, for a
    /// <see cref="TextBox"/>, also each time it loses the focus. Without it, a cell keeps a refused value, and a text
    /// box keeps a text that the row took in another form.
    /// </summary>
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

    /// <summary>The row that has the handler of <paramref name="control"/> now, or null (for tests).</summary>
    internal static PropertyItem? ListenedRow(Control control) => control.GetValue(StateProperty)?._subscription.SubscribedRow;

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
        if (_control is TextBox) _control.LostFocus += OnLostFocus;
        _subscription.SetRow(_control.DataContext as PropertyItem);
        _subscription.SetAttached(_control.IsAttachedToVisualTree());
    }

    private void Stop()
    {
        _control.AttachedToVisualTree -= OnAttachedToVisualTree;
        _control.DetachedFromVisualTree -= OnDetachedFromVisualTree;
        _control.DataContextChanged -= OnDataContextChanged;
        if (_control is TextBox) _control.LostFocus -= OnLostFocus;
        _subscription.SetAttached(false);
        _subscription.SetRow(null);
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e) => _subscription.SetAttached(true);

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e) => _subscription.SetAttached(false);

    private void OnDataContextChanged(object? sender, EventArgs e) => _subscription.SetRow(_control.DataContext as PropertyItem);

    private void OnLostFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_subscription.SubscribedRow is { } row) Dispatcher.UIThread.Post(() => Reset(row));
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PropertyItem.WriteError) || sender is not PropertyItem { WriteError: not null } row) return;
        Dispatcher.UIThread.Post(() => Reset(row));
    }

    private void Reset(PropertyItem row)
    {
        // The cell may show another row by now, or none, or be out of the tree: then the reset is of no use, because a
        // change of the data context already gave the control the value of its new row. A reset then reads the value
        // that the control already shows, so no test can see this guard. It only saves the work.
        if (!ReferenceEquals(_subscription.SubscribedRow, row)) return;
        // Text that the user typed and did not commit yet stays. The context menu of a text box (Cut, Copy, Paste)
        // takes the focus while the user still edits, so an open menu counts as the focus: the test that
        // TextBox.OnLostFocus makes. The next real loss of the focus, after the menu closed, resets the box.
        if (_control is TextBox box && (box.IsKeyboardFocusWithin || box.ContextFlyout?.IsOpen == true
            || box.ContextMenu?.IsOpen == true)) return;
        BindingOperations.GetBindingExpressionBase(_control, _valueProperty)?.UpdateTarget();
    }
}
