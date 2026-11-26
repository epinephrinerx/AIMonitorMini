using System.Text.RegularExpressions;
using AIMonitorMini.Infrastructure.Tests.Spec.Build;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P5;

/// <summary>SPEC_MINI 31.4 B1/B2 + K44.16: build_installer.ps1 no longer produces a portable exe. Nothing is executed.</summary>
public sealed class BuildNoPortableSpecTests
{
    private const string CleanupRegex = @"^AIMonitorMini \d+\.\d+\.\d+\.exe$";

    private static string ScriptPath() => Path.Combine(BuildArtifactsSpecTests.Root(), "build_installer.ps1");

    private static string Script() => File.ReadAllText(ScriptPath());

    [Fact]
    public void Script_has_utf8_bom()
    {
        var bytes = File.ReadAllBytes(ScriptPath());
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Fact]
    public void Script_parses_with_zero_errors()
    {
        using var ast = PsAst.Parse("powershell.exe", ScriptPath());
        Assert.Equal(0, ast.RootElement.GetProperty("errors").GetInt32());
    }

    private static readonly string[] CopyLike = ["copy-item", "copy", "cp", "cpi", "move-item", "move", "mv", "mi", "robocopy", "xcopy"];

    [Fact]
    public void No_copy_or_move_command_targets_installer_out_or_the_portable_name() // B1
    {
        using var ast = PsAst.Parse("powershell.exe", ScriptPath());
        var script = Script();
        var offenders = PsAst.Items(ast, "commands")
            .Where(c => CopyLike.Contains(c.Str("name").ToLowerInvariant()))
            .Select(c => string.Join(' ', c.Args()))
            .Where(a => a.Contains("installer_out", StringComparison.OrdinalIgnoreCase)
                        || a.Contains("installerOut", StringComparison.OrdinalIgnoreCase)
                        || Regex.IsMatch(a, @"AIMonitorMini\s+\$\(?\$?\w*[Vv]ersion", RegexOptions.IgnoreCase))
            .ToList();

        Assert.Empty(offenders);
        Assert.DoesNotMatch(@"AIMonitorMini \$(\(|\{)?\$?appVersion\)?\.exe", script); // the old portable destination name
    }

    [Fact]
    public void Cleanup_pattern_for_old_portable_files_is_present_exactly() // K44.16
    {
        Assert.Contains(CleanupRegex, Script());
    }

    [Fact]
    public void Cleanup_pattern_matches_only_old_portable_names() // K44.16 oracle for the regex above
    {
        var rx = new Regex(CleanupRegex);
        Assert.Matches(rx, "AIMonitorMini 0.1.0.exe");
        Assert.Matches(rx, "AIMonitorMini 12.34.567.exe");
        Assert.DoesNotMatch(rx, "AIMonitorMini Setup 0.1.0.exe");
        Assert.DoesNotMatch(rx, "AIMonitorMini 0.1.0.exe.bak");
        Assert.DoesNotMatch(rx, "AIMonitorMini 0.1.exe");
        Assert.DoesNotMatch(rx, "notes.txt");
    }

    [Fact]
    public void Remove_Item_calls_never_use_a_wildcard_on_installer_out() // K44.16: "ไม่แตะไฟล์อื่น"
    {
        using var ast = PsAst.Parse("powershell.exe", ScriptPath());
        var wild = PsAst.Items(ast, "commands")
            .Where(c => new[] { "remove-item", "rm", "del", "erase", "ri" }.Contains(c.Str("name").ToLowerInvariant()))
            .Select(c => string.Join(' ', c.Args()))
            .Where(a => a.Contains('*'))
            .ToList();

        Assert.Empty(wild);
    }

    [Fact]
    public void Output_name_of_the_installer_is_unchanged() // B1: AIMonitorMini Setup <ver>.exe
    {
        var iss = File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "installer", "AIMonitorMini.iss"));
        Assert.Matches(@"OutputBaseFilename=AIMonitorMini Setup", iss);
    }

    [Fact]
    public void Native_library_self_extract_property_is_kept() // B2
    {
        var csproj = File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "src", "AIMonitorMini.Tray", "AIMonitorMini.Tray.csproj"));
        var combined = csproj + Script();
        Assert.Contains("IncludeNativeLibrariesForSelfExtract", combined);
    }
}
