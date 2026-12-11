// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

// The images are small grids with colors that are linear in the pixel index, so that the expected bilinear values are the closed form
// of a ramp between pixel centers (a pixel (i, j) of the 4 x 2 grid has red 40 i, green 100 j and blue 50, premultiplied and opaque).
// With 72 dots per inch and a scale of 10 a pixel is 10 x 10 units of tiling space and its center is at (10 i + 5, 10 j + 5).
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-033")]
[Requirement("FR-DLS-036")]
public sealed class PatternImageEvaluatorTests
{
    private const double Tolerance = 1e-6;

    private static readonly RectangleF s_box = new(0f, 0f, 100f, 100f);

    // ---- Natural size and materialized size ----

    [TestMethod]
    public void NaturalSize_IsThePixelSizeAtTheImageResolutionAfterTheCrop()
    {
        Assert.AreEqual(new SizeF(4f, 2f), ImagePaintEvaluator.GetNaturalSize(Raster(4, 2, 72f)));
        Assert.AreEqual(new SizeF(3f, 1.5f), ImagePaintEvaluator.GetNaturalSize(Raster(4, 2, 0f)));
        Assert.AreEqual(new SizeF(2f, 1f), ImagePaintEvaluator.GetNaturalSize(Raster(4, 2, 144f)));
        Assert.AreEqual(new SizeF(2f, 2f), ImagePaintEvaluator.GetNaturalSize(Raster(4, 2, 72f, new RectangleF(0f, 0f, 0.5f, 1f))));

        var vector = ImageResource.CreateVector(BlobId.Compute("v"u8), ImageFormat.Svg, new SubListId(0), new SizeF(100f, 50f), new RectangleF(0f, 0f, 0.5f, 0.5f));
        Assert.AreEqual(new SizeF(50f, 25f), ImagePaintEvaluator.GetNaturalSize(vector));
    }

    [TestMethod]
    public void MaterializedSize_IsTheCroppedPixelSizeRoundedToWholePixels()
    {
        Assert.AreEqual(new Size2I(4, 2), ImagePaintEvaluator.GetMaterializedSize(Raster(4, 2, 72f)));
        Assert.AreEqual(new Size2I(3, 2), ImagePaintEvaluator.GetMaterializedSize(Raster(5, 2, 72f, new RectangleF(0f, 0f, 0.5f, 1f))));
        Assert.AreEqual(new Size2I(1, 1), ImagePaintEvaluator.GetMaterializedSize(Raster(5, 2, 72f, new RectangleF(0f, 0f, 0.01f, 0.01f))));
        Assert.AreEqual(new Size2I(32768, 1), ImagePaintEvaluator.GetMaterializedSize(Raster(5, 2, 72f, new RectangleF(0f, 0f, 1e9f, 0.01f))));

        var vector = ImageResource.CreateVector(BlobId.Compute("v"u8), ImageFormat.Emf, new SubListId(0), new SizeF(100f, 50f));
        Assert.AreEqual(new Size2I(100, 50), ImagePaintEvaluator.GetMaterializedSize(vector));
    }

    [TestMethod]
    public void Constructor_RequestsTheMaterializedSizeOnceAndPassesTheResource()
    {
        using ResourceBudget budget = CreateBudget();
        ImageResource image = Raster(4, 2, 72f);
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);

        using var evaluator = new ImagePaintEvaluator(TilePaint(ImageTileMode.Tile), image, materializer, s_box);
        _ = evaluator.Evaluate(new PointF(5f, 5f));
        _ = evaluator.Evaluate(new PointF(15f, 5f));

