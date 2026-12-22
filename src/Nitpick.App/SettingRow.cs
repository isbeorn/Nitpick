using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Nitpick.App;

/// <summary>One setting: title and explanation on the left, the control on the right.</summary>
internal sealed class SettingRow : ContentControl
{
    internal static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(SettingRow), new PropertyMetadata("", (row, _) => ((SettingRow)row).NameContent()));

    internal static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingRow));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Shown below the title, or null.</summary>
    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        NameContent();
    }

    /// <summary>Screen readers would otherwise find a control without a name.</summary>
    private void NameContent()
    {
        if (Content is UIElement control)
            AutomationProperties.SetName(control, Title);
    }
}
