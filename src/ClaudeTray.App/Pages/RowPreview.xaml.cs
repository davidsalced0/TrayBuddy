using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>A sample session row that follows the settings as they change.</summary>
internal sealed partial class RowPreview : UserControl
{
    private readonly SettingsViewModel _settings;
    private readonly SessionItemViewModel _item = new("preview");

    public RowPreview(SettingsViewModel settings)
    {
        _settings = settings;
        InitializeComponent();
        Update();
        Row.ViewModel = _item;

        // Every change of a setting, here or in the file, comes through the view model.
        settings.PropertyChanged += (_, _) => Update();
        ActualThemeChanged += (_, _) => Update();
    }

    private void Update()
    {
        var now = DateTimeOffset.Now;
        var (state, extras) = SampleSession.Create(now);
        _item.Update(state, "my-app", now, _settings.Current, extras, ActualTheme == ElementTheme.Light);
        AutomationProperties.SetName(this, $"Preview: {_item.AutomationName}");
    }
}
