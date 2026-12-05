using System.Windows;
using System.Windows.Controls;
using MahApps.Metro.IconPacks;

namespace Earshot.App.Controls;

/// <summary>A button's content: an icon, then its text. The button keeps its own accessible name.</summary>
public sealed class IconLabel : Control
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.Register(nameof(Kind), typeof(PackIconMaterialKind), typeof(IconLabel), new PropertyMetadata(PackIconMaterialKind.None));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(IconLabel), new PropertyMetadata(""));

    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(IconLabel), new PropertyMetadata(14.0));

    static IconLabel() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(IconLabel), new FrameworkPropertyMetadata(typeof(IconLabel)));

    public PackIconMaterialKind Kind
    {
        get => (PackIconMaterialKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The icon's width and height.</summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }
}
