// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The check of the extension table against files that PowerPoint wrote (T21.17.02, TR-PPTX-008): docs/research/extension-uri-verification.md names a corpus file for every
/// row of section 5.6 of chapter 21, or says that there is none.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-008")]
public sealed partial class ExtensionTableCorpusTests
{
    private const string NoFile = "not in the corpus";

    private static readonly Lazy<Row[]> s_rows = new(static () => ReadRows());

    public static IEnumerable<string> Uris()
    {
        return s_rows.Value.Select(static r => r.Uri);
    }

    [TestMethod]
    public void Document_HasTheRowsOfTheSpecification()
    {
        string spec = File.ReadAllText(Path.Combine(CorpusApi.Default.RepositoryRoot, "docs", "spec", "21-pptx-io.md"));
        string section = spec[spec.IndexOf("### 5.6 ", StringComparison.Ordinal)..spec.IndexOf("### 5.7 ", StringComparison.Ordinal)];

        string[] expected = [.. RowUri().Matches(section).Select(static m => m.Value)];

        Assert.HasCount(43, expected);
        CollectionAssert.AreEqual(expected, s_rows.Value.Select(static r => "`" + r.Uri + "`").ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Uris))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Row_IsInTheNamedFileAtItsParent(string uri)
    {
        Row row = s_rows.Value.Single(r => r.Uri == uri);
        if (row.Id.Length == 0)
        {
            string[] files = [.. PowerPointFiles().Where(f => Find(f, uri).Any()).Select(static f => f.Id)];
            Assert.IsEmpty(files, "The document says that no file has the row; name one of these: " + string.Join(' ', files));
            Assert.Inconclusive("No PowerPoint-written file of the corpus has the extension " + uri + "; the published section is the only source of the row.");
        }

        CorpusFile? file = CorpusApi.Default.Files.FirstOrDefault(f => f.Id == row.Id);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The cache does not have the corpus file " + row.Id + ".");
        }

        (string Part, string Parent, string Element)[] found = [.. Find(file, uri)];

        CollectionAssert.Contains(found.Select(static f => f.Part).ToArray(), row.Part);
        foreach ((string part, string parent, string element) in found)
        {
            CollectionAssert.Contains(row.Parents, parent, part);
            Assert.AreEqual(row.Element, element, part);
        }
    }

    private static IEnumerable<CorpusFile> PowerPointFiles()
    {
        return CorpusApi.Default.Files.Where(static f => f.IsCached && f.Id.StartsWith("team-authored/", StringComparison.Ordinal) && f.Format is "pptx" or "pptm" or "potx" or "potm" or "ppsx" or "ppsm");
    }

    // The places of an extension in a package: the part, the element that has the list, and the element that the extension holds.
    private static IEnumerable<(string Part, string Parent, string Element)> Find(CorpusFile file, string uri)
    {
        using var zip = new ZipArchive(new MemoryStream(file.ReadAllBytes(), writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            foreach (XElement ext in XDocument.Load(stream).Descendants().Where(e => e.Name.LocalName == "ext" && string.Equals((string?)e.Attribute("uri"), uri, StringComparison.OrdinalIgnoreCase)))
            {
                XElement parent = ext.Parent!.Parent!;
                yield return (entry.FullName, Prefix(parent) + parent.Name.LocalName, ext.Elements().First().Name.LocalName);
            }
        }
    }

    private static string Prefix(XElement element)
    {
        return element.Name.NamespaceName switch
        {
            "http://schemas.openxmlformats.org/presentationml/2006/main" or "http://purl.oclc.org/ooxml/presentationml/main" => "p:",
            "http://schemas.openxmlformats.org/drawingml/2006/main" or "http://purl.oclc.org/ooxml/drawingml/main" => "a:",
            "http://schemas.microsoft.com/office/powerpoint/2010/main" => "p14:",
            _ => element.Name.NamespaceName + ":",
        };
    }

    private static Row[] ReadRows()
    {
        string path = Path.Combine(CorpusApi.Default.RepositoryRoot, "docs", "research", "extension-uri-verification.md");
        var rows = new List<Row>();
        foreach (string line in File.ReadLines(path).Where(static l => l.StartsWith("| `", StringComparison.Ordinal)))
        {
            string[] cells = line.Split('|', StringSplitOptions.TrimEntries);
            string[] Codes(int cell)
            {
                return [.. Code().Matches(cells[cell]).Select(static m => m.Groups["text"].Value)];
            }

            string[] file = Codes(5);
            Assert.IsTrue(file.Length == 2 || cells[5] == NoFile, line);
            string element = Codes(3)[0];
            rows.Add(new Row(Codes(1), Codes(2)[0], element[(element.IndexOf(':', StringComparison.Ordinal) + 1)..], file.Length == 2 ? file[0] : string.Empty, file.Length == 2 ? file[1] : string.Empty));
        }

        return [.. rows];
    }

    private sealed record Row(string[] Parents, string Uri, string Element, string Id, string Part);

    [GeneratedRegex("`(?<text>[^`]+)`", RegexOptions.ExplicitCapture)]
    private static partial Regex Code();

    [GeneratedRegex("`\\{[0-9A-F-]{36}\\}`(?= \\|)", RegexOptions.ExplicitCapture)]
    private static partial Regex RowUri();
}
