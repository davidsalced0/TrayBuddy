using TrayBuddy.App.Services;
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
        // It also applies an update that was downloaded but not yet applied, and restarts the app.
        VelopackApp.Build()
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
}
