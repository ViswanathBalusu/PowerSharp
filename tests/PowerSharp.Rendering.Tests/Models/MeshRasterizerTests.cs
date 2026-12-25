// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Models;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Models;

/// <summary>Pictures of models (T15.24.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-207")]
public sealed class MeshRasterizerTests
{
    private const string Expected = "tests/PowerSharp.Rendering.Tests/Models/Expected/";
    private const double MostChangedPixels = 0.0001;

    private static readonly MeshLight[] s_white = [new(new Model3DLight(Model3DLightKind.Ambient, true, null, 1), 1, 1, 1)];

    // A camera at two metres that sees one metre up and down at the origin.
    private static readonly Model3DView s_view = new(
        new Point3D(default, default, new Length(72_000_000)), new Vector3D(default, new Length(36_000_000), default), default, Angle.FromDegrees(53.13010235415598), default, Scale3D.Identity, default, default, 1);

    private static RasterImage? Render(byte[] model, Model3DView? view = null, int size = 40)
    {
        GltfScene scene = GltfMeshLoader.Load(new MemoryStream(model), out _)!;
        return MeshRasterizer.Render(scene, view ?? s_view, s_white, size, size, size);
    }

    private static (int R, int G, int B, int A) Pixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);
        return (pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static int CountOpaque(RasterImage image)
    {
        return Enumerable.Range(0, image.Height).Sum(y => Enumerable.Range(0, image.Width).Count(x => Pixel(image, x, y).A == 255));
    }

    // The front of the cube is at a depth of 1.5 metres, so its half side of 0.5 is 20 * 0.5 / 0.75 = 13.33 pixels.
    [TestMethod]
    public void ACube_IsWhereTheCameraSeesIt()
    {
        using RasterImage image = Render(GlbBuilder.Cube())!;

        Assert.AreEqual(0, Pixel(image, 5, 20).A);
        Assert.AreEqual(255, Pixel(image, 7, 20).A);
        Assert.AreEqual(255, Pixel(image, 32, 20).A);
        Assert.AreEqual(0, Pixel(image, 34, 20).A);
        Assert.AreEqual(26 * 26, CountOpaque(image));
        (int r, int g, int b, _) = Pixel(image, 20, 20);
        Assert.IsTrue(r < g && g < b, "The base color is blue.");
    }

    [TestMethod]
    public void AnOrthographicCamera_HasNoDepth()
    {
        using RasterImage image = Render(GlbBuilder.Cube(), s_view with { FieldOfView = null, OrthographicSize = 2 })!;

        Assert.AreEqual(20 * 20, CountOpaque(image));
    }

    // Two squares, the red one nearer, in both orders.
    [TestMethod]
    [DataRow(1)]
    [DataRow(-1)]
    public void TheNearerTriangle_IsSeen(int side)
    {
        string nodes = "{\"children\":[1,2]},{\"mesh\":0,\"translation\":[0,0," + side + "]},{\"mesh\":0,\"translation\":[0,0,0],\"scale\":[0.5,0.5,1]}";
        using RasterImage image = Render(GlbBuilder.Cube(nodes), s_view with { ModelScale = new Scale3D(0.4, 0.4, 0.4) }, 80)!;
        using RasterImage alone = Render(GlbBuilder.Cube(), s_view with { ModelScale = new Scale3D(0.4, 0.4, 0.4), PostTranslation = new Vector3D(default, default, new Length(14_400_000 * side)) }, 80)!;

        // The small cube is in or behind the large one when that is nearer.
        Assert.AreEqual(CountOpaque(alone), CountOpaque(image));
    }

    [TestMethod]
    public void TheBackOfATriangle_IsSeenOnlyWithTwoSides()
    {
        float[] triangle = [-0.5f, -0.5f, 0, 0.5f, -0.5f, 0, 0, 0.5f, 0];
        Assert.IsNotNull(Render(GlbBuilder.Mesh(triangle, [0, 1, 2])));
        Assert.IsNull(Render(GlbBuilder.Mesh(triangle, [0, 2, 1])));
        Assert.IsNotNull(Render(GlbBuilder.Mesh(triangle, [0, 2, 1], material: "\"doubleSided\":true")));

        // glTF 2.0 section 3.7.4: in a mirrored node the front goes around clockwise, so the same side of the mesh stays in front.
        Assert.IsNotNull(Render(GlbBuilder.Mesh(triangle, [0, 1, 2], "{\"mesh\":0,\"scale\":[-1,1,1]}")));
        Assert.IsNull(Render(GlbBuilder.Mesh(triangle, [0, 2, 1], "{\"mesh\":0,\"scale\":[-1,1,1]}")));
    }

    // A floor that goes from behind the camera to the horizon.
    [TestMethod]
    public void TrianglesThroughTheCamera_AreCut()
    {
        float[] floor = [-50, -0.5f, 50, 50, -0.5f, 50, 0, -0.5f, -500];
        using RasterImage image = Render(GlbBuilder.Mesh(floor, [0, 1, 2]))!;

        Assert.AreEqual(0, Pixel(image, 20, 10).A);
        Assert.AreEqual(255, Pixel(image, 20, 30).A);
        Assert.AreEqual(255, Pixel(image, 0, 39).A);
    }

    [TestMethod]
    public void ACameraThatLooksNowhere_SeesNothing()
    {
        Assert.IsNull(Render(GlbBuilder.Cube(), s_view with { CameraPosition = default }));
        Assert.IsNull(Render(GlbBuilder.Cube(), s_view with { CameraUp = new Vector3D(default, default, new Length(1)) }));
        Assert.IsNull(Render(GlbBuilder.Cube(), s_view with { FieldOfView = default(Angle) }));
        Assert.IsNull(Render(GlbBuilder.Cube(), s_view with { ModelScale = new Scale3D(0, 0, 0) }));
    }

    // Every triangle covers the whole picture.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void WorkOverTheBound_GivesNoPicture()
    {
        float[] wall = [-50, -50, 0, 50, -50, 0, 0, 90, 0];
        ushort[] indices = [.. Enumerable.Repeat(new ushort[] { 0, 1, 2 }, 6000).SelectMany(static triangle => triangle)];

        Assert.IsNull(Render(GlbBuilder.Mesh(wall, indices), size: 60));
        Assert.IsNotNull(Render(GlbBuilder.Mesh(wall, indices[..300]), size: 60));
    }

    [TestMethod]
    [DataRow("cube", 0, 0, 0)]
    [DataRow("cube-turned", 30, 40, 10)]
    public void AModel_IsDrawnAsExpected(string name, int x, int y, int z)
    {
        using var presentation = Presentation.Create();
        Model3DFrame frame = Add(presentation, GlbBuilder.Cube(), 120);
        frame.View = frame.View with { ModelRotation = new Rotation3D(Angle.FromDegrees(x), Angle.FromDegrees(y), Angle.FromDegrees(z)) };
        byte[] png = Model3DPosterRenderer.Instance.RenderPoster(frame, CancellationToken.None)!.Value.ToArray();
        CollectionAssert.AreEqual(png, Model3DPosterRenderer.Instance.RenderPoster(frame, CancellationToken.None)!.Value.ToArray());

        string path = RepositoryFiles.Path(Expected + name + ".png");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, png);
            return;
        }

        PixelMetrics metrics = ImageComparer.Compare(Decode(File.ReadAllBytes(path)), Decode(png)).Pixels;
        Assert.IsLessThanOrEqualTo(MostChangedPixels, metrics.ShareAbove16, metrics.ToString());
    }

    // The cube of a deck that PowerPoint saved, against the posters that PowerPoint drew in it.
    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    public void ThePostersOfPowerPoint_AreAlike()
    {
        CorpusFile? file = Corpus.Query("format:pptx").FirstOrDefault(static item => item.Id == "team-authored/model3d-views");
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The corpus deck model3d-views is not in the cache.");
        }

        using var deck = Presentation.Load(new MemoryStream(file.ReadAllBytes()));
        Model3DFrame[] frames = [.. deck.Slides[0].Shapes.Shapes.OfType<Model3DFrame>()];
        Assert.HasCount(2, frames);
        foreach (Model3DFrame frame in frames)
        {
            using Stream stored = deck.Blobs.Get(frame.Poster!.Blip.Image!.Value.Id).OpenRead();
            using var bytes = new MemoryStream();
            stored.CopyTo(bytes);
            using var expected = RasterImage.Decode(bytes.ToArray(), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
            byte[] png = Model3DPosterRenderer.Instance.RenderPoster(frame, CancellationToken.None)!.Value.ToArray();
            using var actual = RasterImage.Decode(png, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
            Assert.AreEqual(expected.Width, actual.Width, 1.0);
            Assert.AreEqual(expected.Height, actual.Height, 1.0);
            double difference = 0;
            int covered = 0;
            int edges = 0;
            int points = Math.Min(expected.Width, actual.Width) * Math.Min(expected.Height, actual.Height);
            for (int y = 0; y < Math.Min(expected.Height, actual.Height); y++)
            {
                for (int x = 0; x < Math.Min(expected.Width, actual.Width); x++)
                {
                    (int r, int g, int b, int a) = Pixel(expected, x, y);
                    (int r2, int g2, int b2, int a2) = Pixel(actual, x, y);
                    if (a == 255 && a2 == 255)
                    {
                        covered++;
                        difference += (Math.Abs(r - r2) + Math.Abs(g - g2) + Math.Abs(b - b2)) / 3.0;
                    }
                    else if (Math.Abs(a - a2) > 128)
                    {
                        edges++;
                    }
                }
            }

            Assert.IsLessThan(0.005, (double)edges / points, frame.Name + ": the outline");
            Assert.IsLessThan(12.0, difference / covered, frame.Name + ": the mean difference of a color, of 255");
        }
    }

    internal static Model3DFrame Add(Presentation presentation, byte[] model, double points = 100)
    {
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
        return slide.Shapes.Shapes.AddModel3D(new MemoryStream(model), new Rect2D(Length.FromPoints(10), Length.FromPoints(20), Length.FromPoints(points), Length.FromPoints(points)));
    }

    private static RgbaImage Decode(byte[] png)
    {
        using var image = RasterImage.Decode(png, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        return new RgbaImage(image.Width, image.Height, [.. Enumerable.Range(0, image.Height).SelectMany(y => image.GetRowSpan(y).ToArray())]);
    }
}
