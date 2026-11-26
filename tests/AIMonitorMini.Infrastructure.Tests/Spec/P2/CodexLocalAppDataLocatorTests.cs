using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

[CollectionDefinition("P2 LOCALAPPDATA", DisableParallelization = true)]
public sealed class P2LocalAppDataCollection;

/// <summary>SPEC K30.8: Codex is located with CodexExecutableLocator, including %LOCALAPPDATA%\OpenAI\Codexin.</summary>
[Collection("P2 LOCALAPPDATA")]
public sealed class CodexLocalAppDataLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aimm-p2l-" + Guid.NewGuid().ToString("N"));
    private readonly string? _saved = Environment.GetEnvironmentVariable("LOCALAPPDATA");

    public CodexLocalAppDataLocatorTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _saved);
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class MissingCodexReader : ICodexOAuthReader
    {
        public Task<CodexOAuthReadResult> ReadAsync(string path, IClock clock, CancellationToken cancellationToken) =>
            Task.FromResult(CodexOAuthReadResult.Missing(path));
    }

    [Fact]
    public async Task Codex_in_localappdata_bin_is_found_when_not_on_PATH()
    {
        var exe = Path.Combine(_root, "OpenAI", "Codex", "bin", "1.2.3", "codex.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllBytes(exe, []);
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _root);

        var all = await P2Adapter.GetAll(P2Adapter.CreateLoginProviderWithDefaultCodexLocator(new MissingCodexReader()));

        var s = all["openai"];
        Assert.Equal(LoginState.NotSignedIn, s.State); // tool found, credential Missing
        Assert.Equal(exe, s.LoginCommand!.ExecutablePath, ignoreCase: true);
        Assert.Equal(["login"], s.LoginCommand.Arguments);
    }

    [Fact]
    public async Task Codex_is_ToolMissing_when_localappdata_has_no_codex()
    {
        Environment.SetEnvironmentVariable("LOCALAPPDATA", _root);

        var all = await P2Adapter.GetAll(P2Adapter.CreateLoginProviderWithDefaultCodexLocator(new MissingCodexReader()));

        Assert.Equal(LoginState.ToolMissing, all["openai"].State);
        Assert.Null(all["openai"].LoginCommand);
    }
}
