// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Scene.Tables.TableDrawing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>
/// Right-to-left tables and the 3D format of cells (T13.09.05). The colors of a lit cell come from the light of the rig on the angle of the surface, which the tests of
/// <see cref="ThreeDScene"/> compute; a cell was not measured in PowerPoint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RtlAndCell3DTests
{
    private static readonly double s_diagonal = Math.Sqrt(0.5);

    // ------------------------------------------------------------------ right to left

    /// <summary>Everything of a table at once: each part stands where the mirror image of the left-to-right table has it, and the texts keep their left margin.</summary>
    [TestMethod]
    [Requirement("RR-TBL-012")]
    public void RightToLeft_MirrorsPlacesBordersAndDiagonals_ButNotMargins()
    {
        using var leftToRight = new TableTestDeck();
        Write(leftToRight, rightToLeft: false);
        using var rightToLeft = new TableTestDeck();
        Write(rightToLeft, rightToLeft: true);

        AssertList(
            leftToRight,
            "fill 100 50 31 40 r1",
            "fill 130 50 70 40 r2",
            "line 130 50 130 90 2 r5",
            "line 100 50 100 90 4 r3",
            "line 200 50 200 90 6 r4",
            "line 130 50 200 90 1 r6",
            "line 200 50 130 90 1 r7",
            "text 109 50");
        AssertList(
            rightToLeft,
            "fill 169 50 31 40 r1",
            "fill 100 50 70 40 r2",
            "line 170 50 170 90 2 r5",
            "line 200 50 200 90 4 r3",
            "line 100 50 100 90 6 r4",
            "line 170 50 100 90 1 r6",
            "line 100 50 170 90 1 r7",
            "text 179 50");

        static void Write(TableTestDeck deck, bool rightToLeft)
        {
            Table table = deck.Add([30, 70], [40]);
            table.Options = table.Options with { RightToLeft = rightToLeft };
            table[0, 0].Format.Fill = Solid(1);
            table[0, 1].Format.Fill = Solid(2);
            table[0, 0].Format.SetDeclaredBorder(CellEdge.Left, Line(4, 3));
            table[0, 1].Format.SetDeclaredBorder(CellEdge.Right, Line(6, 4));
            table[0, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(2, 5));
            table[0, 1].Format.BorderDiagonalDown = Line(1, 6);
            table[0, 1].Format.BorderDiagonalUp = Line(1, 7);
            CellFormat format = TableTestDeck.Write(table[0, 0], "a").Format;
            format.MarginLeft = Length.FromPoints(9);
            format.MarginRight = Length.FromPoints(2);
            format.MarginTop = format.MarginBottom = Length.Zero;
        }
    }

    [TestMethod]
    [Requirement("RR-TBL-012")]
    public void RightToLeft_AMergedAreaCoversTheMirroredColumns()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([20, 30, 50], [40]);
        table.Options = table.Options with { RightToLeft = true };
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));
        table[0, 0].Format.Fill = Solid(1);

        AssertList(deck, "fill 150 50 50 40 r1");
    }

    // ------------------------------------------------------------------ cell 3D

    /// <summary>The bevel "angle" of equal width and height is a plane of 45 degrees on every side of the cell; the cell beside it stays as it is.</summary>
    [TestMethod]
    [Requirement("RR-TBL-013")]
    public void Bevel_LightsEverySideOfTheCell()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [60]);
        table[0, 0].Format.Fill = table[0, 1].Format.Fill = Fill.Solid(ThreeDScene.Gray);
        table[0, 0].Format.Cell3D = Bevel();
        using RasterImage image = Rasterize(deck);

        AssertGray(image, 150, 80, ThreeDScene.Lit(ThreeDScene.LightOn(0, 1)));
        AssertGray(image, 104, 80, ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal)));
        AssertGray(image, 195, 80, ThreeDScene.Lit(ThreeDScene.LightOn(s_diagonal, s_diagonal)));
        AssertGray(image, 150, 54, ThreeDScene.Lit(ThreeDScene.LightOn(0, s_diagonal)));
        AssertGray(image, 150, 105, ThreeDScene.Lit(ThreeDScene.LightOn(0, s_diagonal)));
        AssertGray(image, 225, 80, 128);
    }

    /// <summary>The light stays where it is in a right-to-left table: the left side of a cell is as bright as in any other.</summary>
    [TestMethod]
    [Requirement("RR-TBL-012")]
    [Requirement("RR-TBL-013")]
    public void Bevel_IsNotMirroredInARightToLeftTable()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [60]);
        table.Options = table.Options with { RightToLeft = true };
        table[0, 0].Format.Fill = Fill.Solid(ThreeDScene.Gray);
        table[0, 0].Format.Cell3D = Bevel();
        using RasterImage image = Rasterize(deck);

        AssertGray(image, 154, 80, ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal)));
        AssertGray(image, 245, 80, ThreeDScene.Lit(ThreeDScene.LightOn(s_diagonal, s_diagonal)));
    }

    [TestMethod]
    [Requirement("RR-TBL-013")]
    public void Bevel_RunsAroundAMergedArea()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [30, 30]);
        _ = table.MergeCells(new TableRange(0, 0, 2, 2));
        table[0, 0].Format.Fill = Fill.Solid(ThreeDScene.Gray);
        table[0, 0].Format.Cell3D = Bevel();
        using RasterImage image = Rasterize(deck);

        AssertGray(image, 150, 80, ThreeDScene.Lit(ThreeDScene.LightOn(0, 1)));
        AssertGray(image, 104, 95, ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal)));
        AssertGray(image, 195, 65, ThreeDScene.Lit(ThreeDScene.LightOn(s_diagonal, s_diagonal)));
    }

    /// <summary>The fill is drawn once: the background shows through one half of it, not through a quarter.</summary>
    [TestMethod]
    [Requirement("RR-TBL-013")]
    [Requirement("RR-TBL-014")]
    public void TranslucentCell_StaysTranslucent()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [60]);
        table[0, 0].Format.Fill = Fill.Solid(ThreeDScene.Gray.WithAlpha(Ratio.FromPercent(50)));
        table[0, 0].Format.Cell3D = Bevel();
        using RasterImage image = Rasterize(deck);

        AssertGray(image, 104, 80, (255 + ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal))) / 2);
        AssertGray(image, 150, 80, (255 + ThreeDScene.Lit(ThreeDScene.LightOn(0, 1))) / 2);
    }

    /// <summary>A gradient is drawn as it is and lit by layers above it; here both ends have the same color, so that the result is that of a plain cell.</summary>
    [TestMethod]
    [Requirement("RR-TBL-013")]
    public void GradientCell_IsLitByLayers()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [60]);
        table[0, 0].Format.Fill = new GradientFill([new GradientStop(Ratio.Zero, ThreeDScene.Gray), new GradientStop(Ratio.One, ThreeDScene.Gray)], new LinearShading(Angle.FromDegrees(0), null), null, TileFlip.None, null);
        table[0, 0].Format.Cell3D = Bevel();
        using RasterImage image = Rasterize(deck);

        AssertGray(image, 104, 80, ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal)));
        AssertGray(image, 150, 80, ThreeDScene.Lit(ThreeDScene.LightOn(0, 1)));
    }

    /// <summary>The order of RR-TBL-002: all fills, the light, the borders, the text.</summary>
    [TestMethod]
    [Requirement("RR-TBL-002")]
    [Requirement("RR-TBL-013")]
    public void Light_IsAboveTheFillsAndBelowBordersAndText()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50, 50], [40]);
        table[0, 0].Format.Fill = Solid(1);
        table[0, 1].Format.Fill = Solid(2);
        table[0, 0].Format.Cell3D = Bevel();
        table[0, 0].Format.BorderLeft = Line(2, 3);
        _ = TableTestDeck.Write(table[0, 0], "a");

        string[] items = List(Build(deck));

        int fill = Array.FindIndex(items, static item => item.EndsWith(" r2", StringComparison.Ordinal));
        int light = Array.IndexOf(items, "layer");
        int border = Array.FindIndex(items, static item => item.StartsWith("line ", StringComparison.Ordinal));
        int text = Array.FindIndex(items, static item => item.StartsWith("text ", StringComparison.Ordinal));
        Assert.IsTrue(fill >= 0 && fill < light && light < border && border < text, string.Join('\n', items));
    }

    /// <summary>As a shape needs a scene, a cell needs a light rig, and light needs something to fall on.</summary>
    [TestMethod]
    [Requirement("RR-TBL-013")]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void WithoutALightRigOrAFill_TheCellIsFlat(bool hasFill, bool hasLight)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([50], [40]);
        table[0, 0].Format.Fill = hasFill ? Solid(1) : Fill.None;
        table[0, 0].Format.Cell3D = hasLight ? Bevel() : Bevel() with { LightRig = null };

        AssertList(deck, hasFill ? ["fill 100 50 50 40 r1"] : []);
    }

    /// <summary>The material of a cell that names none is plastic, not the warm matte of shapes: it has a highlight that the matte one lacks.</summary>
    [TestMethod]
    [Requirement("RR-TBL-013")]
    public void MissingMaterial_IsPlastic()
    {
        Assert.AreEqual(FaceOf(PresetMaterial.Plastic), FaceOf(null));

        static string FaceOf(PresetMaterial? material)
        {
            using var deck = new TableTestDeck();
            Table table = deck.Add([50], [40]);
            table[0, 0].Format.Fill = Fill.Solid(ThreeDScene.Gray);
            table[0, 0].Format.Cell3D = Bevel() with { Material = material };
            using RasterImage image = Rasterize(deck);
            return string.Join(' ', image.GetRowSpan(70).Slice(4 * 100, 4 * 50).ToArray());
        }
    }

    private static Cell3D Bevel()
    {
        return new Cell3D(ThreeDScene.Format(BevelPreset.Angle).Top, ThreeDScene.Front.LightRig, PresetMaterial.Matte);
    }

    private static RasterImage Rasterize(TableTestDeck deck)
    {
        ScenePage page = Build(deck);
        return new ManagedRasterBackend().Rasterize(page.DisplayList, new PixelSize(960, 540), CancellationToken.None);
    }

    // The image is premultiplied and has no background; the page is white.
    private static void AssertGray(RasterImage image, int x, int y, double expected)
    {
        ReadOnlySpan<byte> pixel = image.GetRowSpan(y).Slice(4 * x, 4);
        Assert.AreEqual(expected, pixel[0] + (255 - pixel[3]), 1.6, $"({x}, {y})");
    }
}
