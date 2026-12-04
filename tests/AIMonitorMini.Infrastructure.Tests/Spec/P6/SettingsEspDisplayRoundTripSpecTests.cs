using AIMonitorMini.Application.Settings;
using AIMonitorMini.Infrastructure.Settings;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P6;

/// <summary>SPEC_MINI 32.1 S3: the two new settings survive a save/load and old files load as "". Temp dir only.</summary>
public sealed class SettingsEspDisplayRoundTripSpecTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-p6-" + Guid.NewGuid().ToString("N"));

    public SettingsEspDisplayRoundTripSpecTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { /* best effort */ }
    }

    private string FilePath => Path.Combine(_dir, "settings.json");

    [Theory]
    [InlineData("quota", "gauge")]
    [InlineData("service", "bar")]
    [InlineData("service", "")]
    [InlineData("", "bar")]
    [InlineData("", "")]
    public void Saved_values_are_there_after_a_new_store_loads_the_file(string view, string style)
    {
        new JsonSettingsStore(FilePath).Save(new MiniSettings { EspDisplayView = view, EspDisplayStyle = style });

        var loaded = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(view, loaded.EspDisplayView);
        Assert.Equal(style, loaded.EspDisplayStyle);
    }

    [Fact]
    public void Saving_other_settings_keeps_the_two_values_when_they_are_carried_over()
    {
        var store = new JsonSettingsStore(FilePath);
        store.Save(new MiniSettings { EspDisplayView = "quota", EspDisplayStyle = "gauge", DisplayPort = "COM5" });

        var again = store.Load() with { RefreshIntervalSeconds = 600 };
        store.Save(again);

        var loaded = new JsonSettingsStore(FilePath).Load();
        Assert.Equal("quota", loaded.EspDisplayView);
        Assert.Equal("gauge", loaded.EspDisplayStyle);
        Assert.Equal("COM5", loaded.DisplayPort);
        Assert.Equal(600, loaded.RefreshIntervalSeconds);
    }

    [Fact]
    public void An_old_file_without_the_fields_loads_as_empty_and_keeps_its_other_values() // S3
    {
        File.WriteAllText(FilePath, """{"refreshIntervalSeconds":300,"displayPort":"COM7","startWithWindows":true,"loginPromptShown":true}""");

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal("", s.EspDisplayView);
        Assert.Equal("", s.EspDisplayStyle);
        Assert.Equal(300, s.RefreshIntervalSeconds);
        Assert.Equal("COM7", s.DisplayPort);
        Assert.True(s.StartWithWindows);
        Assert.True(s.LoginPromptShown);
    }

    [Fact]
    public void Saved_file_does_not_lose_the_old_fields()
    {
        new JsonSettingsStore(FilePath).Save(new MiniSettings { EspDisplayView = "service", DisplayPort = "COM9", RefreshIntervalSeconds = 240 });

        var loaded = new JsonSettingsStore(FilePath).Load();

        Assert.Equal("COM9", loaded.DisplayPort);
        Assert.Equal(240, loaded.RefreshIntervalSeconds);
    }

    [Theory]
    [InlineData("""{"espDisplayView":"Quota","espDisplayStyle":"GAUGE"}""")]
    [InlineData("""{"espDisplayView":5,"espDisplayStyle":null}""")]
    [InlineData("""{"espDisplayView":"pages","espDisplayStyle":"circle"}""")]
    public void Bad_stored_values_load_as_empty(string json) // S2 applied on Load; json names assume the store's camelCase naming
    {
        File.WriteAllText(FilePath, json);

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal("", s.EspDisplayView);
        Assert.Equal("", s.EspDisplayStyle);
    }

    [Fact]
    public void Valid_stored_values_are_read_from_a_hand_written_file() // json names assume the store's camelCase naming
    {
        File.WriteAllText(FilePath, """{"espDisplayView":"service","espDisplayStyle":"bar"}""");

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal("service", s.EspDisplayView);
        Assert.Equal("bar", s.EspDisplayStyle);
    }
}
