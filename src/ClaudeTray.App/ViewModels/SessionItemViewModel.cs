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

    // The tray icon's colors (StatusPalette), one brush per color and background.
    private static readonly Dictionary<(StatusColor, bool), SolidColorBrush> Brushes = [];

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
    public partial Brush GitChangesBrush { get; private set; } = BrushFor(StatusColor.Idle, light: false);

    [ObservableProperty]
    public partial string ToolTip { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AutomationName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial Brush IndicatorBrush { get; private set; } = BrushFor(StatusColor.Idle, light: false);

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

    public void Update(SessionState s, string displayName, DateTimeOffset now, AppSettings settings, SessionPresentation.SessionExtras extras, bool light)
    {
        _state = s;
        _showStepTimer = settings.ShowStepTimer;
        Name = displayName;
        StatusLine = SessionPresentation.StatusLine(s);
        AutomationName = $"{displayName}, {StatusLine}";
        Tick(now);

        var details = string.Join(" · ", SessionPresentation.Details(s, settings, extras).Select(d => d.Text));
        Details = details;
        HasDetails = details.Length > 0;

        Memory = SessionPresentation.MemoryText(settings, extras);
        HasMemory = Memory.Length > 0;
        MemoryToolTip = extras.Memory is { } usage ? $"claude.exe memory (private working set): {SessionPresentation.Memory(usage.OwnBytes)}" : string.Empty;

        GitChanges = SessionPresentation.GitChangesText(settings, extras);
        HasGitChanges = GitChanges.Length > 0;
        GitChangesBrush = BrushFor(extras.GitChanges > 0 ? StatusColor.NeedsYou : StatusColor.Idle, light);

        Cwd = s.Cwd;
        TerminalWindow = s.TerminalWindow;
        var where = s.LaunchCwd is { } launch && !string.Equals(launch, s.Cwd, StringComparison.OrdinalIgnoreCase)
            ? $"Started in {launch}\nNow in {s.Cwd}"
            : s.Cwd;
        ToolTip = $"{where}\nSession {s.SessionId}\n"
            + (s.TerminalWindow is { } w ? $"Windows Terminal window 0x{w:X}" : "No terminal window");

        var (indicator, glyph, color) = Describe(s.Status);
        Glyph = glyph;
        IndicatorBrush = BrushFor(color, light);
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

    private static (Indicator, string, StatusColor) Describe(SessionStatus status) => status switch
    {
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting
            => (Indicator.Spinner, string.Empty, StatusColor.Working),
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady
            => (Indicator.Glyph, "", StatusColor.NeedsYou),      // Warning
        SessionStatus.Error => (Indicator.Glyph, "", StatusColor.Error),            // Cancel
        SessionStatus.Done => (Indicator.Glyph, "", StatusColor.Done),           // CheckMark
        SessionStatus.Unresponsive => (Indicator.Dot, string.Empty, StatusColor.Error),
        _ => (Indicator.Dot, string.Empty, StatusColor.Idle),
    };

    private static SolidColorBrush BrushFor(StatusColor color, bool light)
    {
        if (!Brushes.TryGetValue((color, light), out var brush))
        {
            var rgb = StatusPalette.Get(color, light);
            brush = new SolidColorBrush(ColorHelper.FromArgb(255, rgb.R, rgb.G, rgb.B));
            Brushes[(color, light)] = brush;
        }

        return brush;
    }
}
