// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-171")]
[Requirement("FR-RAS-178")]
public sealed class ImageSourceTests
{
    private static ResourceBudget Budget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    // A 40 x 20 image drawn once per scale into a 200 x 200 page.
    private static DisplayList Draws(RectangleF source, params (float Width, float Height)[] sizes)
    {
        return ImageTestSupport.Page(200, b =>
        {
            ImageId id = b.AddImage(ImageTestSupport.Raster(40, 20));
            foreach ((float width, float height) in sizes)
            {
                b.DrawImage(id, Matrix3x2.CreateScale(width, height), source);
            }
        });
    }

    [TestMethod]
    [DataRow(40f, 20f, 1f, 40, 20)]
    [DataRow(10f, 5f, 1f, 10, 5)]
    [DataRow(160f, 80f, 1f, 40, 20)]
    [DataRow(10f, 5f, 0.5f, 20, 5)]
    public void TheTargetSizeIsTheDeviceSizeOverTheVisibleFraction_CappedByTheImage(float width, float height, float fraction, int targetWidth, int targetHeight)
    {
        using ResourceBudget budget = Budget();
        var materializer = new FakeImageMaterializer(budget.Buffers);
        ImageTestSupport.Render(Draws(new RectangleF(0f, 0f, fraction, 1f), (width, height)), 200, materializer);
        Assert.AreEqual(new Size2I(targetWidth, targetHeight), materializer.Requests.Single().TargetPixelSize);
    }

    [TestMethod]
    public void DrawsInOneBucketMaterializeOnce_AndTheBuffersAreReleasedWithThePage()
    {
        using ResourceBudget budget = Budget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        var materializer = new KeepingMaterializer(fake);
        DisplayList page = Draws(ImageTestSupport.Whole, (10f, 5f), (11f, 6f), (40f, 20f));
        ImageTestSupport.Render(page, 200, materializer);
        Assert.AreEqual(2, fake.CallCount);
        Assert.IsTrue(materializer.Results.All(r => r.IsDisposed));

        // The next page materializes again.
        ImageTestSupport.Render(page, 200, materializer);
        Assert.AreEqual(4, fake.CallCount);
    }

    [TestMethod]
    public void AFailedMaterialization_DrawsThePlaceholderAndReportsPs2504Once()
    {
        using ResourceBudget budget = Budget();
        var materializer = new FakeImageMaterializer(budget.Buffers) { OnMaterialize = (_, _) => throw new InvalidOperationException("broken") };
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ImageTestSupport.Page(48, b =>
        {
            ImageId id = b.AddImage(ImageTestSupport.Raster(40, 40));
            var matrix = new Matrix3x2(40f, 0f, 0f, 40f, 4f, 4f);
            b.DrawImage(id, matrix, ImageTestSupport.Whole);
            b.DrawImage(id, matrix, ImageTestSupport.Whole);
        });
        byte[] pixels = ImageTestSupport.Render(page, 48, materializer, sink);

        Assert.AreEqual(1, materializer.CallCount);
        Assert.AreEqual((0, 0, 0, 0), ImageTestSupport.Pixel(pixels, 48, 2, 2));
        Assert.AreEqual((0xA6, 0xA6, 0xA6, 255), ImageTestSupport.Pixel(pixels, 48, 4, 12), "border");
        Assert.AreEqual((0xF2, 0xF2, 0xF2, 255), ImageTestSupport.Pixel(pixels, 48, 5, 12), "fill inside the border");
        Assert.AreEqual((0xA6, 0xA6, 0xA6, 255), ImageTestSupport.Pixel(pixels, 48, 19, 24), "left side of the icon, 10 pixels wide from 19");
        Assert.AreEqual((0xF2, 0xF2, 0xF2, 255), ImageTestSupport.Pixel(pixels, 48, 17, 24), "outside the icon");
        Diagnostic diagnostic = sink.Diagnostics.Single(d => d.Code.ToString() == "PS2504");
        Assert.IsTrue(diagnostic.Arguments.Any(a => a.Key == "image" && a.Value == "0"));
    }

    [TestMethod]
    public void CancellationPropagates()
    {
        using ResourceBudget budget = Budget();
        using var cancellation = new CancellationTokenSource();
        var materializer = new FakeImageMaterializer(budget.Buffers) { OnMaterialize = (_, _) => cancellation.Cancel() };
        DisplayList page = Draws(ImageTestSupport.Whole, (10f, 5f));
        Assert.Throws<OperationCanceledException>(() => ImageTestSupport.Render(page, 200, materializer, cancellation: cancellation.Token));
    }
}
