using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: how the tray icon looks and whether it moves, under a preview of every state.</summary>
internal sealed partial class TrayIconPage : UserControl, IPinnedContent
{
    public TrayIconPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Pinned = new TrayPreview(viewModel);
    }

    public SettingsViewModel ViewModel { get; }

    public UIElement Pinned { get; }
}
