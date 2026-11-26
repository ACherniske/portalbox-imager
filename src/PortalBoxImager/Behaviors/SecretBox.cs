using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PortalBoxImager.Behaviors;

/// <summary>
/// A password field with a "Show" checkbox that swaps the dots for the text. Bind
/// <see cref="Secret"/>; the look is the <c>SecretBox</c> style in App.xaml, whose parts are
/// <c>PART_Hidden</c> (a <see cref="PasswordBox"/>) and <c>PART_Shown</c> (a <see cref="TextBox"/>).
/// Focus given to the control goes on to whichever of the two is showing.
/// </summary>
public sealed class SecretBox : Control
{
    public static readonly DependencyProperty SecretProperty = DependencyProperty.Register(
        nameof(Secret),
        typeof(string),
        typeof(SecretBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public string Secret
    {
        get => (string)GetValue(SecretProperty);
        set => SetValue(SecretProperty, value);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (!ReferenceEquals(e.NewFocus, this))
            return;
        var target = GetTemplateChild("PART_Shown") is UIElement { IsVisible: true } shown ? shown : GetTemplateChild("PART_Hidden") as UIElement;
        target?.Focus();
    }
}
