using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ClaudeTray.App;

/// <summary>Whether something that takes Esc itself is open: a dialog, a menu, a combo box's list.</summary>
internal static class OpenPopups
{
    /// <summary>Tooltips don't count: one shows on the focused row, and Esc should still close the window.</summary>
    public static bool TakeEscape(XamlRoot? root) =>
        root is not null && VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(p => p.Child is not ToolTip);

    /// <summary>Closes any open dialog, as a cancel. The shortcut dialog turns the shortcut off while it is open.</summary>
    public static void CloseDialogs(XamlRoot? root)
    {
        if (root is null)
        {
            return;
        }

        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
        {
            if (popup.Child is ContentDialog dialog)
            {
                dialog.Hide();
            }
        }
    }
}
