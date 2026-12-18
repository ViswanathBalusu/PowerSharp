// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// Strokes thinner than one device pixel (T25.02.03, FR-RAS-112): outlined one device pixel wide, with the alpha of the paint multiplied
/// by the device width, width × √|det M|, as an 8-bit factor. Expected values are worked out from the geometry of the one-pixel band and
/// from round(device width × 255) with halves rounded up, then div255 of the compositor: round(a × b ÷ 255).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-112")]
public sealed class ThinStrokeTests
{
    private static Path Line(params Vector2[] points)
    {
        return StrokeSurface.Line(points);
    }

    // round(a * b / 255), the product of two 8-bit values in the compositor.
    private static int Product(int a, int b)
    {
        return (int)Math.Floor((a * b / 255.0) + 0.5);
    }

    // ------------------------------------------------------------------ policy

    [TestMethod]
    public void TheDeviceWidthIsTheWidthTimesTheGeometricMeanOfTheAxisScales()
    {
        Assert.AreEqual(0.5, ThinStrokePolicy.DeviceWidth(0.5f, Matrix3x2.Identity), 1e-12);
        Assert.AreEqual(2.0, ThinStrokePolicy.DeviceWidth(0.5f, Matrix3x2.CreateScale(4f)), 1e-12);

        // diag(0.5, 2) has det 1: the device width is the width, whatever the axis.
        Assert.AreEqual(0.8, ThinStrokePolicy.DeviceWidth(0.8f, Matrix3x2.CreateScale(0.5f, 2f)), 1e-6);

        // A rotation and a translation do not change it; diag(2, 8) has sqrt(det) = 4.
        Matrix3x2 rotated = Matrix3x2.CreateScale(2f, 8f) * Matrix3x2.CreateRotation(0.7f) * Matrix3x2.CreateTranslation(13f, -4f);
        Assert.AreEqual(0.4, ThinStrokePolicy.DeviceWidth(0.1f, rotated), 1e-6);
    }

    [TestMethod]
    public void AStrokeIsThinAboveZeroAndBelowOneDevicePixel()
    {
        Assert.IsFalse(ThinStrokePolicy.IsThin(1f, Matrix3x2.Identity, out float width, out byte factor), "exactly one pixel");
        Assert.AreEqual(1f, width);
        Assert.AreEqual(255, factor);
        Assert.IsFalse(ThinStrokePolicy.IsThin(0f, Matrix3x2.Identity, out _, out _), "a hairline");
        Assert.IsFalse(ThinStrokePolicy.IsThin(0.25f, Matrix3x2.CreateScale(4f), out _, out _), "one pixel under a 4x scale");

        Assert.IsTrue(ThinStrokePolicy.IsThin(0.5f, Matrix3x2.Identity, out width, out factor));
        Assert.AreEqual(1f, width);
        Assert.AreEqual(128, factor, "127.5 rounds half up");

        Assert.IsTrue(ThinStrokePolicy.IsThin(0.1f, Matrix3x2.CreateScale(4f), out width, out factor));
        Assert.AreEqual(0.25f, width, "one device pixel in user space");
        Assert.AreEqual(102, factor, "0.4 x 255 = 102");

        Assert.IsTrue(ThinStrokePolicy.IsThin(0.999f, Matrix3x2.Identity, out _, out factor));
        Assert.AreEqual(255, factor, "254.745 rounds to 255");
    }

    // ------------------------------------------------------------------ pixels

    [TestMethod]
    public void AHalfPixelLine_HasHalfTheCoverageOfAOnePixelLine()
    {
        Path path = Line(new Vector2(20f, 50f), new Vector2(80f, 50f));
        using var full = new StrokeSurface();
        using var half = new StrokeSurface();

        full.Draw(StrokeSurface.Page(path, new StrokeStyle(1f)));
        half.Draw(StrokeSurface.Page(path, new StrokeStyle(0.5f)));

        // Both are the band [20, 80] x [49.5, 50.5]; the thin one is painted with alpha round(0.5 x 255) = 128.
        for (int x = 20; x < 80; x++)
        {
            Assert.AreEqual(255, full.ColumnSum(x), 2, $"column {x}");
            Assert.AreEqual(full.ColumnSum(x) / 2.0, half.ColumnSum(x), 1.0, $"column {x}");
            Assert.AreEqual(Product(full.Alpha(x, 49), 128), half.Alpha(x, 49), $"{x},49");
        }

        Assert.AreEqual(full.TotalCoverage() / 2.0, half.TotalCoverage(), 60.0 / 255.0);
    }

