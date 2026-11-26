using System.Windows;
using System.Windows.Controls;

namespace PortalBoxImager.Behaviors;

/// <summary>
/// <c>behaviors:PasswordBoxBinding.Password="{Binding Password}"</c>: a two-way binding for a
/// <see cref="PasswordBox"/>, whose own <see cref="PasswordBox.Password"/> cannot be bound.
/// </summary>
public static class PasswordBoxBinding
{
    // The default is null, not "", so the first value a binding pushes (often "") still hooks the box.
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.RegisterAttached(
        "Password",
        typeof(string),
        typeof(PasswordBoxBinding),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPasswordChanged));

    private static readonly DependencyProperty HookedProperty =
        DependencyProperty.RegisterAttached("Hooked", typeof(bool), typeof(PasswordBoxBinding), new PropertyMetadata(false));

    public static string? GetPassword(DependencyObject d) => (string?)d.GetValue(PasswordProperty);

    public static void SetPassword(DependencyObject d, string? value) => d.SetValue(PasswordProperty, value);

    private static void OnPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PasswordBox box)
            return;
        if (!(bool)box.GetValue(HookedProperty))
        {
            box.SetValue(HookedProperty, true);
            box.PasswordChanged += (_, _) => SetPassword(box, box.Password);
        }

        var value = (string?)e.NewValue ?? "";
        if (box.Password != value)
            box.Password = value;
    }
}
