namespace AIMonitorMini.Tray.Presentation;

internal sealed class EspDisplayViewModel
{
    private readonly Action<string, string> _save;

    public EspDisplayViewModel(string view, string style, Action<string, string> save)
    {
        _save = save;
        SelectedView = view is "quota" or "service" ? view : "";
        SelectedStyle = style is "gauge" or "bar" ? style : "";
    }

    public string SelectedView { get; set; }

    public string SelectedStyle { get; set; }

    public IReadOnlyList<(string Value, string Label)> ViewOptions { get; } =
    [
        ("", "Keep the board's choice"),
        ("quota", "By quota type (Session / Weekly / Other)"),
        ("service", "By service (one page per service)")
    ];

    public IReadOnlyList<(string Value, string Label)> StyleOptions { get; } =
    [
        ("", "Keep the board's choice"),
        ("gauge", "Gauge"),
        ("bar", "Bar")
    ];

    public void Apply() => _save(SelectedView, SelectedStyle);
}
