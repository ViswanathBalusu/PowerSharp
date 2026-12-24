// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>Shapes that a perspective camera sees, drawn as pictures (T24.06.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-185")]
public sealed class ProjectiveIslandWarpTests
{
    private const double PixelsPerPoint = 300 / 72.0;

    private static readonly RenderOptions s_exact = new() { Contributors = SceneContributors.Default with { Islands = new ManagedRasterBackend() } };

    private static TestSceneEnvironment New(out AutoShape shape, PresetCamera camera = PresetCamera.PerspectiveRelaxed)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 100, 240, 120);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 40, 40));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.Format.Scene3D = new Scene3D(new Camera3D(camera, null, null, null), ThreeDScene.Front.LightRig, null);
        return scene;
    }

    [TestMethod]
    public void Corners_AreWhereTheCameraSeesThem()
    {
        using TestSceneEnvironment scene = New(out _);

        (RasterImage picture, Matrix3x2 place) = GetPicture(scene, scene.BuildSlide(0, s_exact));

        using (picture)
        {
            Assert.AreEqual(picture.Width / PixelsPerPoint, place.M11, 1e-3);
            Assert.AreEqual(picture.Height / PixelsPerPoint, place.M22, 1e-3);
            Vector2[] expected = [.. GetCorners(PresetCamera.PerspectiveRelaxed, new SizeF(240, 120)).Select(corner => (corner + new Vector2(100, 100) - place.Translation) * (float)PixelsPerPoint)];

            // The far side is shorter, which no parallel view shows.
            Assert.IsGreaterThan(20f, expected[2].X - expected[3].X - (expected[1].X - expected[0].X));
            Vector2[] actual = FindCorners(picture);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsLessThan(0.5f, Vector2.Distance(expected[i], actual[i]), $"corner {i}: expected {expected[i]}, is {actual[i]}");
            }
        }
    }

    [TestMethod]
    public void WithoutARenderer_TheNearestParallelViewIsDrawn()
    {
        using TestSceneEnvironment scene = New(out _);

        ScenePage page = scene.BuildSlide(0);

        Assert.IsEmpty(page.Commands(Opcode.DrawImage));
        Matrix3x2 view = page.Commands(Opcode.PushTransform)[0].AsPushTransform(page.DisplayList.Payloads).Transform;
        Matrix3x2 fit = CameraTransform.Create(PresetCamera.PerspectiveRelaxed).GetAffine(new SizeF(240, 120));
        Assert.AreEqual(fit.M11, view.M11, 1e-4);
        Assert.AreEqual(fit.M22, view.M22, 1e-4);
    }

    [TestMethod]
    public void OtherCameras_AreDrawnAsBefore()
    {
        using TestSceneEnvironment scene = New(out _, PresetCamera.IsometricTopUp);

        Assert.AreEqual(TestSceneEnvironment.Text(scene.BuildSlide(0)), TestSceneEnvironment.Text(scene.BuildSlide(0, s_exact)));
    }

    [TestMethod]
    public void Text_IsInThePicture_AndSearchable()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("ABC", TextFixtures.Format());

        ScenePage page = scene.BuildSlide(0, s_exact);

        Assert.IsEmpty(page.Commands(Opcode.FillPath));
        DrawGlyphRunView run = Assert.ContainsSingle(page.Commands(Opcode.DrawGlyphRun)).AsDrawGlyphRun(page.DisplayList.Payloads);
        Assert.AreEqual((null, null), (run.FillPaint, run.StrokePaint));
        Assert.HasCount(1, page.Texts);
        (RasterImage picture, _) = GetPicture(scene, page);
        using (picture)
        {
            // Black letters on the red box.
            Assert.IsTrue(Enumerable.Range(0, picture.Height).Any(row => HasBlack(picture.GetRowSpan(row))));
        }
    }

    [TestMethod]
    public void Picture_HasOneResolution_WhateverTheScaleOfTheGroup()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        ShapeTree shapes = scene.Presentation.Slides[0].Shapes;
        GroupShape group = shapes.Group([shape, TestSceneEnvironment.AddBox(shapes.Shapes, "other", 400, 300)]);
        DeclaredGroupTransform declared = group.DeclaredGroupTransform!;
        group.DeclaredGroupTransform = declared with { Extent = new Size2D(declared.Extent!.Value.Width / 2, declared.Extent.Value.Height / 2) };

        ScenePage page = scene.BuildSlide(0, s_exact);

        (RasterImage picture, Matrix3x2 place) = GetPicture(scene, page);
        using (picture)
        {
            // The box is 120 points wide on the page.
            Assert.AreEqual(picture.Width / PixelsPerPoint, place.M11, 0.01);
            Assert.AreEqual(120, place.M11, 10);
        }
    }

    [TestMethod]
    public void Map_BringsTheCornersOfABoxToTheirPlaces()
    {
        Vector2[] corners = [new(10, 5), new(90, 20), new(120, 100), new(-5, 80)];
        ProjectiveMap map = ProjectiveMap.FromCorners(new SizeF(50, 40), corners[0], corners[1], corners[2], corners[3])!.Value;
        ProjectiveMap back = map.Invert()!.Value;
        Vector2[] box = [new(0, 0), new(50, 0), new(50, 40), new(0, 40)];

        for (int i = 0; i < 4; i++)
        {
            Assert.IsTrue(map.TryMap(box[i].X, box[i].Y, out (double X, double Y) there));
            Assert.AreEqual(corners[i].X, there.X, 1e-6);
            Assert.AreEqual(corners[i].Y, there.Y, 1e-6);
            Assert.IsTrue(back.TryMap(there.X, there.Y, out (double X, double Y) again));
            Assert.AreEqual(box[i].X, again.X, 1e-6);
            Assert.AreEqual(box[i].Y, again.Y, 1e-6);
        }

        Assert.IsNull(ProjectiveMap.FromCorners(new SizeF(50, 40), new(0, 0), new(1, 1), new(2, 2), new(3, 3)));
    }

    private static Vector2[] GetCorners(PresetCamera camera, SizeF size)
    {
        var view = CameraTransform.Create(camera);
        var middle = new Vector2(size.Width / 2, size.Height / 2);
        return [.. new Vector2[] { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) }.Select(corner => view.Project(new Vector3(corner * middle, 0), size) + middle)];
    }

    private static (RasterImage Picture, Matrix3x2 Place) GetPicture(TestSceneEnvironment scene, ScenePage page)
    {
        DrawImageView drawn = Assert.ContainsSingle(page.Commands(Opcode.DrawImage)).AsDrawImage(page.DisplayList.Payloads);
        var image = (ImageResource)page.DisplayList.Resources.Images[drawn.Image];
        using Stream data = scene.Presentation.Blobs.Get(image.Source).OpenRead();
        return (RasterImage.Decode(data), drawn.Transform);
    }

    private static bool HasBlack(ReadOnlySpan<byte> row)
    {
        for (int i = 0; i + 3 < row.Length; i += 4)
        {
            if (row[i] < 10 && row[i + 1] < 10 && row[i + 2] < 10 && row[i + 3] == 255)
            {
                return true;
            }
        }

        return false;
    }

    // Lines through the edges, found by how much of the pixels across them is covered, meet in the corners.
    private static Vector2[] FindCorners(RasterImage picture)
    {
        int middleX = picture.Width / 2;
        int middleY = picture.Height / 2;
        int[] columns = [.. Enumerable.Range((picture.Width * 2) / 5, picture.Width / 5)];
        int[] rows = [.. Enumerable.Range((picture.Height * 2) / 5, picture.Height / 5)];
        (double A, double B) top = Fit(columns, column => middleY - Cover(Enumerable.Range(0, middleY).Select(row => (column, row))));
        (double A, double B) bottom = Fit(columns, column => middleY + Cover(Enumerable.Range(middleY, picture.Height - middleY).Select(row => (column, row))));
        (double A, double B) left = Fit(rows, row => middleX - Cover(Enumerable.Range(0, middleX).Select(column => (column, row))));
        (double A, double B) right = Fit(rows, row => middleX + Cover(Enumerable.Range(middleX, picture.Width - middleX).Select(column => (column, row))));
        return [Meet(top, left), Meet(top, right), Meet(bottom, right), Meet(bottom, left)];

        double Cover(IEnumerable<(int Column, int Row)> pixels)
        {
            return pixels.Sum(pixel => picture.GetRowSpan(pixel.Row)[(pixel.Column * 4) + 3] / 255.0);
        }

        // Places are those of the middle of the pixels.
        static (double A, double B) Fit(int[] at, Func<int, double> edge)
        {
            double[] x = [.. at.Select(static place => place + 0.5)];
            double[] y = [.. at.Select(edge)];
            double meanX = x.Average();
            double meanY = y.Average();
            double slope = x.Zip(y, (one, other) => (one - meanX) * (other - meanY)).Sum() / x.Sum(one => (one - meanX) * (one - meanX));
            return (slope, meanY - (slope * meanX));
        }

        // y = a x + b and x = c y + d.
        static Vector2 Meet((double A, double B) level, (double A, double B) upright)
        {
            double y = ((level.A * upright.B) + level.B) / (1 - (level.A * upright.A));
            return new Vector2((float)((upright.A * y) + upright.B), (float)y);
        }
    }
}
