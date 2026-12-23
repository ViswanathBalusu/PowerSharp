// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The text round trip (T11.23.01, TR-TXT-002): every deck of the PPTX family of the corpus manifests, each listed with its licence, and a deck built here are loaded and written again with every part
/// rewritten from the model, and no part that holds a text body may differ semantically outside the normalizations of the PPTX profile.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-TXT-002")]
public sealed class TextRoundTripTests
{
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    private static readonly IRoundTripSubject s_rewrite = RoundTripSubject.Create(
        "pptx",
        static bytes => Presentation.Load(bytes, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(
            output, presentation.SourceFormat ?? DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } }));

    /// <summary>The decks of the PPTX family of the manifests.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed").Where(static file => s_formats.Contains(file.Format, StringComparer.Ordinal)).Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void TextOfACorpusDeck_HasNoSemanticDifference_WhenRewritten(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in corpus/.cache; run: " + CorpusApi.FetchCommand);
        }

        byte[] input = file.ReadAllBytes();
        AssertTextUnchanged(id, input);
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void TextOfABuiltDeck_WithBulletsFieldsWarpVerticalTextHyperlinkAndExtension_HasNoSemanticDifference_WhenRewritten()
    {
        byte[] deck = BuildDeck();
        string slide = Read(deck, "ppt/slides/slide1.xml");
        foreach (string markup in new[] { "<a:buAutoNum", "<a:buChar", "<a:fld", "<a:prstTxWarp", "vert=\"vert270\"", "<a:hlinkClick", "<a:br" })
        {
            Assert.Contains(markup, slide, StringComparison.Ordinal);
        }

        AssertTextUnchanged("built", deck);
    }

    internal static byte[] BuildDeck()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(300), Length.FromPoints(200)), "Numbered");
        TextBody body = box.EnsureTextBody();
        body.Properties.VerticalType = VerticalTextKind.Vertical270;
        body.Properties.Warp = new TextWarp(TextWarpPreset.ArchUp);
        body.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        Paragraph second = body.AddParagraph("Bulleted");
        second.Properties.Bullet = new Bullet.Character("\u2022");
        second.AppendLineBreak();
        second.AppendField(FieldType.SlideNumber);
        second.AppendRun(" link").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static void AssertTextUnchanged(string id, byte[] input)
    {
        HashSet<string> text = TextParts(input);
        RoundTripFileResult result = new RoundTripHarness(s_rewrite, PptxNormalizations.Profile).RunFile(id, input);
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        Assert.AreNotEqual(RoundTripOutcome.NotSupported, result.Outcome, id);
        string[] failures = [.. result.Failures.Where(failure => text.Contains(failure.Part.TrimStart('/'))).Select(static failure => failure.ToString()).Take(10)];
        if (failures.Length > 0 && !known.Suppresses("roundtrip-pptx", result))
        {
            Assert.Fail(id + Environment.NewLine + string.Join(Environment.NewLine, failures));
        }
    }

    private static HashSet<string> TextParts(byte[] package)
    {
        var parts = new HashSet<string>(StringComparer.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            if (XDocument.Load(stream).Descendants().Any(static element => element.Name.LocalName is "txBody" or "txStyles" or "defaultTextStyle"))
            {
                parts.Add(entry.FullName);
            }
        }

        return parts;
    }

    private static string Read(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }
}
