using System.Windows;
using System.Windows.Controls;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray;

internal sealed class EspDisplayWindow : Window
{
    public EspDisplayWindow(EspDisplayViewModel viewModel)
    {
        Title = "ESP32 display";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        MinWidth = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(Group("View", "view", viewModel.ViewOptions, viewModel.SelectedView, v => viewModel.SelectedView = v,
            "By service needs ESP32 firmware with view support; older firmware keeps showing quota pages."));
        root.Children.Add(Group("Style", "style", viewModel.StyleOptions, viewModel.SelectedStyle, v => viewModel.SelectedStyle = v,
            "Needs ESP32 firmware with bar support."));
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        buttons.Children.Add(Button("OK", () => { viewModel.Apply(); Close(); }));
        buttons.Children.Add(Button("Cancel", Close));
        buttons.Children.Add(Button("Apply", viewModel.Apply));
        root.Children.Add(buttons);
        Content = root;
    }

    private static System.Windows.Controls.GroupBox Group(string header, string name, IReadOnlyList<(string Value, string Label)> options, string selected, Action<string> select, string note)
    {
        var panel = new StackPanel { Margin = new Thickness(8) };
        foreach (var (value, label) in options)
        {
            var radio = new System.Windows.Controls.RadioButton { Content = label, GroupName = name, IsChecked = value == selected, Margin = new Thickness(0, 2, 0, 2) };
            radio.Checked += (_, _) => select(value);
            panel.Children.Add(radio);
        }
        panel.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) });
        return new System.Windows.Controls.GroupBox { Header = header, Content = panel, Margin = new Thickness(0, 0, 0, 8) };
    }

    private static System.Windows.Controls.Button Button(string text, Action click)
    {
        var button = new System.Windows.Controls.Button { Content = text, MinWidth = 80, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
        button.Click += (_, _) => click();
        return button;
    }
}
