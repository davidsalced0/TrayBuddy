using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App;

/// <summary>
/// What a session row looks like: status indicator, name, status, details and timers. Shared by the
/// session list and the settings preview, so the preview is what the list shows.
/// </summary>
internal sealed partial class SessionRow : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(SessionItemViewModel), typeof(SessionRow), new PropertyMetadata(null));

    public SessionRow() => InitializeComponent();

    public SessionItemViewModel? ViewModel
    {
        get => (SessionItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }
}
