// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Emf;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>The limits of the options reach the pictures of the SVG and EMF exports (spec 05 FR-RAS-262, RR-DIA-002; spec 29 FR-SVG-047).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SVG-047")]
public sealed class SvgLimitsTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MaxRasterIslandPixels_LowersTheResolution(bool emf)
    {
        long limited = Export(emf, ResourceLimits.Server with { MaxRasterIslandPixels = 1_000 }, out ExportSummary summary);
        long free = Export(emf, null, out ExportSummary unlimited);

        Assert.IsLessThan(free / 4, limited);
        Assert.IsTrue(summary.Diagnostics.Any(static d => d.Code.ToString() == "PS2905"));
        Assert.IsFalse(unlimited.Diagnostics.Any(static d => d.Code.ToString() == "PS2905"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MaxRasterIslandPixels_BelowTheSmallestIsland_Fails(bool emf)
    {
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Export(emf, ResourceLimits.Server with { MaxRasterIslandPixels = 1 }, out _));

        Assert.AreEqual(LimitIds.MaxRasterIslandPixels, exception.LimitId);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MemoryBudgetBytes_HoldsForThePictures(bool emf)
    {
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Export(emf, ResourceLimits.Server with { MemoryBudgetBytes = 100_000 }, out _));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
    }

    // FR-WEB-307 and PS2915: the file may have exactly as many bytes as the limit says.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MaxExportBytes_IsTheLargestFile(bool emf)
    {
        long bytes = Export(emf, null, out _);

        Assert.AreEqual(bytes, Export(emf, ResourceLimits.Server with { MaxExportBytes = bytes }, out _));
        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => Export(emf, ResourceLimits.Server with { MaxExportBytes = bytes - 1 }, out _));

        Assert.AreEqual("PS2915", exception.Code.ToString());
    }

    // A page of 200 by 200 points under a sweep gradient, which both formats show as a picture.
    private static long Export(bool emf, ResourceLimits? limits, out ExportSummary summary)
    {
        var runtime = new ExportRuntimeOptions { Limits = limits };
        var builder = new DisplayListBuilder(new SizeF(200f, 200f));
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        builder.FillPath(builder.AddPath(SvgPictureScene.Rectangle(0f, 0f, 200f, 200f)), builder.AddPaint(new SweepGradientPaint(new PointF(100f, 100f), 0f, 360f, stops)));
        DisplayList page = builder.Build();
        using var output = new MemoryStream();
        if (emf)
        {
            summary = EmfDocumentWriter.WriteList(page, output, EmfExportOptions.Default with { Runtime = runtime }, CancellationToken.None).Summary;
            return output.Length;
        }

        using var presentation = Presentation.Create();
        using var writer = SvgDocumentWriter.Start(presentation, SvgExportOptions.Default with { Runtime = runtime }, SlidePageLayout.Default);
        _ = writer.WriteList(page, output, null, 1, declaration: true, CancellationToken.None);
        summary = writer.Summarize(1, output.Length);
        return output.Length;
    }
}
