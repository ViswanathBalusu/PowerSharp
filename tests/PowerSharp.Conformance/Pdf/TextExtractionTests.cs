// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Equations;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// The text of exported PDF files (T27.11.03, spec 27 TR-PDF-024): an extractor of its own reads the text back and it is compared with the text of the
/// slides, after white space is taken out, because lines and paragraphs end where the layout ends them.
/// </summary>
/// <remarks>
/// The parser of chapter 31 cannot read files yet; when it can, it reads the same files here. The texts of the scripts are sentences written for this test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class TextExtractionTests
{
    private const double RequiredAccuracy = 0.995;

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Exports one deck so that loading the fonts and compiling the exporter do not count against the time limit of the first script.</summary>
    [ClassInitialize]
    public static void ExportOnce(TestContext context)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(200)), "warm up");
        _ = Export(presentation, new RenderOptions { Fonts = TestFonts.Options }, "warm up");
    }

    [TestMethod]
    [DataRow("latin", "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m, \u0141\u00F3d\u017A, na\u00EFve fa\u00E7ade 1,234.50 \u20AC")]
    [DataRow("greek", "\u039A\u03B1\u03BB\u03B7\u03BC\u03AD\u03C1\u03B1 \u03BA\u03CC\u03C3\u03BC\u03B5, \u0391\u03B8\u03AE\u03BD\u03B1 \u03A9\u03BC\u03AD\u03B3\u03B1")]
    [DataRow("cyrillic", "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F \u0438 \u0451\u043B\u043A\u0430")]
    [DataRow("latin, greek and cyrillic", "A\u0391\u0410 B\u0392\u0412 E\u0395\u0415 o\u03BF\u043E P\u03A1\u0420 A\u0391\u0410")]
    [DataRow("cjk", "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5\u3001\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3002\uD55C\uAD6D\uC5B4 \uD14D\uC2A4\uD2B8")]
    [DataRow("arabic", "\u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645 \u0648\u0631\u062D\u0645\u0629 \u0627\u0644\u0644\u0647")]
    [DataRow("hebrew", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD \u05D8\u05D5\u05D1")]
    [DataRow("devanagari", "\u0928\u092E\u0938\u094D\u0924\u0947 \u0926\u0941\u0928\u093F\u092F\u093E \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F \u0939\u093F\u0928\u094D\u0926\u0940")]
    [DataRow("thai", "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01 \u0E19\u0E49\u0E33")]
    [DataRow("emoji", "\U0001F600 \U0001F680 \U0001F44D")]
    [Requirement("TR-PDF-024")]
    public void Script_Extracts(string script, string text)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(200)), text);
        PageText page = Export(presentation, new RenderOptions { Fonts = TestFonts.Options }, script).Single();

        string expected = Normalize(text);
        string actual = Normalize(page.Text);
        double accuracy = 1 - ((double)Distance(expected, actual) / expected.Length);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{script}: {accuracy:P2} of {expected.Length} characters"));
        Assert.IsGreaterThanOrEqualTo(RequiredAccuracy, accuracy, script + ": '" + actual + "' for '" + expected + "'");
    }

    /// <summary>
    /// Small capitals give the letters that were typed, whether the font has them (Noto Sans has <c>smcp</c>) or capitals are drawn smaller (Noto Sans CJK SC has
    /// none): the font that a computer has must not change the text that is found and copied.
    /// </summary>
    [TestMethod]
    [DataRow("Noto Sans")]
    [DataRow("Noto Sans CJK SC")]
    [Requirement("TR-PDF-024")]
    [Requirement("FR-LYT-293")]
    public void SmallCapitals_ExtractAsTheLettersOfTheSlide(string family)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        foreach ((string text, TextCaps caps, double top) in new[] { ("Quick Stra\u00DFe", TextCaps.Small, 20), ("QUICK", TextCaps.None, 220) })
        {
            AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(top), Length.FromPoints(900), Length.FromPoints(100)), text);
            RunProperties format = box.TextBody!.Paragraphs[0].Runs.Single().Properties;
            format.Latin = new TextFont(family);
            format.Caps = caps;
        }

        PageText page = Export(presentation, new RenderOptions { Fonts = TestFonts.Options }, "small capitals " + family).Single();

        Assert.AreEqual("QuickStra\u00DFeQUICK", Normalize(page.Text));

        // The text without small capitals comes last; its glyphs have their capitals in the CMap, for readers that ignore ActualText.
        Assert.AreEqual("QUICK", string.Concat(page.Codes.TakeLast(5).Select(static code => code.Text)));
    }

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-024")]
    public void DeckOfTheCorpus_Extracts(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        Presentation presentation;
        try
        {
            presentation = Presentation.Load(file.ReadAllBytes());
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using (presentation)
        {
            // The page shows the value of a field and not its stored text, so both sides evaluate the fields, by one standing clock.
            var clock = new TestClock();
            List<PageText> pages = Export(presentation, new RenderOptions { Time = clock }, id);
            int total = 0;
            int found = 0;
            var missing = new List<string>();
            for (int i = 0; i < pages.Count; i++)
            {
                string page = Normalize(pages[i].Text);
                var fields = FieldContext.For(presentation.Slides[i], clock);
                foreach (string paragraph in Paragraphs(presentation.Slides[i].Shapes.Shapes, fields).Select(Normalize).Where(static text => text.Length > 0))
                {
                    total += paragraph.Length;
                    if (page.Contains(paragraph, StringComparison.Ordinal))
                    {
                        found += paragraph.Length;
                    }
                    else
                    {
                        missing.Add((i + 1).ToString(CultureInfo.InvariantCulture) + ": " + paragraph);
                    }
                }
            }

            if (total == 0)
            {
                Assert.Inconclusive(id + " has no text in shapes.");
            }

            double accuracy = (double)found / total;
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {accuracy:P2} of {total} characters"));
            Assert.IsGreaterThanOrEqualTo(RequiredAccuracy, accuracy, id + " misses " + string.Join(" | ", missing.Take(10)));
        }
    }

    private static List<PageText> Export(Presentation presentation, RenderOptions rendering, string name)
    {
        using var output = new MemoryStream();
        _ = presentation.SaveAsPdf(output, new PdfExportOptions
        {
            Pages = ExportPageSelection.All with { IncludeHidden = true },
            Rendering = rendering,
            Compression = new PdfCompressionOptions { ObjectStreams = false },
            Images = new PdfImageOptions { SufficientResolution = 96, RasterIslandDpi = 96 },
        });

        // For a look at the files: the directory is not part of a normal run.
        if (Environment.GetEnvironmentVariable("POWERSHARP_PDF_OUT") is { Length: > 0 } directory)
        {
            File.WriteAllBytes(System.IO.Path.Combine(directory, name.Replace('/', '_') + ".pdf"), output.ToArray());
        }

        return PdfTextExtractor.Extract(output.ToArray());
    }

    private static IEnumerable<string> Paragraphs(IEnumerable<Shape> shapes, FieldContext fields)
    {
        foreach (Shape shape in shapes)
        {
            if (shape is GroupShape group)
            {
                foreach (string text in Paragraphs(group.Shapes, fields))
                {
                    yield return text;
                }
            }
            else if (shape is AutoShape { TextBody: { } body } && !shape.IsHidden)
            {
                // The text of an equation is LaTeX in the model and mathematical characters on the page, so paragraphs with one cannot be compared.
                foreach (Paragraph paragraph in body.Paragraphs.Where(static paragraph => !paragraph.Items.Any(static item => item is MathItem)))
                {
                    yield return paragraph.Items.Any(static item => item is TextField)
                        ? string.Concat(paragraph.Items.Select(item => item is TextField field ? field.Evaluate(fields) : (item as Run)?.Text))
                        : paragraph.Text;
                }
            }
        }
    }

    private static string Normalize(string text)
    {
        return string.Concat(text.Normalize(NormalizationForm.FormC).Where(static c => !char.IsWhiteSpace(c) && !char.IsControl(c)));
    }

    // The edit distance of Levenshtein.
    private static int Distance(string a, string b)
    {
        int[] row = [.. Enumerable.Range(0, b.Length + 1)];
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row[b.Length];
    }
}
