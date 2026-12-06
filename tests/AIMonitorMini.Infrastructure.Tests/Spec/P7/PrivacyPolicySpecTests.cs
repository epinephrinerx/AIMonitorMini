using System.Text;
using System.Text.RegularExpressions;
using AIMonitorMini.Infrastructure.Tests.Spec.Build;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P7;

/// <summary>
/// SPEC_MINI 33.4 PV10-PV12 (R-MINI-009): structure of PRIVACY.md and its installer packaging. Plain-file checks only;
/// the content itself is judged by the reviewer against the code. Tests that read the file fail until it exists.
/// </summary>
public sealed class PrivacyPolicySpecTests
{
    private const string EnglishTitle = "# AIMonitor Mini Privacy Policy";
    private const string ThaiTitle = "# \u0e19\u0e42\u0e22\u0e1a\u0e32\u0e22\u0e04\u0e27\u0e32\u0e21\u0e40\u0e1b\u0e47\u0e19\u0e2a\u0e48\u0e27\u0e19\u0e15\u0e31\u0e27\u0e02\u0e2d\u0e07 AIMonitor Mini";
    private const string EnglishUpdated = "Last updated: 2026-12-06"; // PV13: R-MINI-010/011 changed the policy
    private const string ThaiUpdated = "\u0e1b\u0e23\u0e31\u0e1a\u0e1b\u0e23\u0e38\u0e07\u0e25\u0e48\u0e32\u0e2a\u0e38\u0e14: 2026-12-06"; // PV13: R-MINI-010/011 changed the policy
    private const string IssuesUrl = "https://github.com/epinephrinerx/AIMonitorMini/issues";

    private static readonly string[] Pv2Headings =
    [
        "What the app reads",
        "Where data is sent",
        "What is sent to the ESP32 display",
        "What is stored on this PC",
        "What is not collected",
        "Deleting your data",
        "Contact",
    ];

    private static string PrivacyPath() => Path.Combine(BuildArtifactsSpecTests.Root(), "PRIVACY.md");

