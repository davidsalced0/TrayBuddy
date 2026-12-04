using Microsoft.UI.Xaml;

namespace ClaudeTray.App.Pages;

/// <summary>A settings page with a part that stays under the header while the rest scrolls.</summary>
internal interface IPinnedContent
{
    UIElement Pinned { get; }
}
