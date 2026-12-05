using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Earshot.App.Localization;

namespace Earshot.App.Controls;

/// <summary>
/// The round "?" next to a setting: resting the mouse on it, clicking it or reaching it with Tab and pressing
/// Enter shows what the setting does. Screen readers read the same text.
/// </summary>
public sealed class HelpButton : Button
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(HelpButton), new PropertyMetadata(null, OnTextChanged));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(HelpButton), new PropertyMetadata(null, OnTextChanged));

    // A tooltip set as ToolTip must keep StaysOpen = true (WPF refuses otherwise): it is closed below instead.
    private readonly ToolTip _tip = new() { Placement = PlacementMode.Bottom };

    static HelpButton() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(HelpButton), new FrameworkPropertyMetadata(typeof(HelpButton)));

    public HelpButton()
    {
        _tip.PlacementTarget = this;
        ToolTip = _tip;
        ToolTipService.SetInitialShowDelay(this, 150);
        ToolTipService.SetShowDuration(this, 60_000);
        // Opened by a click or the keyboard, it closes when the mouse leaves, the focus moves on (a click
        // elsewhere, Tab) or Esc is pressed.
        LostKeyboardFocus += (_, _) => _tip.IsOpen = false;
        MouseLeave += (_, _) => _tip.IsOpen = false;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && _tip.IsOpen)
            {
                _tip.IsOpen = false;
                e.Handled = true;
            }
        };
        Build();
    }

    /// <summary>The setting's name, in bold above the text.</summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>What the setting does.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override void OnClick()
    {
        base.OnClick();
        _tip.IsOpen = !_tip.IsOpen;
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((HelpButton)d).Build();

    private void Build()
    {
        var panel = new StackPanel();
        if (Title is { Length: > 0 } title)
        {
            panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        }

        panel.Children.Add(new TextBlock { Text = Text ?? "", TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
        _tip.Content = panel;
        AutomationProperties.SetName(this, Title is { Length: > 0 } t ? $"{Loc.T("common.help")}: {t}" : Loc.T("common.help"));
        AutomationProperties.SetHelpText(this, Text ?? "");
    }
}
