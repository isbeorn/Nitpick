using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nitpick.Editor.Ui;

/// <summary>A question with named answers, which a message box cannot show.</summary>
internal sealed partial class ChoiceDialog : Window
{
    /// <summary>The answer if the user does not want any of the choices.</summary>
    internal const int Cancelled = -1;

    private int _choice = Cancelled;

    /// <param name="detail">A second, smaller line, or null.</param>
    /// <param name="choices">Button labels. A button to cancel follows them.</param>
    /// <param name="preferred">The highlighted button that Enter presses, or -1 for the one that cancels.</param>
    internal ChoiceDialog(string message, string? detail, IReadOnlyList<string> choices, int preferred)
    {
        InitializeComponent();
        Message.Text = message;
        Detail.Text = detail;
        Detail.Visibility = detail is null ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < choices.Count; i++)
            Add(choices[i], i);
        Add(Strings.Cancel, Cancelled);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
                Close();
        };

        void Add(string text, int choice)
        {
            var button = new Button
            {
                Content = text,
                Style = (Style)FindResource("TextButton"),
                Focusable = true,
                MinWidth = 80,
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = choice == preferred,
                IsCancel = choice == Cancelled,
                Background = (Brush)FindResource(choice == preferred ? "AccentBrush" : "HoverBrush"),
            };
            button.Click += (_, _) =>
            {
                _choice = choice;
                Close();
            };
            Buttons.Children.Add(button);
        }
    }

    /// <summary>Asks and waits for the answer.</summary>
    /// <returns>The position of the chosen button, or <see cref="Cancelled"/>.</returns>
    internal static int Ask(Window owner, string message, string? detail, int preferred, params string[] choices)
    {
        var dialog = new ChoiceDialog(message, detail, choices, preferred) { Owner = owner };
        dialog.ShowDialog();
        return dialog._choice;
    }

    /// <summary>Asks with a checkbox above the buttons.</summary>
    /// <param name="option">Label of the checkbox.</param>
    /// <param name="isChecked">Whether the user checked it, whatever the answer is.</param>
    /// <inheritdoc cref="Ask(Window, string, string?, int, string[])"/>
    internal static int Ask(
        Window owner, string message, string? detail, string option, out bool isChecked, int preferred, params string[] choices)
    {
        var dialog = new ChoiceDialog(message, detail, choices, preferred) { Owner = owner };
        dialog.Option.Content = option;
        dialog.Option.Visibility = Visibility.Visible;
        dialog.ShowDialog();
        isChecked = dialog.Option.IsChecked == true;
        return dialog._choice;
    }
}
