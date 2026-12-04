using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec.P6;

/// <summary>SPEC_MINI 32.4 S13: AboutText. Temp directories only. Compiles only once WO2's P6 API exists.</summary>
public sealed class AboutTextSpecTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-p6-about-" + Guid.NewGuid().ToString("N"));

    public AboutTextSpecTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { /* best effort */ }
    }

    // ---------- Version ----------

    [Fact]
    public void Version_has_two_lines_with_the_firmware() // S13
    {
        Assert.Equal("AIMonitor Mini 0.1.0\nBundled firmware: v0.2.0", AboutText.Version("0.1.0", "v0.2.0"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Version_without_firmware_says_none(string? firmware) // S13
    {
        Assert.Equal("AIMonitor Mini 0.1.0\nBundled firmware: none", AboutText.Version("0.1.0", firmware));
    }

    // ---------- AppVersion ----------

    private static Assembly DynamicAssembly(string? informationalVersion)
    {
        var ab = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("P6Synthetic" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
        if (informationalVersion is not null)
        {
            var ctor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!;
            ab.SetCustomAttribute(new CustomAttributeBuilder(ctor, [informationalVersion]));
        }

        return ab;
    }

    [Theory]
    [InlineData("0.1.0+abc1234", "0.1.0")]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("1.2.3-beta.1+sha.deadbeef", "1.2.3-beta.1")]
    [InlineData("2.0.0+a+b", "2.0.0")] // everything from the first '+'
    public void AppVersion_strips_the_plus_suffix(string attribute, string expected) // S13
    {
        Assert.Equal(expected, AboutText.AppVersion(DynamicAssembly(attribute)));
    }

    [Fact]
    public void AppVersion_is_unknown_without_the_attribute() // S13
    {
        Assert.Equal("unknown", AboutText.AppVersion(DynamicAssembly(null)));
    }

    // ---------- LoadDocument ----------

    [Fact]
    public void LoadDocument_reads_utf8_content()
    {
        const string text = "MIT License\nCopyright (c) test é ทดสอบ ✓\r\nline 3";
        File.WriteAllText(Path.Combine(_dir, "LICENSE"), text, new UTF8Encoding(false));

        Assert.Equal(text, AboutText.LoadDocument(_dir, "LICENSE"));
    }

    [Fact]
    public void LoadDocument_reads_a_file_with_a_utf8_bom_without_the_bom_character()
    {
        File.WriteAllText(Path.Combine(_dir, "NOTICES.md"), "# Notices é", new UTF8Encoding(true));

        var text = AboutText.LoadDocument(_dir, "NOTICES.md");

        Assert.EndsWith("# Notices é", text);
        Assert.True(text.Count(c => c == (char)0xFEFF) <= 1); // never a doubled BOM (ordinal count: culture-aware Contains ignores U+FEFF)
    }

    [Fact]
    public void LoadDocument_missing_file_says_not_found_and_does_not_throw()
    {
        Assert.Equal("LICENSE was not found.", AboutText.LoadDocument(_dir, "LICENSE"));
    }

    [Fact]
    public void LoadDocument_missing_directory_says_not_found_and_does_not_throw()
    {
        Assert.Equal("THIRD-PARTY-NOTICES.md was not found.",
            AboutText.LoadDocument(Path.Combine(_dir, "does", "not", "exist"), "THIRD-PARTY-NOTICES.md"));
    }

    [Fact]
    public void LoadDocument_a_directory_with_the_file_name_says_not_found()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "LICENSE"));

        Assert.Equal("LICENSE was not found.", AboutText.LoadDocument(_dir, "LICENSE"));
    }

    [Fact]
    public void LoadDocument_an_unreadable_locked_file_says_not_found_and_does_not_throw()
    {
        var path = Path.Combine(_dir, "LICENSE");
        File.WriteAllText(path, "secret-looking synthetic text");
        using var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal("LICENSE was not found.", AboutText.LoadDocument(_dir, "LICENSE"));
    }

    [Fact]
    public void LoadDocument_an_empty_file_gives_an_empty_text()
    {
        File.WriteAllText(Path.Combine(_dir, "LICENSE"), "");

        Assert.Equal("", AboutText.LoadDocument(_dir, "LICENSE"));
    }

    [Fact]
    public void LoadDocument_reads_only_the_first_MiB_of_a_bigger_file()
    {
        const int oneMiB = 1024 * 1024;
        var bytes = new byte[oneMiB + 500];
        Array.Fill(bytes, (byte)'a');
        Array.Fill(bytes, (byte)'b', oneMiB, 500);
        File.WriteAllBytes(Path.Combine(_dir, "big.txt"), bytes);

        var text = AboutText.LoadDocument(_dir, "big.txt");

        Assert.Equal(oneMiB, text.Length);
        Assert.DoesNotContain('b', text);
    }

    [Fact]
    public void LoadDocument_a_file_of_exactly_1_MiB_is_returned_whole()
    {
        const int oneMiB = 1024 * 1024;
        File.WriteAllBytes(Path.Combine(_dir, "exact.txt"), Enumerable.Repeat((byte)'x', oneMiB).ToArray());

        Assert.Equal(oneMiB, AboutText.LoadDocument(_dir, "exact.txt").Length);
    }
}
