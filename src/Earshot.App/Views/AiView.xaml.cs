using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Earshot.App.ViewModels;

namespace Earshot.App.Views;

public partial class AiView : UserControl
{
    public AiView() => InitializeComponent();

    private AiViewModel? Page => DataContext as AiViewModel;

    /// <summary>
    /// Hands the typed API key to the page, which saves it in the Windows Credential Manager, and empties the box (a
    /// password box: the key is never shown, bound or kept by the page).
    /// </summary>
    private async void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password;
        KeyBox.Clear();
        if (key.Length > 0 && Page is { } page)
        {
            await page.SaveKeyAsync(key);
        }
    }

    private void KeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveKey_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Page is { Key.IsEditingKey: true })
        {
            CancelKey_Click(sender, e);
            e.Handled = true;
        }
    }

    /// <summary>Opens the empty box to paste a new key over the saved one.</summary>
    private void ReplaceKey_Click(object sender, RoutedEventArgs e)
    {
        KeyBox.Clear();
        Page?.Key.EditKeyCommand.Execute(null);
        Dispatcher.BeginInvoke(() => KeyBox.Focus(), DispatcherPriority.Input);
    }

    /// <summary>Closes the box, forgetting what was typed in it, and keeps the saved key.</summary>
    private void CancelKey_Click(object sender, RoutedEventArgs e)
    {
        KeyBox.Clear();
        Page?.Key.CancelEditKeyCommand.Execute(null);
    }

    /// <summary>"Another model": Enter uses the typed ID.</summary>
    private void CustomModel_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ComboBox box)
        {
            box.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
            e.Handled = true;
        }
    }

    /// <summary>"Another model": a model picked from the key's list is used right away (the text changes after the selection).</summary>
    private void CustomModel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: not null } box)
        {
            Dispatcher.BeginInvoke(() => box.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource(), DispatcherPriority.Background);
        }
    }
}
