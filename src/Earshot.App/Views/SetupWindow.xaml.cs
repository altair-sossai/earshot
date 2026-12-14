using System.Windows;
using Earshot.App.Localization;
using Earshot.App.ViewModels;
using MahApps.Metro.Controls;

namespace Earshot.App.Views;

/// <summary>First run: a <see cref="SetupView"/>, made again when the user picks another language (texts are read once).</summary>
public partial class SetupWindow : MetroWindow
{
    public SetupWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height); // a small or zoomed screen still shows the buttons
        Content = new SetupView();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SetupViewModel old)
            {
                old.LanguageChanged -= ShowAgain;
            }

            if (e.NewValue is SetupViewModel model)
            {
                model.LanguageChanged += ShowAgain;
            }
        };
    }

    /// <summary>Once the list that changed the language is done with its own event.</summary>
    private void ShowAgain() => Dispatcher.BeginInvoke(() =>
    {
        Title = Loc.T("setup.title");
        var view = new SetupView();
        view.Loaded += (_, _) => view.FocusLanguage();
        Content = view;
    });
}
