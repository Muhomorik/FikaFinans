using FikaFinans.Wpf.Interop;

namespace FikaFinans.Wpf.Services;

/// <summary>
/// Default <see cref="IConfirmDialogService"/>: the Windows task dialog, owned by the main
/// window so it opens centred on it.
/// </summary>
public sealed class TaskDialogConfirmService : IConfirmDialogService
{
    /// <inheritdoc />
    public bool Confirm(string title, string question, string details)
        => TaskDialog.Confirm(System.Windows.Application.Current?.MainWindow, title, question, details);
}
