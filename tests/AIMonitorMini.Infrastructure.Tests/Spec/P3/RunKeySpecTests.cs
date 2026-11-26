using AIMonitorMini.Infrastructure.Windows;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P3;

/// <summary>
/// SPEC D6 + K26.6: Run key value is named AIMonitorMini and is `"<exe path>" --tray`. The seam is the registrar's
/// internal fake-registry constructor (integrated P1 code); the Tray composition root passing "--tray" is NOT
/// reachable without running the WPF app and is a manual check. Never touches the real registry.
/// </summary>
public sealed class RunKeySpecTests
{
    private sealed class FakeKey : WindowsStartupRegistrar.IWritableRegistryKey
    {
        public Dictionary<string, string> Values { get; } = [];
        public string? GetStringValue(string name) => Values.GetValueOrDefault(name);
        public void SetStringValue(string name, string value) => Values[name] = value;
        public void DeleteValue(string name) => Values.Remove(name);
        public bool HasValue(string name) => Values.ContainsKey(name);
        public void Dispose() { }
    }

    [Theory]
    [InlineData(@"C:\Users\u\AppData\Local\Programs\AIMonitor Mini\AIMonitorMini.exe")]
    [InlineData(@"D:\Apps\AIMonitorMini.exe")]
    public void Register_WithTrayArgument_WritesQuotedExeThenTray(string exe)
    {
        var key = new FakeKey();
        var registrar = new WindowsStartupRegistrar(WindowsStartupRegistrar.DefaultValueName, _ => key);

        registrar.Register(exe, "--tray");

        // SPEC D6: name AIMonitorMini, value "<exe path>" --tray (path quoted even without spaces)
        Assert.Equal($"\"{exe}\" --tray", Assert.Single(key.Values, kv => kv.Key == "AIMonitorMini").Value);
    }

    [Fact]
    public void Register_ThenIsRegistered_ThenUnregister()
    {
        var key = new FakeKey();
        var registrar = new WindowsStartupRegistrar(WindowsStartupRegistrar.DefaultValueName, _ => key);

        registrar.Register(@"C:\a\AIMonitorMini.exe", "--tray");
        Assert.True(registrar.IsRegistered());
        registrar.Unregister();
        Assert.False(registrar.IsRegistered());
        Assert.Empty(key.Values);
    }
}
