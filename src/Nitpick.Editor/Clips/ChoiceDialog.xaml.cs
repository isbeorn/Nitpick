using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nitpick.Editor.Clips;

/// <summary>A question with named answers, which a message box cannot show.</summary>
internal sealed partial class ChoiceDialog : Window
{
    private int _choice = -1;

    /// <param name="detail">A second, smaller line, or null.</param>
    /// <param name="choices">Button labels. A button called <c>Cancel</c> is also what Esc does.</param>
    /// <param name="preferred">The highlighted button that Enter presses, or -1.</param>
    internal ChoiceDialog(string message, string? detail, IReadOnlyList<string> choices, int preferred)
    {
        InitializeComponent();
        Message.Text = message;
        Detail.Text = detail;
        Detail.Visibility = detail is null ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < choices.Count; i++)
        {
            int index = i;
            var button = new Button
            {
                Content = choices[i],
                Style = (Style)FindResource("TextButton"),
                Focusable = true,
                MinWidth = 80,
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = i == preferred,
                IsCancel = choices[i] == "Cancel",
                Background = (Brush)FindResource(i == preferred ? "AccentBrush" : "HoverBrush"),
            };
            button.Click += (_, _) =>
            {
                _choice = index;
                Close();
            };
            Buttons.Children.Add(button);
        }

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
                Close();
        };
    }

    /// <summary>Asks and waits for the answer.</summary>
    /// <returns>The position of the chosen button, or -1 if the dialog was closed otherwise.</returns>
    internal static int Ask(Window owner, string message, string? detail, int preferred, params string[] choices)
    {
        var dialog = new ChoiceDialog(message, detail, choices, preferred) { Owner = owner };
        dialog.ShowDialog();
        return dialog._choice;
    }
}