    private static string Text()
    {
        var bytes = File.ReadAllBytes(PrivacyPath());
        return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); // throws if not valid UTF-8
    }

    private static List<string> Lines() => Text().Replace("\r\n", "\n").Split('\n').ToList();

    /// <summary>Lines of each top-level section: index 0 = the "# " heading line.</summary>
    private static (List<string> English, List<string> Thai) Sections()
    {
        var lines = Lines();
        var tops = lines.Select((l, i) => (l, i)).Where(x => x.l.StartsWith("# ", StringComparison.Ordinal)).Select(x => x.i).ToList();
        Assert.True(tops.Count == 2, $"expected exactly 2 top-level '# ' headings, found {tops.Count}");
        return (lines.GetRange(tops[0], tops[1] - tops[0]), lines.GetRange(tops[1], lines.Count - tops[1]));
    }

    private static List<string> SecondLevel(List<string> section) =>
        section.Where(l => l.StartsWith("## ", StringComparison.Ordinal)).Select(l => l[3..].Trim()).ToList();

    // ---------- PV10 ----------

    [Fact]
    public void File_exists_at_the_repo_root()
    {
        Assert.True(File.Exists(PrivacyPath()), "PRIVACY.md is missing from the repo root");
    }

    [Fact]
    public void File_is_utf8_without_bom_and_valid()
    {
        var bytes = File.ReadAllBytes(PrivacyPath());

        Assert.True(bytes.Length > 3);
        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM found");
        Assert.False(bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF, "UTF-16 BOM found");
        _ = Text(); // strict decoding: throws on invalid UTF-8
    }

    [Fact]
    public void Has_the_english_then_the_thai_top_heading_exactly()
    {
        var (en, th) = Sections();

        Assert.Equal(EnglishTitle, en[0].TrimEnd());
        Assert.Equal(ThaiTitle, th[0].TrimEnd());
    }

    [Fact]
    public void First_non_blank_line_under_each_title_is_the_last_updated_line() // PV1 + K51
    {
        var (en, th) = Sections();

        Assert.Equal(EnglishUpdated, en.Skip(1).First(l => l.Trim().Length > 0).TrimEnd());
        Assert.Equal(ThaiUpdated, th.Skip(1).First(l => l.Trim().Length > 0).TrimEnd());
    }

    [Fact]
    public void English_section_has_exactly_the_PV2_headings_in_order()
    {
        Assert.Equal(Pv2Headings, SecondLevel(Sections().English));
    }

    [Fact]
    public void Thai_section_has_as_many_second_level_headings_as_the_english_one()
    {
        var (en, th) = Sections();

        Assert.Equal(SecondLevel(en).Count, SecondLevel(th).Count);
        Assert.Equal(Pv2Headings.Length, SecondLevel(th).Count);
    }

    [Fact]
    public void Thai_headings_are_not_empty_and_the_thai_section_contains_thai_text()
    {
        var (_, th) = Sections();

        Assert.All(SecondLevel(th), h => Assert.False(string.IsNullOrWhiteSpace(h)));
        Assert.Matches("[\u0e00-\u0e7f]", string.Join('\n', th));
    }

    [Fact]
    public void Every_second_level_section_has_some_body_text()
    {
        foreach (var section in new[] { Sections().English, Sections().Thai })
        {
            for (var i = 0; i < section.Count; i++)
            {
                if (!section[i].StartsWith("## ", StringComparison.Ordinal)) continue;
                var body = section.Skip(i + 1).TakeWhile(l => !l.StartsWith("#", StringComparison.Ordinal)).Any(l => l.Trim().Length > 0);
                Assert.True(body, $"section '{section[i]}' has no body");
            }
        }
    }

    // ---------- PV11 ----------

    [Fact]
    public void Contains_no_email_address()
    {
        var m = Regex.Match(Text(), @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}");

        Assert.False(m.Success, "email-like text found: " + m.Value);
    }

    [Fact]
    public void Contains_no_path_with_a_real_user_name()
    {
        // Generic placeholders (%USERPROFILE%, <user>, {user}) are fine; "C:\Users\<name>" with a concrete name is not.
        var bad = Regex.Matches(Text(), @"(?i)(?:[A-Z]:[\\/]Users[\\/]|/Users/|/home/)([^\\/\s`""'*<>|)\]]+)")
            .Select(m => m.Groups[1].Value)
            .Where(n => !n.StartsWith('%') && !n.StartsWith('{') && !n.StartsWith('$'))
            .ToList();

        Assert.Empty(bad);
    }

    [Fact]
    public void Contains_the_issues_url()
    {
        Assert.Contains(IssuesUrl, Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void Contact_section_of_each_language_has_the_issues_url()
    {
        var (en, th) = Sections();

        Assert.Contains(IssuesUrl, string.Join('\n', en), StringComparison.Ordinal);
        Assert.Contains(IssuesUrl, string.Join('\n', th), StringComparison.Ordinal);
    }

    // ---------- PV12 ----------

    [Fact]
    public void Installer_installs_PRIVACY_md_to_the_app_folder()
    {
        var iss = File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "installer", "AIMonitorMini.iss"));
        var files = Regex.Match(iss, @"^\[Files\]\s*$(.*?)(?=^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(files.Success, "[Files] section missing");
        var sources = files.Groups[1].Value.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Source:", StringComparison.OrdinalIgnoreCase)).ToList();

        var privacy = Assert.Single(sources, l => Regex.IsMatch(l, @"Source:\s*""[^""]*[/\x5C]PRIVACY\.md""", RegexOptions.IgnoreCase));

        Assert.Matches(@"DestDir:\s*""\{app\}""", privacy);
        Assert.Contains("ignoreversion", privacy);
    }

    [Fact]
    public void Installer_lists_PRIVACY_md_after_THIRD_PARTY_NOTICES() // PV7: right after that line
    {
        var iss = File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "installer", "AIMonitorMini.iss"));

        var notices = iss.IndexOf("THIRD-PARTY-NOTICES.md", StringComparison.Ordinal);
        var privacy = iss.IndexOf("PRIVACY.md", StringComparison.Ordinal);

        Assert.True(notices >= 0 && privacy > notices, "PRIVACY.md Source line must follow the THIRD-PARTY-NOTICES.md line");
    }
}
