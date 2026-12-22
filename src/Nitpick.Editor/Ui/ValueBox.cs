using System.Windows.Controls;
using System.Windows.Input;

namespace Nitpick.Editor.Ui;

/// <summary>Shared behavior of the small text boxes in the toolbar.</summary>
internal static class ValueBox
{
    /// <param name="apply">Uses the typed text. Called when the box loses focus.</param>
    /// <param name="current">Returns the value to show when nothing is typed.</param>
    /// <param name="finished">Moves the focus elsewhere after Enter or Esc.</param>
    internal static void Connect(TextBox box, Action<string> apply, Func<string> current, Action finished)
    {
        box.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape))
                return;

            if (e.Key == Key.Escape)
                box.Text = current();
            e.Handled = true;
            finished();
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            if (box.Text != current())
                apply(box.Text);
            box.Text = current();
        };

        // The box is full, so a new value can only be typed or pasted over a selected old one.
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (box.IsKeyboardFocused)
                return;

            box.Focus();
            e.Handled = true;
        };
    }
}
