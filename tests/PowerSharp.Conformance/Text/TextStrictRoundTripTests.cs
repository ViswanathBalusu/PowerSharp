// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The Strict round trip of the text (T11.23.04, SR-TXT-160, SR-TXT-161): a deck saved as Strict and loaded again has the same text model as the deck it came from.
/// The two models are compared through what the Transitional writer makes of each.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-TXT-160")]
[Requirement("SR-TXT-161")]
public sealed class TextStrictRoundTripTests
{
    // Decks of the corpus with bullets, automatic numbers, fields, vertical text, hyperlinks, math, tab stops and right-to-left text.
    private static readonly string[] s_decks =
    [
        "team-authored/animations-builds", "team-authored/conformance-text-transitional", "team-authored/extension-table-from-ppt", "team-authored/math-structures-1",
        "team-authored/numbering-labels", "team-authored/numbering-sequences", "team-authored/table-layout-and-borders", "team-authored/theme-components-libreoffice",
        "team-authored/variant-pptx",
    ];

    private const string Strict = "http://purl.oclc.org/ooxml/drawingml/main";

    private static readonly XNamespace s_math = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    /// <summary>The text-rich decks of the corpus, and <c>built</c> and <c>matrix</c> for the decks built in memory.</summary>
    public static IEnumerable<string> Files()
    {
        return ["built", "matrix", .. s_decks];
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void DeckSavedAsStrictAndReloaded_HasTheSameTextModel(string id)
    {
        byte[] input;
        if (id is "built")
        {
            input = TextRoundTripTests.BuildDeck();
        }
        else if (id is "matrix")
        {
            input = InheritanceMatrixDeck.Build();
        }
        else
        {
            PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
            if (!file.IsCached)
            {
                Assert.Inconclusive(id + " is not in corpus/.cache; run: " + CorpusApi.FetchCommand);
            }

            input = file.ReadAllBytes();
        }

        byte[] strict = Save(input, OoxmlConformance.Strict);
        Dictionary<string, XDocument> strictParts = Parts(strict);
        Assert.IsTrue(strictParts.Values.Any(static part => part.Descendants().Any(static element => element.Name.NamespaceName == Strict)), "The deck was not written as Strict.");
        foreach (XElement size in strictParts.Values.SelectMany(static part => part.Descendants()).Where(static element => element.Name.NamespaceName == Strict
            && element.Name.LocalName is "spcPct" or "buSzPct" && element.Parent!.Name.LocalName is "lnSpc" or "spcBef" or "spcAft" or "pPr" or "lstStyle"))
        {
            Assert.EndsWith("%", (string?)size.Attribute("val") ?? string.Empty, "A Strict percentage is a percent string (SR-TXT-160).");
        }

        // The words "on" and "off" of Office Math are not in the Strict type of the attribute, so they come back as numbers (FR-PPTX-183). Nothing else may differ.
        Dictionary<string, string> expected = Text(Save(input, OoxmlConformance.Transitional), withMathNumbers: true);
        Dictionary<string, string> actual = Text(Save(strict, OoxmlConformance.Transitional));
        Assert.IsNotEmpty(expected);
        CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
        foreach ((string part, string text) in expected)
        {
            Assert.AreEqual(text, actual[part], part);
        }
    }

    private static byte[] Save(byte[] input, OoxmlConformance conformance)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        using var output = new MemoryStream();
        presentation.Save(
            output,
            presentation.SourceFormat ?? DocumentFormat.Pptx,
            new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        return output.ToArray();
    }

    private static Dictionary<string, XDocument> Parts(byte[] package)
    {
        var parts = new Dictionary<string, XDocument>(StringComparer.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.StartsWith("ppt/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            parts[entry.FullName] = XDocument.Load(stream);
        }

        return parts;
    }

    // The text bodies and text styles of every part, without the namespace declarations, which depend on where the writer puts them.
    private static Dictionary<string, string> Text(byte[] package, bool withMathNumbers = false)
    {
        var text = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, XDocument part) in Parts(package))
        {
            XElement[] bodies = [.. part.Descendants().Where(static element => element.Name.LocalName is "txBody" or "txStyles" or "defaultTextStyle")];
            if (bodies.Length == 0)
            {
                continue;
            }

            foreach (XElement body in bodies)
            {
                body.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
                foreach (XAttribute value in withMathNumbers ? body.Descendants().Attributes(s_math + "val").Where(static value => value.Value is "on" or "off") : [])
                {
                    value.Value = value.Value == "on" ? "1" : "0";
                }
            }

            text[name] = string.Join("\n", bodies.Select(static body => body.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
        }

        return text;
    }
}
