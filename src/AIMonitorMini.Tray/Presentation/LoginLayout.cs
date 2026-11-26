using System.Windows;
using System.Windows.Controls;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray;

internal static class LoginLayout
{
    public const double ButtonWidth = 96;
    public const double ButtonHeight = 32;
    public static readonly Thickness ButtonPadding = new(12, 4, 12, 4);

    public static Border BuildRow(LoginStatusRowViewModel row, Action<string> onLogIn)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(onLogIn);
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition());
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = row.ProviderId switch { "claude" => "Claude", "openai" => "Codex", "agy" => "Antigravity", _ => row.ProviderId };
        var detail = string.IsNullOrWhiteSpace(row.Detail) ? "" : $" — {row.Detail}";
        panel.Children.Add(new TextBlock { Text = $"{name}: {row.StatusText}{detail}\n{row.Hint}", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
        var login = new System.Windows.Controls.Button { Content = "Log in", Width = ButtonWidth, Height = ButtonHeight, Padding = ButtonPadding, IsEnabled = row.CanLogIn, Tag = row.ProviderId, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        login.Click += (_, _) => onLogIn((string)login.Tag);
        Grid.SetColumn(login, 1);
        panel.Children.Add(login);
        return new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), BorderBrush = System.Windows.SystemColors.ActiveBorderBrush, Child = panel };
    }
}
