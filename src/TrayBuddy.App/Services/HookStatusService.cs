using System.Text.Json;
using TrayBuddy.Core.Ipc;

namespace TrayBuddy.App.Services;

/// <summary>What came of installing, repairing or removing the hook, in words for the user.</summary>
internal sealed record HookActionResult(bool Succeeded, string Title, string Message, string? BackupPath = null);

/// <summary>
/// Is the hook deployed, and registered in the user's Claude Code settings (PLAN.md §5)? Installs,
/// repairs and removes it: installing first copies the hook the app carries to its fixed place.
/// </summary>
internal sealed class HookStatusService
{
    /// <summary>Claude Code reads its hooks when a session starts, so open sessions keep the old ones until restarted.</summary>
    public const string RestartInstalled =
        "Restart the Claude Code sessions that are already open: they show up in Tray Buddy only once they start again. New sessions report right away.";

    public const string RestartRemoved =
        "Claude Code sessions that are already open keep reporting to Tray Buddy until you restart them.";

    /// <summary>The copy carried beside the app. A development build has none (tools/dev/deploy-hook.ps1 deploys it).</summary>
    public static string BundledPath { get; } = HookDeployment.BundledPath(AppContext.BaseDirectory);

    /// <summary>There is no hook to register: none at <see cref="AppPaths.HookExecutablePath"/> and none beside the app.</summary>
    public bool ExecutableMissing { get; private set; }

    public HookInstallState State { get; private set; } = HookInstallState.Installed;

    /// <summary>An install or removal is running.</summary>
    public bool IsBusy { get; private set; }

    public event EventHandler? Changed;

    /// <summary>Reads ~/.claude/settings.json; cheap enough to call whenever the window opens.</summary>
    public void Refresh()
    {
        var missing = !File.Exists(AppPaths.HookExecutablePath) && !File.Exists(BundledPath);
        HookInstallState state;
        try
        {
            var json = File.Exists(HookInstaller.UserSettingsPath) ? File.ReadAllText(HookInstaller.UserSettingsPath) : null;
            state = HookInstaller.Check(json, AppPaths.HookExecutablePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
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

    /// <summary>
    /// At startup: if the hook is registered, the deployed copy is made the one the app carries,
    /// so Claude Code runs the hook that matches the app. That replaces an older copy after an
    /// update, and puts back a missing one (installing again empties the install folder).
    /// </summary>
    public async Task UpdateDeployedCopyAsync()
    {
        if (State == HookInstallState.NotInstalled)
        {
            return;
        }

        try
        {
            await Task.Run(DeployIfRegistered);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Cannot update the deployed hook", ex);
        }
    }

    /// <summary>
    /// Copies the carried hook to its fixed place when Claude Code's settings have our entries.
    /// Also run by the installer right after installing, before the app first starts.
    /// </summary>
    /// <exception cref="IOException">The settings can't be read, or the hook can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The settings can't be read, or the hook can't be written.</exception>
    public static void DeployIfRegistered()
    {
        var json = File.Exists(HookInstaller.UserSettingsPath) ? File.ReadAllText(HookInstaller.UserSettingsPath) : null;
        if (HookInstaller.Check(json, AppPaths.HookExecutablePath) == HookInstallState.NotInstalled)
        {
            return;
        }

        if (HookDeployment.Deploy(BundledPath, AppPaths.HookExecutablePath) == HookDeployResult.Copied)
        {
            AppLog.Info($"Deployed the hook at {AppPaths.HookExecutablePath}");
        }
    }

    /// <summary>
    /// After a version change left our entries out of date (<see cref="HookUpgrade.ShouldRepair"/>):
    /// repairs them without a message, because the update caused it, not the user.
    /// </summary>
    public async Task RepairAfterVersionChangeAsync()
    {
        var result = await InstallAsync();
        AppLog.Info(result.Succeeded
            ? "Re-registered the hook after a version change"
            : $"Cannot re-register the hook after a version change: {result.Message}");
    }

    /// <summary>Install or repair: copies the hook to its fixed place, then registers it for every event.</summary>
    public Task<HookActionResult> InstallAsync() => RunAsync(() =>
    {
        HookDeployment.Deploy(BundledPath, AppPaths.HookExecutablePath);
        if (!File.Exists(AppPaths.HookExecutablePath))
        {
            return new HookActionResult(false, "Couldn't install the hook", "The hook program wasn't found. Reinstall Tray Buddy, then try again.");
        }

        var backup = HookInstaller.InstallToFile(HookInstaller.UserSettingsPath, AppPaths.HookExecutablePath, AppPaths.BackupsDirectory);
        AppLog.Info($"Hook installed in {HookInstaller.UserSettingsPath}" + (backup is null ? "" : $", backup {backup}"));
        return new HookActionResult(true, "Hook installed", RestartInstalled, backup);
    }, "install");

    /// <summary>Takes our entries out of Claude Code's settings. The deployed program is left in place.</summary>
    public Task<HookActionResult> RemoveAsync() => RunAsync(() =>
    {
        var backup = HookInstaller.UninstallFromFile(HookInstaller.UserSettingsPath, AppPaths.BackupsDirectory);
        AppLog.Info("Hook removed" + (backup is null ? "" : $", backup {backup}"));
        return new HookActionResult(true, "Hook removed", RestartRemoved, backup);
    }, "remove");

    private async Task<HookActionResult> RunAsync(Func<HookActionResult> action, string what)
    {
        if (IsBusy)
        {
            return new HookActionResult(false, "Busy", "Already working on it.");
        }

        IsBusy = true;
        Changed?.Invoke(this, EventArgs.Empty);
        HookActionResult result;
        try
        {
            result = await Task.Run(action);
        }
        catch (JsonException ex)
        {
            AppLog.Error($"Cannot {what} the hook: Claude Code settings aren't valid JSON", ex);
            result = new HookActionResult(false, $"Couldn't {what} the hook", $"{HookInstaller.UserSettingsPath} isn't valid JSON, so it was left as it is. Fix it, then try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error($"Cannot {what} the hook", ex);
            result = new HookActionResult(false, $"Couldn't {what} the hook", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        Refresh();
        return result;
    }
}
