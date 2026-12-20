namespace LogVice
{
    using System.Drawing;
    using System.Windows.Forms;

    // Hooks that the search and menu work fills in. A partial method without a body is removed by the compiler.
    public sealed partial class MainForm
    {
        partial void SearchOpened(string text, bool commandsFirst);
        partial void SearchTextChanged(string text);
        // Up, Down, Enter, Ctrl+Enter and Esc while the drop-down is open.
        partial void SearchKey(Keys key, ref bool handled);
        partial void SearchClosed();
        // The "..." button.
        partial void ShowMainMenu(Control anchor, Point at);
        // The files pill.
        partial void ShowFilesMenu(Control anchor, Point at);
    }
}
