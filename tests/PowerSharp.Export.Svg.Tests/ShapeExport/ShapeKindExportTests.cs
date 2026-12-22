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
                            // Not compared: the page of a SmartArt shape moves its drawing by the offset of the frame twice, so that most of it is cut off. The raster
                            // picture of the shape shows the same: a defect of the shape pages of scene construction (ShapePageTransforms), not of this export.
                            if (kind == "SmartArtFrame")
                            {
                                continue;
                            }

                            if (shape.IsHidden || scores.ContainsKey(kind))
                            {
                                continue;
                            }

                            TestContext.CancellationToken.ThrowIfCancellationRequested();
                            if (Compare(slide, shape, browser, folder, FormattableString.Invariant($"{browser.Name}-{shot++}")) is { } score)
                            {
                                scores[kind] = score;
                                TestContext.WriteLine(FormattableString.Invariant($"{kind}: {score:F4} ({file.Id}, slide {slide.Number}, shape {index + 1})"));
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

    // Null when the shape draws nothing on its slide. The other shapes are hidden for the picture and shown again after it.
    private double? Compare(Slide slide, Shape shape, (string Name, string Program) browser, string folder, string name)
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
            int columns = Math.Max(8, Math.Min(slideBox.Width, shapeBox.Width));
            int rows = Math.Max(8, Math.Min(slideBox.Height, shapeBox.Height));
            double[] x = SvgEffectTuningTests.Luma(expected, width, Math.Min(slideBox.Left, width - columns), Math.Min(slideBox.Top, height - rows), columns, rows);
            double[] y = SvgEffectTuningTests.Luma(actual, shotWidth, Math.Min(shapeBox.Left, shotWidth - columns), Math.Min(shapeBox.Top, shotHeight - rows), columns, rows);
            return SvgEffectTuningTests.Ssim(x, y, columns, background: -1);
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
