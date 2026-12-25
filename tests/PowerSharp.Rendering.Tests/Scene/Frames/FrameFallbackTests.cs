// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Numerics;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>What is drawn for a frame that its contributor does not draw (T24.07.03, FR-SCN-237, FR-SCN-512).</summary>
[TestClass]
public sealed class FrameFallbackTests
{
    [TestMethod]
    public void ThrowingContributor_LeavesNoPartialCommandsAndIsReportedWithItsType()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], FrameScene.Chart());
        var charts = new FrameScene.Renderer(static builder =>
        {
            builder.PushLayer(LayerParams.Default);
            throw new InvalidOperationException();
        });

        ScenePage page = FrameScene.Build(scene, SceneContributors.Default with { Charts = charts });

        Assert.AreEqual(string.Empty, FrameScene.Order(page));
        scene.Sink.AssertCodes("PS2405");
        scene.Sink.AssertArgument("PS2405", "contributor", "chart");
        scene.Sink.AssertArgument("PS2405", "exception", "InvalidOperationException");
    }

    [TestMethod]
    public void ContributorThatLeavesAScopeOpen_IsNotDrawn()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], FrameScene.Chart());
        var charts = new FrameScene.Renderer(static builder => builder.PushLayer(LayerParams.Default));

        ScenePage page = FrameScene.Build(scene, SceneContributors.Default with { Charts = charts });

        Assert.AreEqual(string.Empty, FrameScene.Order(page));
        scene.Sink.AssertCodes("PS2405");
    }

    [TestMethod]
    public void Cancellation_Propagates()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = FrameScene.Add(scene.Presentation.Slides[0], FrameScene.Chart());
        var charts = new FrameScene.Renderer(static _ => throw new OperationCanceledException());

        Assert.ThrowsExactly<OperationCanceledException>(() => FrameScene.Build(scene, SceneContributors.Default with { Charts = charts }));
    }

    [TestMethod]
    public void TableEffects_WrapWhatTheContributorDrew()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Table table = FrameScene.Add(scene.Presentation.Slides[0], new Table("http://schemas.openxmlformats.org/drawingml/2006/table"));
        table.Effects = new EffectList(OuterShadow: new OuterShadow(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(4), Length.FromPoints(3), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, true));

        ScenePage page = FrameScene.Build(scene, SceneContributors.Default with { Tables = new FrameScene.Renderer() });

        Assert.AreEqual("PushLayer DrawList PopLayer", FrameScene.Order(page));
    }

    [TestMethod]
    public void SmartArtWithoutContributor_DrawsTheShapesOfItsDrawing()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SmartArtFrame frame = FrameScene.Add(scene.Presentation.Slides[0], new SmartArtFrame(), x: 100, y: 50, width: 300, height: 200);
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(TestSceneEnvironment.Box(10, 20, 80, 40).Location, TestSceneEnvironment.Box(10, 20, 80, 40).Size, null, null, null),
            Geometry = new PresetGeometry(PresetShape.Rectangle, []),
        };
        properties.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        frame.Diagram.LoadLater(() => new SmartArtDrawing([new SmartArtDrawingShape("{1}", "one", properties)]));
        long version = scene.Presentation.Version;

        ScenePage page = FrameScene.Build(scene);

        Assert.AreEqual("FillPath", FrameScene.Order(page).Split(' ')[0]);
        Command push = page.DisplayList.Commands.ToArray().First(command => command.Opcode == Opcode.PushTransform);
        Assert.AreEqual(new Vector2(110, 70), Vector2.Transform(Vector2.Zero, push.AsPushTransform(page.DisplayList.Payloads).Transform));
        Assert.AreEqual(version, scene.Presentation.Version);
        scene.Sink.AssertNone();
    }

    /// <summary>
    /// Measured in PowerPoint 16.0 build 20625: the box of the text stays where the drawing puts it while the shape turns, the two rotations add up, and flips change
    /// nothing. The middle of the box is at (100 + 60, 50 + 40).
    /// </summary>
    [TestMethod]
    [DataRow(15, 0, false, false, 15)]
    [DataRow(15, -15, false, false, 0)]
    [DataRow(90, -90, false, false, 0)]
    [DataRow(15, 30, false, false, 45)]
    [DataRow(30, 0, false, true, 30)]
    [DataRow(30, 0, true, false, 30)]
    public void SmartArtText_TurnsWithItsShape(int shape, int text, bool flipHorizontal, bool flipVertical, int expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = PowerSharp.Testing.Fonts.TestFonts.Provider };
        SmartArtFrame frame = FrameScene.Add(scene.Presentation.Slides[0], new SmartArtFrame(), x: 100, y: 50, width: 300, height: 200);
        Rect2D box = TestSceneEnvironment.Box(0, 0, 200, 100);
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(box.Location, box.Size, Angle.FromDegrees(shape), flipHorizontal, flipVertical),
            Geometry = new PresetGeometry(PresetShape.Rectangle, []),
        };
        using var words = new TestSceneEnvironment(slides: 1);
        AutoShape source = words.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, box, "Beta");
        source.TextBody!.Properties.Anchor = RichText.TextAnchor.Center;
        source.TextBody.Paragraphs[0].Properties.Alignment = RichText.TextAlignment.Center;
        Rect2D area = TestSceneEnvironment.Box(20, 10, 80, 60);
        var place = new DeclaredTransform(area.Location, area.Size, Angle.FromDegrees(text), null, null);
        frame.Diagram.LoadDrawing(new SmartArtDrawing([new SmartArtDrawingShape("{1}", "one", properties, text: source.TextBody.Clone(), textTransform: place)]));

        ScenePage page = FrameScene.Build(scene);

        Matrix3x2 matrix = page.DisplayList.Commands.ToArray().Last(static command => command.Opcode == Opcode.PushTransform).AsPushTransform(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(expected, Math.Atan2(matrix.M12, matrix.M11) * 180 / Math.PI, 0.01);
        Assert.IsGreaterThan(0f, matrix.GetDeterminant());

        // The text starts left of the middle by half its width, which is less than half the box.
        var run = (Graphics.Text.GlyphRun)page.DisplayList.Resources.GlyphRuns[page.Commands(Opcode.DrawGlyphRun).Single().AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
        Assert.IsLessThan(40f, Vector2.Distance(new Vector2(160, 90), Vector2.Transform(new Vector2(run.Origin.X, run.Origin.Y), matrix)));
    }

    [TestMethod]
    public void FallbackPictureOfTheBlock_IsDrawnInTheFrame()
    {
        using var saved = new MemoryStream();
        using (var scene = new TestSceneEnvironment(slides: 1))
        {
            Slide slide = scene.Presentation.Slides[0];
            _ = Pictures.PictureScene.AddPicture(scene, new PictureFill(new Blip(Pictures.PictureScene.AddImage(scene)), mode: new StretchMode(null)));
            scene.Presentation.Save(saved, DocumentFormat.Pptx);
        }

        using var loaded = Presentation.Load(new MemoryStream(WrapInAlternateContent(saved.ToArray())));
        var sink = new RecordingDiagnosticsSink();
        using var session = RenderSession.Create(loaded, new RenderOptions { Diagnostics = sink });

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides).Single());

        Shape frame = loaded.Slides[0].Shapes.Shapes.Single(shape => shape is UnknownGraphicFrame);
        Assert.IsNotNull(frame.AlternateContent);
        Assert.HasCount(2, page.Commands(Opcode.DrawImage).ToArray());
        sink.AssertNone();
    }

    /// <summary>Puts a frame whose fallback is the picture of the slide in front of that picture.</summary>
    internal static byte[] WrapInAlternateContent(byte[] package, string uri = "urn:example:unknown")
    {
        var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            int start = xml.IndexOf("<p:pic>", StringComparison.Ordinal);
            int end = xml.IndexOf("</p:pic>", StringComparison.Ordinal) + "</p:pic>".Length;
            string picture = xml[start..end];
            string block = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">"
                + "<mc:Choice xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" Requires=\"p14\">"
                + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"90\" name=\"chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
                + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1270000\" cy=\"635000\"/></p:xfrm>"
                + "<a:graphic><a:graphicData uri=\"" + uri + "\"/></a:graphic></p:graphicFrame></mc:Choice>"
                + "<mc:Fallback>" + picture + "</mc:Fallback></mc:AlternateContent>";
            xml = xml.Insert(end, block);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return stream.ToArray();
    }
}
