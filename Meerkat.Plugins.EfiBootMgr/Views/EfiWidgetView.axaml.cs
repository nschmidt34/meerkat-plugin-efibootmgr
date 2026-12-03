using Avalonia;
using Avalonia.Controls;
using Meerkat.Plugins.EfiBootMgr.ViewModels;

namespace Meerkat.Plugins.EfiBootMgr.Views;

public partial class EfiWidgetView : UserControl
{
    public EfiWidgetView() => InitializeComponent();

    // The panel only holds the page of the chosen tab, which tells the widget whether anybody can see it.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as EfiWidgetViewModel)?.SetAttached(true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        (DataContext as EfiWidgetViewModel)?.SetAttached(false);
    }
}
