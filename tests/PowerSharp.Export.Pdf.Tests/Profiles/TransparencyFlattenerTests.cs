// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Images;
using PowerSharp.Export.Pdf.Tests.StructureTree;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using Path = System.IO.Path;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.15.03 and the nesting of T27.15.04: what becomes a raster island, where the island is, and that the page looks the same.</summary>
[TestClass]
public sealed class TransparencyFlattenerTests
{
    private static readonly SizeF s_page = new(400, 200);
    private static readonly ProfileIslandSettings s_settings = new(72f, 10_000_000, true, null, null);

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    // Regions ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void MergeRegions_JoinsWhatOverlaps_UntilNothingDoes()
    {
        var page = new RectangleF(0, 0, 100, 100);

        // The third rectangle joins the first two.
        List<RectangleF> merged = TransparencyFlattener.MergeRegions([new(0, 0, 10, 10), new(30, 0, 10, 10), new(5, 5, 30, 2), new(80, 80, 10, 10)], page);

        CollectionAssert.AreEquivalent(new List<RectangleF> { new(0, 0, 40, 10), new(80, 80, 10, 10) }, merged);
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void MergeRegions_OverHalfThePage_TakesThePage()
    {
        var page = new RectangleF(0, 0, 100, 100);

        CollectionAssert.AreEqual(new List<RectangleF> { new(0, 0, 50, 100) }, TransparencyFlattener.MergeRegions([new(0, 0, 50, 100)], page));
        CollectionAssert.AreEqual(new List<RectangleF> { page }, TransparencyFlattener.MergeRegions([new(0, 0, 50, 90), new(60, 0, 11, 60)], page));
        CollectionAssert.AreEqual(new List<RectangleF> { new(90, 90, 10, 10) }, TransparencyFlattener.MergeRegions([new(90, 90, 50, 50), new(200, 0, 5, 5)], page));
    }

    // The rewritten page -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void APageWithoutTransparency_IsNotCopied()
    {
        DisplayList page = Page(static builder =>
        {
            builder.PushLayer(new LayerParams(1f));
            Fill(builder, 0, 0, 10, 10, 1f);
            builder.PopLayer();
            Fill(builder, 0, 0, 10, 10, 0f);
        });

        Assert.AreSame(page, Flatten(page));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void OneRegion_KeepsWhatIsBelowAndAbove()
    {
        DisplayList result = Flatten(Page(static builder =>
        {
            Fill(builder, 0, 0, 50, 50, 1f);
            Fill(builder, 10, 10, 20, 20, 0.5f);
            Fill(builder, 20, 20, 5, 5, 1f);
        }));

        Assert.AreEqual("FillPath BeginArtifact DrawImage EndArtifact FillPath", Commands(result));
        AssertImage(result, 2, new RectangleF(10, 10, 20, 20));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TwoRegions_HaveAnIslandEach_AtTheirLastNode()
    {
        DisplayList result = Flatten(Page(static builder =>
        {
            Fill(builder, 0, 0, 20, 20, 0.5f);
            Fill(builder, 100, 0, 20, 20, 0.5f);
            Fill(builder, 10, 10, 20, 20, 0.5f);
        }));

        Assert.AreEqual("BeginArtifact DrawImage EndArtifact BeginArtifact DrawImage EndArtifact", Commands(result));
        AssertImage(result, 1, new RectangleF(100, 0, 20, 20));
        AssertImage(result, 4, new RectangleF(0, 0, 30, 30));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void ANodeInAClipThatAnotherNodeIsNotIn_PutsTheIslandAfterTheClip()
    {
        DisplayList result = Flatten(Page(static builder =>
        {
            Fill(builder, 0, 0, 20, 20, 0.5f);
            builder.PushTransform(Matrix3x2.CreateTranslation(5, 5));
            builder.PushClip(Rect(builder, 0, 0, 10, 10));
            Fill(builder, 0, 0, 40, 40, 0.5f);
            Fill(builder, 0, 0, 2, 2, 1f);
            builder.PopClip();
            builder.PopTransform();
        }));

        Assert.AreEqual("PushTransform PushClip FillPath PopClip BeginArtifact DrawImage EndArtifact PopTransform", Commands(result));

        // The island is placed by the inverse of the transform that is open there.
        AssertImage(result, 5, new RectangleF(-5, -5, 20, 20));
    }

    [TestMethod]
    [Requirement("FR-PDF-097")]
    [Requirement("FR-PDF-102")]
    [DataRow(true, "BeginTag DrawGlyphRun EndTag BeginArtifact DrawImage EndArtifact")]
    [DataRow(false, "BeginTag EndTag BeginArtifact DrawImage EndArtifact")]
    public void TextOfALayer_StaysInItsTagWithoutPaint(bool invisibleText, string expected)
    {
        DisplayList page = Page(static builder =>
        {
            builder.PushLayer(new LayerParams(0.5f));
            TaggedPdf.Tag(builder, StructureRole.P, () => builder.DrawGlyphRun(builder.AddGlyphRun(Run()), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1)))));
            builder.PopLayer();
        });

        DisplayList result = Flatten(page, s_settings with { InvisibleText = invisibleText });

        Assert.AreEqual(expected, Commands(result));
        if (invisibleText)
        {
            Assert.IsNull(result.Commands[1].AsDrawGlyphRun(result.Payloads).FillPaint);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void AnIslandInAFigure_IsItsContent()
    {
        DisplayList result = Flatten(Page(static builder => TaggedPdf.Tag(builder, StructureRole.Figure, () => Fill(builder, 0, 0, 20, 20, 0.5f))));

        Assert.AreEqual("BeginTag DrawImage EndTag", Commands(result));
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void TransparencyInASubList_IsFound()
    {
        DisplayList result = Flatten(Page(static builder =>
        {
            DisplayListBuilder content = builder.BeginSubList();
            Fill(content, 0, 0, 10, 10, 0.5f);
            Fill(content, 50, 0, 10, 10, 1f);
            builder.DrawList(content.EndSubList(), Matrix3x2.CreateTranslation(20, 0));
        }));

        Assert.AreEqual("PushTransform BeginArtifact DrawImage EndArtifact FillPath PopTransform", Commands(result));
        AssertImage(result, 2, new RectangleF(0, 0, 10, 10));
    }

    // Images -------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void APictureWithOnAndOffAlpha_HasAStencilMaskInPdfA1()
    {
        using var deck = new PictureDeck();
        ImageResource image = deck.Png(8, 2, static (x, _) => (200, 10, 10, x < 3 ? (byte)0 : (byte)255));
        byte[] file = WritePdfA(
            1, deck.Settings(null), Page(builder => builder.DrawImage(builder.AddImage(image), Matrix3x2.CreateScale(100), new RectangleF(0, 0, 1, 1), ImageInterpolation.Nearest)));

        (_, string mask, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(static stream => stream.Dictionary.Contains("/ImageMask true", StringComparison.Ordinal));
        Assert.Contains("/Decode[1 0]", mask);
        Assert.DoesNotContain("/ColorSpace", mask);

        // ISO 32000-1 section 8.9.6.2: with this array a sample of 1 is painted.
        // Each row starts with its PNG filter, and the first byte of the first row has nothing before it.
        Assert.HasCount(4, data);
        Assert.AreEqual(0b0001_1111, data[1]);
        ProfileFile.AssertPdfA(file, 1, "B");
    }

    [TestMethod]
    [Requirement("FR-PDF-102")]
    public void APictureWithPartialAlpha_IsFlattened()
    {
        using var deck = new PictureDeck();
        ImageResource image = deck.Png(8, 2, static (x, _) => (200, 10, 10, (byte)(30 * x)));
        byte[] file = WritePdfA(1, deck.Settings(null), Page(builder => builder.DrawImage(builder.AddImage(image), Matrix3x2.CreateScale(100), new RectangleF(0, 0, 1, 1))));

        ProfileFile.AssertPdfA(file, 1, "B");
        Assert.DoesNotContain("/ImageMask", ExportedPdf.Latin1(file));
    }

    // Nesting ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-066")]
    [DataRow(0, 14)]
    [DataRow(1, 4)]
    [DataRow(2, 7)]
    [DataRow(3, 7)]
    public void DeepNesting_BecomesAnIslandWithPs2707(int part, int version)
    {
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = Page(static builder =>
        {
            for (int depth = 0; depth < 40; depth++)
            {
                builder.PushClip(Rect(builder, depth, 0, 100, 100));
            }

            Fill(builder, 0, 0, 100, 100, 1f);
            for (int depth = 0; depth < 40; depth++)
            {
                builder.PopClip();
            }
        });
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Diagnostics = new DiagnosticsReporter(sink) };
        byte[] file = part == 0 ? Write(settings with { MinorVersion = version - 10 }, page) : WritePdfA(part, settings, page);

        int deepest = 0;
        int depth = 0;
        foreach (string line in ExportedPdf.ContentStreams(file).Single().Split((char[])[' ', '\n']))
        {
            depth += line == "q" ? 1 : line == "Q" ? -1 : 0;
            deepest = Math.Max(deepest, depth);
        }

        Assert.AreEqual(0, depth);
        Assert.IsTrue(deepest is > 20 and <= 28, deepest.ToString(CultureInfo.InvariantCulture));
        Assert.HasCount(1, sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS2707"));
        Assert.Contains("/Subtype/Image", ExportedPdf.Latin1(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-066")]
    public void DeepNesting_InPdf17_StaysAsItIs()
    {
        DisplayList page = Page(static builder =>
        {
            for (int depth = 0; depth < 40; depth++)
            {
                builder.PushClip(Rect(builder, depth, 0, 100, 100));
            }

            Fill(builder, 0, 0, 100, 100, 1f);
            builder.CloseScopesTo(0);
        });

        Assert.DoesNotContain("/Subtype/Image", ExportedPdf.Latin1(Write(ExportedPdf.PlainClassic, page)));
    }

    // The look -----------------------------------------------------------------------------------------------------------------------------

    /// <summary>RR-PDF-014: PDF/A-1b against PDF/A-2b, both drawn by a renderer that is not ours.</summary>
    [TestMethod]
    [Requirement("FR-PDF-102")]
    [DataRow("shapes")]
    [DataRow("clips")]
    [DataRow("blend")]
    public void PdfA1b_LooksLikePdfA2b(string scene)
    {
        string? renderer = FindOnPath("pdftoppm");
        if (renderer is null)
        {
            Assert.Inconclusive("pdftoppm is not installed; a machine that has it runs this check.");
            return;
        }

        DisplayList page = Page(builder => Draw(builder, scene));
        string directory = Directory.CreateTempSubdirectory("powersharp-flatten").FullName;
        try
        {
            float[] flat = Render(renderer, directory, "a1", WritePdfA(1, ExportedPdf.PlainClassic with { RasterIslandDpi = 144f }, page));
            float[] transparent = Render(renderer, directory, "a2", WritePdfA(2, ExportedPdf.PlainClassic with { RasterIslandDpi = 144f }, page));

            double similarity = Similarity(flat, transparent, 1600);
            TestContext.WriteLine(similarity.ToString(CultureInfo.InvariantCulture));
            Assert.IsGreaterThanOrEqualTo(0.98, similarity);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void Draw(DisplayListBuilder builder, string scene)
    {
        Fill(builder, 20, 20, 150, 100, 1f);
        switch (scene)
        {
            case "shapes":
                Fill(builder, 60, 60, 60, 100, 0.5f, 0f, 0f, 1f);
                Fill(builder, 300, 40, 60, 60, 0.3f, 0f, 0.5f, 0f);
                Fill(builder, 90, 90, 40, 40, 1f, 1f, 1f, 0f);
                break;
            case "clips":
                Fill(builder, 40, 40, 60, 60, 0.5f, 0f, 0f, 1f);
                builder.PushTransform(Matrix3x2.CreateRotation(0.2f) * Matrix3x2.CreateTranslation(60, 20));
                builder.PushClip(Rect(builder, 0, 0, 60, 60));
                Fill(builder, 0, 0, 200, 200, 0.4f, 0f, 0.6f, 0f);
                builder.PopClip();
                Fill(builder, 10, 10, 10, 10, 1f, 1f, 0f, 1f);
                builder.PopTransform();
                break;
            default:
                builder.PushLayer(new LayerParams(0.8f, BlendMode.Multiply));
                Fill(builder, 60, 60, 60, 100, 1f, 0f, 1f, 1f);
                Fill(builder, 80, 80, 60, 60, 1f, 1f, 1f, 0f);
                builder.PopLayer();
                break;
        }
    }

    private static float[] Render(string renderer, string directory, string name, byte[] file)
    {
        // This renderer draws an image one device pixel too large to the right and below, so the pages are drawn finer than the islands.
        string path = Path.Combine(directory, name + ".pdf");
        File.WriteAllBytes(path, file);
        using Process process = Process.Start(new ProcessStartInfo(renderer, ["-r", "288", "-gray", "-singlefile", path, Path.Combine(directory, name)]))!;
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode);

        // A binary PGM: P5, the size, 255, one line each, then the samples.
        byte[] image = File.ReadAllBytes(Path.Combine(directory, name + ".pgm"));
        byte[] samples = image[^(1600 * 800)..];
        return [.. samples.Select(static sample => (float)sample)];
    }

    // The mean SSIM of Wang et al. 2004 over windows of 8 x 8 samples that do not overlap.
    private static double Similarity(float[] a, float[] b, int width)
    {
        double sum = 0;
        int windows = 0;
        for (int top = 0; top + 8 <= a.Length / width; top += 8)
        {
            for (int left = 0; left + 8 <= width; left += 8)
            {
                double meanA = 0;
                double meanB = 0;
                double squareA = 0;
                double squareB = 0;
                double product = 0;
                for (int i = 0; i < 64; i++)
                {
                    int index = ((top + (i / 8)) * width) + left + (i % 8);
                    meanA += a[index] / 64;
                    meanB += b[index] / 64;
                    squareA += a[index] * (double)a[index] / 64;
                    squareB += b[index] * (double)b[index] / 64;
                    product += a[index] * (double)b[index] / 64;
                }

                const double C1 = 0.01 * 255 * 0.01 * 255;
                const double C2 = 0.03 * 255 * 0.03 * 255;
                sum += ((2 * meanA * meanB) + C1) * ((2 * (product - (meanA * meanB))) + C2)
                    / (((meanA * meanA) + (meanB * meanB) + C1) * (squareA - (meanA * meanA) + squareB - (meanB * meanB) + C2));
                windows++;
            }
        }

        return sum / windows;
    }

    private static string? FindOnPath(string program)
    {
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, program + (OperatingSystem.IsWindows() ? ".exe" : "")))
            .FirstOrDefault(File.Exists);
    }

    private static byte[] WritePdfA(int part, PdfDocumentWriterSettings settings, DisplayList page)
    {
        return Write(
            settings with { MinorVersion = part == 1 ? 4 : 7, Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = part, PdfAConformance = "B" } } },
            page);
    }

    private static byte[] Write(PdfDocumentWriterSettings settings, DisplayList page)
    {
        using var output = new MemoryStream();
        var renderer = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = settings.ImageMaterializer });
        using (var writer = new PdfDocumentWriter(output, settings with { IslandRenderer = renderer }))
        {
            writer.BeginDocument(DocumentInfo.Default);
            DisplayList list = writer.PrepareForProfile(page, settings.RasterIslandDpi ?? 72f, null, default);
            writer.RenderPage(FallbackRewriter.Rewrite(FallbackPlanner.Plan(list, writer.Capabilities), PlannerOptions.Default), default);
            writer.EndDocument();
        }

        return output.ToArray();
    }

    private static DisplayList Flatten(DisplayList page, ProfileIslandSettings? settings = null)
    {
        return new TransparencyFlattener(null, new PdfImageSettings(), static _ => false, static _ => false).Flatten(page, settings ?? s_settings);
    }

    private static string Commands(DisplayList list)
    {
        return string.Join(' ', list.Commands.ToArray().Select(static command => command.Opcode));
    }

    private static void AssertImage(DisplayList list, int index, RectangleF expected)
    {
        Matrix3x2 transform = list.Commands[index].AsDrawImage(list.Payloads).Transform;
        Assert.AreEqual(expected, new RectangleF(transform.M31, transform.M32, transform.M11, transform.M22));
    }

    private static DisplayList Page(Action<DisplayListBuilder> draw)
    {
        DisplayListBuilder builder = new(s_page);
        draw(builder);
        return builder.Build();
    }

    private static PowerSharp.Graphics.Resources.PathId Rect(DisplayListBuilder builder, float x, float y, float width, float height)
    {
        return builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath());
    }

    private static void Fill(DisplayListBuilder builder, float x, float y, float width, float height, float alpha, float red = 1f, float green = 0f, float blue = 0f)
    {
        builder.FillPath(Rect(builder, x, y, width, height), builder.AddPaint(new SolidPaint(new ColorF(red, green, blue, alpha))));
    }

    private static GlyphRun Run()
    {
        return GlyphRun.Create(
            BoxGlyphFontFace.Default, 10f, [5u, 6u], GlyphPositions.FromAdvances([6f, 6f]), new PointF(10, 20), GlyphOrientation.Horizontal, 0, "en", "Hi", [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]);
    }
}
