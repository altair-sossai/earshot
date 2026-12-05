using System.Windows;
using System.Windows.Controls;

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
}

/// <summary>A rounded card holding <see cref="SettingRow"/>s, with a thin line between them.</summary>
public sealed class SettingsCard : ItemsControl
{
    static SettingsCard() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingsCard), new FrameworkPropertyMetadata(typeof(SettingsCard)));

    public SettingsCard() => AlternationCount = int.MaxValue;
}
