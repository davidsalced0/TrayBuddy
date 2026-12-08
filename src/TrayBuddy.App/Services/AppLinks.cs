namespace TrayBuddy.App.Services;

/// <summary>Tray Buddy's pages on GitHub.</summary>
internal static class AppLinks
{
    public const string Repository = "https://github.com/davidsalced0/TrayBuddy";

    /// <summary>How the hooks work and what Tray Buddy sees (docs/privacy.md on the default branch).</summary>
    public static Uri Privacy { get; } = new($"{Repository}/blob/HEAD/docs/privacy.md");
}
