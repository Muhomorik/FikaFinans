using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FikaFinans.Wpf.Interop;

/// <summary>
/// P/Invoke wrapper for the Win32 <c>TaskDialog</c> API in <c>comctl32.dll</c> v6, giving
/// the modern Windows 11 dialog (rounded corners, Segoe UI Variable, themed icons) that
/// <see cref="MessageBox"/> can't render — WPF's MessageBox still calls the legacy User32
/// path. WPF apps already ship the v6 manifest this API needs, so no extra wiring.
/// </summary>
internal static class TaskDialog
{
    [Flags]
    private enum CommonButtons
    {
        Ok = 0x0001,
        Yes = 0x0002,
        No = 0x0004,
    }

    /// <summary>commctrl.h's IDYES — the button id the dialog returns for Yes.</summary>
    private const int IdYes = 6;

    // commctrl.h: MAKEINTRESOURCEW(-1) etc — cast through ushort lands on 0xFFFF, 0xFFFD, ...
    private static readonly IntPtr WarningIcon = new(unchecked((ushort)-1));
    private static readonly IntPtr InformationIcon = new(unchecked((ushort)-3));

    [DllImport("comctl32.dll", EntryPoint = "TaskDialog", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    private static extern void TaskDialogNative(
        IntPtr hwndParent,
        IntPtr hInstance,
        string pszWindowTitle,
        string? pszMainInstruction,
        string? pszContent,
        CommonButtons dwCommonButtons,
        IntPtr pszIcon,
        out int pnButton);

    public static void ShowWarning(Window? owner, string title, string mainInstruction, string content)
        => Show(owner, title, mainInstruction, content, WarningIcon);

    public static void ShowInformation(Window? owner, string title, string mainInstruction, string content)
        => Show(owner, title, mainInstruction, content, InformationIcon);

    /// <summary>Asks a Yes / No question.</summary>
    /// <returns><c>true</c> only when Yes was pressed; No and closing the dialog are <c>false</c>.</returns>
    public static bool Confirm(Window? owner, string title, string mainInstruction, string content)
    {
        var button = Show(owner, title, mainInstruction, content, WarningIcon, CommonButtons.Yes | CommonButtons.No);
        return button == IdYes;
    }

    private static int Show(Window? owner, string title, string mainInstruction, string content, IntPtr icon,
        CommonButtons buttons = CommonButtons.Ok)
    {
        var hwnd = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        TaskDialogNative(hwnd, IntPtr.Zero, title, mainInstruction, content, buttons, icon, out var button);
        return button;
    }
}
