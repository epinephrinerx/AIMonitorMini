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

    private static string RegexFromScript()
    {
        var m = Regex.Match(Script(), @"'(\^AIMonitorMini[^']*\$)'");
        Assert.True(m.Success, "cleanup regex literal not found in build_installer.ps1");
        return m.Groups[1].Value;
    }

    [Fact]
    public void Cleanup_pattern_taken_from_the_script_matches_only_old_portable_names() // K44.16
    {
        var rx = new Regex(RegexFromScript());
        Assert.Matches(rx, "AIMonitorMini 0.1.0.exe");
        Assert.Matches(rx, "AIMonitorMini 12.34.567.exe");
        Assert.DoesNotMatch(rx, "AIMonitorMini Setup 0.1.0.exe");
        Assert.DoesNotMatch(rx, "AIMonitorMini 0.1.0.exe.bak");
        Assert.DoesNotMatch(rx, "AIMonitorMini 0.1.exe");
        Assert.DoesNotMatch(rx, "notes.txt");
    }

    private const string RunCleanupSnippet = @"
$ErrorActionPreference = 'Stop'
$t = $null; $e = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($env:AIMM_SCRIPT, [ref]$t, [ref]$e)
$found = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.PipelineAst] -and $n.Extent.Text -match 'Remove-Item' -and $n.Extent.Text -match 'installerOutDir' }, $true))
if ($found.Count -eq 0) { Write-Output 'NO-CLEANUP-STATEMENT'; exit 0 }
$stmt = ($found | Sort-Object { $_.Extent.Text.Length } | Select-Object -First 1).Extent.Text
$installerOutDir = $env:AIMM_DIR
Invoke-Expression $stmt
Write-Output 'DONE'
";

    [Fact]
    public async Task Running_the_cleanup_statement_removes_only_old_portable_files_in_a_temp_dir() // K44.16 (never the real installer_out)
    {
        var dir = Path.Combine(Path.GetTempPath(), "aimm-cleanup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string[] removed = ["AIMonitorMini 0.1.0.exe", "AIMonitorMini 1.22.333.exe"];
            string[] kept = ["AIMonitorMini Setup 0.1.0.exe", "notes.txt", "AIMonitorMini 0.1.0.exe.bak", "AIMonitorMini 0.1.exe"];
            foreach (var f in removed.Concat(kept))
            {
                File.WriteAllText(Path.Combine(dir, f), "x");
            }

            var dirNamedLikePortable = Path.Combine(dir, "AIMonitorMini 9.9.9.exe");
            Directory.CreateDirectory(dirNamedLikePortable);
            File.WriteAllText(Path.Combine(dirNamedLikePortable, "inner.txt"), "x");

            var psi = new System.Diagnostics.ProcessStartInfo(PsAst.FindOnPath("powershell.exe") ?? throw new FileNotFoundException("powershell.exe"))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(RunCleanupSnippet)) })
            {
                psi.ArgumentList.Add(a);
            }

            psi.Environment["AIMM_SCRIPT"] = ScriptPath();
            psi.Environment["AIMM_DIR"] = dir;
            using var p = System.Diagnostics.Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync(new CancellationTokenSource(60_000).Token);
            var output = (await stdout).Trim();
            Assert.True(output == "DONE", $"cleanup statement not found or failed. stdout='{output}' stderr='{await stderr}'");

            foreach (var f in removed)
            {
                Assert.False(File.Exists(Path.Combine(dir, f)), $"{f} should have been removed");
            }

            foreach (var f in kept)
            {
                Assert.True(File.Exists(Path.Combine(dir, f)), $"{f} must be kept");
            }

            Assert.True(Directory.Exists(dirNamedLikePortable), "a directory named like a portable file must be kept");
            Assert.True(File.Exists(Path.Combine(dirNamedLikePortable, "inner.txt")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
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
