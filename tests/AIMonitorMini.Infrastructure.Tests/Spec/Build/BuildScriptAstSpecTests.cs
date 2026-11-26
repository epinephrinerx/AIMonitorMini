using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Build;

/// <summary>
/// SPEC 5.1-5.3 (pins, build steps, installer packaging) checked structurally: the build script is parsed with the
/// PowerShell language parser (never executed) and the real command invocations are inspected.
/// </summary>
public sealed class BuildScriptAstSpecTests : IDisposable
{
    private readonly JsonDocument _ast = PsAst.Parse("powershell.exe", Path.Combine(BuildArtifactsSpecTests.Root(), "build_installer.ps1"));

    public void Dispose() => _ast.Dispose();

    private static string Root() => BuildArtifactsSpecTests.Root();
    private static string Script() => File.ReadAllText(Path.Combine(Root(), "build_installer.ps1"));

    private List<JsonElement> Cmds => PsAst.Items(_ast, "commands").ToList();
    private List<JsonElement> Ifs => PsAst.Items(_ast, "ifs").ToList();

    private static bool HasPair(List<string> args, string flag, string value)
    {
        var i = args.FindIndex(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Count && args[i + 1].Equals(value, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- pins.json (M19) ----------

    [Theory]
    [InlineData("esptool")]
    [InlineData("firmware")]
    public void Pins_file_name_is_last_url_segment_and_version_matches(string key) // SPEC 5.1
    {
        using var pins = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "third_party", "pins.json")));
        var e = pins.RootElement.GetProperty(key);
        var url = e.GetProperty("url").GetString()!;
        var file = e.GetProperty("fileName").GetString()!;
        var version = e.GetProperty("version").GetString()!;
        Assert.Equal(Path.GetFileName(new Uri(url).AbsolutePath), file);
        Assert.Contains("/" + version + "/", url);
        Assert.Matches("^[0-9a-f]{64}$", e.GetProperty("sha256").GetString()!);
    }

