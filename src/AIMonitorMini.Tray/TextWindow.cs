using System.Windows;
using System.Windows.Controls;

namespace AIMonitorMini.Tray;

internal sealed class TextWindow : Window
{
    public TextWindow(string title, string text)
    {
        Title = title;
        Width = 640;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Margin = new Thickness(12) };
        var close = new System.Windows.Controls.Button { Content = "Close", MinWidth = 80, Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);
        root.Children.Add(new System.Windows.Controls.TextBox
        {
            Text = text,
            IsReadOnly = true,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap
        });
        Content = root;
    }
}
