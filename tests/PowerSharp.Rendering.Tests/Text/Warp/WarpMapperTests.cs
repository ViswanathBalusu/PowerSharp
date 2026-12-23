// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>
/// How outlines are mapped through the envelopes of the presets (T12.11.02). The points come from the definitions of the presets in ECMA-376, worked out
/// by hand for the size of the box.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WarpMapperTests
{
    // The outline of the letter is in font units of 1/1000 em, so its corners can lie a little beside the exact ones.
    private const float Tolerance = 0.05f;

    /// <summary>textTriangle of 400 by 200: the upper path goes from (0, 100) over (200, 0) to (400, 100), the lower one along y = 200.</summary>
    [TestMethod]
    [Requirement("FR-LYT-281")]
    [Requirement("FR-LYT-282")]
    public void TwoPaths_TheSquareFillsTheSpaceBetweenThem()
    {
        using TestSceneEnvironment scene = WarpScene.New("l", TextWarpPreset.Triangle, 400, 200);

        Path outline = Assert.ContainsSingle(WarpScene.GetOutlines(scene.BuildSlide(0)));

        AssertOutline(outline, [new(0, 100), new(200, 0), new(400, 100), new(400, 200), new(0, 200), new(0, 100)]);
    }

    /// <summary>
    /// textDeflateInflate of 400 by 200 with its adjust value 35000. The upper band is between y = 0 and the quadratic curve (0, 90), (200, 30),
    /// (400, 90), whose middle is at y = 60; the lower one between (0, 110), (200, 50), (400, 110) with its middle at y = 80 and y = 200.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    public void FourPaths_EachLineFillsItsBand()
    {
        using TestSceneEnvironment scene = WarpScene.New("l\nl", TextWarpPreset.DeflateInflate, 400, 200);

        Path[] outlines = WarpScene.GetOutlines(scene.BuildSlide(0));

        Assert.HasCount(2, outlines);
        AssertOutline(outlines[0], [new(0, 0), new(400, 0), .. Curve(new(400, 90), new(200, 30), new(0, 90)), new(0, 0)]);
        AssertOutline(outlines[1], [.. Curve(new(0, 110), new(200, 50), new(400, 110)), new(400, 200), new(0, 200), new(0, 110)]);
    }

    /// <summary>
    /// textArchUp of 200 by 200 is the upper half of the circle around (100, 100) with the radius 100. The letter keeps its shape: it is turned around the
    /// middle of its advance, which lies on the circle, at half of its advance from the start of the path.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    [Requirement("FR-LYT-283")]
    [DataRow(TextAlignment.Left)]
    [DataRow(TextAlignment.Center)]
    [DataRow(TextAlignment.Right)]
    public void OnePath_TheSquareIsTurnedAsAWhole(TextAlignment alignment)
    {
        using TestSceneEnvironment plain = WarpScene.New("l", null, 200, 200);
        using TestSceneEnvironment scene = WarpScene.New("l", TextWarpPreset.ArchUp, 200, 200, alignment);

        Path outline = Assert.ContainsSingle(WarpScene.GetOutlines(scene.BuildSlide(0)));
        Vector2[] corners = [.. outline.Points.ToArray().Distinct()];

        // l has an advance of 258 and a stem that is 88 wide in its middle (Noto Sans, 1000 units); 24 pt.
        Assert.HasCount(4, corners);
        var center = new Vector2(100, 100);
        float advance = 24 * 0.258f;
        float distance = alignment switch
        {
            TextAlignment.Left => advance / 2,
            TextAlignment.Right => (100 * MathF.PI) - (advance / 2),
            _ => 50 * MathF.PI,
        };
        (float sin, float cos) = MathF.SinCos(distance / 100);
        var up = new Vector2(-cos, -sin);
        Vector2 along = new(-up.Y, up.X);
        float[] across = [.. corners.Select(corner => Vector2.Dot(corner - center, along)).Order()];
        float[] heights = [.. corners.Select(corner => Vector2.Dot(corner - center, up)).Order()];
        Assert.AreEqual(-0.044f * 24, across[0], Tolerance);
        Assert.AreEqual(across[0], across[1], 0.02f);
        Assert.AreEqual(across[2], across[3], 0.02f);
        Assert.AreEqual(0.044f * 24, across[3], Tolerance);
        Assert.AreEqual(heights[0], heights[1], 0.02f);
        Assert.AreEqual(heights[2], heights[3], 0.02f);

        // The circle runs through the letter.
        Assert.IsTrue(heights[0] < 100 && heights[3] > 100);
    }

    /// <summary>
    /// Text goes along a path by its length. The curve is x = 100 t², a straight line that a point runs through faster and faster: its half is at
    /// t = 0.707 and not at t = 0.5, where x is 25.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-282")]
    public void Paths_AreMeasuredByTheirLength()
    {
        var guide = WarpGuide.Create(new PathBuilder().MoveTo(Vector2.Zero).QuadTo(Vector2.Zero, new Vector2(100, 0)).ToPath());

        Assert.AreEqual(100, guide.Length, 0.001);
        foreach (int part in new[] { 0, 10, 25, 50, 90, 100 })
        {
            Assert.AreEqual(part, guide.GetAt(part).Point.X, 0.01f);
        }
    }

    /// <summary>A bent straight edge is within 0.02 pt of the exact curve wherever it is looked at.</summary>
    [TestMethod]
    [Requirement("FR-LYT-281")]
    public void BentOutlines_AreWithinTheTolerance()
    {
        var square = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(1, 0)).LineTo(Vector2.One).LineTo(new Vector2(0, 1)).Close().ToPath();
        var builder = new PathBuilder();
        WarpMapping.Append(builder, square, Map);

        List<Vector2> bent = WarpScene.Sample(builder.ToPath());
        foreach (Vector2 point in WarpScene.Sample(square, 500))
        {
            Assert.IsLessThan(0.021f, WarpScene.GetDistance(bent, Map(point)), point.ToString());
        }

        static Vector2 Map(Vector2 point)
        {
            return new Vector2(400 * point.X, (200 * point.Y) + (30 * MathF.Sin(point.X * 4 * MathF.PI)));
        }
    }

    private static IEnumerable<Vector2> Curve(Vector2 start, Vector2 control, Vector2 end)
    {
        return Enumerable.Range(0, 101).Select(i => i / 100f).Select(t => ((1 - t) * (1 - t) * start) + (2 * t * (1 - t) * control) + (t * t * end));
    }

    /// <summary>Checks that an outline and a closed line cover each other.</summary>
    private static void AssertOutline(Path outline, Vector2[] expected)
    {
        List<Vector2> actual = WarpScene.Sample(outline);
        foreach (Vector2 point in expected)
        {
            Assert.IsLessThan(Tolerance, WarpScene.GetDistance(actual, point), "expected " + point);
        }

        foreach (Vector2 point in actual)
        {
            Assert.IsLessThan(Tolerance, WarpScene.GetDistance(expected, point), "drawn " + point);
        }
    }
}
