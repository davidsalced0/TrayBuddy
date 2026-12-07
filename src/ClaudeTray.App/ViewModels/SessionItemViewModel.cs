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

    // The details line under the status; each is empty when hidden or when there is nothing to say.

    [ObservableProperty]
    public partial string PermissionMode { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string WorkingFolder { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string GitBranch { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Subagents { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string BackgroundTasks { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Headless { get; private set; } = string.Empty;

    /// <summary>Uncommitted changes in the working folder ("5 changes", "clean"), in their own spot on the details line.</summary>
    [ObservableProperty]
    public partial string GitChanges { get; private set; } = string.Empty;


    /// <summary>Memory of the session's claude.exe, measured every second.</summary>
    [ObservableProperty]
    public partial string Memory { get; private set; } = string.Empty;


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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSeparators))]
    public partial bool ShowIcons { get; private set; } = true;

    /// <summary>Without icons, dots keep the details apart.</summary>
    public bool ShowSeparators => !ShowIcons;

    public SessionItemViewModel(string sessionId) => SessionId = sessionId;

    public string SessionId { get; }

    public string? Cwd { get; private set; }

    public long? TerminalWindow { get; private set; }

    public void Update(SessionState s, string displayName, DateTimeOffset now, AppSettings settings, SessionPresentation.SessionExtras extras, bool light)
    {
        _state = s;
        _showStepTimer = settings.ShowStepTimer;
        ShowIcons = settings.ShowDetailIcons;
        Name = displayName;
        StatusLine = SessionPresentation.StatusLine(s);
        Tick(now);

        var details = SessionPresentation.Details(s, settings, extras);
        string Of(DetailKind kind) => details.FirstOrDefault(d => d.Kind == kind)?.Text ?? string.Empty;
        PermissionMode = Of(DetailKind.PermissionMode);
        WorkingFolder = Of(DetailKind.WorkingFolder);
        GitBranch = Of(DetailKind.GitBranch);
        Subagents = Of(DetailKind.Subagents);
        BackgroundTasks = Of(DetailKind.BackgroundTasks);
        Headless = Of(DetailKind.Headless);

        Memory = SessionPresentation.MemoryText(settings, extras);
        MemoryToolTip = extras.Memory is { } usage ? $"claude.exe memory (private working set): {SessionPresentation.Memory(usage.OwnBytes)}" : string.Empty;

        GitChanges = SessionPresentation.GitChangesText(settings, extras);
        GitChangesBrush = BrushFor(extras.GitChanges > 0 ? StatusColor.NeedsYou : StatusColor.Idle, light);

        // In words, since the icons are all that name the details on screen. The timers are left out.
        var spoken = details.Select(d => SessionPresentation.Describe(d.Kind, d.Text)).ToList();
        if (GitChanges.Length > 0)
        {
            spoken.Add(SessionPresentation.Describe(DetailKind.GitChanges, GitChanges));
        }

        if (Memory.Length > 0)
        {
            spoken.Add(SessionPresentation.Describe(DetailKind.Memory, Memory));
        }

        AutomationName = string.Join(", ", [displayName, StatusLine, .. spoken]);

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

    internal static SolidColorBrush BrushFor(StatusColor color, bool light)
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
