using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;
using ClaudeTray.Core.State;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;

namespace ClaudeTray.App.ViewModels;

/// <summary>One row of the session window. Lives as long as its session, and is updated in place.</summary>
internal sealed partial class SessionItemViewModel : ObservableObject
{
    private enum Indicator
    {
        Spinner,
        Glyph,
        Dot,
    }

    // Same colors as the tray icon (StatusIconRenderer).
    private static readonly SolidColorBrush Blue = Brush(59, 130, 246);
    private static readonly SolidColorBrush Orange = Brush(245, 158, 11);
    private static readonly SolidColorBrush Green = Brush(34, 197, 94);
    private static readonly SolidColorBrush Red = Brush(239, 68, 68);
    private static readonly SolidColorBrush Gray = Brush(140, 140, 140);

    private SessionState? _state;
    private bool _showStepTimer = true;

    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusLine { get; private set; } = string.Empty;

    /// <summary>How long the session has been open (right of the name).</summary>
    [ObservableProperty]
    public partial string Elapsed { get; private set; } = string.Empty;

    /// <summary>How long the current step has lasted (right of the status); empty when nothing is going on.</summary>
    [ObservableProperty]
    public partial string StepElapsed { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStepElapsed { get; private set; }

    /// <summary>The quiet line under the status: mode, folder, git, memory… as plain text.</summary>
    [ObservableProperty]
    public partial string Details { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDetails { get; private set; }

    /// <summary>Uncommitted changes in the working folder ("5 changes", "clean"), in their own spot on the details line.</summary>
    [ObservableProperty]
    public partial string GitChanges { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasGitChanges { get; private set; }

    /// <summary>Memory of the session's claude.exe, measured every second.</summary>
    [ObservableProperty]
    public partial string Memory { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMemory { get; private set; }

    [ObservableProperty]
    public partial string MemoryToolTip { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial Brush GitChangesBrush { get; private set; } = Gray;

    [ObservableProperty]
    public partial string ToolTip { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AutomationName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial Brush IndicatorBrush { get; private set; } = Gray;

    [ObservableProperty]
    public partial bool ShowSpinner { get; private set; }

    [ObservableProperty]
    public partial bool ShowGlyph { get; private set; }

    [ObservableProperty]
    public partial bool ShowDot { get; private set; }

    public SessionItemViewModel(string sessionId) => SessionId = sessionId;

    public string SessionId { get; }

    public string? Cwd { get; private set; }

    public long? TerminalWindow { get; private set; }

    public void Update(SessionState s, string displayName, DateTimeOffset now, AppSettings settings, SessionPresentation.SessionExtras extras)
    {
        _state = s;
        _showStepTimer = settings.ShowStepTimer;
        Name = displayName;
        StatusLine = SessionPresentation.StatusLine(s);
        AutomationName = $"{displayName}, {StatusLine}";
        Tick(now);

        var details = string.Join(" · ", SessionPresentation.Details(s, settings, extras));
        Details = details;
        HasDetails = details.Length > 0;

        Memory = SessionPresentation.MemoryText(settings, extras);
        HasMemory = Memory.Length > 0;
        MemoryToolTip = extras.Memory is { } usage ? $"claude.exe memory (private working set): {SessionPresentation.Memory(usage.OwnBytes)}" : string.Empty;

        GitChanges = SessionPresentation.GitChangesText(settings, extras);
        HasGitChanges = GitChanges.Length > 0;
        GitChangesBrush = extras.GitChanges > 0 ? Orange : Gray;

        Cwd = s.Cwd;
        TerminalWindow = s.TerminalWindow;
        var where = s.LaunchCwd is { } launch && !string.Equals(launch, s.Cwd, StringComparison.OrdinalIgnoreCase)
            ? $"Started in {launch}\nNow in {s.Cwd}"
            : s.Cwd;
        ToolTip = $"{where}\nSession {s.SessionId}\n"
            + (s.TerminalWindow is { } w ? $"Windows Terminal window 0x{w:X}" : "No terminal window");

        var (indicator, glyph, brush) = Describe(s.Status);
        Glyph = glyph;
        IndicatorBrush = brush;
        ShowSpinner = indicator == Indicator.Spinner;
        ShowGlyph = indicator == Indicator.Glyph;
        ShowDot = indicator == Indicator.Dot;
    }

    /// <summary>Refreshes both timers (called every second while the window is open).</summary>
    public void Tick(DateTimeOffset now)
    {
        if (_state is not { } s)
        {
            return;
        }

        Elapsed = SessionPresentation.SessionClock(s, now);
        StepElapsed = _showStepTimer ? SessionPresentation.StepClock(s, now) : string.Empty;
        HasStepElapsed = StepElapsed.Length > 0;
    }

    private static (Indicator, string, SolidColorBrush) Describe(SessionStatus status) => status switch
    {
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting
            => (Indicator.Spinner, string.Empty, Blue),
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady
            => (Indicator.Glyph, "", Orange),      // Warning
        SessionStatus.Error => (Indicator.Glyph, "", Red),            // Cancel
        SessionStatus.Done => (Indicator.Glyph, "", Green),           // CheckMark
        SessionStatus.Unresponsive => (Indicator.Dot, string.Empty, Red),
        _ => (Indicator.Dot, string.Empty, Gray),
    };

    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));
}
