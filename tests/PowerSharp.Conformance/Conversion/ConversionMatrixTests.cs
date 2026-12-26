// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Pdf;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Conversion;

/// <summary>
/// The conversion matrix (T34.12.02, TR-LOW-002): each document format is converted to each format that the library writes, file to file as a caller does it, for the decks of
/// <see cref="ConversionDecks"/>. Every output passes its validator (<see cref="OutputValidators"/>), and an output that is a presentation has the slides of the input when it is read again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-LOW-002")]
public sealed class ConversionMatrixTests
{
    private const string Harness = "conversion-matrix";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Gets the pairs of an input and an output format.</summary>
    public static IEnumerable<(ExportFormat From, ExportFormat To)> Pairs => ConversionDecks.Formats.SelectMany(static from => Enum.GetValues<ExportFormat>().Select(to => (from, to)));

    /// <summary>Gets the input formats with each format that gives a picture of each slide.</summary>
    public static IEnumerable<(ExportFormat From, ExportFormat To)> Pictures => ConversionDecks.Formats.SelectMany(static from =>
        new[] { ExportFormat.Png, ExportFormat.Jpeg, ExportFormat.Bmp, ExportFormat.TiffPerSlide, ExportFormat.GifPerSlide }.Select(to => (from, to)));

    /// <summary>Gets the input formats.</summary>
    public static IEnumerable<ExportFormat> Inputs => ConversionDecks.Formats;

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void EveryInput_ConvertsToEveryOutput_AndPassesItsValidator(ExportFormat from, ExportFormat to)
    {
        OutputValidators.Require(to);
        var faults = new List<string>();
        foreach (ConversionInput input in ConversionDecks.Inputs(from))
        {
            using var folder = new TestTempDirectory();
            string source = Path.Combine(folder.Path, "input" + ExportFormats.GetDefaultExtension(from));
            File.WriteAllBytes(source, input.Content);
            string target = Path.Combine(folder.Path, "out", "deck" + ExportFormats.GetDefaultExtension(to));

            List<string> found;
            try
            {
                ConversionResult result = Converter.Convert(source, target, new ConvertOptions { Format = to, NamePattern = "{number}.{ext}" }, TestContext.CancellationToken);
                found = Check(input, from, to, result);
            }
            catch (InvalidOperationException exception)
            {
                found = [exception.Message];
            }

            // A known issue holds until it is repaired: then the entry has to go, so that the fault cannot come back unnoticed.
            foreach (KnownIssue issue in KnownIssues(input, from, to))
            {
                string text = issue.Signature![(issue.Signature!.IndexOf(": ", StringComparison.Ordinal) + 2)..];
                if (found.RemoveAll(fault => fault.Contains(text, StringComparison.Ordinal)) == 0)
                {
                    found.Add("The known issue is repaired; remove it from corpus/known-issues.json: " + issue.Signature);
                }
            }

            faults.AddRange(found.Select(fault => input.Name + ": " + fault));
        }

        Assert.IsEmpty(faults, $"{from} to {to}: {faults.Count} faults:\n{string.Join('\n', faults.Take(20))}");
    }

    [TestMethod]
    [DynamicData(nameof(Pictures))]
    [Requirement("RR-LOW-002")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void PictureOfEachSlide_IsTheOneOfRenderToImage(ExportFormat from, ExportFormat to)
    {
        RasterFormat format = to switch
        {
            ExportFormat.Png => RasterFormat.Png,
            ExportFormat.Jpeg => RasterFormat.Jpeg,
            ExportFormat.Bmp => RasterFormat.Bmp,
            ExportFormat.TiffPerSlide => RasterFormat.Tiff,
            _ => RasterFormat.Gif,
        };
        foreach (ConversionInput input in ConversionDecks.Inputs(from))
        {
            using var presentation = Presentation.Load(input.Content);
            using var folder = new TestTempDirectory();

            ConversionResult result = Converter.ConvertPerSlide(
                presentation, to, folder.Path, static context => context.Number + "." + context.Extension, new ConvertOptions { IncludeHidden = true, MaxDegreeOfParallelism = 2 }, TestContext.CancellationToken);

            Assert.HasCount(presentation.Slides.Count, result.Outputs, input.Name);
            for (int i = 0; i < presentation.Slides.Count; i++)
            {
                using RenderedImage expected = presentation.Slides[i].RenderToImage(new RasterOptions { Format = format });
                Assert.IsTrue(expected.Encode().Span.SequenceEqual(File.ReadAllBytes(result.Outputs[i])), $"{input.Name}, slide {i + 1}");
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Inputs))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void PdfOfEveryInput_PassesVeraPdf(ExportFormat from)
    {
        var options = new ConvertOptions { Pdf = new PdfExportOptions { Compliance = PdfCompliance.PdfA2b } };
        foreach (ConversionInput input in ConversionDecks.Inputs(from))
        {
            using var output = new MemoryStream();
            _ = Converter.Convert(new MemoryStream(input.Content, writable: false), output, ExportFormat.Pdf, options, TestContext.CancellationToken);

            IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), "2b", "matrix-" + from + "-" + input.Name);

            Assert.IsEmpty(failed, input.Name + ": " + string.Join("; ", failed));
        }
    }

