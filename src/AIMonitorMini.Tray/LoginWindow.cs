using System.ComponentModel;
using System.Collections.Specialized;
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
        _viewModel = viewModel;
        Title = "AIMonitor Mini — Login";
        Width = 540;
        Height = 300;
        ResizeMode = ResizeMode.CanResize;
        var root = new DockPanel { Margin = new Thickness(12) };
        var refresh = new System.Windows.Controls.Button { Content = "Refresh", Padding = new Thickness(10, 5, 10, 5), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        refresh.Click += async (_, _) => await _viewModel.RefreshAsync();
        DockPanel.SetDock(refresh, Dock.Bottom);
        root.Children.Add(refresh);
        root.Children.Add(_rows);
        Content = root;
        _viewModel.PropertyChanged += ViewModelChanged;
        _viewModel.Statuses.CollectionChanged += StatusesChanged;
        Activated += async (_, _) => await _viewModel.RefreshAsync();
        Closed += (_, _) =>
        {
            _viewModel.PropertyChanged -= ViewModelChanged;
            _viewModel.Statuses.CollectionChanged -= StatusesChanged;
            foreach (var row in _viewModel.Statuses) row.PropertyChanged -= RowChanged;
            _viewModel.Dispose();
        };
        foreach (var row in _viewModel.Statuses) row.PropertyChanged += RowChanged;
        RenderRows();
    }

    private void ViewModelChanged(object? sender, PropertyChangedEventArgs e) => RenderRows();

    private void RowChanged(object? sender, PropertyChangedEventArgs e) => RenderRows();

    private void StatusesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (LoginStatusRowViewModel row in e.OldItems) row.PropertyChanged -= RowChanged;
        if (e.NewItems is not null)
            foreach (LoginStatusRowViewModel row in e.NewItems) row.PropertyChanged += RowChanged;
        RenderRows();
    }

    private void RenderRows()
    {
        _rows.Children.Clear();
        foreach (var row in _viewModel.Statuses)
        {
            var panel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            var name = row.ProviderId switch { "claude" => "Claude", "openai" => "Codex", "agy" => "Antigravity", _ => row.ProviderId };
            var detail = string.IsNullOrWhiteSpace(row.Detail) ? "" : $" — {row.Detail}";
            panel.Children.Add(new TextBlock { Text = $"{name}: {row.StatusText}{detail}\n{row.Hint}", Width = 440, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var login = new System.Windows.Controls.Button { Content = "Log in", IsEnabled = row.CanLogIn, Tag = row.ProviderId };
            login.Click += async (sender, _) => await _viewModel.LogInAsync((string)((System.Windows.Controls.Button)sender).Tag);
            panel.Children.Add(login);
            _rows.Children.Add(panel);
        }
    }
}
