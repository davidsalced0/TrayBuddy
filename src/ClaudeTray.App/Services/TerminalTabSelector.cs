using System.Diagnostics;
using System.Runtime.InteropServices;
using ClaudeTray.App.Interop;
using ClaudeTray.Core.Presentation;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace ClaudeTray.App.Services;

/// <summary>
/// Selects the Windows Terminal tab that holds a claude.exe. Windows Terminal names each tab after
/// the console title of the program in its focused pane and exposes its tabs through UI
/// Automation, so: read claude's console title and select the tab with that name. When several
/// tabs share it, give claude's console a unique title for a moment to find the right one.
/// Doesn't work when the tab's name doesn't follow the title (renamed tab,
/// suppressApplicationTitle) or claude is in a pane that isn't focused; then nothing changes.
/// </summary>
internal static class TerminalTabSelector
{
    private static readonly TimeSpan MarkerWait = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan MarkerPoll = TimeSpan.FromMilliseconds(40);

    // CUIAutomation is free-threaded; one instance serves every call.
    private static readonly Lazy<IUIAutomation> Automation = new(() => (IUIAutomation)new CUIAutomation());

    /// <summary>
    /// Selects the tab of <paramref name="claudePid"/> in <paramref name="window"/>. Blocking and
    /// makes cross-process UI Automation calls, so never call it on the UI thread.
    /// </summary>
    public static bool Select(int claudePid, long window)
    {
        try
        {
            return SelectCore(claudePid, window);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            AppLog.Error($"Cannot select the terminal tab of pid {claudePid}", ex);
            return false;
        }
    }

    private static bool SelectCore(int claudePid, long window)
    {
        var title = AttachedConsole.Run(claudePid, null, AttachedConsole.Title);
        if (title is null)
        {
            return false;
        }

        var automation = Automation.Value;
        var root = automation.ElementFromHandle((HWND)(nint)window);
        var isTab = automation.CreatePropertyCondition(UIA_PROPERTY_ID.UIA_ControlTypePropertyId, (int)UIA_CONTROLTYPE_ID.UIA_TabItemControlTypeId);

        var tabs = TabsOf(root, isTab);
        if (TerminalTabs.UniqueMatch(Names(tabs), title) is { } index)
        {
            return SelectTab(tabs[index]);
        }

        // Several tabs (or none) have that name: mark ours and wait for the tab to show it.
        var marker = TerminalTabs.MarkerTitle(Guid.NewGuid());
        if (!AttachedConsole.Run(claudePid, false, () => AttachedConsole.SetTitle(marker)))
        {
            return false;
        }

        try
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < MarkerWait)
            {
                Thread.Sleep(MarkerPoll);
                tabs = TabsOf(root, isTab);
                if (TerminalTabs.UniqueMatch(Names(tabs), marker) is { } marked)
                {
                    return SelectTab(tabs[marked]);
                }
            }

            AppLog.Info($"No tab of window 0x{window:X} took the title of pid {claudePid}; focusing the window only");
            return false;
        }
        finally
        {
            // Put the title back, unless claude set a new one meanwhile.
            AttachedConsole.Run(claudePid, false, () => AttachedConsole.Title() == marker && AttachedConsole.SetTitle(title));
        }
    }

    private static List<IUIAutomationElement> TabsOf(IUIAutomationElement root, IUIAutomationCondition isTab)
    {
        var found = root.FindAll(TreeScope.TreeScope_Descendants, isTab);
        var tabs = new List<IUIAutomationElement>(found?.Length ?? 0);
        for (var i = 0; i < (found?.Length ?? 0); i++)
        {
            tabs.Add(found!.GetElement(i));
        }

        return tabs;
    }

    private static string[] Names(List<IUIAutomationElement> tabs) =>
        [.. tabs.Select(t => t.GetCurrentPropertyValue(UIA_PROPERTY_ID.UIA_NamePropertyId) as string ?? string.Empty)];

    private static bool SelectTab(IUIAutomationElement tab)
    {
        if (tab.GetCurrentPattern(UIA_PATTERN_ID.UIA_SelectionItemPatternId) is not IUIAutomationSelectionItemPattern pattern)
        {
            return false;
        }

        pattern.Select();
        return true;
    }
}
