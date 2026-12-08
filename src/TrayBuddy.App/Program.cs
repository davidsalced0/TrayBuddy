using TrayBuddy.App.Services;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace TrayBuddy.App;

/// <summary>
/// The entry point, in place of the one XAML generates (DISABLE_XAML_GENERATED_MAIN), so Velopack
/// runs first (PLAN.md §10.2).
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // The installer starts the app with --veloapp-* arguments to run its hooks; those runs end here.
        // In automatic mode it also applies an update that was downloaded but not yet applied, and
        // restarts the app; in the other modes that update waits for the user (PLAN.md §10.6).
        VelopackApp.Build()
            .SetAutoApplyOnStartup(UpdatePolicy.InstallsAtStartup(ReadUpdateMode()))
            // Installing (also again, over an install) empties the install folder, hook included: put it back
            // at once, so Claude Code's entries don't point at a missing program until the app starts.
            .OnAfterInstallFastCallback(_ => AfterInstall())
            .OnBeforeUninstallFastCallback(_ => UninstallCleanup.Run())
            .Run();

        // What the generated Main does.
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }

    /// <summary>The update mode, read without writing anything; a file that can't be read means the default.</summary>
    private static UpdateMode ReadUpdateMode() =>
        SettingsStore.TryLoad(AppPaths.SettingsPath, out var settings) ? settings.UpdateMode : new AppSettings().UpdateMode;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "The install goes on; the app deploys the hook again at startup.")]
    private static void AfterInstall()
    {
        try
        {
            HookStatusService.DeployIfRegistered();
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot deploy the hook after installing", ex);
        }
    }
}
