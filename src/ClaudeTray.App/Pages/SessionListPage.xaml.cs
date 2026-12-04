using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: Which details each session shows.</summary>
internal sealed partial class SessionListPage : UserControl
{
    public SessionListPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        // Each setting carries the icon its detail has on the rows, so the page doubles as a legend.
        PermissionModeCard.HeaderIcon = DetailIcons.Create(DetailKind.PermissionMode);
        WorkingFolderCard.HeaderIcon = DetailIcons.Create(DetailKind.WorkingFolder);
        GitBranchCard.HeaderIcon = DetailIcons.Create(DetailKind.GitBranch);
        GitChangesCard.HeaderIcon = DetailIcons.Create(DetailKind.GitChanges);
        MemoryCard.HeaderIcon = DetailIcons.Create(DetailKind.Memory);
        BackgroundWorkCard.HeaderIcon = DetailIcons.Create(DetailKind.Subagents);
        StepTimerCard.HeaderIcon = DetailIcons.Create(DetailKind.StepTimer);
    }

    public SettingsViewModel ViewModel { get; }
}
