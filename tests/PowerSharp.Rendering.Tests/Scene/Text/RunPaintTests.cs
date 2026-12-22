// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>The fills and outlines of runs (T24.03.03, FR-SCN-135, FR-SCN-136).</summary>
[TestClass]
public sealed class RunPaintTests
{
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Gradient = "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\"/></a:gs></a:gsLst><a:lin ang=\"0\"/></a:gradFill>";
    private const string Pattern = "<a:pattFill prst=\"lgCheck\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"0000FF\"/></a:bgClr></a:pattFill>";

    [TestMethod]
    public void SolidRun_MatchesTheSnapshot()
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "Red", Red);

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "SolidRun");
    }

    [TestMethod]
    public void GradientOverThreeLines_MatchesTheSnapshot()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene);
        Append(body.Paragraphs[0], "One", Gradient);
        Append(body.AddParagraph(), "Second", Gradient);
        Append(body.AddParagraph(), "Three", Gradient);

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "GradientLines");
    }

    [TestMethod]
    public void PatternRun_MatchesTheSnapshot()
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "Checks", Pattern);

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "PatternRun");
    }

    [TestMethod]
    public void OutlineWithoutFill_MatchesTheSnapshot()
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "Hollow", "<a:ln w=\"25400\">" + Red + "<a:prstDash val=\"dash\"/></a:ln>", "<a:noFill/>");

        ScenePage page = scene.BuildSlide(0);

        DrawGlyphRunView draw = Draws(page).Single();
        Assert.IsNull(draw.FillPaint);
        Assert.IsNotNull(draw.StrokePaint);
        TestSceneEnvironment.AssertSnapshot(page, "HollowRun");
    }

    /// <summary>Measured: every line has a gradient of its own, from its first to its last visible character, which all its runs share.</summary>
    [TestMethod]
    public void Gradient_SpansTheLineAndNotTheRun()
    {
        TextLayout? layout = null;
        using TestSceneEnvironment scene = NewScene(element => layout = element.Page.Texts.Single().Layout);
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        Append(paragraph, "One ", Gradient);
        Append(paragraph, "two", Red);
        Append(paragraph, "three  ", Gradient);

        ScenePage page = scene.BuildSlide(0);

        LinearGradientPaint[] paints = [.. Draws(page).Select(draw => page.DisplayList.Resources.Paints[draw.FillPaint!.Value]).OfType<LinearGradientPaint>()];
        Assert.HasCount(2, paints);
        Assert.AreEqual(paints[0], paints[1]);
        RectangleF line = layout!.Lines.Single().Bounds;
        Assert.AreEqual(line.Left, Vector2.Transform(ToVector(paints[0].Start), paints[0].Transform).X, 0.01f);
        Assert.AreEqual(line.Right, Vector2.Transform(ToVector(paints[0].End), paints[0].Transform).X, 0.01f);
    }

    /// <summary>Measured: the box of the line ends at the ascent and the descent, however far the lines are apart.</summary>
    [TestMethod]
    public void LineBox_IgnoresTheLineSpacingAndHoldsTheBullet()
    {
        TextLayout? layout = null;
        TextLineFrame frame = default;
        using TestSceneEnvironment scene = NewScene(element =>
        {
            layout = element.Page.Texts.Single().Layout;
            frame = TextLineFrame.Of(element, layout, 0, Matrix3x2.Identity);
        });
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(200));
        paragraph.Properties.Bullet = new Bullet.Character("-");
        Append(paragraph, "One", Red);

        _ = scene.BuildSlide(0);

        LayoutLine line = layout!.Lines[0];
        Assert.AreEqual(line.AscentPt + line.DescentPt, frame.Box.Height, 0.01f);
        Assert.AreEqual(line.BaselinePt - line.AscentPt, frame.Box.Top, 0.01f);
        Assert.AreEqual(layout.Bullets.Single().Bounds.Left, frame.Box.Left, 0.01f);
        Assert.AreEqual(line.Bounds.Right, frame.Box.Right, 0.01f);
    }

    /// <summary>The effective formatting drops picture fills until T11.28.01, so the formatting is given here.</summary>
    [TestMethod]
    public void PictureRun_IsClippedToItsGlyphs()
    {
        RectangleF box = default;
        ImageReference? image = null;
        using TestSceneEnvironment scene = NewScene(element =>
        {
            SceneText text = element.Page.Texts.Single();
            var frame = TextLineFrame.Of(element, text.Layout, 0, text.Transform);
            box = frame.Box;
            PositionedGlyphRun run = text.Layout.GlyphRuns.Single();
            TextPaintSource source = element.Page.TextInputs.Paints[run.Style.StyleKey];
            var fill = new PictureFill(new Blip(image!), mode: new StretchMode(null));
            GlyphRunEmitter.Emit(run, source with { Run = source.Run with { Fill = fill } }, frame);
        });
        image = PictureScene.AddImage(scene);
        Append(AddText(scene).Paragraphs[0], "Pic", Red);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushClipGlyphs DrawImage PopClip DrawGlyphRun", string.Join(' ', PictureScene.Order(page).Split(' ').SkipWhile(static name => name != "PushClipGlyphs")));
        Matrix3x2 picture = PictureScene.ImageToPage(page);
        Assert.AreEqual(box.Width, picture.M11, 0.01f);
        Assert.AreEqual(box.Height, picture.M22, 0.01f);
        Assert.IsNull(Draws(page).Last().FillPaint, "the text stays searchable");
    }

    [TestMethod]
    [DataRow("", 0.75f, "Round")]
    [DataRow(" w=\"0\"", 0f, "Round")]
    [DataRow(" w=\"38100\"", 3f, "Miter")]
    public void Outline_HasTheWidthAndTheJoinOfTheLine(string width, float expected, string join)
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "One", "<a:ln" + width + ">" + Gradient + (join == "Miter" ? "<a:miter lim=\"800000\"/>" : string.Empty) + "</a:ln>", Red);

        ScenePage page = scene.BuildSlide(0);

        DrawGlyphRunView draw = Draws(page).Single();
        var stroke = (StrokeStyle)page.DisplayList.Resources.Strokes[draw.Stroke!.Value];
        Assert.AreEqual(expected, stroke.Width);
        Assert.AreEqual(join, stroke.Join.ToString());
        Assert.IsInstanceOfType<LinearGradientPaint>(page.DisplayList.Resources.Paints[draw.StrokePaint!.Value]);
        Assert.IsInstanceOfType<SolidPaint>(page.DisplayList.Resources.Paints[draw.FillPaint!.Value]);
    }

    [TestMethod]
    public void OutlineWithNoFill_DrawsNoStroke()
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "One", "<a:ln w=\"25400\"><a:noFill/></a:ln>", Red);

        Assert.IsNull(Draws(scene.BuildSlide(0)).Single().StrokePaint);
    }

    /// <summary>Measured: an underline has the gradient of its line.</summary>
    [TestMethod]
    public void Underline_HasThePaintOfTheText()
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddText(scene).Paragraphs[0], "One", Gradient).Underline = TextUnderline.Single;

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(Draws(page).Single().FillPaint, page.Commands(Opcode.FillPath).Last().AsFillPath().Paint);
    }

    private static TestSceneEnvironment NewScene(Action<ElementContext>? afterText = null)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = afterText is null ? TestPart.Nothing : new TestPart(afterText) };
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
    }

    private static TextBody AddText(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody;
    }

    /// <summary>The model has no typed members for the fill and the line of a run until T11.28.01.</summary>
    private static RunProperties Append(Paragraph paragraph, string text, params string[] elements)
    {
        const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
        RunProperties properties = paragraph.AppendRun(text, new RunProperties { Language = "en-US", Latin = new TextFont(TestFonts.DefaultRegularFamily) }).Properties;
        for (int i = 0; i < elements.Length; i++)
        {
            string xml = elements[i];
            string name = xml[3..xml.IndexOfAny([' ', '>', '/'], 3)];
            properties.Preserved.Add(PreservedPayload.CreateXml(
                PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.AfterChild(i), DrawingMl, name, xml, "a", [new PreservedNamespace("a", DrawingMl)]));
        }

        return properties;
    }

    private static DrawGlyphRunView[] Draws(ScenePage page)
    {
        return [.. page.Commands(Opcode.DrawGlyphRun).Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads))];
    }

    private static Vector2 ToVector(PointF point)
    {
        return new Vector2(point.X, point.Y);
    }
}
