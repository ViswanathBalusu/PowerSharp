// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>Solid fills, stops and linear gradients (T24.02.03, FR-SCN-093, FR-SCN-094, FR-SCN-095). The box is 200 × 100.</summary>
[TestClass]
public sealed class LinearGradientMapperTests
{
    private static readonly DeclaredStop[] s_blackToWhite = [Stop(0, 0), Stop(100_000, 255)];

    /// <summary>The first and last color lie at the corners of the box; at 45° the axis is (200 + 100) / 2 long in each direction, halved around (100, 50).</summary>
    [TestMethod]
    [DataRow(0, 0, 50, 200, 50)]
    [DataRow(45, 25, -25, 175, 125)]
    [DataRow(90, 100, 0, 100, 100)]
    [DataRow(135, 175, -25, 25, 125)]
    [DataRow(210, 196.65064, 105.80127, 3.34936, -5.80127)]
    [DataRow(330, 3.34936, 105.80127, 196.65064, -5.80127)]
    public void Map_NotScaled_RunsAcrossTheBox(double degrees, double startX, double startY, double endX, double endY)
    {
        LinearGradientPaint paint = Map(new LinearShading(Angle.FromDegrees(degrees), false));

        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
        Assert.AreEqual(ExtendMode.Pad, paint.Extend);
        GradientScene.AssertPoint(startX, startY, paint.Start);
        GradientScene.AssertPoint(endX, endY, paint.End);
    }

    /// <summary>The same in a square of side 1, which is stretched to the box: at 45° from corner to corner.</summary>
    [TestMethod]
    [DataRow(0, 0, 0.5, 1, 0.5)]
    [DataRow(45, 0, 0, 1, 1)]
    [DataRow(90, 0.5, 0, 0.5, 1)]
    [DataRow(135, 1, 0, 0, 1)]
    [DataRow(210, 1.0915064, 0.8415064, -0.0915064, 0.1584936)]
    [DataRow(330, -0.0915064, 0.8415064, 1.0915064, 0.1584936)]
    public void Map_Scaled_RunsAcrossTheStretchedSquare(double degrees, double startX, double startY, double endX, double endY)
    {
        LinearGradientPaint paint = Map(new LinearShading(Angle.FromDegrees(degrees), true));

        Assert.AreEqual(new Matrix3x2(200, 0, 0, 100, 0, 0), paint.Transform);
        GradientScene.AssertPoint(startX, startY, paint.Start, 1e-5f);
        GradientScene.AssertPoint(endX, endY, paint.End, 1e-5f);
    }

    /// <summary>
    /// Gets every angle in steps of 15° with the aspect ratios 1 : 1, 3 : 1 and 1 : 3. The first and the last color touch the box at its corners: along the
    /// axis the corners reach from 0 to 1, in the box or, when it is scaled, in the square that is stretched to it.
    /// </summary>
    [TestMethod]
    [DataRow(100, 100, false)]
    [DataRow(300, 100, false)]
    [DataRow(100, 300, false)]
    [DataRow(100, 100, true)]
    [DataRow(300, 100, true)]
    [DataRow(100, 300, true)]
    public void Map_EveryAngle_TouchesTheCorners(float width, float height, bool isScaled)
    {
        for (int degrees = 0; degrees < 360; degrees += 15)
        {
            var fill = new GradientFill(s_blackToWhite, new LinearShading(Angle.FromDegrees(degrees), isScaled), null, TileFlip.None, null);
            LinearGradientPaint paint = LinearGradientMapper.Map(fill, GradientScene.Stops, GradientScene.Place(10, 20, width, height));

            var axis = new Vector2(paint.End.X - paint.Start.X, paint.End.Y - paint.Start.Y);
            Assert.AreEqual(Math.Cos(degrees * Math.PI / 180), axis.X / axis.Length(), 1e-4, $"{degrees}°");
            Assert.AreEqual(Math.Sin(degrees * Math.PI / 180), axis.Y / axis.Length(), 1e-4, $"{degrees}°");
            Assert.IsTrue(Matrix3x2.Invert(paint.Transform, out Matrix3x2 toPaint));
            float[] positions =
            [
                .. new Vector2[] { new(0, 0), new(width, 0), new(width, height), new(0, height) }
                    .Select(corner => Vector2.Dot(Vector2.Transform(corner, toPaint) - new Vector2(paint.Start.X, paint.Start.Y), axis) / axis.LengthSquared()),
            ];
            Assert.AreEqual(0f, positions.Min(), 1e-4f, $"{degrees}°");
            Assert.AreEqual(1f, positions.Max(), 1e-4f, $"{degrees}°");
        }
    }

    [TestMethod]
    public void Map_WithoutShading_RunsFromLeftToRight()
    {
        LinearGradientPaint paint = Map(null);

        GradientScene.AssertPoint(0, 50, paint.Start);
        GradientScene.AssertPoint(200, 50, paint.End);
    }

    [TestMethod]
    [DataRow(0, -100_000, 0, 400, ExtendMode.Pad)]
    [DataRow(50_000, 0, 100, 200, ExtendMode.Reflect)]
    [DataRow(60_000, 40_000, 0, 200, ExtendMode.Pad)]
    public void Map_TileRectangle_MovesTheEndsAndMirrorsOutside(int left, int right, double startX, double endX, ExtendMode extend)
    {
        var tile = new RelativeRect(new Ratio(left), default, new Ratio(right), default);
        var fill = new GradientFill(s_blackToWhite, new LinearShading(default, false), tile, TileFlip.None, null);

        LinearGradientPaint paint = LinearGradientMapper.Map(fill, GradientScene.Stops, GradientScene.Place(10, 20, 200, 100));

        GradientScene.AssertPoint(startX, 50, paint.Start);
        GradientScene.AssertPoint(endX, 50, paint.End);
        Assert.AreEqual(extend, paint.Extend);
    }

