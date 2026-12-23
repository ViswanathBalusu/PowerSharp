// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>The fixtures of the group "frames" (T24.25.06, TR-SCN-011): frames of 100 by 50 points, which contributors of the tests fill.</summary>
internal static class FrameFixtures
{
    private static readonly Uri s_link = new("https://example.invalid/media.bin");

    private static readonly IGraphicFrameRenderer s_red = new Contributor(new ColorF(1, 0, 0, 1));
    private static readonly IGraphicFrameRenderer s_green = new Contributor(new ColorF(0, 1, 0, 1));
    private static readonly IGraphicFrameRenderer s_blue = new Contributor(new ColorF(0, 0, 1, 1));

    public static IGraphicFrameRenderer Failing { get; } = new Contributor(new ColorF(1, 0, 0, 1), fails: true);

    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("frames", "Contributors", FourFrames) { Options = With(s_red, s_green, s_blue) },
        new("frames", "Contributors_Fail", FourFrames, "PS2405", "PS2405", "PS2405", "PS2405", "PS1805") { Options = With(Failing, Failing, Failing) },
        new("frames", "Contributor_Declines", ChartBeforeAShape, "PS2405") { Options = With(null, new Contributor(default, canRender: false), null) },
        new("frames", "SmartArtDrawing", SmartArtDrawing),
        new("frames", "SmartArtDrawing_ContributorFails", SmartArtDrawing, "PS2405") { Options = With(null, null, Failing) },
        new("frames", "Unknown", static scene => FrameBeforeAShape(scene, FrameScene.Unknown("urn:example:unknown")), "PS2402"),
        new("frames", "Ole", Ole, "PS1505"),
        new("frames", "Media", Media, "PS1405"),
    ];

    /// <summary>Makes options with contributors for tables, charts and SmartArt.</summary>
    public static RenderOptions With(IGraphicFrameRenderer? tables, IGraphicFrameRenderer? charts, IGraphicFrameRenderer? smartArt)
    {
        return new RenderOptions { Contributors = new SceneContributors(tables, charts, smartArt, null, null, null) };
    }

    private static Slide FourFrames(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Add(slide, "table", 50, new Table(GraphicDataUriTable.TableUri));
        Add(slide, "chart", 200, FrameScene.Chart());
        Add(slide, "chartEx", 350, FrameScene.Unknown(GraphicDataUriTable.ChartExUri));
        Add(slide, "smartArt", 500, new SmartArtFrame());
        SceneDeckFactory.AddPlain(slide.Shapes.Shapes, "after", SceneDeckFactory.Green, 50, 200);
        return slide;
    }

    private static Slide ChartBeforeAShape(TestSceneEnvironment scene)
    {
        return FrameBeforeAShape(scene, FrameScene.Chart());
    }

    /// <summary>The shape after the frame shows that the page goes on where it was.</summary>
    private static Slide FrameBeforeAShape(TestSceneEnvironment scene, Shape frame)
    {
        Slide slide = scene.AddSlide();
        Add(slide, "frame", 50, frame);
        SceneDeckFactory.AddPlain(slide.Shapes.Shapes, "after", SceneDeckFactory.Green, 50, 200);
        return slide;
    }

    /// <summary>A diagram whose file has its drawing, a red rectangle of 40 by 20 at (10, 20) in the frame.</summary>
    private static Slide SmartArtDrawing(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        SmartArtFrame frame = Add(slide, "smartArt", 50, new SmartArtFrame());
        PowerSharp.Primitives.Geometry.Rect2D box = TestSceneEnvironment.Box(10, 20, 40, 20);
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(box.Location, box.Size, null, null, null),
            Geometry = new PresetGeometry(PresetShape.Rectangle, []),
        };
        properties.Format.Fill = Fill.Solid(SceneDeckFactory.Rgb(SceneDeckFactory.Red));
        frame.Diagram.LoadLater(() => new SmartArtDrawing([new SmartArtDrawingShape("{1}", "one", properties)]));
        return slide;
    }

    private static Slide Ole(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Add(slide, "preview", 50, new OleObjectFrame(new LinkedOle(s_link, UpdateAutomatically: false)) { Preview = new PictureFill(new Blip(PictureScene.AddImage(scene))) });
        Add(slide, "withoutPreview", 200, new OleObjectFrame(new LinkedOle(s_link, UpdateAutomatically: false)));
        return slide;
    }

    /// <summary>A video whose poster is cut at the left, one whose poster is a link, and an audio file without a poster.</summary>
    private static Slide Media(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        var poster = new PictureFill(new Blip(PictureScene.AddImage(scene)), PictureScene.Percent(10, 0, 0, 0), new StretchMode(null));
        Add(slide, "video", 50, new VideoFrame(new LinkedMedia(s_link)) { Fill = poster });
        Add(slide, "linkedPoster", 200, new VideoFrame(new LinkedMedia(s_link)) { Fill = new PictureFill(new Blip(link: new Uri("https://example.invalid/poster.png"))) });
        Add(slide, "audio", 350, new AudioFrame(new LinkedMedia(s_link)));
        return slide;
    }

    private static T Add<T>(Slide slide, string name, double x, T frame)
        where T : Shape
    {
        frame.Name = name;
        return FrameScene.Add(slide, frame, x, 50);
    }

    /// <summary>Fills the frame from its corner to (100, 50) in frame coordinates. A failing one draws, opens a scope and throws.</summary>
    private sealed class Contributor(ColorF color, bool fails = false, bool canRender = true) : IGraphicFrameRenderer
    {
        public bool CanRender(GraphicFrame frame)
        {
            return canRender;
        }

        public void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder)
        {
            var box = new PathBuilder().MoveTo(default).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 50)).LineTo(new Vector2(0, 50)).Close().ToPath();
            builder.FillPath(builder.AddPath(box), builder.AddPaint(new SolidPaint(color)));
            if (fails)
            {
                builder.PushLayer(LayerParams.Default);
                throw new InvalidOperationException("The contributor fails.");
            }
        }
    }
}
