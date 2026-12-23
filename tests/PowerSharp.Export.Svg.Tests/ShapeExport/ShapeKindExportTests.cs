// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Tests.Effects;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Svg.Tests.ShapeExport;

/// <summary>Every kind of shape exports alone, with its identity and callbacks (FR-SVG-102, FR-SVG-103).</summary>
[TestClass]
public sealed class ShapeKindExportTests
{
    private const double MinimumScore = 0.94;
    private const int SampleWidth = 160;
    private const int SampleHeight = 120;

    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("FR-SVG-103")]
    public void TheRootGroup_CarriesTheRef_AndTheCallbackRuns()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        Shape shape = presentation.Slides[0].Shapes.Shapes[0];
        int calls = 0;
        SvgExportOptions options = SvgExportOptions.Default with { Callbacks = new SvgCallbacks(OnShape: context => { calls++; context.Id = "mine"; }) };
        using var output = new MemoryStream();

        _ = shape.SaveAsSvg(output, options);

        output.Position = 0;
        XElement root = XDocument.Load(output).Root!;
        XElement group = root.Elements(s_svg + "g").First();
        Assert.AreEqual(1, calls);
        Assert.AreEqual("mine", group.Attribute("id")!.Value);
        Assert.AreEqual(ElementRef.Of(shape).ToString(), group.Attribute("data-ref")!.Value);
        Assert.AreEqual("shape", root.Attribute("aria-roledescription")!.Value);
    }

    // The shapes of the corpus, up to a few of each kind: auto shapes, groups, pictures, tables, charts, SmartArt, OLE objects and media among them.
    [TestMethod]
    [Requirement("FR-SVG-102")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void ShapesOfEveryKindInTheCorpus_ExportAlone()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (CorpusFile file in files)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
            {
                continue;
            }

            using (presentation)
            {
                foreach (Shape shape in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes))
                {
                    string kind = shape.GetType().Name;
                    if (kinds.GetValueOrDefault(kind) >= 5)
                    {
                        continue;
                    }

                    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                    using var output = new MemoryStream();
                    _ = shape.SaveAsSvg(output);
                    output.Position = 0;
                    Assert.IsTrue(
                        XDocument.Load(output).Descendants().Any(e => e.Attribute("data-ref")?.Value == ElementRef.Of(shape).ToString()),
                        $"{file.Id}: {kind} {ElementRef.Of(shape)}");
                }
            }
        }

        TestContext.WriteLine(string.Join(", ", kinds.Select(static k => $"{k.Key} {k.Value}")));
        Assert.IsGreaterThan(3, kinds.Count);
    }

    // Charts have no public way to be added; a saved deck gets the frame of one. The scene draws no chart yet (E17): what is exported is what it draws today.
    [TestMethod]
    [Requirement("FR-SVG-102")]
    [Requirement("FR-SVG-103")]
    public void AChartFrame_ExportsWithItsIdentityAndCallback()
    {
        const string Frame =
            "<p:graphicFrame xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:nvGraphicFramePr><p:cNvPr id=\"99\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"914400\" y=\"914400\"/><a:ext cx=\"3657600\" cy=\"2743200\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"/></a:graphic></p:graphicFrame>";
        using var file = new MemoryStream();
        using (Presentation source = ExportDecks.Shapes(1))
        {
            source.Save(file, DocumentFormat.Pptx);
        }

        using (var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry part = zip.Entries.Single(static e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal));
            string xml;
            using (var reader = new StreamReader(part.Open()))
            {
                xml = reader.ReadToEnd();
            }

            string name = part.FullName;
            part.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(xml.Replace("</p:spTree>", Frame + "</p:spTree>", StringComparison.Ordinal));
        }

        file.Position = 0;
        using var presentation = Presentation.Load(file);
        Shape chart = presentation.Slides[0].Shapes.Shapes[^1];
        var refs = new List<string>();
        SvgExportOptions options = SvgExportOptions.Default with { Callbacks = new SvgCallbacks(OnShape: context => { refs.Add(context.Ref.ToString()); context.Id = "chart"; }) };
        using var output = new MemoryStream();

        SvgExportResult result = chart.SaveAsSvg(output, options);

        output.Position = 0;
        XElement group = XDocument.Load(output).Descendants(s_svg + "g").Single(e => e.Attribute("data-ref") is not null);
        TestContext.WriteLine(group.ToString());
        TestContext.WriteLine(string.Join(", ", result.Summary.Diagnostics.Select(static d => d.Code.ToString())));
        Assert.AreEqual("Chart", chart.Name);
        Assert.AreEqual(ElementRef.Of(chart).ToString(), group.Attribute("data-ref")!.Value);
        Assert.AreEqual("chart", group.Attribute("id")!.Value);
        Assert.AreEqual(ElementRef.Of(chart).ToString(), refs.Single());
    }

    // The first shape of each kind in the corpus, alone on its slide with a plain background: the raster backend's picture of the slide against the browser's picture of
    // the export of the shape, aligned by the boxes of what they draw.
    [TestMethod]
    [Requirement("FR-SVG-102")]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryShapeKind_LooksAsOnItsSlide()
    {
        (string Name, string Program) browser = SvgEffectTuningTests.Browsers().FirstOrDefault(static b => File.Exists(b.Program));
        if (browser.Program is null)
        {
            Assert.Inconclusive("No browser is installed. Set POWERSHARP_BROWSER to a Chromium or Firefox program.");
        }

        CorpusFile[] files = [.. Corpus.Default.Files.Where(static f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        var scores = new SortedDictionary<string, double>(StringComparer.Ordinal);
        var empty = new SortedSet<string>(StringComparer.Ordinal);
        string folder = Directory.CreateTempSubdirectory("powersharp-svg-shapes-").FullName;
        try
        {
            int shot = 0;
            foreach (CorpusFile file in files)
            {
                Presentation presentation;
                try
                {
                    presentation = Presentation.Load(file.CachePath);
                }
                catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
                {
                    continue;
                }

                using (presentation)
                {
                    foreach (Slide slide in presentation.Slides)
                    {
                        Shape[] shapes = [.. slide.Shapes.Shapes];
                        for (int index = 0; index < shapes.Length; index++)
                        {
                            Shape shape = shapes[index];
                            string kind = shape.GetType().Name;
                            if (shape.IsHidden || scores.ContainsKey(kind))
                            {
                                continue;
                            }

                            TestContext.CancellationToken.ThrowIfCancellationRequested();
                            if (Compare(slide, shape, browser, folder, FormattableString.Invariant($"{browser.Name}-{shot++}")) is { } match)
                            {
                                scores[kind] = match.Score;
                                TestContext.WriteLine(FormattableString.Invariant($"{kind}: {match.Score:F4}, moved by ({match.X}, {match.Y}) ({file.Id}, slide {slide.Number}, shape {index + 1})"));
                            }
                            else
                            {
                                _ = empty.Add(kind);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A process of the browser still holds its profile; the folder is in the temporary directory.
            }
        }

        TestContext.WriteLine("Drew nothing on their slides: " + string.Join(", ", empty.Except(scores.Keys)));
        Assert.IsGreaterThan(3, scores.Count);
        Assert.IsGreaterThanOrEqualTo(MinimumScore, scores.Values.Min(), string.Join("; ", scores.Select(static s => FormattableString.Invariant($"{s.Key} {s.Value:F4}"))));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(0, -1)]
    [DataRow(-1, 1)]
    public void TheComparison_AcceptsABoxThatIsOnePixelOff(int dx, int dy)
    {
        (double score, int x, int y) = CompareSamples(Sample(dx, dy));

        Assert.AreEqual(1.0, score, 1e-9);
        Assert.AreEqual((dx, dy), (x, y));
    }

    [TestMethod]
    [DataRow(2, 0, 0x2060C0u, false)]
    [DataRow(-2, 0, 0x2060C0u, false)]
    [DataRow(0, 2, 0x2060C0u, false)]
    [DataRow(0, -2, 0x2060C0u, false)]
    [DataRow(0, 0, 0xF0B040u, false)]
    [DataRow(1, 0, 0xF0B040u, false)]
    [DataRow(0, 0, 0x2060C0u, true)]
    [DataRow(1, 0, 0x2060C0u, true)]
    public void TheComparison_RejectsAPictureThatIsTwoPixelsOffOrDiffers(int dx, int dy, uint color, bool partMissing)
    {
        (double score, int x, int y) = CompareSamples(Sample(dx, dy, color, partMissing));

        TestContext.WriteLine(FormattableString.Invariant($"{score:F4}, moved by ({x}, {y})"));
        Assert.IsLessThan(MinimumScore, score);
    }

    // The same box for both, so that the move is that of the content against its box.
    private static (double Score, int X, int Y) CompareSamples(byte[] actual)
    {
        byte[] expected = Sample(0, 0);
        var box = Box.Of(expected, SampleWidth, SampleHeight);
        return Align(expected, SampleWidth, SampleHeight, box, actual, SampleWidth, SampleHeight, box);
    }

    // A chart in small: thin lines above each other on the left, bars on the right.
    private static byte[] Sample(int dx, int dy, uint color = 0x2060C0, bool partMissing = false)
    {
        byte[] rgba = new byte[4 * SampleWidth * SampleHeight];
        for (int j = 0; j < SampleHeight; j++)
        {
            for (int i = 0; i < SampleWidth; i++)
            {
                int x = i - dx - 20, y = j - dy - 15;
                bool line = x is >= 0 and < 50 && y is >= 0 and < 82 && y % 8 < 2;
                bool bar = x is >= 60 and < 118 && y is >= 0 and < 82 && x % 12 < 10 && !(partMissing && x >= 84);
                uint rgb = line ? 0x203040u : bar ? color : 0xFFF0FAu;
                int k = 4 * ((j * SampleWidth) + i);
                (rgba[k], rgba[k + 1], rgba[k + 2], rgba[k + 3]) = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            }
        }

        return rgba;
    }

    // Null when the shape draws nothing on its slide. The other shapes are hidden for the picture and shown again after it.
    private (double Score, int X, int Y)? Compare(Slide slide, Shape shape, (string Name, string Program) browser, string folder, string name)
    {
        const double Scale = 2;
        Shape[] others = [.. slide.Shapes.Shapes.Where(o => !ReferenceEquals(o, shape) && !o.IsHidden)];
        foreach (Shape other in others)
        {
            other.IsHidden = true;
        }

        bool masters = slide.ShowMasterShapes;
        BackgroundProperties? background = slide.Background.Properties;
        slide.ShowMasterShapes = false;
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(255, 240, 250)));
        try
        {
            using RenderedImage rendered = slide.RenderToImage(new RasterOptions { Dpi = 144 });
            byte[] expected = SvgPictureScene.Pixels(Png(rendered), out int width, out int height);
            var slideBox = Box.Of(expected, width, height);
            if (slideBox.Width <= 0)
            {
                return null;
            }

            using var output = new MemoryStream();
            _ = shape.SaveAsSvg(output, SvgExportOptions.Default with { IdPrefix = "s-" });
            output.Position = 0;
            XElement root = XDocument.Load(output, System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
            double[] view = [.. root.Attribute("viewBox")!.Value.Split(' ').Select(static n => double.Parse(n, CultureInfo.InvariantCulture))];
            int w = (int)Math.Ceiling(view[2] * Scale);
            int h = (int)Math.Ceiling(view[3] * Scale);
            root.SetAttributeValue("width", (view[2] * Scale).ToString(CultureInfo.InvariantCulture));
            root.SetAttributeValue("height", (view[3] * Scale).ToString(CultureInfo.InvariantCulture));

            // A margin around the export keeps a shape that fills its page apart from the edge of the window, which browsers do not make smaller than 500 pixels.
            var page = new XElement(
                s_svg + "svg",
                new XAttribute("width", w + 500),
                new XAttribute("height", h + 500),
                new XElement(s_svg + "rect", new XAttribute("width", "100%"), new XAttribute("height", "100%"), new XAttribute("fill", "#fff0fa")),
                root);
            string path = System.IO.Path.Combine(folder, name + ".svg");
            page.Save(path, System.Xml.Linq.SaveOptions.DisableFormatting);
            byte[] actual = SvgPictureScene.Pixels(
                SvgEffectTuningTests.Screenshot(browser.Program, path, folder, name, w + 500, h + 500, TestContext.CancellationToken), out int shotWidth, out int shotHeight);
            var shapeBox = Box.Of(actual, shotWidth, Math.Min(shotHeight, h));
            Assert.IsTrue(
                Math.Abs(shapeBox.Width - slideBox.Width) <= 3 && Math.Abs(shapeBox.Height - slideBox.Height) <= 3,
                FormattableString.Invariant($"{shape.GetType().Name} draws {slideBox.Width}x{slideBox.Height} on its slide and {shapeBox.Width}x{shapeBox.Height} alone."));
            return Align(expected, width, height, slideBox, actual, shotWidth, shotHeight, shapeBox);
        }
        finally
        {
            foreach (Shape other in others)
            {
                other.IsHidden = false;
            }

            slide.ShowMasterShapes = masters;
            slide.Background.Properties = background;
        }
    }

    // The box of a picture can start one pixel early or late: a few faint edge pixels, which the rasterizer and the browser smooth differently, decide whether a column or a row
    // belongs to it. All of the shape is then compared one pixel off, which costs an OLE object with text and thin lines 0.19. So the score is the best one of the nine positions
    // within one pixel; the one that the boxes give is taken when no other is better. X and Y say how far to the right and down the actual picture was read.
    private static (double Score, int X, int Y) Align(byte[] expected, int width, int height, Box slideBox, byte[] actual, int shotWidth, int shotHeight, Box shapeBox)
    {
        int columns = Math.Max(8, Math.Min(slideBox.Width, shapeBox.Width));
        int rows = Math.Max(8, Math.Min(slideBox.Height, shapeBox.Height));
        int left = Math.Min(slideBox.Left, width - columns);
        int top = Math.Min(slideBox.Top, height - rows);
        int shotLeft = Math.Min(shapeBox.Left, shotWidth - columns);
        int shotTop = Math.Min(shapeBox.Top, shotHeight - rows);
        (double Score, int X, int Y) best = (Score(0, 0)!.Value, 0, 0);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (Score(dx, dy) is { } score && score > best.Score)
                {
                    best = (score, dx, dy);
                }
            }
        }

        return best;

        // Null when the position is outside both pictures. At the edge of the actual one, the expected one moves the other way.
        double? Score(int dx, int dy)
        {
            if (Move(shotLeft, left, dx, shotWidth - columns, width - columns) is not { } x || Move(shotTop, top, dy, shotHeight - rows, height - rows) is not { } y)
            {
                return null;
            }

            double[] one = SvgEffectTuningTests.Luma(expected, width, x.Expected, y.Expected, columns, rows);
            double[] other = SvgEffectTuningTests.Luma(actual, shotWidth, x.Actual, y.Actual, columns, rows);
            return SvgEffectTuningTests.Ssim(one, other, columns, background: -1);
        }

        static (int Actual, int Expected)? Move(int actual, int expected, int by, int lastActual, int lastExpected)
        {
            return actual + by >= 0 && actual + by <= lastActual ? (actual + by, expected)
                : expected - by >= 0 && expected - by <= lastExpected ? (actual, expected - by)
                : null;
        }
    }

    private static byte[] Png(RenderedImage rendered)
    {
        using var stream = new MemoryStream();
        rendered.Save(stream, RasterFormat.Png);
        return stream.ToArray();
    }

    // The box of the pixels that are not the background.
    private readonly record struct Box(int Left, int Top, int Width, int Height)
    {
        public static Box Of(byte[] rgba, int stride, int rows)
        {
            int left = stride, top = rows, right = 0, bottom = 0;
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < stride; i++)
                {
                    int k = 4 * ((j * stride) + i);
                    if (Math.Abs(rgba[k] - 255) + Math.Abs(rgba[k + 1] - 240) + Math.Abs(rgba[k + 2] - 250) > 6)
                    {
                        (left, right) = (Math.Min(left, i), Math.Max(right, i + 1));
                        (top, bottom) = (Math.Min(top, j), Math.Max(bottom, j + 1));
                    }
                }
            }

            return right > left ? new Box(left, top, right - left, bottom - top) : default;
        }
    }
}
