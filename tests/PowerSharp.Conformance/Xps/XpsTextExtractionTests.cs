// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Conformance.Xps;

/// <summary>
/// The text of exported XPS packages against the text of the slides (T28.12.03, spec 28 TR-XPS-005): once as the markup says it, in the <c>UnicodeString</c> of the glyph runs, and once as MuPDF
/// extracts it. <c>POWERSHARP_MUTOOL</c> names the program of MuPDF; without it that part is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-XPS-005")]
public sealed class XpsTextExtractionTests
{
    private const double RequiredAccuracy = 0.995;
    private const string MuToolVariable = "POWERSHARP_MUTOOL";

    public required TestContext TestContext { get; set; }

    /// <summary>Exports one deck so that loading the fonts and compiling the exporter do not count against the time limit of the first script.</summary>
    [ClassInitialize]
    public static void ExportOnce(TestContext context)
    {
        _ = Export("warm up", XpsVariant.OpenXps);
    }

    [TestMethod]
    [DataRow("latin", "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m, \u0141\u00F3d\u017A, na\u00EFve fa\u00E7ade 1,234.50 \u20AC")]
    [DataRow("greek", "\u039A\u03B1\u03BB\u03B7\u03BC\u03AD\u03C1\u03B1 \u03BA\u03CC\u03C3\u03BC\u03B5, \u0391\u03B8\u03AE\u03BD\u03B1")]
    [DataRow("cyrillic", "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F")]
    [DataRow("cjk", "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5\u3001\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3002")]
    [DataRow("arabic", "\u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645 \u0648\u0631\u062D\u0645\u0629")]
    [DataRow("hebrew", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD \u05D8\u05D5\u05D1")]
    [DataRow("devanagari", "\u0928\u092E\u0938\u094D\u0924\u0947 \u0926\u0941\u0928\u093F\u092F\u093E \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F")]
    [DataRow("thai", "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01")]
    [DataRow("emoji", "\U0001F600 \U0001F680 \U0001F44D")]
    [DataRow("braces", "{} {0} a {name}")]
    public void Markup_HoldsTheText(string script, string text)
    {
        foreach (XpsVariant variant in (XpsVariant[])[XpsVariant.MsXps, XpsVariant.OpenXps])
        {
            Check(script + " in " + variant, text, ReadMarkup(Export(text, variant)));
        }
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    [DataRow("latin", "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m, \u0141\u00F3d\u017A, na\u00EFve fa\u00E7ade 1,234.50 \u20AC")]
    [DataRow("greek", "\u039A\u03B1\u03BB\u03B7\u03BC\u03AD\u03C1\u03B1 \u03BA\u03CC\u03C3\u03BC\u03B5, \u0391\u03B8\u03AE\u03BD\u03B1")]
    [DataRow("cyrillic", "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F")]
    [DataRow("cjk", "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5\u3001\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3002")]
    [DataRow("arabic", "\u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645 \u0648\u0631\u062D\u0645\u0629")]
    [DataRow("hebrew", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD \u05D8\u05D5\u05D1")]
    [DataRow("devanagari", "\u0928\u092E\u0938\u094D\u0924\u0947 \u0926\u0941\u0928\u093F\u092F\u093E \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F")]
    [DataRow("thai", "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01")]
    [DataRow("emoji", "\U0001F600 \U0001F680 \U0001F44D")]
    public async Task MuPdf_ExtractsTheText(string script, string text)
    {
        string? program = Environment.GetEnvironmentVariable(MuToolVariable);
        if (string.IsNullOrWhiteSpace(program))
        {
            Assert.Inconclusive("Set " + MuToolVariable + " to the program mutool of MuPDF to extract the text.");
        }

        foreach (XpsVariant variant in (XpsVariant[])[XpsVariant.MsXps, XpsVariant.OpenXps])
        {
            string extracted = await ExtractAsync(program!, Export(text, variant), variant, TestContext.CancellationToken);
            Check(script + " in " + variant, text, extracted);
        }
    }

    private void Check(string what, string text, string extracted)
    {
        string expected = Normalize(text);
        string actual = Normalize(extracted);
        double accuracy = 1 - ((double)Distance(expected, actual) / expected.Length);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what}: {accuracy:P2} of {expected.Length} characters"));
        Assert.IsGreaterThanOrEqualTo(RequiredAccuracy, accuracy, what + ": '" + actual + "' for '" + expected + "'");
    }

    private static byte[] Export(string text, XpsVariant variant)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(200)), text);
        var defaults = new XpsExportOptions { Variant = variant };
        using var output = new MemoryStream();
        _ = presentation.SaveAsXps(output, defaults with { Rendering = defaults.Rendering with { Fonts = TestFonts.Options } });
        return output.ToArray();
    }

    // The strings of the runs, line by line. A run holds its text in logical order (FR-XPS-063), but the runs of a line are written from left to right, so those of a line from right to left are
    // read by their positions. An empty pair of braces at the start escapes a string that begins with a brace (ECMA-388, the attribute UnicodeString).
    private static string ReadMarkup(byte[] package)
    {
        var text = new StringBuilder();
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry page in zip.Entries.Where(static entry => entry.Name.EndsWith(".fpage", StringComparison.OrdinalIgnoreCase)))
        {
            using Stream content = page.Open();
            var runs = XDocument.Load(content).Descendants().Where(static element => element.Name.LocalName == "Glyphs" && element.Attribute("UnicodeString") is not null)
                .Select(static element => (Text: (string)element.Attribute("UnicodeString")!, X: Number(element, "OriginX"), Y: Number(element, "OriginY"), IsRightToLeft: Number(element, "BidiLevel") % 2 != 0)).ToList();
            foreach (IGrouping<double, (string Text, double X, double Y, bool IsRightToLeft)> line in runs.GroupBy(static run => run.Y))
            {
                foreach ((string run, _, _, _) in line.All(static run => run.IsRightToLeft) ? line.OrderByDescending(static run => run.X) : line.AsEnumerable())
                {
                    _ = text.Append(run.StartsWith("{}", StringComparison.Ordinal) ? run[2..] : run);
                }
            }
        }

        return text.ToString();
    }

    private static double Number(XElement element, string name)
    {
        return double.Parse((string?)element.Attribute(name) ?? "0", CultureInfo.InvariantCulture);
    }

    private static async Task<string> ExtractAsync(string program, byte[] package, XpsVariant variant, CancellationToken ct)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-mutool-");
        try
        {
            string path = Path.Combine(directory.FullName, variant == XpsVariant.OpenXps ? "file.oxps" : "file.xps");
            await File.WriteAllBytesAsync(path, package, ct);
            var start = new ProcessStartInfo(program, (IEnumerable<string>)["draw", "-q", "-F", "txt", "-o", "-", path])
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using Process process = Process.Start(start)!;
            string text = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            Assert.AreEqual(0, process.ExitCode, "mutool cannot read the file.");
            return text;
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Lines end where the layout ends them, so white space does not count.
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
