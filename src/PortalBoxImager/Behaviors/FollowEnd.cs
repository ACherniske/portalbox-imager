using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PortalBoxImager.Behaviors;

/// <summary>
/// <c>behaviors:FollowEnd.IsEnabled="True"</c> on a list: new lines scroll it to the end while the
/// person is at the end. Scrolling up stops that; scrolling back to the end starts it again.
/// </summary>
public static class FollowEnd
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(FollowEnd), new PropertyMetadata(false, OnIsEnabledChanged));

    // On the list's ScrollViewer: true while it should follow new lines.
    private static readonly DependencyProperty AtEndProperty =
        DependencyProperty.RegisterAttached("AtEnd", typeof(bool), typeof(FollowEnd), new PropertyMetadata(true));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement list && (bool)e.NewValue)
            list.Loaded += (_, _) => Hook(list);
    }

    private static void Hook(FrameworkElement list)
    {
        if (FindScrollViewer(list) is not { } scroll)
            return;
        scroll.ScrollChanged -= OnScrollChanged;
        scroll.ScrollChanged += OnScrollChanged;
        scroll.ScrollToEnd();
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        if (e.ExtentHeightChange != 0)
        {
            // New lines (or the list was just shown): follow them if the person was at the end.
            if ((bool)scroll.GetValue(AtEndProperty))
                scroll.ScrollToEnd();
            return;
        }

        // The person scrolled (or resized): follow again only once they are back at the end.
        scroll.SetValue(AtEndProperty, scroll.VerticalOffset >= scroll.ScrollableHeight - 1);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
                return found;
        }

        return null;
    }
}
