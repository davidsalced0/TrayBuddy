using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace ClaudeTray.App.Pages;

/// <summary>
/// A clickable settings card that screen readers can also activate: the toolkit's own card offers
/// the invoke pattern but fails when it is used.
/// </summary>
internal sealed partial class NavigationCard : SettingsCard
{
    public NavigationCard()
    {
        IsClickEnabled = true;
        Click += (_, _) => Open();
    }

    /// <summary>The card was clicked, or activated from the keyboard or an accessibility tool.</summary>
    public event EventHandler? Opened;

    public void Open() => Opened?.Invoke(this, EventArgs.Empty);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer(NavigationCard owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        public void Invoke()
        {
            if (owner.IsEnabled)
            {
                owner.DispatcherQueue.TryEnqueue(owner.Open);
            }
        }

        protected override object? GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(NavigationCard);

        protected override string GetNameCore() => owner.Header as string ?? base.GetNameCore();

        protected override string GetHelpTextCore() => owner.Description as string ?? base.GetHelpTextCore();
    }
}
