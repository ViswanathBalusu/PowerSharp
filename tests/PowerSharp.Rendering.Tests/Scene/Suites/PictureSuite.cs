// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>Pictures and picture fills (T24.25.06, TR-SCN-010): snapshots, and next to them the places that the formulas of spec 24 section 6.9 give by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-010")]
public sealed class PictureSuite
{
    private const double Tolerance = 0.01;

    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("pictures");
    }

    /// <summary>The place of the drawn part on the page and the part of the picture, both as left, top, width and height.</summary>
    [TestMethod]
    [Requirement("FR-SCN-210")]
    [Requirement("FR-SCN-211")]
    [Requirement("FR-SCN-213")]
    [DataRow("Crops", "whole", 50, 50, 200, 100, 0, 0, 1, 1)]
    [DataRow("Crops", "cropped", 300, 50, 200, 100, 0.1, 0.2, 0.6, 0.4)]
    [DataRow("Crops_Negative", "padded", 90, 62.5, 160, 50, 0, 0, 1, 1)]
    [DataRow("Crops_Negative", "both", 400, 50, 100, 100, 0, 0, 0.5, 1)]
    [DataRow("FillRectangles", "inside", 100, 50, 150, 50, 0, 0, 1, 1)]
    [DataRow("FillRectangles", "outside", 280, 30, 220, 120, 0, 0, 1, 1)]
    [DataRow("FillRectangles", "withCrop", 650, 50, 100, 100, 0.5, 0, 0.5, 1)]
    public void Picture_LiesWhereItsRectanglesPutIt(string fixture, string name, double x, double y, double width, double height, double left, double top, double partWidth, double partHeight)
    {
        using SuitePage page = SuiteRunner.Open("pictures", fixture);

        DrawnCommand image = page.Of(name).Single();

        AssertBox(x, y, width, height, image.Bounds);
        AssertBox(left, top, partWidth, partHeight, image.Image!.Crop);

        // What reaches out of the frame is cut off.
        if (name == "outside")
        {
            AssertBox(300, 50, 200, 100, image.Clips.Single());
        }
        else
        {
            Assert.IsEmpty(image.Clips);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-213")]
    public void CropOfEverything_DrawsNothing()
    {
        using SuitePage page = SuiteRunner.Open("pictures", "Crops");

        Assert.IsEmpty(page.Of("nothing"));
    }

    /// <summary>
    /// The corner of a tile and the distance to the next that looks the same. A tile is 75 points wide and high at 96 DPI and 50 at 144; mirrored tiles repeat after two. The
    /// offset of 10 and 5 points is not scaled.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-214")]
    [DataRow("default", 50, 50, 50, 50, 75, 75, ImageTileMode.Tile)]
    [DataRow("offset", 300, 50, 310, 55, 37.5, 37.5, ImageTileMode.Tile)]
    [DataRow("bottomRight", 550, 50, 712.5, 112.5, 75, 75, ImageTileMode.FlipXY)]
    [DataRow("mirroredAcross", 50, 200, 50, 200, 150, 37.5, ImageTileMode.FlipX)]
    [DataRow("withoutMode", 300, 200, 300, 200, 75, 75, ImageTileMode.Tile)]
    [DataRow("resolution", 550, 200, 550, 200, 50, 50, ImageTileMode.Tile)]
    public void Tiles_StartWhereTheyShould(string name, double x, double y, double tileX, double tileY, double periodX, double periodY, ImageTileMode mode)
    {
        using SuitePage page = SuiteRunner.Open("pictures", "Tiles");

        DrawnCommand fill = page.Of(name).Single();

        var paint = (ImagePaint)fill.Paint!;
        Assert.AreEqual(mode, paint.TileMode);
        double tileWidth = fill.Image!.PixelSize.Width * 72 / fill.Image.DpiX * paint.ScaleX;
        double tileHeight = fill.Image.PixelSize.Height * 72 / fill.Image.DpiY * paint.ScaleY;
        Assert.AreEqual(periodX, mode is ImageTileMode.FlipX or ImageTileMode.FlipXY ? 2 * tileWidth : tileWidth, Tolerance);
        Assert.AreEqual(periodY, mode is ImageTileMode.FlipXY ? 2 * tileHeight : tileHeight, Tolerance);

        // The first tile lies at the corner of the filled area.
        double across = (tileX - fill.Bounds.Left) / periodX;
        double down = (tileY - fill.Bounds.Top) / periodY;
        Assert.AreEqual(Math.Round(across), across, 1e-3);
        Assert.AreEqual(Math.Round(down), down, 1e-3);

        // The area covers the shape, and the clip leaves nothing else of it.
        RectangleF seen = fill.Clips.Count == 0 ? fill.Bounds : fill.Clips.Single();
        AssertBox(x, y, 200, 100, seen);
        Assert.IsTrue(fill.Bounds.Left <= seen.Left && fill.Bounds.Top <= seen.Top && fill.Bounds.Right >= seen.Right && fill.Bounds.Bottom >= seen.Bottom);
    }

    /// <summary>Where the top left, top right, bottom right and bottom left corner of the picture go. A flip comes before the rotation about the middle of the frame.</summary>
    [TestMethod]
    [Requirement("FR-SCN-216")]
    [DataRow("horizontal", 250, 50, 50, 50, 50, 150, 250, 150)]
    [DataRow("vertical", 300, 150, 500, 150, 500, 50, 300, 50)]
    [DataRow("both", 750, 150, 550, 150, 550, 50, 750, 50)]
    [DataRow("turned", 200, 200, 200, 400, 100, 400, 100, 200)]
    [DataRow("turnedAndFlipped", 450, 400, 450, 200, 350, 200, 350, 400)]
    public void Flips_MirrorThePicture(string name, params double[] corners)
    {
        using SuitePage page = SuiteRunner.Open("pictures", "Flips");

        Vector2[] points = page.Of(name).Single().Points;

        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(corners[2 * i], points[i].X, Tolerance, $"{i}: {points[i]}");
            Assert.AreEqual(corners[(2 * i) + 1], points[i].Y, Tolerance, $"{i}: {points[i]}");
        }
    }

    /// <summary>
    /// The line of a picture lies outside of its geometry, as in PowerPoint. The sides of the diamond are 100 × 50 ÷ √(100² + 50²) = 44.72 from its middle, so a line of
    /// 4 points whose middle is 2 further out runs through corners 46.72 ÷ 44.72 times as far away.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-210")]
    public void Geometry_ClipsThePicture()
    {
        using SuitePage page = SuiteRunner.Open("pictures", "Geometry");
        DrawnCommand[] drawn = page.Of("diamond");

        Assert.AreEqual("FillPath DrawImage StrokePath", Order(drawn));
        AssertBox(50, 50, 200, 100, drawn[0].Bounds);
        AssertBox(50, 50, 200, 100, drawn[1].Clips.Single());
        AssertBox(45.53, 47.76, 208.94, 104.47, drawn[2].Bounds);
        Assert.AreEqual((4f, "0000C0"), (drawn[2].Stroke!.Width, drawn[2].Color));
    }

    [TestMethod]
    [Requirement("FR-SCN-212")]
    public void Svg_IsDrawnWhenItIsPreferred()
    {
        using SuitePage preferred = SuiteRunner.Open("pictures", "Svg");
        DrawnCommand[] halves = preferred.Of("svg");
        Assert.AreEqual("FillPath FillPath", Order(halves));
        Assert.AreEqual(("00FF00", "0000FF"), (halves[0].Color, halves[1].Color));
        AssertBox(50, 50, 100, 100, halves[0].Bounds);
        AssertBox(150, 50, 100, 100, halves[1].Bounds);

        using SuitePage raster = SuiteRunner.Open("pictures", "Svg_NotPreferred");
        DrawnCommand image = raster.Of("svg").Single();
        Assert.AreEqual(Opcode.DrawImage, image.Opcode);
        AssertBox(50, 50, 200, 100, image.Bounds);
    }

    /// <summary>Both frames show the placeholder of RR-IMG-040, whose symbol is a quarter of the shorter side high, and the diagnostics say why.</summary>
    [TestMethod]
    [Requirement("FR-SCN-215")]
    [Requirement("FR-SCN-365")]
    public void MissingImages_ShowThePlaceholder()
    {
        using SuitePage page = SuiteRunner.Open("pictures", "Missing");

        Assert.AreEqual("PS1406 PS1405", page.Codes);
        foreach ((string name, float x) in new[] { ("damaged", 50f), ("linked", 300f) })
        {
            DrawnCommand[] drawn = page.Of(name);
            Assert.AreEqual("FillPath StrokePath FillPath", Order(drawn), name);
            AssertBox(x, 50, 200, 100, drawn[0].Bounds);
            Assert.AreEqual("F2F2F2 A6A6A6 A6A6A6", string.Join(' ', drawn.Select(static command => command.Color)), name);
            AssertBox(x + 87.5, 87.5, 25, 25, drawn[2].Bounds);
        }
    }

    private static string Order(DrawnCommand[] commands)
    {
        return string.Join(' ', commands.Select(static command => command.Opcode));
    }

    private static void AssertBox(double x, double y, double width, double height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.Left, Tolerance, $"{actual}");
        Assert.AreEqual(y, actual.Top, Tolerance, $"{actual}");
        Assert.AreEqual(width, actual.Width, Tolerance, $"{actual}");
        Assert.AreEqual(height, actual.Height, Tolerance, $"{actual}");
    }
}
