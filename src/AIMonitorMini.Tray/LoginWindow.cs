using System.Windows;
using System.Windows.Controls;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray;

internal sealed class LoginWindow : Window
{
    private readonly LoginWindowViewModel _viewModel;
    private readonly StackPanel _rows = new();
    public LoginWindow(LoginWindowViewModel viewModel)
    {
        _viewModel = viewModel; Title = "AIMonitor Mini — Login"; Width = 540; Height = 300; ResizeMode = ResizeMode.CanResize;
        var root = new DockPanel { Margin = new Thickness(12) };
        var refresh = new System.Windows.Controls.Button { Content = "Refresh", Padding = new Thickness(10, 5, 10, 5), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        refresh.Click += async (_, _) => await ReloadAsync(); DockPanel.SetDock(refresh, Dock.Bottom); root.Children.Add(refresh); root.Children.Add(_rows); Content = root;
        Activated += async (_, _) => await ReloadAsync(); Closed += (_, _) => _viewModel.Dispose();
    }
    private async Task ReloadAsync()
    {
        await _viewModel.RefreshAsync(); _rows.Children.Clear();
        foreach (var row in _viewModel.Statuses)
        {
            var panel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            var name = row.ProviderId switch { "claude" => "Claude", "openai" => "Codex", "agy" => "Antigravity", _ => row.ProviderId };
            var tool = row.ProviderId switch { "claude" => "Claude Code", "openai" => "Codex", _ => "AGY" };
            var detail = row.State == AIMonitorMini.Application.Login.LoginState.ToolMissing ? $"Install {tool} and make sure it is on PATH." : row.Detail;
            var advice = row.ProviderId switch
            {
                "claude" => "Signs in through Claude Code. AIMonitor Mini only reads that login.",
                "openai" => "Signs in with your ChatGPT account through Codex. AIMonitor Mini only reads that login.",
                _ => "Opens AGY; sign in when it asks. AIMonitor Mini only reads that login."
            };
            panel.Children.Add(new TextBlock { Text = $"{name}: {StateText(row.State)} — {detail}\n{advice}", Width = 440, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var login = new System.Windows.Controls.Button { Content = "Log in", IsEnabled = row.LoginCommand is not null, Tag = row.ProviderId };
            login.Click += async (sender, _) => await _viewModel.LogInAsync((string)((System.Windows.Controls.Button)sender).Tag);
            panel.Children.Add(login); _rows.Children.Add(panel);
        }
    }
    private static string StateText(AIMonitorMini.Application.Login.LoginState state) => state switch
    { AIMonitorMini.Application.Login.LoginState.SignedIn => "Signed in", AIMonitorMini.Application.Login.LoginState.NotSignedIn => "Not signed in", AIMonitorMini.Application.Login.LoginState.Expired => "Expired", AIMonitorMini.Application.Login.LoginState.ToolMissing => "Not installed", _ => "Checking..." };
}
