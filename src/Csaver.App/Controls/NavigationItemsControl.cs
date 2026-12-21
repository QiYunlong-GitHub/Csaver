using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Csaver.App.Controls;

// A plain ItemsControl reports each item to UI Automation as a data item without its templated
// content, so screen readers cannot reach the navigation buttons. This peer exposes the visual
// children directly, and each navigation button appears as a named button.
public sealed class NavigationItemsControl : ItemsControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
