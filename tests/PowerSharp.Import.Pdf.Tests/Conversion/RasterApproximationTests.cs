// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="RasterApproximation"/> (T31.15.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RasterApproximationTests
{
    private static readonly SizeF s_slide = new(200, 100);

    private static ApproximatedMarks? Render(ListRun run, bool withRasterizer = true, int dpi = 72, long maximum = 16_000_000)
    {
        var service = new RasterApproximation(withRasterizer ? run.CreateRasterizer() : null, run.Images, run.Run.Document.Store.Guard, new PagePictureOptions(dpi, MaxPixels: maximum));
        Assert.AreEqual(withRasterizer, service.IsAvailable);
        return service.Render(run.Run.Page.Marks, ListRun.ToList, s_slide);
    }

    [TestMethod]
    [Requirement("RR-IMP-014")]
    public void Marks_AreCroppedAndTransparent()
    {
        using var run = new ListRun("/G gs 1 0 0 rg 20 10 30 40 re 60 10 10 10 re f", "/ExtGState << /G << /ca .5 >> >>");
        ApproximatedMarks marks = Render(run)!;
        Assert.AreEqual(new PdfRectangle(20, 50, 70, 90), marks.Bounds);
        Assert.AreEqual((50, 40), (marks.Picture.Width, marks.Picture.Height));

        using var image = RasterImage.Decode(new MemoryStream(marks.Picture.Data.ToArray()));
        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        byte[] inside = image.GetRowSpan(5).Slice(4 * 5, 4).ToArray();
        Assert.AreEqual("FF0000", Convert.ToHexString(inside, 0, 3));
        Assert.IsLessThanOrEqualTo(1, Math.Abs(inside[3] - 127));
        Assert.AreEqual(0, image.GetRowSpan(5)[(4 * 45) + 3]);
    }

    [TestMethod]
    public void TheCrop_FollowsWhatIsVisible()
    {
        // The clip and the edge of the slide cut the area, and the resolution sinks to the limit.
        using var run = new ListRun("190 0 50 20 re W n 0 0 500 500 re f");
        Assert.AreEqual(new PdfRectangle(190, 80, 200, 100), Render(run)!.Bounds);
        ApproximatedMarks small = Render(run, dpi: 720, maximum: 200)!;
        Assert.IsLessThanOrEqualTo(200, small.Picture.Width * small.Picture.Height);
        using var hidden = new ListRun("300 0 9 9 re f");
        Assert.IsNull(Render(hidden));
        using var transparent = new ListRun("/G gs 0 0 9 9 re f", "/ExtGState << /G << /ca 0 >> >>");
        Assert.IsNull(Render(transparent));
    }

    [TestMethod]
    [Requirement("FR-IMP-279")]
    public void WithoutARasterizer_ThereIsNoPicture()
    {
        using var run = new ListRun("0 0 9 9 re f");
        Assert.IsNull(Render(run, withRasterizer: false));
    }

    [TestMethod]
    [Requirement("FR-IMP-279")]
    [DataRow("Editable", false)]
    [DataRow("Auto", null)]
    [DataRow("Picture", true)]
    [DataRow("PictureWithText", true)]
    public void PictureModes_NeedARasterizer(string mode, bool? isNeeded)
    {
        var context = new PdfOpenContext();
        void Require()
        {
            RasterApproximation.Require(false, Enum.Parse<PdfImportMode>(mode), context.Reporter);
        }

        if (isNeeded is null)
        {
            _ = Assert.ThrowsExactly<FeatureNotSupportedException>(Require);
        }
        else if (isNeeded.Value)
        {
            FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(Require);
            StringAssert.Contains(exception.Message, "rasterizer", StringComparison.Ordinal);
        }
        else
        {
            Require();
        }

        using var run = new ListRun("");
        RasterApproximation.Require(true, PdfImportMode.Picture, context.Reporter);
    }
}
