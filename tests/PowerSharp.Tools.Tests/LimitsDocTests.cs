// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.CodeGen;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the limits reference page that tools/CodeGen/Limits.cs writes (T05.02.08, FR-DIA-137, SR-DIA-007): the page for the fixture
/// catalog compared with a golden file, what it states per limit, the links to the spec chapters, the staleness check, and that the
/// committed page is the one the tool generates and that the documentation navigation lists. Set <c>POWERSHARP_UPDATE_GOLDEN=1</c> to
/// rewrite the golden file from the current output.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class LimitsDocTests
{
    private const string Page = "docs/reference/limits.md";

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Generate_FixtureCatalog_MatchesTheGoldenPage()
    {
        using var tree = FixtureTree.Create();

        (int exitCode, _, string error) = tree.Run();

        Assert.AreEqual(0, exitCode, error);
        string actual = tree.Read(Page);
        string goldenPath = GoldenPath("limits.md");
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllText(goldenPath, actual, new UTF8Encoding(false));
        }

        Assert.IsTrue(File.Exists(goldenPath), "Missing golden file " + goldenPath);
        Assert.AreEqual(File.ReadAllText(goldenPath, Encoding.UTF8).ReplaceLineEndings("\n"), actual);
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Generate_Twice_GivesTheSamePage_WithLfLineEndsAndNoByteOrderMark()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string first = tree.Read(Page);

        Assert.AreEqual(0, tree.Run().ExitCode);

        Assert.AreEqual(first, tree.Read(Page));
        byte[] bytes = File.ReadAllBytes(tree.PathOf(Page));
        Assert.IsFalse(bytes.Contains((byte)'\r'), "The page has a CR.");
        Assert.AreNotEqual(0xEF, bytes[0], "The page starts with a byte order mark.");
        Assert.IsTrue(first.EndsWith('\n'));
        Assert.IsFalse(first.EndsWith("\n\n", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Page_StatesEveryFieldOfEveryLimit()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string page = tree.Read(Page);
        var catalog = LimitCatalog.Parse(tree.Read("eng/limits/limits.json"));

        StringAssert.Contains(page, "12 limits.");
        foreach (LimitDefinition limit in catalog.Limits)
        {
            string anchor = "<a id=\"" + limit.Name.ToLowerInvariant() + "\"></a>";
            Assert.AreEqual(1, Occurrences(page, anchor), limit.Name + " needs exactly one anchor.");
            int start = page.IndexOf(anchor, StringComparison.Ordinal);
            int next = page.IndexOf("<a id=", start + anchor.Length, StringComparison.Ordinal);
            string section = page[start..(next < 0 ? page.Length : next)];

            StringAssert.Contains(section, "### " + limit.Name);
            StringAssert.Contains(section, Markdown(limit.Description));
            StringAssert.Contains(section, "- Unit: " + Markdown(limit.Unit));
            if (limit.DerivedFrom is { } source)
            {
                StringAssert.Contains(section, $"every preset equals [{source}](#{source.ToLowerInvariant()})");
            }
            else
            {
                StringAssert.Contains(section, $"Untrusted {Text(limit.Untrusted)}, Server (default) {Text(limit.Server)}, TrustedDesktop {Text(limit.TrustedDesktop)}");
            }

            foreach (string action in limit.Actions)
            {
                StringAssert.Contains(section, "- Actions: ");
                StringAssert.Contains(section, action);
            }

            StringAssert.Contains(section, "- Defined by: " + limit.Owner.ToString("00", CultureInfo.InvariantCulture));
            StringAssert.Contains(section, "- Enforced in: " + string.Join(", ", limit.EnforcedIn.Select(c => c.ToString("00", CultureInfo.InvariantCulture))));
            StringAssert.Contains(page, $"| [{limit.Name}](#{limit.Name.ToLowerInvariant()}) | {Markdown(limit.Unit)} |");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Page_MarksTheDefaultActionOfALimitWithTwoActions_AndShowsNoLimitAsNone()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string page = tree.Read(Page);

        StringAssert.Contains(page, "- Actions: Clamp (default), Fail");
        StringAssert.Contains(page, "| Clamp (default)/Fail |");
        StringAssert.Contains(page, "- Preset values: Untrusted 60 s, Server (default) none, TrustedDesktop none");
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Page_LinksTheChaptersThatHaveASpecFile()
    {
        using var tree = FixtureTree.Create();
        tree.Write("docs/spec/05-diagnostics.md", "x");
        tree.Write("docs/spec/14-pictures.md", "x");
        tree.Write("docs/spec/README.md", "x");

        // The page is written before the spec scan, which fails here because the chapters list no limit tables; the exit code is not the subject.
        tree.Run();

        string page = tree.Read(Page);

        StringAssert.Contains(page, "- Defined by: [05](../spec/05-diagnostics.md)");
        StringAssert.Contains(page, "[14](../spec/14-pictures.md)");
        StringAssert.Contains(page, "- Enforced in: 06\n", "A chapter without a file is named, not linked.");
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Check_AfterGenerate_Succeeds_AndAStalePageFails()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        Assert.AreEqual(0, tree.Run("--check").ExitCode);

        string stale = tree.Read(Page).Replace("| 256 MiB |", "| 128 MiB |", StringComparison.Ordinal);
        Assert.AreNotEqual(tree.Read(Page), stale, "The fixture page has no 256 MiB cell to stale.");
        tree.Write(Page, stale);
        (int exitCode, _, string error) = tree.Run("--check");

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "docs/reference/limits.md differs from a regeneration");
        Assert.AreEqual(stale, tree.Read(Page), "--check must not write.");
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Check_WithAMissingPage_Fails()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        File.Delete(tree.PathOf(Page));

        (int exitCode, _, string error) = tree.Run("--check");

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "docs/reference/limits.md differs from a regeneration");
        Assert.IsFalse(File.Exists(tree.PathOf(Page)));
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Check_AcceptsCrLfLineEndsInTheCommittedPage()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        tree.Write(Page, tree.Read(Page).ReplaceLineEndings("\r\n"));

        Assert.AreEqual(0, tree.Run("--check").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-DIA-138")]
    public void Generate_LimitWithoutAnEnforcingChapter_WritesNoPage()
    {
        string text = File.ReadAllText(FixturePath("limits.input.json")).ReplaceLineEndings("\n").Replace("\"enforcedIn\": [14, 25]", "\"enforcedIn\": []", StringComparison.Ordinal);
        using var tree = FixtureTree.Create(text);

        (int exitCode, _, string error) = tree.Run();

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "needs an enforcing chapter");
        Assert.IsFalse(File.Exists(tree.PathOf(Page)));
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void CommittedPage_IsWhatTheToolGeneratesFromTheCommittedCatalog_AndListsEveryLimit()
    {
        string root = RepositoryRoot();
        var catalog = LimitCatalog.Parse(File.ReadAllText(Path.Combine(root, "eng", "limits", "limits.json")));
        string committed = File.ReadAllText(Path.Combine(root, "docs", "reference", "limits.md")).ReplaceLineEndings("\n");

        Dictionary<int, string> chapters = [];
        foreach (string file in Directory.GetFiles(Path.Combine(root, "docs", "spec"), "*.md"))
        {
            string name = Path.GetFileName(file);
            if (name.Length > 3 && char.IsAsciiDigit(name[0]) && char.IsAsciiDigit(name[1]) && name[2] == '-')
            {
                chapters[int.Parse(name[..2], CultureInfo.InvariantCulture)] = name;
            }
        }

        Assert.AreEqual(LimitsGenerator.EmitReference(catalog, chapters), committed, "docs/reference/limits.md is stale; run `dotnet run tools/CodeGen/Limits.cs`.");
        StringAssert.Contains(committed, catalog.Limits.Count.ToString(CultureInfo.InvariantCulture) + " limits.");
        foreach (LimitDefinition limit in catalog.Limits)
        {
            StringAssert.Contains(committed, "### " + limit.Name);
        }

        // Every link of the page resolves to an anchor of the page or to a spec file.
        HashSet<string> anchors = [.. AnchorTag().Matches(committed).Select(m => m.Groups["id"].Value)];
        foreach (Match link in MarkdownLink().Matches(committed))
        {
            string target = link.Groups["target"].Value;
            if (target.StartsWith('#'))
            {
                Assert.IsTrue(anchors.Contains(target[1..]), "Unresolved anchor " + target);
            }
            else
            {
                Assert.IsTrue(File.Exists(Path.GetFullPath(Path.Combine(root, "docs", "reference", target.Replace('/', Path.DirectorySeparatorChar)))), "Unresolved link " + target);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-137")]
    public void Toc_ListsTheLimitsReference()
    {
        string root = RepositoryRoot();
        string toc = File.ReadAllText(Path.Combine(root, "docs", "toc.yml"));

        StringAssert.Contains(toc, "href: reference/limits.md");
        Assert.IsTrue(File.Exists(Path.Combine(root, "docs", "reference", "limits.md")));
    }

    // The page escapes the characters that Markdown reads as HTML or as a table cell border.
    private static string Markdown(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal);
    }

    private static string Text(LimitValue? value)
    {
        return value is null ? "none" : value.Text;
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string FixturePath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "Limits", name);
    }

    private static string GoldenPath(string fileName, [CallerFilePath] string testFile = "")
    {
        // The golden files live in the source tree (next to this file), so that updating them changes the repository, not the output folder.
        string source = Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "Limits", "Golden", fileName + ".golden");
        return Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1" ? source : Path.Combine(AppContext.BaseDirectory, "Fixtures", "Limits", "Golden", fileName + ".golden");
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex("""<a id="(?<id>[^"]+)"></a>""", RegexOptions.CultureInvariant)]
    private static partial Regex AnchorTag();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLink();

    /// <summary>A repository in a temporary folder that holds the catalog.</summary>
    private sealed class FixtureTree : IDisposable
    {
        private FixtureTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static FixtureTree Create(string? catalog = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-limitsdoc-tests", Guid.NewGuid().ToString("N"));
            var tree = new FixtureTree(root);
            tree.Write("PowerSharp.slnx", "<Solution />\n");
            tree.Write("eng/limits/limits.json", catalog ?? File.ReadAllText(FixturePath("limits.input.json")));
            return tree;
        }

        public (int ExitCode, string Output, string Error) Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = LimitsGenerator.Run(["--root", Root, .. args], output, error);
            return (exitCode, output.ToString(), error.ToString());
        }

        public string PathOf(string relative)
        {
            return Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
        }

        public string Read(string relative)
        {
            return File.ReadAllText(PathOf(relative), Encoding.UTF8);
        }

        public void Write(string relative, string content)
        {
            string path = PathOf(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a locked temp folder must not fail the test.
            }
        }
    }
}
