using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: Which details each session shows.</summary>
internal sealed partial class SessionListPage : UserControl, IPinnedContent
{
    public SessionListPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Pinned = new RowPreview(viewModel);

        // Each setting carries the icon its detail has on the rows, so the page doubles as a legend.
        PermissionModeCard.HeaderIcon = DetailIcons.Create(DetailKind.PermissionMode);
        WorkingFolderCard.HeaderIcon = DetailIcons.Create(DetailKind.WorkingFolder);
        GitBranchCard.HeaderIcon = DetailIcons.Create(DetailKind.GitBranch);
        GitChangesCard.HeaderIcon = DetailIcons.Create(DetailKind.GitChanges);
        MemoryCard.HeaderIcon = DetailIcons.Create(DetailKind.Memory);
        BackgroundWorkCard.HeaderIcon = DetailIcons.Create(DetailKind.Subagents);
        StepTimerCard.HeaderIcon = DetailIcons.Create(DetailKind.StepTimer);
        DetailIconsCard.HeaderIcon = new FontIcon { Glyph = "" }; // Picture
    }

    public SettingsViewModel ViewModel { get; }

    public UIElement Pinned { get; }
}
