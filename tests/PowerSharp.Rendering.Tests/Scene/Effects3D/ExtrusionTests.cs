// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>The sides of extruded shapes and their contour (T24.06.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-186")]
[Requirement("RR-FMT-037")]
public sealed class ExtrusionTests
{
    private const float Depth = 30;
    private static readonly SizeF s_size = new(100, 60);

    private static ThreeDScene Extruded(PresetCamera camera, PresetShape geometry = PresetShape.Rectangle, double contour = 0)
    {
        var scene = new ThreeDScene(geometry);
        scene.Shape.Format.Scene3D = new Scene3D(new Camera3D(camera, null, null, null), ThreeDScene.Front.LightRig, null);
        scene.Shape.Format.Shape3D = ThreeDScene.Format(contour: contour) with { ExtrusionHeight = Length.FromPoints(Depth) };
        return scene;
    }

    private static (RectangleF Bounds, ColorF Color)[] Fills(ScenePage page)
    {
        return
        [
            .. page.Commands(Opcode.FillPath).Select(static command => command.AsFillPath())
                .Select(fill => (page.DisplayList.Resources.Paths[fill.Path].Bounds, ((SolidPaint)page.DisplayList.Resources.Paints[fill.Paint]).Color)),
        ];
    }

    private static Vector2 GetDepth(ThreeDScene scene)
    {
        return AffineCameraProjector.GetDepth(scene.Shape, scene.Shape.GetEffectiveFormat(), s_size) ?? default;
    }

    /// <summary>The back, drawn below the matrix of the camera, is where the camera shows it.</summary>
    [TestMethod]
    [DataRow(PresetCamera.IsometricTopUp)]
    [DataRow(PresetCamera.IsometricOffAxis1Right)]
    [DataRow(PresetCamera.ObliqueTopLeft)]
    [DataRow(PresetCamera.ObliqueBottomRight)]
    public void TheBack_IsWhereTheCameraShowsIt(PresetCamera preset)
    {
        using ThreeDScene scene = Extruded(preset);
        var camera = CameraTransform.Create(preset);

        Vector2 depth = GetDepth(scene);

        foreach (Vector2 corner in new Vector2[] { new(0, 0), new(100, 0), new(0, 60), new(100, 60) })
        {
            var middle = new Vector2(50, 30);
            Vector2 expected = camera.Project(new Vector3(corner - middle, -Depth), s_size) + middle;
            Assert.IsLessThan(0.01f, Vector2.Distance(expected, Vector2.Transform(corner + depth, camera.GetAffine(s_size))));
        }
    }

    [TestMethod]
    public void ARectangle_HasTwoSides_InTheirLight()
    {
        using ThreeDScene scene = Extruded(PresetCamera.IsometricTopUp);
        Vector2 depth = GetDepth(scene);

        (RectangleF Bounds, ColorF Color)[] fills = Fills(scene.Build());

        // The mean color below, the two sides, and the front, which is a fill with the light above it.
        Assert.HasCount(5, fills);
        bool isRightSeen = depth.X > 0;
        double upright = 128 / 255.0 * ThreeDScene.LightOn(isRightSeen ? 1 : -1, 0);
        double level = 128 / 255.0 * ThreeDScene.LightOn(0, 0);
        (RectangleF Bounds, ColorF Color) side = fills[1..3].Single(fill => Math.Abs(fill.Color.R - upright) < 0.005);
        (RectangleF Bounds, ColorF Color) other = fills[1..3].Single(fill => Math.Abs(fill.Color.R - level) < 0.005);
        Assert.AreEqual(Math.Abs(depth.X), side.Bounds.Width, 0.01);
        Assert.AreEqual(60 + Math.Abs(depth.Y), side.Bounds.Height, 0.01);
        Assert.AreEqual(100 + Math.Abs(depth.X), other.Bounds.Width, 0.01);
        Assert.AreEqual(new RectangleF(0, 0, 100, 60), fills[3].Bounds);
        scene.Environment.Sink.AssertCodes("PS1005", "PS2403");
    }

    [TestMethod]
    public void TheSides_GoFromTheFarthestToTheNearest_AndFaceTheCamera()
    {
        // A square with a notch at the top: on the way to the back, up and to the right, the inner side of the notch lies behind its outer one.
        var outline = new PowerSharp.Graphics.Paths.PathBuilder()
            .MoveTo(new(0, 0)).LineTo(new(20, 0)).LineTo(new(20, 30)).LineTo(new(40, 30)).LineTo(new(40, 0)).LineTo(new(60, 0)).LineTo(new(60, 60)).LineTo(new(0, 60)).Close().ToPath();
        var depth = new Vector2(10, -10);

        List<ExtrusionApproximator.Side> sides = ExtrusionApproximator.GetSides(Silhouette.Of(outline, 0), depth);

        Assert.HasCount(5, sides);
        Assert.IsTrue(sides.TrueForAll(side => Vector2.Dot(side.Normal, depth) > 0));
        CollectionAssert.AreEqual(sides.Select(static side => side.Nearness).Order().ToArray(), sides.Select(static side => side.Nearness).ToArray());

        // The left wall of the notch comes to lie behind the top and the right side of the part to its right.
        int wall = sides.FindIndex(static side => side.Start.X == 20 && side.End.X == 20);
        Assert.IsGreaterThan(wall, sides.FindIndex(static side => side.Start.Y == 0 && side.End.Y == 0 && side.Start.X >= 40));
        Assert.IsGreaterThan(wall, sides.FindIndex(static side => side.Start.X == 60 && side.End.X == 60));
    }

