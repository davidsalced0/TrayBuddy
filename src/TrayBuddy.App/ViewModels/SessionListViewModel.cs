using System.Collections.ObjectModel;
using TrayBuddy.App.Services;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Presentation;
using TrayBuddy.Core.Settings;
using TrayBuddy.Core.State;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TrayBuddy.App.ViewModels;

/// <summary>Everything the session window shows. <see cref="Refresh"/> reconciles it with the tracker in place.</summary>
internal sealed partial class SessionListViewModel : ObservableObject
{
    private readonly Dictionary<string, SessionItemViewModel> _items = new(StringComparer.Ordinal);

    public ObservableCollection<SessionGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; } = true;

    [ObservableProperty]
    public partial string HiddenText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasHiddenText { get; private set; }

    /// <summary>Memory of all Claude Code together, bottom left of the window.</summary>
    [ObservableProperty]
    public partial string TotalMemory { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasTotalMemory { get; private set; }

    [ObservableProperty]
    public partial string TotalMemoryToolTip { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowHookWarning { get; private set; }

    [ObservableProperty]
    public partial string HookTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string HookMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string HookActionText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanInstallHook { get; private set; }

    /// <summary>The hook was just installed from the empty state: say what to do next, until closed.</summary>
    [ObservableProperty]
    public partial bool ShowHookResult { get; private set; }

    [ObservableProperty]
    public partial Microsoft.UI.Xaml.Controls.InfoBarSeverity HookResultSeverity { get; private set; }

    [ObservableProperty]
    public partial string HookResultTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string HookResultMessage { get; private set; } = string.Empty;

    public void ShowHookActionResult(HookActionResult result)
    {
        HookResultSeverity = result.Succeeded ? Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success : Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
        HookResultTitle = result.Title;
        HookResultMessage = result.Message;
        ShowHookResult = true;
    }

    public void DismissHookResult() => ShowHookResult = false;

    public void Refresh(SessionTracker tracker, HookStatusService hook, SessionProbe probe, AppSettings settings, DateTimeOffset now)
    {
        var visible = tracker.VisibleSessions.Where(s => s.Status != SessionStatus.Ended).ToList();
        var groups = SessionPresentation.Group(visible);
        var names = SessionPresentation.DisplayNames(visible);
        var live = new HashSet<string>(StringComparer.Ordinal);
        var light = SystemTheme.IsLightFor(settings.Theme);

        for (var gi = 0; gi < groups.Count; gi++)
        {
            var wanted = groups[gi];
            var group = Groups.FirstOrDefault(g => g.Group == wanted.Group) ?? new SessionGroupViewModel(wanted.Group);

            var at = Groups.IndexOf(group);
            if (at < 0)
            {
                Groups.Insert(gi, group);
            }
            else if (at != gi)
            {
                Groups.Move(at, gi);
            }

            for (var i = 0; i < wanted.Sessions.Count; i++)
            {
                var session = wanted.Sessions[i];
                live.Add(session.SessionId);

                if (!_items.TryGetValue(session.SessionId, out var item))
                {
                    item = new SessionItemViewModel(session.SessionId);
                    _items[session.SessionId] = item;
                }

                item.Update(session, names[session.SessionId], now, settings, probe.Get(session, settings.NeedsGit, settings.ShowMemory), light);

                var current = group.Items.IndexOf(item);
                if (current < 0)
                {
                    foreach (var other in Groups.Where(g => g != group))
                    {
                        other.Items.Remove(item); // the session changed group: keep the same row object
                    }

                    group.Items.Insert(i, item);
                }
                else if (current != i)
                {
                    group.Items.Move(current, i);
                }
            }

            for (var k = group.Items.Count - 1; k >= 0; k--)
            {
                if (!wanted.Sessions.Any(s => s.SessionId == group.Items[k].SessionId))
                {
                    group.Items.RemoveAt(k);
                }
            }
        }

        for (var k = Groups.Count - 1; k >= 0; k--)
        {
            if (!groups.Any(g => g.Group == Groups[k].Group))
            {
                Groups.RemoveAt(k);
            }
        }

        foreach (var id in _items.Keys.Where(id => !live.Contains(id)).ToList())
        {
            _items.Remove(id);
        }

        Summary = tracker.Aggregate().Details;
        IsEmpty = Groups.Count == 0;

        var headlessShown = tracker.Sessions.Count(s => s.Terminal == TerminalBinding.None && s.Status != SessionStatus.Ended);
        HiddenText = SessionPresentation.HiddenSessionsText(tracker.HiddenCount, tracker.ShowAllSessions, headlessShown);
        HasHiddenText = HiddenText.Length > 0;

        TotalMemory = SessionPresentation.TotalMemoryText(settings, probe.Total);
        HasTotalMemory = TotalMemory.Length > 0;
        TotalMemoryToolTip = probe.Total is { } total
            ? $"All Claude Code processes (private working set): {total.Breakdown}"
            : string.Empty;

        RefreshHook(hook);
    }

    /// <summary>Updates the elapsed-time texts; cheap, called once a second while the window is open.</summary>
    public void Tick(DateTimeOffset now)
    {
        foreach (var item in _items.Values)
        {
            item.Tick(now);
        }
    }

    private void RefreshHook(HookStatusService hook)
    {
        var text = HookStatusText.For(hook.State, hook.ExecutableMissing);
        ShowHookWarning = text.Health != HookHealth.Connected;
        HookTitle = text.Title;
        HookMessage = text.Message;
        HookActionText = text.Action ?? string.Empty;
        CanInstallHook = text.Action is not null && !hook.IsBusy;
    }
}
