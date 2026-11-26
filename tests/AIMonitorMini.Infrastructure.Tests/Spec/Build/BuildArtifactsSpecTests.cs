using System.Text.RegularExpressions;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Build;

/// <summary>
/// SPEC 5.1-5.3, 5.4 F7, 9 (LICENSE). Plain-file checks only: nothing is executed, downloaded or installed.
/// These files are written by the Writing Owner; failures before merge are expected.
/// </summary>
public sealed class BuildArtifactsSpecTests
{
    private const string EsptoolUrl = "https://github.com/espressif/esptool/releases/download/v5.7.0/esptool-v5.7.0-windows-amd64.zip";
    private const string EsptoolSha = "c97911246149141eab535b3a6dd5367cd3c16ba17098bce27ac6af780708c9e9";
    private const string FirmwareUrl = "https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.2.0/aimonitor-cyd-v0.2.0.bin";
    private const string FirmwareSha = "9778201bb55badc72418c8bcf497796dabeaf2b56f390e02ba803442082fd6b6";

    // AppId of AIMonitor 2.0 (D:\Dev\Apps\AIMonitor2.0\installer\AIMonitor2.iss line 41) - must never be reused. SPEC 5.3
    private const string Old20AppGuid = "2F8A6D51-9C74-4B3E-A1D6-58E07C4B9A12";

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AIMonitorMini.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Read(params string[] rel) => File.ReadAllText(Path.Combine([Root(), .. rel]));

    private static string Iss() => Read("installer", "AIMonitorMini.iss");

