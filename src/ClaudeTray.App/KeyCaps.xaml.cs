using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App;

/// <summary>Shows a shortcut as key caps: Ctrl, Alt, Shift, C.</summary>
internal sealed partial class KeyCaps : UserControl
{
    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys), typeof(object), typeof(KeyCaps), new PropertyMetadata(null, (d, _) => ((KeyCaps)d).Update()));

    public KeyCaps() => InitializeComponent();

    public IReadOnlyList<string>? Keys
    {
        get => (IReadOnlyList<string>?)GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    private void Update() => Items.ItemsSource = Keys;
}