    [TestMethod]
    public void Stops_KeepPositionsAndResolveThemeColors()
    {
        EffectiveTheme theme = GradientScene.NewTheme();
        var accent = ColorSpec.FromScheme(SchemeColor.Accent1);
        var fill = new GradientFill([Stop(100_000, 255), Stop(33_333, 0), new DeclaredStop(new Ratio(0), accent), new DeclaredStop(new Ratio(33_333), accent)], null, null, TileFlip.None, null);

        GradientStops stops = GradientStopMapper.Map(fill, theme)!;

        Assert.AreEqual(4, stops.Count);
        Assert.AreEqual(new Graphics.Paints.GradientStop(0, theme.Resolve(accent)), stops[0]);
        Assert.AreEqual(new Graphics.Paints.GradientStop(0.33333f, new ColorF(0, 0, 0, 1)), stops[1]);
        Assert.AreEqual(new Graphics.Paints.GradientStop(0.33333f, theme.Resolve(accent)), stops[2]);
        Assert.AreEqual(new Graphics.Paints.GradientStop(1, new ColorF(1, 1, 1, 1)), stops[3]);
    }

    [TestMethod]
    public void Stops_OneOrNone_AreSolidOrNothing()
    {
        EffectiveTheme theme = GradientScene.NewTheme();

        Assert.IsNull(GradientStopMapper.Map(new GradientFill([], null, null, TileFlip.None, null), theme));
        Assert.IsTrue(GradientStopMapper.Map(new GradientFill([Stop(50_000, 9)], null, null, TileFlip.None, null), theme)!.IsSolid);
    }

    [TestMethod]
    public void PathFillMode_ChangesEveryColor()
    {
        EffectiveTheme theme = GradientScene.NewTheme();
        var fill = new GradientFill(s_blackToWhite, null, null, TileFlip.None, null);

        GradientStops stops = GradientStopMapper.Map(fill, theme, PathFillMode.Lighten)!;

        Assert.AreEqual(0.4f, stops[0].Color.G, 1e-6f);
        Assert.AreEqual(1f, stops[^1].Color.G, 1e-6f);
        Assert.AreEqual(0.6f, SolidPaintMapper.Map(ColorSpec.FromSrgb(255, 255, 255), theme, PathFillMode.Darken).Color.R, 1e-6f);
    }

    [TestMethod]
    public void Solid_FortyPercentAlpha_IsKept()
    {
        SolidPaint paint = SolidPaintMapper.Map(ColorSpec.FromSrgb(255, 0, 51).WithAlpha(new Ratio(40_000)), GradientScene.NewTheme());

        Assert.AreEqual(1f, paint.Color.R, 1e-6f);
        Assert.AreEqual(0.2f, paint.Color.B, 1e-6f);
        Assert.AreEqual(0.4f, paint.Color.A, 1e-6f);
    }

    /// <summary>
    /// A box of 160 × 80 turned by 30° whose fill stays upright. The rectangle around it is 178.564 × 149.282, which PowerPoint fills: along the
    /// middle of the shape the ramp was measured to span 179 ± 1 points.
    /// </summary>
    [TestMethod]
    public void Map_NotRotatedWithTheShape_RunsAcrossTheUprightBounds()
    {
        FillRotation place = GradientScene.Place(20, 290, 160, 80, 30, flipHorizontal: true);
        var fill = new GradientFill(s_blackToWhite, new LinearShading(default, false), null, TileFlip.None, false);

        LinearGradientPaint paint = LinearGradientMapper.Map(fill, GradientScene.Stops, place);

        GradientScene.AssertPoint(10.71797, 330, GradientScene.ToPage(paint.Start, paint.Transform, place));
        GradientScene.AssertPoint(189.28203, 330, GradientScene.ToPage(paint.End, paint.Transform, place));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(null)]
    public void Map_RotatedWithTheShape_TurnsAndMirrors(bool? rotates)
    {
        FillRotation place = GradientScene.Place(20, 290, 160, 80, 90, flipHorizontal: true);
        var fill = new GradientFill(s_blackToWhite, new LinearShading(default, false), null, TileFlip.None, rotates);

        LinearGradientPaint paint = LinearGradientMapper.Map(fill, GradientScene.Stops, place);

        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
        GradientScene.AssertPoint(100, 410, GradientScene.ToPage(paint.Start, paint.Transform, place));
        GradientScene.AssertPoint(100, 250, GradientScene.ToPage(paint.End, paint.Transform, place));
    }

    private static LinearGradientPaint Map(GradientShading? shading)
    {
        return LinearGradientMapper.Map(new GradientFill(s_blackToWhite, shading, null, TileFlip.None, null), GradientScene.Stops, GradientScene.Place(10, 20, 200, 100));
    }

    private static DeclaredStop Stop(int position, byte gray)
    {
        return new DeclaredStop(new Ratio(position), ColorSpec.FromSrgb(gray, gray, gray));
    }
}