    private static string Section(string iss, string name)
    {
        var m = Regex.Match(iss, @"^\[" + name + @"\]\s*$(.*?)(?=^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(m.Success, $"section [{name}] missing");
        return m.Groups[1].Value;
    }

    // ---------- pins.json (5.1) ----------

    [Theory]
    [InlineData(EsptoolUrl)]
    [InlineData(EsptoolSha)]
    [InlineData(FirmwareUrl)]
    [InlineData(FirmwareSha)]
    public void Pins_json_contains_locked_values(string value) // SPEC 5.1
    {
        Assert.Contains(value, Read("third_party", "pins.json"));
    }

    [Fact]
    public void Pins_json_is_valid_json_and_hashes_are_lowercase_hex() // SPEC 5.1
    {
        var text = Read("third_party", "pins.json");
        using var doc = System.Text.Json.JsonDocument.Parse(text);
        Assert.Equal(System.Text.Json.JsonValueKind.Object, doc.RootElement.ValueKind);
        Assert.Equal(2, Regex.Matches(text, "[0-9a-f]{64}").Count); // exactly the two pinned hashes
    }

    // ---------- build_installer.ps1 (5.2) ----------

    [Fact]
    public void Build_script_starts_with_utf8_bom() // SPEC 5.2
    {
        var bytes = File.ReadAllBytes(Path.Combine(Root(), "build_installer.ps1"));
        Assert.True(bytes.Length > 3);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Theory]
    [InlineData("IsccPath")]
    [InlineData("SkipInstaller")]
    [InlineData("SkipTests")]
    public void Build_script_declares_parameters(string name) // SPEC 5.2
    {
        Assert.Matches(@"\$" + name + @"\b", Read("build_installer.ps1"));
    }

    [Fact]
    public void Build_script_has_mismatch_message_and_pins_reference() // SPEC 5.2
    {
        var s = Read("build_installer.ps1");
        Assert.Contains("SHA-256 mismatch for", s);
        Assert.Contains("expected", s);
        Assert.Contains("got", s);
        Assert.Contains("pins.json", s);
        Assert.DoesNotContain(EsptoolUrl, s); // URLs live only in pins.json (SPEC 5.1 "ที่เดียว")
        Assert.DoesNotContain(FirmwareUrl, s);
    }

    // ---------- installer/AIMonitorMini.iss (5.3) ----------

    [Fact]
    public void Iss_app_identity() // SPEC 5.3
    {
        var iss = Iss();
        Assert.Contains("AppId={{8E4B2C71-5A3D-4F6E-9B12-7C0D3A9E5F41}", iss);
        Assert.Matches(@"(?m)^AppName=.*AIMonitor Mini", iss); // AppName may be a #define; accept either
        Assert.Contains("Apichart Chantanis", iss);
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains(@"DefaultDirName={localappdata}\Programs\AIMonitorMini", iss);
        Assert.Contains("CloseApplications=yes", iss);
    }

    [Fact]
    public void Iss_does_not_reuse_aimonitor_2_identity() // SPEC 5.3
    {
        var iss = Iss();
        Assert.DoesNotContain(Old20AppGuid, iss, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AIMonitor2", iss, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AIMonitor 2.0", iss, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"AIMonitor\.exe", iss);
    }

    [Fact]
    public void Iss_ships_publish_folder_license_and_notices() // SPEC 5.3
    {
        var files = Section(Iss(), "Files");
        Assert.Contains("publish", files);
        Assert.Contains("win-x64", files);
        Assert.Contains("LICENSE", files);
        Assert.Contains("THIRD-PARTY-NOTICES.md", files);
    }

    [Fact]
    public void Iss_start_menu_entries_include_flash_shortcut() // SPEC 5.3
    {
        var icons = Section(Iss(), "Icons");
        Assert.Contains("AIMonitor Mini", icons);
        var flash = icons.Split('\n').Single(l => l.Contains("Flash ESP32 board"));
        Assert.Contains("AIMonitorMini.exe", flash);
        Assert.Contains("--flash", flash);
        Assert.Contains("Uninstall", icons, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Iss_run_section_start_checked_flash_unchecked() // SPEC 5.3, R-MINI-002 criterion 2
    {
        var run = Section(Iss(), "Run").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith(';')).ToList();

        var start = Assert.Single(run, l => l.Contains("Start AIMonitor Mini"));
        Assert.Contains("postinstall", start);
        Assert.DoesNotContain("unchecked", start);

        var flash = Assert.Single(run, l => l.Contains("Flash the ESP32 board now"));
        Assert.Contains("--flash", flash);
        Assert.Matches(@"Flags:[^;]*\bpostinstall\b", flash);
        Assert.Matches(@"Flags:[^;]*\bunchecked\b", flash);
        Assert.Matches(@"Flags:[^;]*\bnowait\b", flash);
    }

    private static List<string> ActiveLines(string iss) =>
        iss.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith(';') && !l.StartsWith("//")).ToList();

    [Fact]
    public void Iss_never_writes_an_autostart_run_key() // SPEC 5.3 + K35.13: installer must not WRITE a Run key
    {
        var iss = Iss();
        var lines = ActiveLines(iss);
        Assert.DoesNotMatch(@"(?im)^\[Registry\]\s*\r?\n\s*[^;\s\[]", iss); // no active [Registry] entries at all
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"RegWrite\w*Value", RegexOptions.IgnoreCase)
            && Regex.IsMatch(l, @"\\Run\b", RegexOptions.IgnoreCase));
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"^Root:.*CurrentVersion\\Run", RegexOptions.IgnoreCase));
    }

    [Fact]
    public void Iss_uninstall_deletes_the_hkcu_run_value() // SPEC K35.13: RegDeleteValue in [Code], not [Registry]
    {
        var code = Section(Iss(), "Code");
        Assert.Matches(
            @"RegDeleteValue\(\s*HKEY_CURRENT_USER\s*,\s*'Software\\Microsoft\\Windows\\CurrentVersion\\Run'\s*,\s*'AIMonitorMini'\s*\)",
            code);
        Assert.Matches(@"usPostUninstall|usUninstall", code); // runs during uninstall only
    }

    [Fact]
    public void Iss_uninstallrun_closes_the_app() // SPEC 5.3
    {
        var u = Section(Iss(), "UninstallRun");
        Assert.Contains("AIMonitorMini.exe", u);
    }

    [Fact]
    public void Iss_uninstallrun_taskkill_tree_and_esptool() // SPEC K35.13
    {
        var lines = ActiveLines(Section(Iss(), "UninstallRun"));
        var app = Assert.Single(lines, l => l.Contains("AIMonitorMini.exe"));
        Assert.Contains("taskkill", app, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"/F\b", app);
        Assert.Matches(@"/T\b", app); // whole process tree
        var esp = Assert.Single(lines, l => l.Contains("esptool.exe"));
        Assert.Contains("taskkill", esp, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"/F\b", esp);
        Assert.Contains("/IM", esp);
    }

    // ---------- K35.1-K35.3: build_installer.ps1 ----------

    [Fact]
    public void Build_script_has_exactly_one_bom() // SPEC K35.1
    {
        var bytes = File.ReadAllBytes(Path.Combine(Root(), "build_installer.ps1"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.NotEqual(0xEF, bytes[3]); // a second BOM would start with EF again
        Assert.DoesNotContain('﻿', File.ReadAllText(Path.Combine(Root(), "build_installer.ps1"))); // ReadAllText strips only the first BOM
    }

    [Theory]
    [InlineData("powershell.exe")] // Windows PowerShell 5.1
    [InlineData("pwsh.exe")] // PowerShell 7
    public void Build_script_parses_without_errors(string host) // SPEC K35.1 (parse only, the script is not run)
    {
        var exe = FindOnPath(host);
        if (exe is null)
        {
            return; // host not installed on this machine
        }

        var script = Path.Combine(Root(), "build_installer.ps1");
        var psi = new System.Diagnostics.ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[]
        {
            "-NoProfile", "-NonInteractive", "-Command",
            "$e=$null;$t=$null;[void][System.Management.Automation.Language.Parser]::ParseFile($env:AIMM_SCRIPT,[ref]$t,[ref]$e);Write-Output ('ERRORS=' + $e.Count)",
        })
        {
            psi.ArgumentList.Add(a);
        }

        psi.Environment["AIMM_SCRIPT"] = script;
        using var p = System.Diagnostics.Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000));
        Assert.Contains("ERRORS=0", stdout);
    }

    private static string? FindOnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(d => d.Length > 0)
            .Select(d => Path.Combine(d.Trim('"'), exe))
            .FirstOrDefault(File.Exists);

    [Fact]
    public void Build_script_reads_version_under_strict_mode_safely() // SPEC K35.2
    {
        var s = Read("build_installer.ps1");
        var strict = Regex.Match(s, @"Set-StrictMode\s+-Version\s+Latest");
        Assert.True(strict.Success);
        var read = s.IndexOf("VersionPrefix", StringComparison.Ordinal);
        Assert.True(read > strict.Index, "StrictMode must be active before VersionPrefix is read");
        // Member-access enumeration of an absent property throws under StrictMode; selection must test for the property first.
        Assert.DoesNotMatch(@"PropertyGroup\.VersionPrefix", s);
        Assert.Matches(@"VersionPrefix['""]\]|Where-Object|-ne \$null", s);
    }

    [Fact]
    public void Build_script_publish_includes_native_libraries_for_self_extract() // SPEC K35.3
    {
        var s = Read("build_installer.ps1");
        var publish = s.Split('\n').Single(l => l.TrimStart().StartsWith("dotnet publish", StringComparison.Ordinal));
        Assert.Contains("-p:IncludeNativeLibrariesForSelfExtract=true", publish);
        Assert.Contains("-p:PublishSingleFile=true", publish);
        Assert.Contains("--self-contained true", publish);
        Assert.Contains("win-x64", publish);
    }

    // ---------- THIRD-PARTY-NOTICES.md (F7) and LICENSE (K section 9) ----------

    [Theory]
    [InlineData("esptool")]
    [InlineData("v5.7.0")]
    [InlineData("Espressif")]
    [InlineData("GPL-2.0-or-later")]
    [InlineData("https://github.com/espressif/esptool")]
    [InlineData("AIMonitor-ESP32")]
    [InlineData("v0.2.0")]
    [InlineData("GPL-3.0")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32")]
    [InlineData("System.IO.Ports")]
    [InlineData("System.Management")]
    [InlineData("MIT")]
    [InlineData(".NET Foundation")]
    public void Third_party_notices_content(string needle) // SPEC F7, R-MINI-002 criterion 10
    {
        Assert.Contains(needle, Read("THIRD-PARTY-NOTICES.md"));
    }

    [Fact]
    public void License_is_gpl3() // SPEC section 9
    {
        var text = Read("LICENSE");
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", text);
        Assert.Contains("Version 3, 29 June 2007", text);
    }
}
