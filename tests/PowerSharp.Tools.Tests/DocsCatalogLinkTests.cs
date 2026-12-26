// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// The docs link check of the human error-code catalog (T05.09.01, FR-DIA-084): the navigation of the documentation site lists
/// <c>docs/reference/codes.md</c>; every link of the catalog resolves to a file and an anchor; every code has the anchor that
/// <c>DiagnosticDescriptor.HelpAnchor</c> and the <c>helpUrl</c> of the agent catalog name; and links from the code tables of the
/// spec chapters to the catalog resolve. There is no general docs link checker yet, so this is the check for the pages and
/// links that the catalog owns.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class DocsCatalogLinkTests
{
    private const string Catalog = "docs/reference/codes.md";

    [GeneratedRegex("""<a id="(?<id>[^"]+)"></a>""", RegexOptions.CultureInvariant)]
    private static partial Regex AnchorTag();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"^\|\s*`?\*{0,2}(?<code>PS[AL]?\d{4})\*{0,2}`?\s*\|", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeTableRow();

    [GeneratedRegex(@"DiagnosticCode\.Parse\(""(?<code>PS\d{4})""\),[\s\S]*?\n\s+""(?<anchor>ps\d{4})""\)+;", RegexOptions.CultureInvariant)]
    private static partial Regex DescriptorAnchor();

    [GeneratedRegex(@"^\s*href:\s*(?<href>\S+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TocHref();

    [TestMethod]
    [Requirement("FR-DIA-084")]
    public void Toc_LinksTheCatalog_AndEveryHrefExists()
    {
        string toc = Read("docs/toc.yml");

        string[] hrefs = [.. TocHref().Matches(toc).Select(m => m.Groups["href"].Value)];

        CollectionAssert.Contains(hrefs, "reference/codes.md", "docs/toc.yml must link the code catalog.");
        foreach (string href in hrefs)
        {
            Assert.IsTrue(File.Exists(Path.Combine(Root(), "docs", href.Replace('/', Path.DirectorySeparatorChar))), "docs/toc.yml links " + href + ", which does not exist.");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-084")]
    public void Catalog_RelativeLinks_ResolveToFilesAndAnchors()
    {
        string markdown = Read(Catalog);
        HashSet<string> own = Anchors(markdown);
        int checkedLinks = 0;

        foreach (Match match in MarkdownLink().Matches(markdown))
        {
            string target = match.Groups["target"].Value;
            if (target.Contains("://", StringComparison.Ordinal))
            {
                continue;
            }

            checkedLinks++;
            AssertResolves(target, "docs/reference", own, Catalog);
        }

        Assert.IsGreaterThan(30, checkedLinks, "The catalog is expected to link its chapters and their specs.");
    }

    [TestMethod]
    [Requirement("FR-DIA-084")]
    public void Catalog_HasAnAnchorForEveryRegisteredCode()
    {
        HashSet<string> anchors = Anchors(Read(Catalog));
        using var registry = JsonDocument.Parse(Read("eng/diagnostics/registry.json"));

        foreach (JsonElement code in registry.RootElement.GetProperty("codes").EnumerateArray())
        {
            string id = code.GetProperty("code").GetString()!;
            Assert.Contains(id.ToLowerInvariant(), anchors, id + " has no anchor in " + Catalog + ".");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-084")]
    public void HelpAnchors_OfTheGeneratedDescriptors_ResolveInTheCatalog()
    {
        HashSet<string> anchors = Anchors(Read(Catalog));
        int descriptors = 0;

        foreach (string file in Directory.GetFiles(Path.Combine(Root(), "src"), "DiagnosticDescriptors.g.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            foreach (Match match in DescriptorAnchor().Matches(File.ReadAllText(file, Encoding.UTF8)))
            {
                descriptors++;
                Assert.AreEqual(match.Groups["code"].Value.ToLowerInvariant(), match.Groups["anchor"].Value, "The HelpAnchor of " + match.Groups["code"].Value + " in " + file + ".");
                Assert.Contains(match.Groups["anchor"].Value, anchors, "The HelpAnchor " + match.Groups["anchor"].Value + " of " + file + " has no anchor in " + Catalog + ".");
            }
        }

        Assert.IsGreaterThan(0, descriptors, "No generated descriptor was found.");
    }

    [TestMethod]
    [Requirement("FR-DIA-084")]
    [Requirement("SR-DIA-004")]
    public void AgentCatalog_HelpUrls_PointAtAnAnchorOfTheCatalog()
    {
        HashSet<string> anchors = Anchors(Read(Catalog));
        using var catalog = JsonDocument.Parse(Read("src/PowerSharp/Agent/Catalog/codes.json"));

        foreach (JsonElement code in catalog.RootElement.GetProperty("codes").EnumerateArray())
        {
            string helpUrl = code.GetProperty("helpUrl").GetString()!;
            int hash = helpUrl.IndexOf('#', StringComparison.Ordinal);
            Assert.IsTrue(hash > 0 && helpUrl[..hash].EndsWith("/" + Catalog, StringComparison.Ordinal), "The helpUrl " + helpUrl + " must point at " + Catalog + ".");
            Assert.Contains(helpUrl[(hash + 1)..], anchors, "The helpUrl " + helpUrl + " has no anchor in " + Catalog + ".");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-084")]
    public void SpecCodeTables_ListOnlyCodesTheCatalogHasAnEntryFor_AndTheirCatalogLinksResolve()
    {
        HashSet<string> anchors = Anchors(Read(Catalog));
        int rows = 0;

        foreach (string file in Directory.GetFiles(Path.Combine(Root(), "docs", "spec"), "*.md").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            string text = File.ReadAllText(file, Encoding.UTF8);
            foreach (Match row in CodeTableRow().Matches(text))
            {
                rows++;
                string anchor = row.Groups["code"].Value.ToLowerInvariant();
                Assert.Contains(anchor, anchors, "docs/spec/" + name + " tables " + row.Groups["code"].Value + ", which has no entry in " + Catalog + ".");
            }

            foreach (Match link in MarkdownLink().Matches(text))
            {
                string target = link.Groups["target"].Value;
                if (target.Contains("reference/codes.md", StringComparison.Ordinal) && !target.Contains("://", StringComparison.Ordinal))
                {
                    AssertResolves(target, "docs/spec", anchors, "docs/spec/" + name);
                }
            }
        }

        Assert.IsGreaterThan(100, rows, "The spec chapters are expected to have code table rows.");
    }

    private static void AssertResolves(string target, string fromDirectory, HashSet<string> ownAnchors, string source)
    {
        int hash = target.IndexOf('#', StringComparison.Ordinal);
        string path = hash < 0 ? target : target[..hash];
        string? fragment = hash < 0 ? null : target[(hash + 1)..];
        if (path.Length == 0)
        {
            Assert.IsTrue(fragment is null || ownAnchors.Contains(fragment), source + " links #" + fragment + ", which has no anchor.");
            return;
        }

        string full = Path.GetFullPath(Path.Combine(Root(), fromDirectory.Replace('/', Path.DirectorySeparatorChar), path.Replace('/', Path.DirectorySeparatorChar)));
        Assert.IsTrue(File.Exists(full), source + " links " + target + ", which does not exist.");
        if (fragment is not null && string.Equals(Path.GetFullPath(Path.Combine(Root(), Catalog.Replace('/', Path.DirectorySeparatorChar))), full, StringComparison.Ordinal))
        {
            Assert.Contains(fragment, ownAnchors, source + " links " + target + ", which has no anchor.");
        }
    }

    private static HashSet<string> Anchors(string markdown)
    {
        return [.. AnchorTag().Matches(markdown).Select(m => m.Groups["id"].Value)];
    }

    private static string Read(string relative)
    {
        return File.ReadAllText(Path.Combine(Root(), relative.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
    }

    private static string Root()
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
}
