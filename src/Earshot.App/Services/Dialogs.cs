using System.Windows;
using Earshot.App.Localization;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Win32;

namespace Earshot.App.Services;

/// <summary>Questions and pickers the pages need (replaced by a fake in tests).</summary>
public interface IDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string yes);

    Task AlertAsync(string title, string message);

    string? PickFolder(string? initial);

    string? PickFile(string filter);
}

/// <summary>MahApps dialogs inside the main window, and the Windows folder/file pickers.</summary>
public sealed class Dialogs : IDialogs
{
    private static MetroWindow? Window => Application.Current?.MainWindow as MetroWindow;

    public async Task<bool> ConfirmAsync(string title, string message, string yes)
    {
        if (Window is not { } window)
        {
            return MessageBox.Show(message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        }

        var result = await window.ShowMessageAsync(title, message, MessageDialogStyle.AffirmativeAndNegative, new MetroDialogSettings
        {
            AffirmativeButtonText = yes,
            NegativeButtonText = Loc.T("common.cancel"),
            DefaultButtonFocus = MessageDialogResult.Negative,
            AnimateShow = false,
            AnimateHide = false,
        });
        return result == MessageDialogResult.Affirmative;
    }

    public async Task AlertAsync(string title, string message)
    {
        if (Window is not { } window)
        {
            MessageBox.Show(message, title);
            return;
        }

        await window.ShowMessageAsync(title, message, MessageDialogStyle.Affirmative, new MetroDialogSettings
        {
            AffirmativeButtonText = "OK",
            AnimateShow = false,
            AnimateHide = false,
        });
    }

    public string? PickFolder(string? initial)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = initial is not null && Directory.Exists(initial) ? initial : null };
        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FolderName : null;
    }

    public string? PickFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }
}
