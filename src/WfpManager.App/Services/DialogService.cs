using System.Windows;
using Microsoft.Win32;

namespace WfpManager.App.Services;

public interface IDialogService
{
    bool Confirm(string title, string message, bool warning = false);

    void Info(string title, string message);

    void Error(string title, Exception exception);

    string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null);
}

public sealed class DialogService : IDialogService
{
    private static Window? Owner => Application.Current?.MainWindow;

    public bool Confirm(string title, string message, bool warning = false)
        => MessageBox.Show(Owner!, message, title, MessageBoxButton.YesNo, warning ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No)
           == MessageBoxResult.Yes;

    public void Info(string title, string message)
        => MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string title, Exception exception)
        => MessageBox.Show(Owner!, exception.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = defaultFileName,
            InitialDirectory = initialDirectory ?? string.Empty,
            AddExtension = true,
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }
}
