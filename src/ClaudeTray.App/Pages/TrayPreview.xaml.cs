using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;
using SystemColors = System.Drawing.SystemColors;

namespace ClaudeTray.App.Pages;

/// <summary>
/// Every look of the tray icon, enlarged and named, drawn by the same code as the real one and
/// moving as it does. Follows the style and animation settings as they change.
/// </summary>
internal sealed partial class TrayPreview : UserControl, ILivePinned
{
    private const double IconDip = 28;
    private const double CellDip = 80;
    private const int LooksOnFirstLine = 4;

    private readonly SettingsViewModel _settings;
    private readonly Dictionary<TrayLook, Image> _images = [];
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _animation;
    private IconSurroundings _surroundings;
    private bool _playing;
    private int _frame;

    public TrayPreview(SettingsViewModel settings)
    {
        _settings = settings;
        InitializeComponent();

        var looks = Enum.GetValues<TrayLook>();
        for (var i = 0; i < looks.Length; i++)
        {
            (i < LooksOnFirstLine ? FirstLine : SecondLine).Children.Add(Cell(looks[i]));
        }

        _animation = DispatcherQueue.CreateTimer();
        _animation.Interval = TrayAnimation.FrameInterval;
        _animation.Tick += (_, _) =>
        {
            _frame = (_frame + 1) % TrayAnimation.FrameCount;
            Draw(animatedOnly: true);
        };

        // Every change of a setting, here or in the file, comes through the view model.
        settings.PropertyChanged += (_, _) => Update();
        Loaded += (_, _) =>
        {
            XamlRoot.Changed += OnXamlRootChanged;
            Update();
        };
    }

    public bool Playing
    {
        set
        {
            _playing = value;
            Update();
        }
    }

    // A move to a monitor with another scale needs sharper or smaller pictures.
    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => Draw(animatedOnly: false);

    /// <summary>Redraws everything and starts or stops the movement.</summary>
    private void Update()
    {
        _surroundings = StatusIconRenderer.CurrentSurroundings();
        Taskbar.Background = new SolidColorBrush(TaskbarColor(_surroundings));

        if (_playing && _settings.Current.AnimateIcon)
        {
            _animation.Start(); // no effect when it already runs
        }
        else
        {
            _animation.Stop();
            _frame = 0;
        }

        AutomationProperties.SetName(this, $"Preview of the {_settings.Current.TrayIconStyle} tray icons");
        Draw(animatedOnly: false);
    }

    private StackPanel Cell(TrayLook look)
    {
        var image = new Image { Width = IconDip, Height = IconDip };
        AutomationProperties.SetAccessibilityView(image, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _images[look] = image;

        var name = new TextBlock
        {
            Text = look.Label(),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        };

        var cell = new StackPanel { Width = CellDip, Spacing = 6 };
        cell.Children.Add(image);
        cell.Children.Add(name);
        return cell;
    }

    private void Draw(bool animatedOnly)
    {
        var scale = XamlRoot?.RasterizationScale ?? 1;
        var size = (int)Math.Round(IconDip * scale);
        foreach (var (look, image) in _images)
        {
            if (!animatedOnly || look.IsAnimated())
            {
                image.Source = Picture(look, size);
            }
        }
    }

    private WriteableBitmap Picture(TrayLook look, int size)
    {
        using var drawn = StatusIconArt.Draw(look, size, _surroundings, _settings.Current.TrayIconStyle, _settings.Current.AnimateIcon, _frame);
        var data = drawn.LockBits(new System.Drawing.Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * size]; // premultiplied BGRA, as WriteableBitmap wants it
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            var picture = new WriteableBitmap(size, size);
            pixels.CopyTo(picture.PixelBuffer);
            return picture;
        }
        finally
        {
            drawn.UnlockBits(data);
        }
    }

    private static Color TaskbarColor(IconSurroundings surroundings)
    {
        if (surroundings.HighContrast)
        {
            var window = SystemColors.Window;
            return Color.FromArgb(255, window.R, window.G, window.B);
        }

        var shade = surroundings.LightTaskbar ? (byte)0xEE : (byte)0x1C;
        return Color.FromArgb(255, shade, shade, shade);
    }
}
