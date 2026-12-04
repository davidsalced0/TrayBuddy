using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App;

/// <summary>One detail of a session row: its icon, unless turned off, and its text. Hidden while there is no text.</summary>
internal sealed partial class DetailChip : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(DetailChip), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(DetailChip), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty ShowIconProperty =
        DependencyProperty.Register(nameof(ShowIcon), typeof(bool), typeof(DetailChip), new PropertyMetadata(true, OnChanged));

    private DetailKind _kind;

    public DetailChip()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Which detail this is, which decides its icon.</summary>
    public DetailKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            var icon = DetailIcons.Create(value);
            if (icon is FontIcon glyph)
            {
                glyph.FontSize = 12;
            }

            IconHost.Content = icon;
            Show();
        }
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool ShowIcon
    {
        get => (bool)GetValue(ShowIconProperty);
        set => SetValue(ShowIconProperty, value);
    }

    /// <summary>The hover text; when empty, the detail described in words.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((DetailChip)sender).Show();

    private void Show()
    {
        var text = Text ?? string.Empty;
        Value.Text = text;
        IconHost.Visibility = ShowIcon ? Visibility.Visible : Visibility.Collapsed;
        Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(this, string.IsNullOrEmpty(Hint) ? SessionPresentation.Describe(Kind, text) : Hint);
    }
}
