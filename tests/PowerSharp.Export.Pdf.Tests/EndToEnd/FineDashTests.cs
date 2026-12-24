// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>Dashed strokes that PDF cannot cap as the display list does (T27.25.05): their outline has only the dashes near the page, and one with too many dashes is a picture.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-056")]
public sealed partial class FineDashTests
{
    private static readonly SizeF s_page = new(200, 100);

    [TestMethod]
    public void ALongLine_HasOnlyTheDashesNearThePage()
    {
        // 200,000 points with a dash every 20 points; the page is 200 points wide and its margin as much again on both sides.
        byte[] file = Export(static builder => Stroke(builder, Line(-100_000, 100_000), Dashes(10), Solid(builder)));

        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.IsEmpty(PdfTextExtractor.Images(file));
        int dashes = DashPattern().Count(content);
        Assert.IsTrue(dashes is >= 30 and <= 34, $"{dashes} dashes");
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void ALongLineWithTinyDashes_IsAPicture_WithinAMemoryLimit(bool isGradient, bool isInALayer)
    {
        // 500,000 dashes, of which 150,000 are near the page. A line with more than a million would be solid.
        long before = GC.GetAllocatedBytesForCurrentThread();
        byte[] file = Export(builder =>
        {
            if (isInALayer)
            {
                builder.PushLayer(new Graphics.Layers.LayerParams(0.5f));
                Stroke(builder, Line(0, 200), new StrokeStyle(1f), Solid(builder));
            }

            Stroke(builder, Line(-1_000, 1_000), Dashes(0.002f), isGradient ? Gradient(builder) : Solid(builder));
            if (isInALayer)
            {
                builder.PopLayer();
            }
        });
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsNotEmpty(PdfTextExtractor.Images(file));
        Assert.IsLessThan(1_000_000, file.Length);
        Assert.IsLessThan(200_000_000, allocated);
    }

    [TestMethod]
    public void AFillWithSuchALine_StaysAShape()
    {
        byte[] file = Export(static builder =>
        {
            PathId path = builder.AddPath(new PathBuilder().MoveTo(new Vector2(20, 20)).LineTo(new Vector2(180, 20)).LineTo(new Vector2(100, 80)).Close().ToPath());
            builder.FillPath(path, builder.AddPaint(new SolidPaint(new ColorF(0, 1, 0, 1))));
            builder.StrokePath(path, builder.AddStroke(Dashes(0.002f)), Solid(builder));
        });

        string content = ExportedPdf.ContentStreams(file).Single();
        Assert.Contains("0 1 0 rg", content);
        Assert.Contains("20 20 m", content);
        Assert.IsNotEmpty(PdfTextExtractor.Images(file));
    }

    // In a Form XObject that is drawn in several places every dash counts, wherever it is.
    [TestMethod]
    public void ASharedSubList_KeepsAllItsDashes()
    {
        byte[] file = Export(static builder =>
        {
            DisplayListBuilder content = builder.BeginSubList();
            Stroke(content, Line(0, 2000), Dashes(10), Solid(builder));
            SubListId id = content.EndSubList();
            builder.DrawList(id, Matrix3x2.Identity);
            builder.DrawList(id, Matrix3x2.CreateTranslation(-1900, 0));
        });

        int most = ExportedPdf.TopLevelStreams(file).Max(static stream => DashPattern().Count(Encoding.Latin1.GetString(stream.Data)));
        Assert.AreEqual(100, most);
    }

    private static byte[] Export(Action<DisplayListBuilder> draw)
    {
        var builder = new DisplayListBuilder(s_page);
        draw(builder);
        return ExportedPdf.Export([builder.Build()], ExportedPdf.PlainClassic);
    }

    private static void Stroke(DisplayListBuilder builder, Path path, StrokeStyle style, PaintId paint)
    {
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), paint);
    }

    private static StrokeStyle Dashes(float length)
    {
        return new StrokeStyle(2f, StrokeCap.Round, dashArray: [length, length], capsOnDashes: false);
    }

    private static PaintId Solid(DisplayListBuilder builder)
    {
        return builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1)));
    }

    private static PaintId Gradient(DisplayListBuilder builder)
    {
        return builder.AddPaint(new LinearGradientPaint(
            new Vector2(0, 0),
            new Vector2(200, 0),
            GradientStops.Create([new GradientStop(0, new ColorF(1, 0, 0, 1)), new GradientStop(1, new ColorF(0, 0, 1, 1))])));
    }

    private static Path Line(float from, float to)
    {
        return new PathBuilder().MoveTo(new Vector2(from, 50)).LineTo(new Vector2(to, 50)).ToPath();
    }

    // A dash with flat ends is a rectangle (re), one with a round end begins with m.
    [GeneratedRegex(@"\s(m|re)\s", RegexOptions.CultureInvariant)]
    private static partial Regex DashPattern();
}
