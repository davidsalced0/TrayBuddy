using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace ClaudeTray.App;

/// <summary>The icon of each session detail, the same on the session rows and on the settings that show them.</summary>
internal static class DetailIcons
{
    // Segoe Fluent Icons has no glyph for these two, so they are drawn, in a 12 × 12 box.

    // Three commits (rings), the line between two of them, and the branch that joins it.
    private const string GitBranch =
        "F1 M3,0.5 a2,2 0 1 1 0,4 a2,2 0 1 1 0,-4 z M3,1.5 a1,1 0 1 0 0,2 a1,1 0 1 0 0,-2 z " +
        "M3,7.5 a2,2 0 1 1 0,4 a2,2 0 1 1 0,-4 z M3,8.5 a1,1 0 1 0 0,2 a1,1 0 1 0 0,-2 z " +
        "M9,1.5 a2,2 0 1 1 0,4 a2,2 0 1 1 0,-4 z M9,2.5 a1,1 0 1 0 0,2 a1,1 0 1 0 0,-2 z " +
        "M2.5,4.3 h1 v3.4 h-1 z " +
        "M8.5,5.3 h1 v0.7 a2.5,2.5 0 0 1 -2.5,2.5 H3.5 v-1 H7 a1.5,1.5 0 0 0 1.5,-1.5 z";

    // A window crossed out: a session without one.
    private const string NoWindow =
        "F1 M0,1 H12 V11 H0 Z M1,4 V10 H11 V4 Z M0.2,11.2 L10.6,0 L11.8,0.8 L1.4,12 Z";

    public static IconElement Create(DetailKind kind) => kind switch
    {
        DetailKind.PermissionMode => Glyph(""),   // Shield
        DetailKind.WorkingFolder => Glyph(""),    // Folder
        DetailKind.GitBranch => Drawing(GitBranch),
        DetailKind.GitChanges => Glyph(""),       // Edit
        DetailKind.Memory => Glyph(""),           // Component (a chip)
        DetailKind.Subagents => Glyph(""),        // People
        DetailKind.BackgroundTasks => Glyph(""),  // CommandPrompt
        DetailKind.Headless => Drawing(NoWindow),
        DetailKind.StepTimer => Glyph(""),        // Stopwatch
        _ => Glyph(""),                           // Recent (a clock)
    };

    private static FontIcon Glyph(string glyph) => new() { Glyph = glyph };

    private static PathIcon Drawing(string data) => new() { Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data) };
}
