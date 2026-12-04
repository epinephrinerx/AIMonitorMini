using System.Text.RegularExpressions;
using AIMonitorMini.Infrastructure.Tests.Spec.Build;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P6;

/// <summary>
/// SPEC_MINI 32.4 S14: the About menu reads LICENSE and THIRD-PARTY-NOTICES.md from AppContext.BaseDirectory, so the
/// installer must put them in {app}, the same folder as AIMonitorMini.exe. Plain-file check, nothing executed.
/// </summary>
public sealed class InstallerAboutFilesSpecTests
{
    private static string Iss() => File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "installer", "AIMonitorMini.iss"));

    private static List<string> FilesSection()
    {
        var m = Regex.Match(Iss(), @"^\[Files\]\s*$(.*?)(?=^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(m.Success, "[Files] section missing");
        return m.Groups[1].Value.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Source:", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static string? DestDirOf(string line)
    {
        var m = Regex.Match(line, @"DestDir:\s*""([^""]*)""");
        return m.Success ? m.Groups[1].Value : null;
    }

    [Theory]
    [InlineData("LICENSE")]
    [InlineData("THIRD-PARTY-NOTICES.md")]
    public void Document_is_installed_into_the_app_folder(string file)
    {
        var line = Assert.Single(FilesSection(), l => Regex.IsMatch(l, @"Source:\s*""[^""]*[/\x5C]" + Regex.Escape(file) + @"""", RegexOptions.IgnoreCase));

        Assert.Equal("{app}", DestDirOf(line));
    }

    [Fact]
    public void The_exe_is_installed_into_the_same_folder_as_the_documents()
    {
        // The published exe comes from the publish folder copied to {app}; the shortcuts point at {app}\AIMonitorMini.exe.
        var iss = Iss();
        Assert.Contains(@"{app}\AIMonitorMini.exe", iss);
        var publish = Assert.Single(FilesSection(), l => l.Contains("publish", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("{app}", DestDirOf(publish));
    }

    [Theory]
    [InlineData("LICENSE")]
    [InlineData("THIRD-PARTY-NOTICES.md")]
    public void Source_document_exists_in_the_repository(string file)
    {
        Assert.True(File.Exists(Path.Combine(BuildArtifactsSpecTests.Root(), file)), file + " is missing from the repo root");
    }
}