    /// <summary>The sides of a curve are strips of nearly one color; what is below them does not show between two of them.</summary>
    [TestMethod]
    public void TheSideOfAnEllipse_HasNoStripes()
    {
        using ThreeDScene scene = Extruded(PresetCamera.PerspectiveRelaxed, PresetShape.Ellipse);
        _ = scene.Build();

        // A row through the side below the front, without the ends of the ellipse.
        int[] row = [.. Enumerable.Range(115, 70).Select(x => (int)scene.Pixel(x, 158).G)];

        Assert.IsGreaterThan(12, row.Max() - row.Min(), "The row does not go around the ellipse.");
        for (int i = 1; i < row.Length - 1; i++)
        {
            Assert.IsLessThanOrEqualTo(4, Math.Abs(row[i - 1] - (2 * row[i]) + row[i + 1]), $"at {115 + i}: {string.Join(' ', row)}");
        }
    }

    [TestMethod]
    public void TheColor_IsThatOfTheExtrusion()
    {
        using ThreeDScene scene = Extruded(PresetCamera.ObliqueTopLeft);
        scene.Shape.Format.Shape3D = scene.Shape.Format.Shape3D! with { ExtrusionColor = ColorSpec.FromSrgb(200, 0, 0) };

        (RectangleF Bounds, ColorF Color)[] fills = Fills(scene.Build());

        Assert.IsTrue(fills[..^2].All(static fill => fill.Color.R > 0.3f && fill.Color.G < 0.01f));
        Assert.AreEqual(fills[^1].Color.R, fills[^1].Color.G);
    }

    [TestMethod]
    public void TheContour_LiesAboveTheSidesAndBelowNothingElse_InItsWidth()
    {
        using ThreeDScene scene = Extruded(PresetCamera.ObliqueTopLeft, contour: 3);

        ScenePage page = scene.Build();

        StrokePathView contour = page.Commands(Opcode.StrokePath).Single().AsStrokePath();
        Assert.AreEqual(3, page.DisplayList.Resources.Strokes[contour.Stroke].Width, 0.001);
        Assert.AreEqual(new ColorF(0, 0, 1, 1), ((SolidPaint)page.DisplayList.Resources.Paints[contour.Paint]).Color);
    }

    [TestMethod]
    public void TwoShapes_ReportOneApproximation()
    {
        using ThreeDScene scene = Extruded(PresetCamera.ObliqueTopLeft);
        AutoShape second = TestSceneEnvironment.AddBox(scene.Environment.Presentation.Slides[0].Shapes.Shapes, "second", 300, 10);
        second.Format.Fill = Fill.Solid(ThreeDScene.Gray);
        second.Format.Scene3D = scene.Shape.Format.Scene3D;
        second.Format.Shape3D = scene.Shape.Format.Shape3D;

        _ = scene.Build();

        scene.Environment.Sink.AssertCodes("PS1005", "PS2403");
    }

    /// <summary>A camera in front of the shape sees no sides, and one behind it another face; that is not drawn, and said.</summary>
    [TestMethod]
    public void WithoutVisibleSides_NothingIsDrawn()
    {
        using ThreeDScene front = Extruded(PresetCamera.OrthographicFront);
        Assert.HasCount(2, Fills(front.Build()));
        front.Environment.Sink.AssertCodes("PS1005");

        using ThreeDScene behind = Extruded(PresetCamera.OrthographicFront);
        var turned = new Rotation3D(default, Angle.FromDegrees(160), default);
        behind.Shape.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, turned), ThreeDScene.Front.LightRig, null);
        Assert.HasCount(2, Fills(behind.Build()));
    }

    [TestMethod]
    public void TheBounds_HoldTheBack()
    {
        using ThreeDScene scene = Extruded(PresetCamera.ObliqueTopRight);
        ScenePage page = scene.Build();

        RectangleF visual = page.Metrics.Find(PowerSharp.AgentInterface.ElementRef.Of(scene.Shape))!.VisualBounds;
        scene.Environment.Presentation.UseVisualExtents();
        Rect2D measured = scene.Shape.GetSlideBounds(BoundsKind.Visual);

        Assert.IsGreaterThan(105, visual.Width);
        Assert.IsGreaterThan(65, visual.Height);
        Assert.AreEqual(visual.Width, measured.Width.ToPoints(), 0.01);
        Assert.AreEqual(visual.Height, measured.Height.ToPoints(), 0.01);
    }
}