    [TestMethod]
    public void TheSwitchIsAtExactlyOneDevicePixel()
    {
        // A vertical line under diag(4, 0.25), whose det is 1: x = 10.125 maps to 40.5, so a pen of user width 1 is the device band
        // [38.5, 42.5], and pixel (40, 50) lies inside it. At width 1 (device width 1.0) the stroke is drawn as it is, at full alpha;
        // just below, it is outlined with width 1 and painted with alpha round(0.99 x 255) = 252.
        var transform = Matrix3x2.CreateScale(4f, 0.25f);
        Path path = Line(new Vector2(10.125f, 100f), new Vector2(10.125f, 300f));
        using var atOne = new StrokeSurface();
        using var below = new StrokeSurface();
        using var above = new StrokeSurface();

        atOne.Draw(StrokeSurface.Page(path, new StrokeStyle(1f), transform));
        below.Draw(StrokeSurface.Page(path, new StrokeStyle(0.99f), transform));
        above.Draw(StrokeSurface.Page(path, new StrokeStyle(1.01f), transform));

        Assert.AreEqual(255, atOne.Alpha(40, 50));
        Assert.AreEqual(252, below.Alpha(40, 50));
        Assert.AreEqual(255, above.Alpha(40, 50));
        Assert.AreEqual(Product(atOne.Alpha(38, 50), 252), below.Alpha(38, 50), "the thin stroke has the same band");
    }

    [TestMethod]
    public void TheDeviceWidthIsTheGeometricMeanUnderAnAnisotropicScale()
    {
        using var surface = new StrokeSurface();

        // Under diag(0.5, 2) a horizontal line of width 0.8 is 1.6 pixels tall, but its device width is 0.8 x sqrt(0.5 x 2) = 0.8: it is
        // thin, outlined with user width 1 (2 pixels tall here) and painted with alpha round(0.8 x 255) = 204. The user line y = 25.25
        // maps to y = 50.5, so the band is [49.5, 51.5]: row 50 full, rows 49 and 51 half.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(40f, 25.25f), new Vector2(160f, 25.25f)), new StrokeStyle(0.8f), Matrix3x2.CreateScale(0.5f, 2f)));

        for (int x = 20; x < 80; x++)
        {
            Assert.AreEqual(204, surface.Alpha(x, 50), $"{x},50");
            Assert.AreEqual(Product(204, 128), surface.Alpha(x, 49), 1, $"{x},49");
            Assert.AreEqual(Product(204, 128), surface.Alpha(x, 51), 1, $"{x},51");
            Assert.AreEqual(0, surface.Alpha(x, 48), $"{x},48");
            Assert.AreEqual(0, surface.Alpha(x, 52), $"{x},52");
        }
    }

    [TestMethod]
    public void AThinStrokeKeepsItsSquareCaps()
    {
        Path path = Line(new Vector2(20f, 50.5f), new Vector2(80f, 50.5f));
        using var square = new StrokeSurface();
        using var flat = new StrokeSurface();

        square.Draw(StrokeSurface.Page(path, new StrokeStyle(0.5f, StrokeCap.Square)));
        flat.Draw(StrokeSurface.Page(path, new StrokeStyle(0.5f, StrokeCap.Flat)));

        // The one-pixel outline is the band [20, 80] x [50, 51]; square caps extend it by half its width, 0.5 pixel, at both ends, so
        // pixels 19 and 80 of row 50 are half covered: round(round(127.5) x 128 / 255) = 64.
        Assert.AreEqual(128, square.Alpha(50, 50));
        Assert.AreEqual(Product(128, 128), square.Alpha(19, 50), 1);
        Assert.AreEqual(Product(128, 128), square.Alpha(80, 50), 1);
        Assert.AreEqual(0, square.Alpha(18, 50));
        Assert.AreEqual(0, square.Alpha(81, 50));

        Assert.AreEqual(128, flat.Alpha(50, 50));
        Assert.AreEqual(0, flat.Alpha(19, 50));
        Assert.AreEqual(0, flat.Alpha(80, 50));
    }

    [TestMethod]
    public void AThinStrokeKeepsItsDashes()
    {
        using var surface = new StrokeSurface();

        // Dashes of 10 on 10 from x = 20: [20, 30], [40, 50], [60, 70], each one pixel tall in row 50 at alpha 128.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50.5f), new Vector2(80f, 50.5f)), new StrokeStyle(0.5f, dashArray: [10f, 10f])));

        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            bool inDash = x is (>= 20 and < 30) or (>= 40 and < 50) or (>= 60 and < 70);
            Assert.AreEqual(inDash ? 128 : 0, surface.ColumnSum(x), $"{x}");
        }
    }

    [TestMethod]
    public void AThinStrokeUnderAScale_IsTheSameAsTheSameDeviceWidthUnscaled()
    {
        using var scaled = new StrokeSurface();
        using var plain = new StrokeSurface();

        // Width 2 under a 0.25 scale is a device width of 0.5, like width 0.5 unscaled.
        scaled.Draw(StrokeSurface.Page(Line(new Vector2(80f, 202f), new Vector2(320f, 202f)), new StrokeStyle(2f), Matrix3x2.CreateScale(0.25f)));
        plain.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50.5f), new Vector2(80f, 50.5f)), new StrokeStyle(0.5f)));

        for (int y = 45; y < 56; y++)
        {
            for (int x = 15; x < 86; x++)
            {
                Assert.AreEqual(plain.Alpha(x, y), scaled.Alpha(x, y), 1, $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AStrokeWhoseFactorRoundsToZeroDrawsNothing()
    {
        using var surface = new StrokeSurface();

        // round(0.001 x 255) = round(0.255) = 0.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50f), new Vector2(80f, 50f)), new StrokeStyle(0.001f)));

        Assert.AreEqual(0.0, surface.TotalCoverage());
    }
}
