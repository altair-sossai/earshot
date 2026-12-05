using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;

namespace Earshot.App.Controls;

/// <summary>One line of a settings card: the setting's name, a "?" with what it does, and its control on the right.</summary>
public sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public static readonly DependencyProperty InfoProperty =
        DependencyProperty.Register(nameof(Info), typeof(string), typeof(SettingRow), new PropertyMetadata(null));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingRow), new PropertyMetadata(null));

    static SettingRow() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow), new FrameworkPropertyMetadata(typeof(SettingRow)));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>What the setting does: shown by the "?" next to the label (mouse, click or keyboard).</summary>
    public string? Info
    {
        get => (string?)GetValue(InfoProperty);
        set => SetValue(InfoProperty, value);
    }

    /// <summary>A short line under the label (state, path...), when the row needs one.</summary>
    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>
    /// The control of the row, when it has no text of its own (a list, a switch), is named after the row for screen
    /// readers; a button that says what it does ("Change…") keeps its words.
    /// </summary>
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (oldContent is DependencyObject old && BindingOperations.GetBinding(old, AutomationProperties.NameProperty)?.Source == this)
        {
            BindingOperations.ClearBinding(old, AutomationProperties.NameProperty);
        }

        if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
            string.IsNullOrEmpty(AutomationProperties.GetName(control)))
        {
            BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SettingRowAutomationPeer(this);

    /// <summary>The row as screen readers see it: a group named after the setting, with what it does as its help.</summary>
    private sealed class SettingRowAutomationPeer(SettingRow row) : FrameworkElementAutomationPeer(row)
    {
        protected override string GetNameCore() => AutomationProperties.GetName(row) is { Length: > 0 } name ? name : row.Label;

        protected override string GetHelpTextCore() => AutomationProperties.GetHelpText(row) is { Length: > 0 } help ? help : row.Info ?? row.Description ?? "";

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(SettingRow);
    }
}

/// <summary>The top of a settings page: its name and one sentence on what it is for.</summary>
public sealed class PageHeader : Control
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(PageHeader), new PropertyMetadata(""));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(PageHeader), new PropertyMetadata(null));

    static PageHeader() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(PageHeader), new FrameworkPropertyMetadata(typeof(PageHeader)));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}

/// <summary>A rounded card holding <see cref="SettingRow"/>s, with a thin line between them.</summary>
public sealed class SettingsCard : ItemsControl
{
    static SettingsCard() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingsCard), new FrameworkPropertyMetadata(typeof(SettingsCard)));

    public SettingsCard() => AlternationCount = int.MaxValue;
}