    [TestMethod]
    [DataRow("<p>a</b></p>", "</b> where <p> is open")]
    [DataRow("<p>a", "</html> where <p> is open")]
    [DataRow("<p id=\"a\"></p><p id=\"a\"></p>", "the ID a twice")]
    [DataRow("<p>a & b</p>", "no character reference")]
    [DataRow("<p class=a></p>", "no quotes")]
    [DataRow("<p class=\"a\" class=\"b\"></p>", "the attribute class twice")]
    [DataRow("<div/>", "not closed by its slash")]
    [DataRow("<p>a < b</p>", "begins no tag")]
    [DataRow("<svg><path d=\"M0 0\"/></svg><br><img src='a &amp; b'><script>if (a < b && c) {}</script>", null)]
    public void TheCheckOfHtml_FindsWhatIsWrong(string body, string? expected)
    {
        IReadOnlyList<string> faults = HtmlMarkup.Validate("<!DOCTYPE html>\n<html>" + body + "</html>");

        Assert.AreEqual(expected is null ? 0 : 1, faults.Count, string.Join("; ", faults));
        Assert.IsTrue(expected is null || faults[0].Contains(expected, StringComparison.Ordinal), string.Join("; ", faults));
    }

    // The entries of the harness for an input. A signature is the input format, the family of the output format and what the fault says.
    private static IEnumerable<KnownIssue> KnownIssues(ConversionInput input, ExportFormat from, ExportFormat to)
    {
        string pair = from + " " + (IsOoxml(to) ? "Ooxml" : to is ExportFormat.Odp or ExportFormat.Otp ? "OdfPackage" : to.ToString()) + ": ";
        var known = KnownIssueList.Load(CorpusApi.Default.RepositoryRoot);
        Assert.IsEmpty(known.Expired(Harness));
        return known.Issues.Where(issue => issue.Harness == Harness && (issue.Id == input.Name || issue.Id == "team-authored/" + input.Name) && issue.Signature?.StartsWith(pair, StringComparison.Ordinal) == true);
    }

    private static List<string> Check(ConversionInput input, ExportFormat from, ExportFormat to, ConversionResult result)
    {
        var faults = new List<string>();
        using var source = Presentation.Load(input.Content);
        ExportFormatKind kind = ExportFormats.GetKind(to);
        int visible = source.Slides.Count(static slide => !slide.Hidden);
        int pages = kind == ExportFormatKind.Document ? source.Slides.Count : visible;
        if (result.PageCount != pages)
        {
            faults.Add(FormattableString.Invariant($"The result has {result.PageCount} pages and not {pages}."));
        }

        string extension = ExportFormats.GetDefaultExtension(to);
        string[] outputs = [.. result.Outputs.Where(path => Path.GetExtension(path) == extension)];
        int expected = kind == ExportFormatKind.PerSlide || to == ExportFormat.Xaml ? pages : 1;
        if (outputs.Length != expected || !result.Outputs.All(File.Exists))
        {
            faults.Add(FormattableString.Invariant($"There are {outputs.Length} files and not {expected}."));
        }

        // An error that the input has already stays in a file of the same family (FR-TST-194).
        bool isSameFamily = (IsOoxml(from) && IsOoxml(to)) || (IsOdf(from) && IsOdf(to));
        HashSet<string> known = isSameFamily ? [.. Findings(from, input.Content).Select(KeyOf)] : [];
        foreach (string output in outputs)
        {
            byte[] content = File.ReadAllBytes(output);
            faults.AddRange((IsOoxml(to) ? Findings(to, content) : OutputValidators.Validate(to, content, pages)).Where(fault => !known.Contains(KeyOf(fault))).Select(fault => Path.GetFileName(output) + ": " + fault));
            if (kind == ExportFormatKind.Document)
            {
                using var again = Presentation.Load(content);
                if (again.Slides.Count != source.Slides.Count || !again.Slides.Select(static slide => slide.Hidden).SequenceEqual(source.Slides.Select(static slide => slide.Hidden)))
                {
                    faults.Add("The output has other slides.");
                }
            }

            // The words of the built deck are on their slides, whatever it went through.
            if (input.Name == ConversionDecks.Built && kind is ExportFormatKind.Document or ExportFormatKind.Text)
            {
                using Presentation? again = kind == ExportFormatKind.Document ? Presentation.Load(content) : null;
                string text = again is null ? System.Text.Encoding.UTF8.GetString(content) : PresentationText.Extract(again).ToPlainText();
                string[] slides = text.Split('\f');
                string[] words = kind == ExportFormatKind.Document ? ConversionDecks.Words : [ConversionDecks.Words[0], ConversionDecks.Words[2]];
                if (slides.Length != words.Length || !slides.Zip(words).All(static pair => pair.First.Contains(pair.Second, StringComparison.Ordinal)))
                {
                    faults.Add("The words of the slides are not there: " + text);
                }
            }
        }

        return faults;
    }

    private static bool IsOoxml(ExportFormat format)
    {
        return format is ExportFormat.Pptx or ExportFormat.Pptm or ExportFormat.Ppsx or ExportFormat.Ppsm or ExportFormat.Potx or ExportFormat.Potm or ExportFormat.PptxFlatXml;
    }

    private static bool IsOdf(ExportFormat format)
    {
        return format is ExportFormat.Odp or ExportFormat.Otp or ExportFormat.Fodp;
    }

    // Without the position, which moves when anything before it changes.
    private static IEnumerable<string> Findings(ExportFormat format, byte[] content)
    {
        return IsOoxml(format)
            ? OutputValidators.PackageFindings(format == ExportFormat.PptxFlatXml ? OutputValidators.Unflatten(content) : content).Select(static finding => SchemaFindingKey.Of(finding).ToString()!)
            : OutputValidators.Validate(format, content, 0);
    }

    // An error in the XML of an OpenDocument file is the same in a package and in a flat file, whose elements have other ancestors.
    private static string KeyOf(string finding)
    {
        return finding.Contains(": /office:", StringComparison.Ordinal) ? finding[(finding.LastIndexOf('/') + 1)..] : finding;
    }
}
