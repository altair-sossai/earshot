using System.Windows.Controls;

namespace Earshot.App.Views;

/// <summary>The three steps of the first run, with what is downloading below them.</summary>
public partial class SetupView : UserControl
{
    public SetupView() => InitializeComponent();

    /// <summary>Back to the list just used, when the view was made again in another language.</summary>
    public void FocusLanguage() => AppLanguageBox.Focus();
}