    [Fact]
    public void Pins_firmware_name_is_the_one_the_app_looks_for() // SPEC F4: aimonitor-cyd-v<semver>.bin; SPEC 5.1 v0.2.0
    {
        using var pins = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "third_party", "pins.json")));
        var fw = pins.RootElement.GetProperty("firmware");
        Assert.Equal("aimonitor-cyd-v0.2.0.bin", fw.GetProperty("fileName").GetString());
        Assert.Equal("v0.2.0", fw.GetProperty("version").GetString());
        Assert.Equal("esptool-v5.7.0-windows-amd64.zip", pins.RootElement.GetProperty("esptool").GetProperty("fileName").GetString());
    }

    [Fact]
    public void Build_script_consumes_the_pinned_names_and_values() // SPEC 5.1/5.2
    {
        var ensure = Cmds.Where(c => c.Str("name") == "Ensure-PinnedFile").ToList();
        Assert.Equal(2, ensure.Count);
        var joined = ensure.Select(c => string.Join(" ", c.Args())).ToList();
        Assert.Contains(joined, j => j.Contains("$pins.esptool.url") && j.Contains("$pins.esptool.sha256") && j.Contains("$esptoolZip"));
        Assert.Contains(joined, j => j.Contains("$pins.firmware.url") && j.Contains("$pins.firmware.sha256") && j.Contains("$firmwareBin"));
        var script = Script();
        Assert.Matches(@"\$esptoolZip\s*=\s*Join-Path\s+\$downloadsDir\s+\$pins\.esptool\.fileName", script);
        Assert.Matches(@"\$firmwareBin\s*=\s*Join-Path\s+\$downloadsDir\s+\$pins\.firmware\.fileName", script);
        Assert.Contains("third_party\\downloads", script);
    }

    // ---------- build steps (M21, M26, M27, M28) ----------

    [Fact]
    public void Dotnet_build_runs_in_release() // SPEC 5.2 (M21)
    {
        var build = Cmds.Single(c => c.Str("name") == "dotnet" && c.Args().Contains("build"));
        Assert.True(HasPair(build.Args(), "-c", "Release"));
        Assert.DoesNotContain("Debug", Script(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Dotnet_test_runs_only_unless_skip_tests() // SPEC 5.2 (M27)
    {
        var tests = Cmds.Where(c => c.Str("name") == "dotnet" && c.Args().Contains("test")).ToList();
        var test = Assert.Single(tests);
        Assert.True(HasPair(test.Args(), "-c", "Release"));

        var guard = Ifs.Single(i => Regex.IsMatch(i.Str("cond").Trim(), @"^\-not\s+\$SkipTests$"));
        Assert.True(test.GetProperty("start").GetInt32() >= guard.GetProperty("bodyStart").GetInt32());
        Assert.True(test.GetProperty("end").GetInt32() <= guard.GetProperty("bodyEnd").GetInt32());
    }

    [Fact]
    public void Publish_runs_win_x64_single_file_release() // SPEC 5.2
    {
        var pub = Cmds.Single(c => c.Str("name") == "dotnet" && c.Args().Contains("publish"));
        var a = pub.Args();
        Assert.True(HasPair(a, "-c", "Release"));
        Assert.True(HasPair(a, "-r", "win-x64"));
        Assert.True(HasPair(a, "--self-contained", "true"));
        Assert.Contains("-p:PublishSingleFile=true", a);
        Assert.Contains("-p:IncludeNativeLibrariesForSelfExtract=true", a);
        Assert.True(HasPair(a, "-o", "$publishDir"));
        Assert.Matches(@"\$publishDir\s*=\s*Join-Path\s+\$RepoRoot\s+""publish\\win-x64""", Script());
    }

    [Fact]
    public void Each_dotnet_step_checks_exit_code_and_throws() // SPEC 5.2 "build ล้มเมื่อ..."
    {
        var checks = Ifs.Where(i => i.Str("cond").Contains("$LASTEXITCODE") && i.GetProperty("hasThrow").GetBoolean()).ToList();
        foreach (var verb in new[] { "dotnet build failed", "dotnet test failed", "dotnet publish failed", "ISCC failed" })
        {
            Assert.Contains(checks, c => c.Str("throwText").Contains(verb));
        }

        Assert.All(checks, c =>
        {
            Assert.Equal("Ine", c.Str("op")); // -ne
            Assert.Equal("$LASTEXITCODE", c.Str("left"));
            Assert.Equal("0", c.Str("right"));
        });
    }

    [Fact]
    public void Iscc_is_invoked_with_app_version_unless_skip_installer() // SPEC 5.2 (M28)
    {
        var iscc = Cmds.Single(c => c.Str("op") == "Ampersand");
        Assert.Equal("$iscc", iscc.Str("first"));
        var a = iscc.Args();
        Assert.Contains("\"/DAppVersion=$appVersion\"", a);
        Assert.Contains("$issPath", a);

        var guard = Ifs.Single(i => Regex.IsMatch(i.Str("cond").Trim(), @"^\-not\s+\$SkipInstaller$"));
        Assert.Contains("& $iscc", guard.Str("body"));
        Assert.True(iscc.GetProperty("start").GetInt32() >= guard.GetProperty("bodyStart").GetInt32());
        Assert.Matches(@"\$issPath\s*=\s*Join-Path\s+\$RepoRoot\s+""installer\\AIMonitorMini\.iss""", Script());
        Assert.Contains("Resolve-IsccPath", guard.Str("body"));
    }

    [Fact]
    public void Installer_output_only_goes_under_installer_out_and_no_portable_copy() // SPEC 5.2, superseded by R-MINI-006 / K44.16
    {
        var s = Script();
        Assert.Contains("installer_out", s);
        Assert.DoesNotMatch(@"""AIMonitorMini \$appVersion\.exe""", s); // no portable copy name any more
        Assert.Contains(@"^AIMonitorMini \d+\.\d+\.\d+\.exe$", s); // cleanup of old portable files, exact regex
        Assert.Matches(@"tools\\esptool", s);
        Assert.Matches(@"""firmware""", s);
    }

    // ---------- hash comparison (M26) ----------

    [Fact]
    public void Downloaded_hash_mismatch_throws_the_spec_message() // SPEC 5.2
    {
        var assigns = PsAst.Items(_ast, "assigns").ToList();
        var actual = assigns.Single(a => a.Str("left") == "$actualHash");
        Assert.Contains("Get-FileHash", actual.Str("right"));
        Assert.Contains("SHA256", actual.Str("right"));
        Assert.Contains("$DestinationPath", actual.Str("right"));

        var cmp = Ifs.Single(i => i.Str("left") == "$actualHash");
        Assert.Equal("Ine", cmp.Str("op")); // -ne: mismatch enters the body
        Assert.Contains("$ExpectedSha256", cmp.Str("right"));
        Assert.True(cmp.GetProperty("hasThrow").GetBoolean());
        Assert.Contains("SHA-256 mismatch for ${Name}: expected $ExpectedSha256, got $actualHash", cmp.Str("throwText"));
        Assert.True(actual.GetProperty("start").GetInt32() < cmp.GetProperty("start").GetInt32());
        Assert.Contains("$ErrorActionPreference = \"Stop\"", Script());

        var download = Cmds.Single(c => c.Str("name") == "Invoke-WebRequest");
        Assert.True(download.GetProperty("end").GetInt32() < actual.GetProperty("start").GetInt32()); // verify after download
    }

    [Fact]
    public void Cached_file_is_reused_only_when_hash_equals_pin() // SPEC 5.2 "มีไฟล์และ hash ตรงแล้วข้าม"
    {
        var cached = Ifs.Single(i => i.Str("left") == "$existingHash");
        Assert.Equal("Ieq", cached.Str("op")); // -eq
        Assert.Contains("$ExpectedSha256", cached.Str("right"));
        Assert.Contains("return", cached.Str("body"));
        Assert.False(cached.GetProperty("hasThrow").GetBoolean());
    }

    // ---------- installer packaging (M20) ----------

    [Fact]
    public void Iss_files_package_the_whole_publish_folder_recursively() // SPEC 5.3 (M20)
    {
        var iss = File.ReadAllText(Path.Combine(Root(), "installer", "AIMonitorMini.iss"));
        var files = Regex.Match(iss, @"^\[Files\]\s*$(.*?)(?=^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        var lines = files.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Source:")).ToList();
        var pub = Assert.Single(lines, l => l.Contains("publish"));
        Assert.Matches(@"Source:\s*""\.\.\\publish\\win-x64\\\*""", pub); // everything, not a single extension
        Assert.Matches(@"DestDir:\s*""\{app\}""", pub);
        Assert.Contains("recursesubdirs", pub); // brings tools\esptool and firmware
        Assert.Contains("createallsubdirs", pub);
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"Source:\s*""[^""]*\.(txt|md)""") && l.Contains("publish"));

        // the script puts esptool and firmware inside that very folder
        var s = Script();
        Assert.Matches(@"\$esptoolDestDir\s*=\s*Join-Path\s+\$publishDir\s+""tools\\esptool""", s);
        Assert.Matches(@"\$firmwareDestDir\s*=\s*Join-Path\s+\$publishDir\s+""firmware""", s);
        Assert.Matches(@"Copy-Item[^\r\n]*""esptool\.exe""", s);
        Assert.Matches(@"Copy-Item[^\r\n]*\$pins\.firmware\.fileName", s);
    }
}
