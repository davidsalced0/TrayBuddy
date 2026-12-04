using System.Diagnostics;
using ClaudeTray.Core.Ipc;

namespace ClaudeTray.App.Services;

/// <summary>Is the hook deployed, and registered in the user's Claude Code settings?</summary>
internal sealed class HookStatusService
{
    /// <summary>The exe isn't at <see cref="AppPaths.HookExecutablePath"/> (not deployed yet).</summary>
    public bool ExecutableMissing { get; private set; }

    public HookInstallState State { get; private set; } = HookInstallState.Installed;

    public event EventHandler? Changed;

    /// <summary>Reads ~/.claude/settings.json; cheap enough to call whenever the window opens.</summary>
    public void Refresh()
    {
        var missing = !File.Exists(AppPaths.HookExecutablePath);
        HookInstallState state;
        try
        {
            var json = File.Exists(HookInstaller.UserSettingsPath) ? File.ReadAllText(HookInstaller.UserSettingsPath) : null;
            state = HookInstaller.Check(json, AppPaths.HookExecutablePath);
        }
        catch (IOException ex)
        {
            AppLog.Error("Cannot read Claude Code settings", ex);
            return;
        }

        if (missing != ExecutableMissing || state != State)
        {
            ExecutableMissing = missing;
            State = state;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Registers the deployed hook (install or repair) by running its own --install.</summary>
    public async Task InstallAsync()
    {
        if (!File.Exists(AppPaths.HookExecutablePath))
        {
            AppLog.Error($"Cannot install: {AppPaths.HookExecutablePath} not found");
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(AppPaths.HookExecutablePath, "--install")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await process.WaitForExitAsync(timeout.Token);
            AppLog.Info($"Hook --install exited with {process.ExitCode}");
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AppLog.Error("Hook --install failed", ex);
        }

        Refresh();
    }
}
