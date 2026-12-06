using ClaudeTray.App.Services;
using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Presentation;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.ViewModels;

/// <summary>
/// The hook's state and what can be done about it, for <see cref="HookConnectionControl"/> (shared by
/// the Claude Code hooks settings page and the setup) and the remove card of that page.
/// </summary>
internal sealed partial class HookViewModel : ObservableObject
{
    private readonly HookStatusService _hook;

    public HookViewModel(HookStatusService hook)
    {
        _hook = hook;
        _hook.Changed += OnChanged;
        Update();
    }

    /// <summary>Stops following the service, for a view model that goes away with its window.</summary>
    public void Detach() => _hook.Changed -= OnChanged;

    [ObservableProperty]
    public partial InfoBarSeverity Severity { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ActionText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasAction { get; private set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial bool CanAct { get; private set; }

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    /// <summary>Our entries are in Claude Code's settings, fully or partly, so they can be removed.</summary>
    [ObservableProperty]
    public partial bool CanRemove { get; private set; }

    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    [ObservableProperty]
    public partial InfoBarSeverity ResultSeverity { get; private set; }

    [ObservableProperty]
    public partial string ResultTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string BackupText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasBackup { get; private set; }

    public string? BackupPath { get; private set; }

    public static string SettingsPath => HookInstaller.UserSettingsPath;

    public static string ProgramPath => AppPaths.HookExecutablePath;

    /// <summary>Reads Claude Code's settings again (they may have been edited by hand).</summary>
    public void Refresh() => _hook.Refresh();

    public async Task InstallAsync() => Show(await _hook.InstallAsync(), InfoBarSeverity.Success);

    // Removing worked, but it isn't good news: it only reads as information.
    public async Task RemoveAsync() => Show(await _hook.RemoveAsync(), InfoBarSeverity.Informational);

    /// <summary>Forgets the last result, for example when the page is shown again.</summary>
    public void ClearResult()
    {
        HasResult = false;
        HasBackup = false;
        BackupPath = null;
    }

    private void Show(HookActionResult result, InfoBarSeverity onSuccess)
    {
        ResultSeverity = result.Succeeded ? onSuccess : InfoBarSeverity.Error;
        ResultTitle = result.Title;
        ResultMessage = result.Message;
        BackupPath = result.BackupPath;
        HasBackup = result.BackupPath is not null;
        BackupText = result.BackupPath is { } path ? $"Your previous settings were saved as {Path.GetFileName(path)}." : string.Empty;
        HasResult = true;
    }

    private void OnChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        var text = HookStatusText.For(_hook.State, _hook.ExecutableMissing);
        Severity = text.Health switch
        {
            HookHealth.Connected => InfoBarSeverity.Success,
            HookHealth.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Error,
        };
        Title = text.Title;
        Message = text.Message;
        ActionText = text.Action ?? string.Empty;
        HasAction = text.Action is not null;
        IsBusy = _hook.IsBusy;
        CanAct = HasAction && !IsBusy;
        IsConnected = text.Health == HookHealth.Connected;
        CanRemove = _hook.State != HookInstallState.NotInstalled && !IsBusy;
    }
}
