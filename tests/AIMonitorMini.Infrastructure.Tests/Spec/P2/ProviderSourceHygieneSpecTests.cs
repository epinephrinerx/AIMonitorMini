using System.Text.RegularExpressions;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P2;

/// <summary>SPEC K30.5 / K39.5 / K32.3 source hygiene for src/**/Providers/**.</summary>
public sealed class ProviderSourceHygieneSpecTests
{
    // RefreshAllUseCase.cs is new in Mini (SPEC V5), not ported from 2.0, so it has no header.
    private static readonly string[] MiniOnlyFiles = ["RefreshAllUseCase.cs"];

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AIMonitorMini.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName;
    }

    private static IEnumerable<string> ProviderSources()
    {
        var root = FindRepoRoot();
        Assert.NotNull(root);
        var src = Path.Combine(root!, "src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(f, @"[\\/]Providers[\\/]"))
            .Where(f => !MiniOnlyFiles.Contains(Path.GetFileName(f)));
    }

    [Fact]
    public void Every_ported_provider_file_has_the_Ported_from_header()
    {
        var files = ProviderSources().ToList();
        Assert.NotEmpty(files);

        var missing = files
            .Where(f => !File.ReadLines(f).Take(5).Any(l => l.TrimStart('\uFEFF').StartsWith("// Ported from AIMonitor 2.0 ", StringComparison.Ordinal)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void No_provider_source_mentions_ApiKey()
    {
        // SPEC K32.3: the ApiKey enum literal and comments about OpenAiApiKeyCandidate are removed (V2).
        var offenders = ProviderSources()
            .Where(f => File.ReadAllText(f).Contains("ApiKey", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }
}
