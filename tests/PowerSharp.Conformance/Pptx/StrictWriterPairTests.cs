// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// A Transitional deck saved as Strict against the Strict file that PowerPoint saved from the same open presentation (FR-PPTX-183): every part has the same elements, attributes and values.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-183")]
public sealed class StrictWriterPairTests
{
    private const string PairTag = "conformance-pair:";
    private const string FormTag = "conformance-form:";

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Save_TransitionalDeckAsStrict_GivesThePartsThatPowerPointWrites()
    {
        int pairs = 0;
        foreach (IGrouping<string, CorpusFile> pair in CorpusApi.Query("format:pptx and not malformed")
            .Where(static file => file.IsCached && Tag(file, PairTag) is not null)
            .GroupBy(static file => Tag(file, PairTag)!))
        {
            var forms = pair.ToDictionary(static file => Tag(file, FormTag)!);
            if (!forms.TryGetValue("transitional", out CorpusFile? transitional) || !forms.TryGetValue("strict", out CorpusFile? strict))
            {
                continue;
            }

            pairs++;
            Dictionary<string, XElement> expected = ReadParts(strict.ReadAllBytes());
            Dictionary<string, XElement> actual = ReadParts(SaveAsStrict(transitional.ReadAllBytes()));
            CollectionAssert.AreEquivalent(expected.Keys, actual.Keys, pair.Key);
            foreach ((string name, XElement part) in expected)
            {
                Assert.AreEqual(part.ToString(), actual[name].ToString(), pair.Key + " " + name);
            }
        }

        if (pairs == 0)
        {
            Assert.Inconclusive("The cache has no pair of the corpus with the tag " + PairTag + "<deck>. Fill it with: " + CorpusApi.FetchCommand);
        }
    }

    private static byte[] SaveAsStrict(byte[] package)
    {
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
        return output.ToArray();
    }

    // The document properties hold the times of the two saves.
    private static Dictionary<string, XElement> ReadParts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false));
        var parts = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName.StartsWith("ppt/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            {
                using Stream stream = entry.Open();
                parts.Add(entry.FullName, Normalize(XElement.Load(stream)));
            }
        }

        return parts;
    }

    // Prefixes and the order of attributes mean nothing.
    private static XElement Normalize(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal),
            element.Nodes().Select(static node => node is XElement child ? Normalize(child) : node));
    }

    private static string? Tag(CorpusFile file, string prefix)
    {
        return file.ManualTags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }
}
