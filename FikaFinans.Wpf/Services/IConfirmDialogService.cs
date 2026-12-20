namespace FikaFinans.Wpf.Services;

/// <summary>Asks the user a Yes / No question before something that can't be taken back.</summary>
public interface IConfirmDialogService
{
    /// <param name="title">The dialog's window title.</param>
    /// <param name="question">The question, in the dialog's large type.</param>
    /// <param name="details">What happens on Yes, in the dialog's body.</param>
    /// <returns><c>true</c> only when the user pressed Yes.</returns>
    bool Confirm(string title, string question, string details);
}
