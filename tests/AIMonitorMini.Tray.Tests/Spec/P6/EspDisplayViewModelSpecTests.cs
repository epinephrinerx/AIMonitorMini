using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec.P6;

/// <summary>SPEC_MINI 32.3 S8-S9: EspDisplayViewModel, no WPF. Compiles only once WO2's P6 API exists.</summary>
public sealed class EspDisplayViewModelSpecTests
{
    private readonly List<(string View, string Style)> _saved = [];

    private EspDisplayViewModel Create(string view = "", string style = "") => new(view, style, (v, s) => _saved.Add((v, s)));

    [Theory]
    [InlineData("quota", "gauge")]
    [InlineData("service", "bar")]
    [InlineData("", "")]
    public void Initial_values_are_the_ones_passed_in(string view, string style) // S8
    {
        var vm = Create(view, style);

        Assert.Equal(view, vm.SelectedView);
        Assert.Equal(style, vm.SelectedStyle);
    }

    [Theory]
    [InlineData("Quota", "GAUGE")]
    [InlineData(" quota", "bar ")]
    [InlineData("pages", "circle")]
    [InlineData(null, null)]
    public void Initial_values_pass_through_the_settings_rule_S2(string? view, string? style) // S8: wrong case, null, unknown -> ""
    {
        var vm = Create(view!, style!);

        Assert.Equal("", vm.SelectedView);
        Assert.Equal("", vm.SelectedStyle);
    }

    [Fact]
    public void Each_initial_value_is_normalised_on_its_own() // S8
    {
        var vm = Create("service", "BAR");

        Assert.Equal("service", vm.SelectedView);
        Assert.Equal("", vm.SelectedStyle);
    }

    [Fact]
    public void View_options_are_exact_and_in_order() // S9
    {
        Assert.Equal(
        [
            ("", "Keep the board's choice"),
            ("quota", "By quota type (Session / Weekly / Other)"),
            ("service", "By service (one page per service)"),
        ], Create().ViewOptions.ToList());
    }

    [Fact]
    public void Style_options_are_exact_and_in_order() // S9
    {
        Assert.Equal(
        [
            ("", "Keep the board's choice"),
            ("gauge", "Gauge"),
            ("bar", "Bar"),
        ], Create().StyleOptions.ToList());
    }

    [Fact]
    public void Apply_calls_save_exactly_once_with_the_selected_values() // S8
    {
        var vm = Create("quota", "gauge");
        vm.SelectedView = "service";
        vm.SelectedStyle = "bar";

        vm.Apply();

        Assert.Equal([("service", "bar")], _saved);
    }

    [Fact]
    public void Apply_without_changes_saves_the_initial_values_once() // S8
    {
        var vm = Create("quota", "");

        vm.Apply();

        Assert.Equal([("quota", "")], _saved);
    }

    [Fact]
    public void Nothing_is_saved_before_Apply() // S8/S9: selecting is not saving (Cancel simply never calls Apply)
    {
        var vm = Create();
        vm.SelectedView = "service";
        vm.SelectedStyle = "gauge";

        Assert.Empty(_saved);
    }

    [Fact]
    public void Apply_twice_saves_twice_with_the_latest_values() // S9: "OK = Apply then close; values applied earlier stay"
    {
        var vm = Create();
        vm.SelectedView = "quota";
        vm.Apply();
        vm.SelectedStyle = "bar";
        vm.Apply();

        Assert.Equal([("quota", ""), ("quota", "bar")], _saved);
    }
}