        Assert.AreEqual(1, materializer.CallCount);
        Assert.AreEqual(new Size2I(4, 2), materializer.LastRequestedSize);
        Assert.AreSame(image, materializer.LastImage);
    }

    [TestMethod]
    public void Constructor_AcceptsAnExplicitMaterializedSize()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);

        using var evaluator = new ImagePaintEvaluator(TilePaint(ImageTileMode.Tile), Raster(4, 2, 72f), materializer, s_box, materializedSize: new Size2I(64, 32));

        Assert.AreEqual(new Size2I(64, 32), materializer.LastRequestedSize);
    }

    // ---- Nearest ----

    [TestMethod]
    public void Nearest_ReturnsThePixelThatHoldsThePoint_InEveryTile()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Nearest);

        for (int tileX = -1; tileX <= 2; tileX++)
        {
            for (int tileY = -1; tileY <= 2; tileY++)
            {
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        // Anywhere inside the pixel square gives the pixel, not only the center.
                        float x = (tileX * 40f) + (i * 10f) + 1f;
                        float y = (tileY * 20f) + (j * 10f) + 9f;

                        AssertRamp(i, j, evaluator.Evaluate(new PointF(x, y)), $"tile ({tileX}, {tileY}), pixel ({i}, {j})");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Nearest_PixelEdgesBelongToThePixelThatTheyStart()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Nearest);

        AssertRamp(1, 1, evaluator.Evaluate(new PointF(10f, 10f)));
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(9.999f, 9.999f)));
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(40f, 20f)));
    }

    // ---- Bilinear ----

    [TestMethod]
    public void Bilinear_AtAPixelCenterIsThePixel()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Bilinear);

        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                AssertRamp(i, j, evaluator.Evaluate(new PointF((i * 10f) + 5f, (j * 10f) + 5f)), $"pixel ({i}, {j})");
            }
        }
    }

    [TestMethod]
    public void Bilinear_BetweenPixelCentersFollowsTheRamp()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Bilinear);

        // Red is 40 (x - 5) / 10 between x = 5 and x = 35, green is 100 (y - 5) / 10 between y = 5 and y = 15, in 255ths.
        AssertColor(10.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(7.5f, 5f)));
        AssertColor(28.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(12f, 5f)));
        AssertColor(60.0 / 255.0, 50.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(20f, 10f)));
        AssertColor(100.0 / 255.0, 25.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(30f, 7.5f)));
    }

    [TestMethod]
    public void Bilinear_WithModeNone_KeepsTheEdgePixelUpToTheEdgeOfTheImage()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.None), ImageInterpolation.Bilinear);

        // Half a pixel in from the edge the neighbour is clamped to the edge pixel itself, so there is no fade to transparent.
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(0f, 0f)));
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(2f, 3f)));
        AssertRamp(3, 1, evaluator.Evaluate(new PointF(39.999f, 19.999f)));
        AssertColor(0.0, 100.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(0f, 15f)));
    }

    [TestMethod]
    public void Bilinear_WithModeTile_IsContinuousAcrossTheSeamByWrapping()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Bilinear);

        // At the seam the neighbours are pixel 3 (red 120) and pixel 0 (red 0) of the same image: the middle is 60.
        ColorF left = evaluator.Evaluate(new PointF(39.9999f, 5f));
        ColorF right = evaluator.Evaluate(new PointF(40.0001f, 5f));
        ColorF seam = evaluator.Evaluate(new PointF(40f, 5f));

        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, seam);
        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, left, 1e-3);
        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, right, 1e-3);

        // The same holds vertically: pixel row 1 (green 100) and row 0 (green 0).
        AssertColor(0.0, 50.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(5f, 20f)));
        AssertColor(0.0, 50.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(5f, -20f)));
    }

    [TestMethod]
    public void Bilinear_WithFlipX_MeetsTheMirroredNeighbourAsItself()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.FlipX), ImageInterpolation.Bilinear);

        // Tile 1 is mirrored, so across the seam at x = 40 the neighbour of pixel 3 is pixel 3 again: red stays 120 on both sides.
        AssertColor(120.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(40f, 5f)));
        AssertColor(120.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(39.9999f, 5f)), 1e-3);
        AssertColor(120.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(40.0001f, 5f)), 1e-3);

        // The seam at x = 80 is the other way round: both sides show pixel 0 (red 0).
        AssertColor(0.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(80f, 5f)));

        // The rows are not flipped by FlipX, so the vertical seam still wraps from row 1 to row 0.
        AssertColor(0.0, 50.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(5f, 20f)));
    }

    [TestMethod]
    public void Bilinear_WithFlipY_MeetsTheMirroredNeighbourAsItself()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.FlipY), ImageInterpolation.Bilinear);

        // The seam at y = 20 joins row 1 with its mirror, row 1 again: green stays 100.
        AssertColor(0.0, 100.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(5f, 20f)));

        // The columns are not flipped by FlipY, so the horizontal seam wraps from pixel 3 to pixel 0.
        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(40f, 5f)));
    }

    // ---- Flip modes show the picture mirrored ----

    [TestMethod]
    public void FlipModes_ShowTheMirroredPictureOnOddTiles_AtIndexesMinusOneToTwo()
    {
        using ResourceBudget budget = CreateBudget();
        foreach (ImageTileMode mode in new[] { ImageTileMode.Tile, ImageTileMode.FlipX, ImageTileMode.FlipY, ImageTileMode.FlipXY })
        {
            using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(mode), ImageInterpolation.Nearest);
            for (int column = -1; column <= 2; column++)
            {
                for (int row = -1; row <= 2; row++)
                {
                    bool mirrorX = (mode is ImageTileMode.FlipX or ImageTileMode.FlipXY) && Math.Abs(column) % 2 == 1;
                    bool mirrorY = (mode is ImageTileMode.FlipY or ImageTileMode.FlipXY) && Math.Abs(row) % 2 == 1;

                    // The pixel at column 1 and row 0 of the picture, probed in tile (column, row) at its place or mirrored.
                    float x = (column * 40f) + (mirrorX ? 25f : 15f);
                    float y = (row * 20f) + (mirrorY ? 15f : 5f);

                    AssertRamp(1, 0, evaluator.Evaluate(new PointF(x, y)), $"{mode}, tile ({column}, {row})");
                }
            }
        }
    }

    // ---- Mode none, alignment, scale ----

    [TestMethod]
    public void ModeNone_PaintsOnlyTheImageRectangle()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.None), ImageInterpolation.Bilinear);

        AssertRamp(0, 0, evaluator.Evaluate(new PointF(5f, 5f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(40f, 5f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(-0.001f, 5f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(5f, 20f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(5f, -0.001f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(500f, 500f)));
    }

    [TestMethod]
    public void Alignment_PlacesTheImageInTheFillBox()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.None, ImageAlignment.BottomRight), ImageInterpolation.Nearest);

        // The 40 x 20 tile sits against the bottom-right corner of the 100 x 100 box: it starts at (60, 80).
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(61f, 81f)));
        AssertRamp(3, 1, evaluator.Evaluate(new PointF(99f, 99f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(59f, 90f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(5f, 5f)));
    }

    [TestMethod]
    public void Alignment_CenterOfARepeatingFill_ShiftsThePhase()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile, ImageAlignment.Center), ImageInterpolation.Nearest);

        // Centered, the tile starts at (30, 40); the grid has columns at ..., -10, 30, 70, ... and rows at ..., 20, 40, 60, ....
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(31f, 41f)));
        AssertRamp(3, 0, evaluator.Evaluate(new PointF(25f, 41f)));
        AssertRamp(0, 1, evaluator.Evaluate(new PointF(31f, 35f)));
    }

    [TestMethod]
    public void Scale_ChangesTheTileSizeAndNotThePixels()
    {
        using ResourceBudget budget = CreateBudget();
        var paint = new ImagePaint(new ImageId(0), ImageTileMode.Tile, ImageAlignment.TopLeft, 20f, 5f);
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, paint, ImageInterpolation.Nearest);

        // 4 x 2 pixels at 20 x 5: a pixel is 20 wide and 5 high, the tile 80 x 10.
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(19f, 4f)));
        AssertRamp(1, 1, evaluator.Evaluate(new PointF(21f, 6f)));
        AssertRamp(3, 1, evaluator.Evaluate(new PointF(79f, 9f)));
        AssertRamp(0, 0, evaluator.Evaluate(new PointF(80.5f, 10.5f)));
    }

    // ---- Transform ----

    [TestMethod]
    public void Transform_MapsTilingSpaceToTheSpaceOfTheCommand()
    {
        using ResourceBudget budget = CreateBudget();
        var translated = new ImagePaint(new ImageId(0), ImageTileMode.None, ImageAlignment.TopLeft, 10f, 10f, Matrix3x2.CreateTranslation(100f, 50f));
        using ImagePaintEvaluator translatedEvaluator = CreateEvaluator(budget, translated, ImageInterpolation.Nearest);

        AssertRamp(0, 0, translatedEvaluator.Evaluate(new PointF(105f, 55f)));
        AssertRamp(2, 1, translatedEvaluator.Evaluate(new PointF(125f, 65f)));
        Assert.AreEqual(default, translatedEvaluator.Evaluate(new PointF(5f, 5f)));

        // A quarter turn: tiling (x, y) is (-y, x) in the command, so tiling (25, 5) is command (-5, 25).
        var turned = new ImagePaint(new ImageId(0), ImageTileMode.None, ImageAlignment.TopLeft, 10f, 10f, new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        using ImagePaintEvaluator turnedEvaluator = CreateEvaluator(budget, turned, ImageInterpolation.Nearest);

        AssertRamp(2, 0, turnedEvaluator.Evaluate(new PointF(-5f, 25f)));
        AssertRamp(0, 1, turnedEvaluator.Evaluate(new PointF(-15f, 5f)));
    }

    [TestMethod]
    public void Transform_ThatCannotBeInverted_DrawsNothing()
    {
        using ResourceBudget budget = CreateBudget();
        var singular = new ImagePaint(new ImageId(0), ImageTileMode.Tile, ImageAlignment.TopLeft, 10f, 10f, new Matrix3x2(1f, 0f, 1f, 0f, 0f, 0f));
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, singular, ImageInterpolation.Bilinear);

        Assert.AreEqual(default, evaluator.Evaluate(new PointF(5f, 5f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(15f, 0f)));
    }

    [TestMethod]
    public void NonFinitePoints_DrawNothing()
    {
        using ResourceBudget budget = CreateBudget();
        using ImagePaintEvaluator evaluator = CreateEvaluator(budget, TilePaint(ImageTileMode.Tile), ImageInterpolation.Bilinear);

        Assert.AreEqual(default, evaluator.Evaluate(new PointF(float.NaN, 5f)));
        Assert.AreEqual(default, evaluator.Evaluate(new PointF(5f, float.PositiveInfinity)));
    }

    // ---- Alpha ----

    [TestMethod]
    public void Pixels_ArePremultipliedAndTheResultIsStraight()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 2, 1, (i, _) => i == 0 ? new Px(64, 32, 0, 128) : new Px(0, 0, 0, 0));
        var paint = new ImagePaint(new ImageId(0), ImageTileMode.None, ImageAlignment.TopLeft, 10f, 10f);

        using var nearest = new ImagePaintEvaluator(paint, Raster(2, 1, 72f), materializer, s_box, ImageInterpolation.Nearest);
        using var bilinear = new ImagePaintEvaluator(paint, Raster(2, 1, 72f), materializer, s_box, ImageInterpolation.Bilinear);

        // Straight color: premultiplied value over alpha. The fully transparent pixel has no color.
        AssertColor(0.5, 0.25, 0.0, 128.0 / 255.0, nearest.Evaluate(new PointF(5f, 5f)));
        Assert.AreEqual(default, nearest.Evaluate(new PointF(15f, 5f)));

        // Halfway to the transparent pixel the coverage halves and the color is not darkened.
        AssertColor(0.5, 0.25, 0.0, 64.0 / 255.0, bilinear.Evaluate(new PointF(10f, 5f)));

        PremultipliedColorF premultiplied = bilinear.EvaluatePremultiplied(new PointF(10f, 5f));
        Assert.AreEqual(32.0 / 255.0, premultiplied.R, Tolerance);
        Assert.AreEqual(16.0 / 255.0, premultiplied.G, Tolerance);
        Assert.AreEqual(64.0 / 255.0, premultiplied.A, Tolerance);
    }

    [TestMethod]
    public void Pixels_WithRoundingBeyondAlpha_AreClampedToOne()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 1, 1, (_, _) => new Px(130, 20, 0, 128));
        var paint = new ImagePaint(new ImageId(0), ImageTileMode.None, ImageAlignment.TopLeft, 10f, 10f);

        using var evaluator = new ImagePaintEvaluator(paint, Raster(1, 1, 72f), materializer, s_box, ImageInterpolation.Nearest);

        ColorF color = evaluator.Evaluate(new PointF(5f, 5f));
        Assert.AreEqual(1f, color.R);
        Assert.AreEqual(20.0 / 128.0, color.G, Tolerance);
    }

    // ---- The size that the materializer returns ----

    [TestMethod]
    public void Result_DoesNotDependOnTheSizeThatTheMaterializerReturns()
    {
        using ResourceBudget budget = CreateBudget();
        var same = new GridMaterializer(budget, 4, 2, RampPixel);
        var doubled = new GridMaterializer(budget, 8, 4, (i, j) => RampPixel(i / 2, j / 2));
        ImagePaint paint = TilePaint(ImageTileMode.FlipXY);

        using var small = new ImagePaintEvaluator(paint, Raster(4, 2, 72f), same, s_box, ImageInterpolation.Nearest);
        using var large = new ImagePaintEvaluator(paint, Raster(4, 2, 72f), doubled, s_box, ImageInterpolation.Nearest);

        for (float x = -45f; x < 90f; x += 7.3f)
        {
            for (float y = -25f; y < 50f; y += 3.1f)
            {
                Assert.AreEqual(small.Evaluate(new PointF(x, y)), large.Evaluate(new PointF(x, y)), $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    public void Stride_PaddingIsNotRead()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        using var evaluator = new ImagePaintEvaluator(TilePaint(ImageTileMode.Tile), Raster(4, 2, 72f), materializer, s_box, ImageInterpolation.Bilinear);

        // The padding of the rows of the fake is 0xFF; a read of it would show up as white or a changed alpha at the right edge.
        AssertRamp(3, 1, evaluator.Evaluate(new PointF(35f, 15f)));
        AssertColor(84.0 / 255.0, 100.0 / 255.0, 50.0 / 255.0, 1.0, evaluator.Evaluate(new PointF(38f, 15f)));
    }

    // ---- Lifetime and validation ----

    [TestMethod]
    public void Dispose_ReturnsThePixelsAndLaterEvaluationThrows()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        var evaluator = new ImagePaintEvaluator(TilePaint(ImageTileMode.Tile), Raster(4, 2, 72f), materializer, s_box);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        evaluator.Dispose();
        evaluator.Dispose();

        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => evaluator.Evaluate(new PointF(5f, 5f)));
    }

    [TestMethod]
    public void Constructor_RejectsInvalidArguments()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        ImageResource image = Raster(4, 2, 72f);
        ImagePaint paint = TilePaint(ImageTileMode.Tile);

        Assert.ThrowsExactly<ArgumentNullException>(() => new ImagePaintEvaluator(null!, image, materializer, s_box));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImagePaintEvaluator(paint, null!, materializer, s_box));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImagePaintEvaluator(paint, image, null!, s_box));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImagePaintEvaluator(paint, image, materializer, s_box, ImageInterpolation.Bicubic));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImagePaintEvaluator(paint, image, materializer, s_box, ImageInterpolation.HighQuality));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImagePaintEvaluator(paint, image, materializer, new RectangleF(float.NaN, 0f, 1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImagePaintEvaluator(paint, image, materializer, s_box, materializedSize: default(Size2I)));
        Assert.AreEqual(0, materializer.CallCount, "A rejected argument must not reach the materializer.");
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    // ---- Pattern evaluator ----

    [TestMethod]
    public void Pattern_AsksTheSourceForThePositionWithinTheTileInTileSpace()
    {
        var source = new RecordingTileSource();
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateTranslation(100f, 50f));

        ColorF color = PatternEvaluator.Evaluate(paint, new PointF(103f, 57f), source);

        Assert.AreEqual(1, source.Calls.Count);
        Assert.AreEqual(3.0, source.Calls[0].X, Tolerance);
        Assert.AreEqual(7.0, source.Calls[0].Y, Tolerance);
        Assert.AreSame(paint, source.Calls[0].Pattern);
        Assert.AreEqual(new ColorF(3f / 8f, 7f / 8f, 0f, 1f), color);
    }

    [TestMethod]
    public void Pattern_RepeatsTheTileInEveryDirectionWithoutMirroring()
    {
        var source = new RecordingTileSource();
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateTranslation(100f, 50f));

        // Tiles (1, 0), (-1, 0), (0, -1) and (2, 3): the position within the tile is the same picture position every time.
        _ = PatternEvaluator.Evaluate(paint, new PointF(111f, 51f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(99f, 51f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(103f, 49f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(119f, 75f), source);

        AssertCall(source.Calls[0], 3.0, 1.0);
        AssertCall(source.Calls[1], 7.0, 1.0);
        AssertCall(source.Calls[2], 3.0, 7.0);
        AssertCall(source.Calls[3], 3.0, 1.0);
    }

    [TestMethod]
    public void Pattern_WithAnOffsetTileRectangle_GivesPositionsInsideThatRectangle()
    {
        var source = new RecordingTileSource();
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(5f, -3f, 8f, 4f));

        _ = PatternEvaluator.Evaluate(paint, new PointF(6f, -2f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(14f, 2.5f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(4f, -4f), source);

        AssertCall(source.Calls[0], 6.0, -2.0);
        AssertCall(source.Calls[1], 6.0, -1.5);
        AssertCall(source.Calls[2], 12.0, 0.0);
    }

    [TestMethod]
    public void Pattern_AppliesTheInverseOfAScalingTransform()
    {
        var source = new RecordingTileSource();

        // The transform doubles tile space: the tile is 16 x 16 in the command.
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateScale(2f));
        _ = PatternEvaluator.Evaluate(paint, new PointF(20f, 6f), source);
        _ = PatternEvaluator.Evaluate(paint, new PointF(-2f, 0f), source);

        AssertCall(source.Calls[0], 2.0, 3.0);
        AssertCall(source.Calls[1], 7.0, 0.0);
    }

    [TestMethod]
    public void Pattern_WithATransformThatCannotBeInvertedOrAPointThatIsNotFinite_DrawsNothingWithoutAskingTheSource()
    {
        var source = new RecordingTileSource();
        var singular = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f), new Matrix3x2(1f, 0f, 1f, 0f, 0f, 0f));
        var plain = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f));

        Assert.AreEqual(default, PatternEvaluator.Evaluate(singular, new PointF(3f, 3f), source));
        Assert.AreEqual(default, PatternEvaluator.Evaluate(plain, new PointF(float.NaN, 3f), source));
        Assert.AreEqual(default, PatternEvaluator.Evaluate(plain, new PointF(3f, float.NegativeInfinity), source));
        Assert.IsEmpty(source.Calls);
    }

    [TestMethod]
    public void Pattern_RejectsNullArguments()
    {
        var paint = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f));

        Assert.ThrowsExactly<ArgumentNullException>(() => PatternEvaluator.Evaluate(null!, default, new RecordingTileSource()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PatternEvaluator.Evaluate(paint, default, null!));
    }

    // ---- Image tile source ----

    [TestMethod]
    public void ImageTileSource_StretchesTheImageOverTheTileRectangle()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        var images = ResourceTable.Create<ImageId, ImageResource>([Raster(4, 2, 72f)]);
        using var source = new ImageTileSource(images, materializer, ImageInterpolation.Nearest);
        var paint = PatternPaint.FromImage(new ImageId(0), new RectangleF(10f, 20f, 8f, 4f), Matrix3x2.CreateTranslation(100f, 0f));

        // A 4 x 2 image over the 8 x 4 tile (10, 20): pixels are 2 x 2 units. Tile space (11, 21) is pixel (0, 0) and (17.5, 23.5) is
        // pixel (3, 1); the command is 100 to the right of tile space. Tile column -1 starts at x = 2 and tile row -1 at y = 16.
        AssertRamp(0, 0, PatternEvaluator.Evaluate(paint, new PointF(111f, 21f), source));
        AssertRamp(3, 1, PatternEvaluator.Evaluate(paint, new PointF(117.5f, 23.5f), source));
        AssertRamp(2, 0, PatternEvaluator.Evaluate(paint, new PointF(115f, 17f), source), "tile row -1 shows the same picture");
        AssertRamp(1, 1, PatternEvaluator.Evaluate(paint, new PointF(105f, 22f), source), "tile column -1 shows the same picture");
        Assert.AreEqual(1, materializer.CallCount, "The image is materialized once.");
    }

    [TestMethod]
    public void ImageTileSource_WithBilinear_WrapsAcrossTheTileSeam()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        var images = ResourceTable.Create<ImageId, ImageResource>([Raster(4, 2, 72f)]);
        using var source = new ImageTileSource(images, materializer);
        var paint = PatternPaint.FromImage(new ImageId(0), new RectangleF(0f, 0f, 8f, 4f));

        // The seam at x = 8 lies between pixel 3 (red 120) and pixel 0 (red 0) of the next tile: 60 on both sides (y = 1 is a row center).
        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, PatternEvaluator.Evaluate(paint, new PointF(7.99999f, 1f), source), 1e-3);
        AssertColor(60.0 / 255.0, 0.0, 50.0 / 255.0, 1.0, PatternEvaluator.Evaluate(paint, new PointF(8.00001f, 1f), source), 1e-3);
    }

    [TestMethod]
    public void ImageTileSource_RejectsSubListTilesAndReturnsPixelsOnDispose()
    {
        using ResourceBudget budget = CreateBudget();
        var materializer = new GridMaterializer(budget, 4, 2, RampPixel);
        var images = ResourceTable.Create<ImageId, ImageResource>([Raster(4, 2, 72f)]);
        var source = new ImageTileSource(images, materializer);

        Assert.ThrowsExactly<NotSupportedException>(() => source.Sample(PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 4f)), 1.0, 1.0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => source.Sample(PatternPaint.FromImage(new ImageId(5), new RectangleF(0f, 0f, 8f, 4f)), 1.0, 1.0));
        _ = source.Sample(PatternPaint.FromImage(new ImageId(0), new RectangleF(0f, 0f, 8f, 4f)), 1.0, 1.0);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        source.Dispose();

        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => source.Sample(PatternPaint.FromImage(new ImageId(0), new RectangleF(0f, 0f, 8f, 4f)), 1.0, 1.0));
    }

    [TestMethod]
    public void ImageSampler_RejectsBicubicFilters()
    {
        Assert.IsTrue(ImageSampler.IsSupported(ImageInterpolation.Nearest));
        Assert.IsTrue(ImageSampler.IsSupported(ImageInterpolation.Bilinear));
        Assert.IsFalse(ImageSampler.IsSupported(ImageInterpolation.Bicubic));
        Assert.IsFalse(ImageSampler.IsSupported(ImageInterpolation.HighQuality));
    }

    // ---- Helpers ----

    private static ResourceBudget CreateBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    private static ImageResource Raster(int width, int height, float dpi, RectangleF? crop = null)
    {
        return ImageResource.CreateRaster(BlobId.Compute("grid"u8), ImageFormat.Png, new Size2I(width, height), dpi, dpi, crop: crop);
    }

    // The 4 x 2 picture at 72 dpi scaled by 10: 40 x 20 tiling units, pixels of 10 x 10.
    private static ImagePaint TilePaint(ImageTileMode mode, ImageAlignment alignment = ImageAlignment.TopLeft)
    {
        return new ImagePaint(new ImageId(0), mode, alignment, 10f, 10f);
    }

    private static ImagePaintEvaluator CreateEvaluator(ResourceBudget budget, ImagePaint paint, ImageInterpolation interpolation)
    {
        return new ImagePaintEvaluator(paint, Raster(4, 2, 72f), new GridMaterializer(budget, 4, 2, RampPixel), s_box, interpolation);
    }

    private static Px RampPixel(int i, int j)
    {
        return new Px((byte)(40 * i), (byte)(100 * j), 50, 255);
    }

    private static void AssertRamp(int i, int j, ColorF actual, string label = "")
    {
        AssertColor((40 * i) / 255.0, (100 * j) / 255.0, 50.0 / 255.0, 1.0, actual, Tolerance, label);
    }

    private static void AssertColor(double r, double g, double b, double a, ColorF actual, double tolerance = Tolerance, string label = "")
    {
        string text = $"{label} expected ({r}, {g}, {b}, {a}) but was {actual}";
        Assert.AreEqual(r, actual.R, tolerance, text);
        Assert.AreEqual(g, actual.G, tolerance, text);
        Assert.AreEqual(b, actual.B, tolerance, text);
        Assert.AreEqual(a, actual.A, tolerance, text);
    }

    private static void AssertCall(TileCall call, double x, double y)
    {
        Assert.AreEqual(x, call.X, Tolerance, $"x of ({call.X}, {call.Y})");
        Assert.AreEqual(y, call.Y, Tolerance, $"y of ({call.X}, {call.Y})");
    }

    private readonly record struct Px(byte R, byte G, byte B, byte A);

    private readonly record struct TileCall(PatternPaint Pattern, double X, double Y);

    // The color encodes the position in the tile so that a test can see which position was asked for.
    private sealed class RecordingTileSource : ITileSource
    {
        public List<TileCall> Calls { get; } = [];

        public ColorF Sample(PatternPaint pattern, double x, double y)
        {
            Calls.Add(new TileCall(pattern, x, y));
            return new ColorF((float)(x / 8.0), (float)(y / 8.0), 0f, 1f);
        }
    }

    // Writes the given premultiplied pixels into rows that are four bytes longer than they need to be, with 0xFF in the padding.
    private sealed class GridMaterializer(ResourceBudget budget, int width, int height, Func<int, int, Px> pixel) : IImageMaterializer
    {
        public int CallCount { get; private set; }

        public Size2I LastRequestedSize { get; private set; }

        public ImageResource? LastImage { get; private set; }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastRequestedSize = targetPixelSize;
            LastImage = image;
            int stride = (width * 4) + 4;
            RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(stride * height);
            Span<byte> bytes = buffer.Span;
            bytes.Fill(0xFF);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Px p = pixel(x, y);
                    int offset = (y * stride) + (x * 4);
                    bytes[offset] = p.R;
                    bytes[offset + 1] = p.G;
                    bytes[offset + 2] = p.B;
                    bytes[offset + 3] = p.A;
                }
            }

            return new MaterializedImage(buffer, new Size2I(width, height), stride);
        }
    }
}
