using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Earshot.App.ViewModels;

namespace Earshot.App.Views;

public partial class ModelsView : UserControl
{
    public ModelsView() => InitializeComponent();

    /// <summary>
    /// Hands the typed API key to the page, which saves it in the Windows Credential Manager, and empties the box (a
    /// password box: the key is never shown, bound or kept by the page).
    /// </summary>
    private async void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password;
        KeyBox.Clear();
        if (key.Length > 0 && DataContext is ModelsViewModel { Details: { } details })
        {
            await details.SaveKeyAsync(key);
        }
    }

    private void KeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveKey_Click(sender, e);
            e.Handled = true;
        }
    }
}
