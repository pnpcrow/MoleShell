namespace MoleShell;

// MessageBox uses the Windows button language even after an in-app switch.
// Custom TaskDialog buttons follow the selected language and default to Cancel.
internal static class Dialogs
{
    public static bool Confirm(IWin32Window? owner, string heading, string message, string action)
    {
        var accept = new TaskDialogButton(action);
        var cancel = new TaskDialogButton(UiText.Cancel);
        var page = new TaskDialogPage
        {
            Caption = "MoleShell",
            Heading = heading,
            Text = message,
            Icon = TaskDialogIcon.Warning,
            Buttons = { cancel, accept },
            DefaultButton = cancel,
            AllowCancel = true
        };
        var result = owner == null ? TaskDialog.ShowDialog(page) : TaskDialog.ShowDialog(owner, page);
        return result == accept;
    }

    public static void Warn(string message) => TaskDialog.ShowDialog(new TaskDialogPage
    {
        Caption = "MoleShell",
        Text = message,
        Icon = TaskDialogIcon.Warning,
        Buttons = { new TaskDialogButton(UiText.Ok) },
        AllowCancel = true
    });
}
