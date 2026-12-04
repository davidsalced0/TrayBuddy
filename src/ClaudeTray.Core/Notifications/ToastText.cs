using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Notifications;

/// <summary>The two lines of a notification, e.g. "my-api needs your permission" / "Bash: npm test".</summary>
public static class ToastText
{
    public static (string Title, string Body) For(ToastKind kind, string sessionName, SessionState session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var detail = string.IsNullOrWhiteSpace(session.Detail) ? null : session.Detail;
        return kind switch
        {
            ToastKind.NeedsPermission => ($"{sessionName} needs your permission", detail ?? "Claude Code is waiting for your approval"),
            ToastKind.NeedsAnswer => ($"{sessionName} has a question", detail ?? "Claude Code is waiting for your answer"),
            ToastKind.PlanReady => ($"{sessionName} has a plan ready", "Review the plan in the terminal"),
            ToastKind.Error => ($"{sessionName} stopped with an error", detail ?? "API error"),
            _ => ($"{sessionName} is done", SessionPresentation.StatusLine(session)),
        };
    }
}
