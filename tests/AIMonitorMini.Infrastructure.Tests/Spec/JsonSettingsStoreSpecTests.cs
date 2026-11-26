using System.Text.Json;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Infrastructure.Settings;

namespace AIMonitorMini.Infrastructure.Tests.Spec;

/// <summary>
/// SPEC_MINI D5 + K7: JsonSettingsStore. Assumes `new JsonSettingsStore(string filePath)` and
/// `MiniSettings Load()` / `void Save(MiniSettings)` on ISettingsStore (open questions Q3, Q4). Never touches %APPDATA%.
/// </summary>
public sealed class JsonSettingsStoreSpecTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-spec-" + Guid.NewGuid().ToString("N"));

    public JsonSettingsStoreSpecTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // best effort
        }
    }

    private string FilePath => Path.Combine(_dir, "settings.json");

    private MiniSettings LoadFrom(string json)
    {
        File.WriteAllText(FilePath, json);
        return new JsonSettingsStore(FilePath).Load();
    }

    // ---- defaults / missing / corrupt ----

    [Fact]
    public void MissingFile_GivesDefaults_AndDoesNotCreateTheFile()
    {
        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(180, s.RefreshIntervalSeconds);
        Assert.Equal("auto", s.DisplayPort);
        Assert.False(s.StartWithWindows);
        Assert.Null(s.LastFlashedFirmware);
        Assert.False(s.LoginPromptShown);
        Assert.False(File.Exists(FilePath)); // D5: loading never writes
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not json")]
    [InlineData("[1,2,3]")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    public void CorruptFile_GivesDefaults_DoesNotThrow_AndIsNotOverwrittenByLoad(string content)
    {
        File.WriteAllText(FilePath, content);
        var before = File.ReadAllBytes(FilePath);

        var s = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(new MiniSettings(), s);
        Assert.Equal(before, File.ReadAllBytes(FilePath)); // D5: "do not overwrite a bad file until the next save"
    }

    [Fact]
    public void BinaryGarbage_GivesDefaults()
    {
        File.WriteAllBytes(FilePath, [0xFF, 0xFE, 0x00, 0x80, 0x01]);

        Assert.Equal(new MiniSettings(), new JsonSettingsStore(FilePath).Load());
    }

    [Fact]
    public void UnreadableFile_GivesDefaults_DoesNotThrow()
    {
        // D5: "missing / unreadable". A directory in place of the file cannot be read as a file.
        Directory.CreateDirectory(FilePath);

        Assert.Equal(new MiniSettings(), new JsonSettingsStore(FilePath).Load());
    }

    [Fact]
    public void Save_AfterACorruptLoad_ReplacesTheBadFile()
    {
        File.WriteAllText(FilePath, "{broken");
        var store = new JsonSettingsStore(FilePath);
        _ = store.Load();

        store.Save(new MiniSettings { RefreshIntervalSeconds = 300 });

        Assert.Equal(300, new JsonSettingsStore(FilePath).Load().RefreshIntervalSeconds);
    }

    [Fact]
    public void UnknownFields_AreIgnored_KnownFieldsStillLoad()
    {
        var s = LoadFrom("""{"refreshIntervalSeconds":300,"colour":{"a":[1,2]},"displayPort":"COM3","future":true}""");

        Assert.Equal(300, s.RefreshIntervalSeconds);
        Assert.Equal("COM3", s.DisplayPort);
    }

    [Fact]
    public void EmptyObject_GivesDefaults()
    {
        Assert.Equal(new MiniSettings(), LoadFrom("{}"));
    }

    // ---- K7: per-field type validation ----

    [Fact]
    public void WrongTypeInOneField_ResetsOnlyThatField()
    {
        // K7: "wrong type -> that field's default; other fields kept".
        var s = LoadFrom("""
            {"refreshIntervalSeconds":"fast","displayPort":"COM7","startWithWindows":true,
             "lastFlashedFirmware":"v0.2.0","loginPromptShown":true}
            """);

        Assert.Equal(180, s.RefreshIntervalSeconds);
        Assert.Equal("COM7", s.DisplayPort);
        Assert.True(s.StartWithWindows);
        Assert.Equal("v0.2.0", s.LastFlashedFirmware);
        Assert.True(s.LoginPromptShown);
    }

    [Fact]
    public void WrongTypesInTheOtherFields_AreEachReset_WhileAValidIntervalSurvives()
    {
        var s = LoadFrom("""
            {"refreshIntervalSeconds":600,"displayPort":5,"startWithWindows":"yes",
             "lastFlashedFirmware":12,"loginPromptShown":1}
            """);

        Assert.Equal(600, s.RefreshIntervalSeconds);
        Assert.Equal("auto", s.DisplayPort);
        Assert.False(s.StartWithWindows);
        Assert.Null(s.LastFlashedFirmware);
        Assert.False(s.LoginPromptShown);
    }

    [Fact]
    public void NullValues_BehaveAsWrongType_FieldDefaults()
    {
        var s = LoadFrom("""{"refreshIntervalSeconds":null,"displayPort":null,"startWithWindows":null,"loginPromptShown":null}""");

        Assert.Equal(new MiniSettings(), s);
    }

    [Theory]
    [InlineData(10, 30)] // below minimum -> 30
    [InlineData(0, 30)]
    [InlineData(-5, 30)]
    [InlineData(29, 30)]
    [InlineData(30, 30)] // boundary kept
    [InlineData(31, 31)]
    [InlineData(180, 180)]
    [InlineData(86399, 86399)]
    [InlineData(86400, 86400)] // boundary kept
    [InlineData(86401, 86400)]
    [InlineData(100000, 86400)] // above maximum -> 86400
    public void RefreshInterval_IsClampedTo30_86400_OnLoad(int stored, int expected)
    {
        // K7: clamp 30..86400.
        Assert.Equal(expected, LoadFrom($$"""{"refreshIntervalSeconds":{{stored}}}""").RefreshIntervalSeconds);
    }

    [Theory]
    [InlineData("99999999999", 86400)] // beyond int: still a JSON number -> clamp
    [InlineData("300.0", 300)] // decimal -> truncated
    [InlineData("45.9", 45)] // truncated, not rounded
    [InlineData("10.5", 30)] // truncated to 10, then clamped up
    [InlineData("\"abc\"", 180)] // not a number -> default
    [InlineData("true", 180)]
    [InlineData("-99999999999", 30)]
    public void RefreshInterval_AnyJsonNumber_IsTruncatedThenClamped_NonNumberIsDefault(string rawJson, int expected)
    {
        // SPEC K22.4.
        Assert.Equal(expected, LoadFrom("{\"refreshIntervalSeconds\":" + rawJson + "}").RefreshIntervalSeconds);
    }

    [Fact]
    public void DefaultFilePath_IsUnderAppData_AIMonitorMini_SettingsJson()
    {
        // SPEC K26.4 / D5: %APPDATA%\AIMonitorMini\settings.json.
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AIMonitorMini", "settings.json");

        Assert.Equal(expected, JsonSettingsStore.DefaultFilePath);
        Assert.EndsWith(@"\AIMonitorMini\settings.json", JsonSettingsStore.DefaultFilePath);
    }

    [Theory]
    [InlineData("COM5", "COM5")]
    [InlineData("com5", "COM5")] // stored upper-case
    [InlineData("Com12", "COM12")]
    [InlineData("COM1", "COM1")]
    [InlineData("COM10", "COM10")]
    [InlineData("COM999", "COM999")]
    [InlineData("auto", "auto")]
    [InlineData("AUTO", "auto")] // stored lower-case
    [InlineData("Auto", "auto")]
    [InlineData("COM0", "auto")] // first digit 1-9
    [InlineData("COM01", "auto")]
    [InlineData("COM1234", "auto")] // at most 3 digits
    [InlineData("COM", "auto")]
    [InlineData("LPT1", "auto")]
    [InlineData("x", "auto")]
    [InlineData("", "auto")]
    [InlineData(" com5 ", "COM5")] // K19: trim first
    [InlineData("COM5\n", "COM5")] // trim removes the newline; \z then matches
    [InlineData("COM5\nx", "auto")] // whole string must match
    [InlineData("COM5x", "auto")]
    [InlineData("/dev/ttyUSB0", "auto")]
    public void DisplayPort_IsValidated(string stored, string expected)
    {
        // K7: must be "auto" or ^COM[1-9][0-9]{0,2}$ (case-insensitive), stored "auto"/upper-case, else "auto".
        var json = JsonSerializer.Serialize(new Dictionary<string, object> { ["displayPort"] = stored });

        Assert.Equal(expected, LoadFrom(json).DisplayPort);
    }

    // ---- save / round trip ----

    [Fact]
    public void RoundTrip_PreservesEveryField()
    {
        var original = new MiniSettings
        {
            RefreshIntervalSeconds = 600,
            DisplayPort = "COM7",
            StartWithWindows = true,
            LastFlashedFirmware = "v0.2.0",
            LoginPromptShown = true,
        };
        new JsonSettingsStore(FilePath).Save(original);

        var loaded = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(600, loaded.RefreshIntervalSeconds);
        Assert.Equal("COM7", loaded.DisplayPort);
        Assert.True(loaded.StartWithWindows);
        Assert.Equal("v0.2.0", loaded.LastFlashedFirmware);
        Assert.True(loaded.LoginPromptShown);
    }

    [Fact]
    public void Save_WritesUtf8CamelCaseJson()
    {
        // D5: "UTF-8, camelCase".
        new JsonSettingsStore(FilePath).Save(new MiniSettings
        {
            RefreshIntervalSeconds = 300,
            DisplayPort = "COM3",
            StartWithWindows = true,
            LastFlashedFirmware = "v0.2.0",
            LoginPromptShown = true,
        });

        using var doc = JsonDocument.Parse(File.ReadAllBytes(FilePath)); // throws if not valid UTF-8 JSON
        var root = doc.RootElement;
        Assert.Equal(300, root.GetProperty("refreshIntervalSeconds").GetInt32());
        Assert.Equal("COM3", root.GetProperty("displayPort").GetString());
        Assert.True(root.GetProperty("startWithWindows").GetBoolean());
        Assert.Equal("v0.2.0", root.GetProperty("lastFlashedFirmware").GetString());
        Assert.True(root.GetProperty("loginPromptShown").GetBoolean());
    }

    [Fact]
    public void Save_ReturnsTrue_OnSuccess()
    {
        // K18: bool Save(MiniSettings).
        Assert.True(new JsonSettingsStore(FilePath).Save(new MiniSettings()));
    }

    [Fact]
    public void Save_ReturnsFalse_WithoutThrowing_WhenTheFileCannotBeWritten()
    {
        // K7/K18: write failure -> false, no throw. A regular file stands where the parent directory should be.
        var blocker = Path.Combine(_dir, "blocker");
        File.WriteAllText(blocker, "x");
        var impossible = Path.Combine(blocker, "sub", "settings.json");

        var result = true;
        var error = Record.Exception(() => result = new JsonSettingsStore(impossible).Save(new MiniSettings()));

        Assert.Null(error);
        Assert.False(result);
    }

    [Fact]
    public void Save_Twice_LastWins()
    {
        var store = new JsonSettingsStore(FilePath);
        store.Save(new MiniSettings { RefreshIntervalSeconds = 300 });
        store.Save(new MiniSettings { RefreshIntervalSeconds = 900 });

        Assert.Equal(900, new JsonSettingsStore(FilePath).Load().RefreshIntervalSeconds);
    }

    [Fact]
    public void Save_IsAtomic_LeavesNoTemporaryFilesBehind()
    {
        // D5: "atomic save (AtomicFileWriter)": after a successful save only the target file remains.
        new JsonSettingsStore(FilePath).Save(new MiniSettings());

        Assert.Equal([FilePath], Directory.GetFileSystemEntries(_dir));
    }

    [Fact]
    public void Save_CreatesTheMissingDirectory()
    {
        // First run: %APPDATA%\AIMonitorMini does not exist yet (Q5: spec does not say who creates it).
        var nested = Path.Combine(_dir, "sub", "AIMonitorMini", "settings.json");

        new JsonSettingsStore(nested).Save(new MiniSettings { RefreshIntervalSeconds = 300 });

        Assert.Equal(300, new JsonSettingsStore(nested).Load().RefreshIntervalSeconds);
    }
}
