// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// Text fills, outlines, effects and 3D text, modelled since T11.28.01 and T11.28.02, come back as the file had them (T11.28.05). There is no corpus manifest of
/// text decks yet (T11.23.01), so every file of the PPTX family of the manifests that holds such formatting takes part.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-TXT-095")]
[Requirement("SR-TXT-097")]
[Requirement("SR-TXT-027")]
[Requirement("FR-TXT-029")]
public sealed class TextFormattingRoundTripTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_strictA = "http://purl.oclc.org/ooxml/drawingml/main";
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void CorpusParts_WithTextFormatting_AreByteIdentical_AndKeepTheirContentWhenRewritten()
    {
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        var failures = new List<string>();
        int files = 0;
        foreach (PowerSharp.Testing.Corpus.CorpusFile file in CorpusApi.Query("not hostile and not malformed"))
        {
            if (!file.IsCached || !s_formats.Contains(file.Format, StringComparer.Ordinal))
            {
                continue;
            }

            byte[] input = file.ReadAllBytes();
            var formatted = Parts(input).Where(static part => HasTextFormatting(part.Value)).ToDictionary(StringComparer.Ordinal);
            if (formatted.Count == 0)
            {
                continue;
            }

            files++;
            Dictionary<string, byte[]> saved = Parts(Save(input, forceRewrite: false));
            foreach ((string name, byte[] content) in formatted)
            {
                if (!saved.TryGetValue(name, out byte[]? after) || !after.AsSpan().SequenceEqual(content))
                {
                    failures.Add(file.Id + " " + name + ": not byte-identical without an edit");
                }
            }

            IRoundTripSubject subject = RoundTripSubject.Create(
                file.Format,
                static bytes => Presentation.Load(bytes, new LoadOptions { Format = DocumentFormat.Pptx }),
                static (presentation, output) => presentation.Save(
                    output, presentation.SourceFormat ?? DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } }));
            RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(file.Id, input);
            if (result.Outcome != RoundTripOutcome.Passed && !known.Suppresses("roundtrip-pptx", result))
            {
                failures.AddRange(result.Failures.Where(failure => formatted.ContainsKey(failure.Part.TrimStart('/'))).Take(6).Select(failure => file.Id + " " + failure));
            }
        }

        if (files == 0)
        {
            Assert.Inconclusive("No cached deck holds text formatting; run: " + CorpusApi.FetchCommand);
        }

        TestContext.WriteLine(files.ToString(CultureInfo.InvariantCulture) + " decks with text formatting");
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, failures));
    }

    // Runs without the corpus: what the writer makes of the modelled members is what it writes again after reading it back.
    [TestMethod]
    public void ADeckWithTextFillOutlineEffectsAnd3D_IsWrittenByteIdentically_AfterReadingItBack()
    {
        byte[] first;
        using (var presentation = Presentation.Create())
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(300), Length.FromPoints(80)), "Formatted");
            TextBody body = box.EnsureTextBody();
            RunProperties run = ((Run)body.Paragraphs[0].Items[0]).Properties;
            run.Fill = new GradientFill(
                [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(200, 0, 0)), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(0, 0, 200))],
                null,
                null,
                TileFlip.None,
                null);
            run.Outline = new LineProperties { Width = Length.FromPoints(1) };
            run.Effects = new EffectList();
            run.UnderlineLine = new UnderlineLine.FollowText();
            run.UnderlineFill = new UnderlineFill.Explicit(new SolidFill(ColorSpec.FromSrgb(0, 100, 0)));
            body.Properties.Scene3D = new Scene3D(new Camera3D(default, null, null, null), new LightRig3D(default, default, null), null);
            body.Properties.Text3D = new Text3DSpec.Flat(Length.FromPoints(2));
            first = Write(presentation, new SaveOptions());
        }

        string slideName = Parts(first).Keys.Single(static name => name.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        Assert.IsTrue(HasTextFormatting(Parts(first)[slideName]));
        Assert.AreEqual(Text(first, slideName), Text(Save(first, forceRewrite: false), slideName));
        // Byte for byte in the formatting elements; a rewrite may repeat namespace declarations elsewhere in the part.
        Assert.AreEqual(FormattingElements(Text(first, slideName)), FormattingElements(Text(Save(first, forceRewrite: true), slideName)));
    }

    private static string FormattingElements(string part)
    {
        return string.Join("\n", System.Text.RegularExpressions.Regex.Matches(part, "<a:(rPr|bodyPr)\\b[^>]*[^/]>.*?</a:\\1>").Select(static match => match.Value));
    }

    private static string Text(byte[] package, string part)
    {
        return System.Text.Encoding.UTF8.GetString(Parts(package)[part]);
    }

    private static byte[] Save(byte[] input, bool forceRewrite)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        return Write(presentation, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = forceRewrite } });
    }

    private static byte[] Write(Presentation presentation, SaveOptions options)
    {
        using var output = new MemoryStream();
        presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    private static Dictionary<string, byte[]> Parts(byte[] package)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            parts[entry.FullName] = content.ToArray();
        }

        return parts;
    }

    private static bool HasTextFormatting(byte[] part)
    {
        var document = XDocument.Load(new MemoryStream(part));
        return document.Descendants().Any(static element =>
            (element.Name.Namespace == s_a || element.Name.Namespace == s_strictA)
            && element.Name.LocalName switch
            {
                "rPr" or "defRPr" or "endParaRPr" => element.Elements().Any(static child =>
                    child.Name.LocalName is "ln" or "gradFill" or "blipFill" or "pattFill" or "solidFill" or "noFill" or "effectLst" or "effectDag" or "uLn" or "uFill"),
                "bodyPr" => element.Elements().Any(static child => child.Name.LocalName is "scene3d" or "sp3d" or "flatTx"),
                _ => false,
            });
    }
}
