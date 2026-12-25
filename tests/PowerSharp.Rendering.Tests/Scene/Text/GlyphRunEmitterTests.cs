// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Text bodies as glyph runs (T24.03.02, FR-SCN-130, FR-SCN-147, RR-SCN-005).</summary>
[TestClass]
public sealed class GlyphRunEmitterTests
{
    private const string Arabic = "\u0633\u0644\u0627\u0645";

    [TestMethod]
    [DataRow("office", "en-US")]
    [DataRow(Arabic, "ar-SA")]
    public void Run_CarriesTheTextTheClustersAndTheLanguage(string text, string language)
    {
        using TestSceneEnvironment scene = NewScene();
        AddText(scene).Paragraphs[0].AppendRun(text, Format(language));

        GlyphRun run = GetRuns(scene.BuildSlide(0)).Single();

        Assert.AreEqual(text, run.SourceText);
        Assert.AreEqual(language, run.Language);
        Assert.AreEqual(language == "ar-SA", run.IsRightToLeft);
        int[] covered = new int[text.Length];
        foreach (GlyphCluster cluster in run.Clusters.ToArray().Distinct())
        {
            for (int i = cluster.Start; i < cluster.End; i++)
            {
                covered[i]++;
            }
        }

        Assert.IsTrue(covered.All(static count => count == 1), "every character is in one cluster");
        Assert.AreEqual(run.GlyphCount, run.Clusters.Length);
        scene.Sink.AssertNone();
    }

    /// <summary>Latin, Arabic and Latin in a paragraph from left to right: the Arabic word is between the others.</summary>
    [TestMethod]
    public void MixedDirections_AreDrawnInVisualOrder()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        _ = paragraph.AppendRun("abc ", Format("en-US"));
        _ = paragraph.AppendRun(Arabic + " " + Arabic, Format("ar-SA"));
        _ = paragraph.AppendRun(" def", Format("en-US"));

        GlyphRun[] runs = GetRuns(scene.BuildSlide(0));

        Assert.IsGreaterThanOrEqualTo(3, runs.Length);
        CollectionAssert.AreEqual(runs.OrderBy(static run => run.Origin.X).ToArray(), runs);
        Assert.AreEqual((0, "en-US"), (runs[0].BidiLevel, runs[0].Language));
        Assert.AreEqual((0, "en-US"), (runs[^1].BidiLevel, runs[^1].Language));
        Assert.IsTrue(runs[1..^1].Any(static run => run.BidiLevel == 1 && run.Language == "ar-SA"));
    }

    [TestMethod]
    public void TwoParagraphs_MatchTheSnapshot()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene);
        _ = body.Paragraphs[0].AppendRun("One", Format("en-US"));
        _ = body.AddParagraph().AppendRun("Two", Format("en-US"));

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "TwoParagraphs");
    }

    /// <summary>The link is in the second paragraph; its box starts where the text before it ends and is as high as the line.</summary>
    [TestMethod]
    public void Hyperlink_RecordsItsLineBoxes()
    {
        SceneText? text = null;
        using TestSceneEnvironment scene = NewScene(SceneComponents.Default with { Links = new TestPart(element => text = element.Page.Texts.Single()) });
        TextBody body = AddText(scene);
        _ = body.Paragraphs[0].AppendRun("One", Format("en-US"));
        Paragraph paragraph = body.AddParagraph();
        _ = paragraph.AppendRun("see ", Format("en-US"));
        RunProperties linked = Format("en-US");
        linked.ClickHyperlink = Hyperlink.NextSlide;
        _ = paragraph.AppendRun("next", linked);

        _ = scene.BuildSlide(0);

        TextLinkArea link = text!.Links.Single();
        RectangleF box = link.Rectangles.Single();
        RectangleF line = text.Layout.Lines[1].Bounds;
        Assert.AreEqual(Hyperlink.NextSlide, link.Hyperlink);
        Assert.AreEqual(text.Layout.GlyphRuns[^1].Run.Origin.X, box.X, 0.01f);
        Assert.AreEqual((line.Y, line.Height), (box.Y, box.Height));
        Assert.AreEqual(line.X + line.Width, box.X + box.Width, 0.01f);
    }

    /// <summary>The highlight lies behind the text; the underline and the strikethrough, in the color of the text (white, from the style of the shape), lie on it (section 6.6.1).</summary>
    [TestMethod]
    public void Decorations_LieAroundTheGlyphsInTheirOrder()
    {
        using TestSceneEnvironment scene = NewScene(SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing });
        RunProperties format = Format("en-US");
        format.Highlight = ColorSpec.FromSrgb(255, 255, 0);
        format.Underline = TextUnderline.Single;
        format.Strike = TextStrike.Single;
        _ = AddText(scene).Paragraphs[0].AppendRun("One", format);

        ScenePage page = scene.BuildSlide(0);

        Command[] drawn = [.. page.DisplayList.Commands.ToArray().Where(static command => command.Opcode is Opcode.FillPath or Opcode.DrawGlyphRun)];
        CollectionAssert.AreEqual(
            new List<Opcode> { Opcode.FillPath, Opcode.DrawGlyphRun, Opcode.FillPath, Opcode.FillPath },
            drawn.Select(static command => command.Opcode).ToList());
        ColorF[] colors = [.. drawn.Where(static command => command.Opcode == Opcode.FillPath).Select(command => ((SolidPaint)page.DisplayList.Resources.Paints[command.AsFillPath().Paint]).Color)];
        CollectionAssert.AreEqual(new List<ColorF> { new(1, 1, 0, 1), new(1, 1, 1, 1), new(1, 1, 1, 1) }, colors);
    }

    /// <summary>PowerPoint draws the wave of a thin wavy underline one pixel wide at every resolution, and fills that of a heavy one.</summary>
    [TestMethod]
    [DataRow(TextUnderline.Wavy, true)]
    [DataRow(TextUnderline.WavyDouble, true)]
    [DataRow(TextUnderline.WavyHeavy, false)]
    public void ThinWavyUnderlines_AreHairlines(TextUnderline underline, bool expected)
    {
        using TestSceneEnvironment scene = NewScene(SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing });
        RunProperties format = Format("en-US");
        format.Underline = underline;
        _ = AddText(scene).Paragraphs[0].AppendRun("One", format);

        ScenePage page = scene.BuildSlide(0);

        Assert.HasCount(expected ? 0 : 1, page.Commands(Opcode.FillPath).ToArray());
        Assert.HasCount(expected ? 1 : 0, page.Commands(Opcode.StrokePath).ToArray());
        if (expected)
        {
            Assert.AreEqual(0f, page.DisplayList.Resources.Strokes[new StrokeId(0)].Width);
        }
    }

    [TestMethod]
    public void Handout_ShowsThePageNumberInItsPlaceholder()
    {
        using TestSceneEnvironment scene = NewScene();
        for (int i = 1; i < 7; i++)
        {
            _ = scene.AddSlide();
        }

        HandoutMaster master = DefaultTemplate.EnsureHandoutMaster(scene.Presentation);
        master.Shapes.Shapes.Clear();
        AutoShape number = master.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 200, 50), "x");
        number.Placeholder = new Placeholder(PlaceholderType.SlideNumber);
        Paragraph paragraph = number.TextBody!.Paragraphs[0];
        paragraph.RemoveItemAt(0);
        _ = paragraph.AppendField(FieldType.SlideNumber, Format("en-US"));
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        string[] texts = [.. session.GetPages(PageSelection.AllSlides).Select(page => GetRuns(session.BuildPage(page)).Single().SourceText)];

        Assert.AreEqual("1|2", string.Join('|', texts));
    }

    private static TestSceneEnvironment NewScene(SceneComponents? components = null)
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = components is null ? null : new SceneBuilder(components) };
    }

    private static TextBody AddText(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody;
    }

    private static RunProperties Format(string language)
    {
        return new RunProperties
        {
            Language = language,
            Latin = new TextFont(TestFonts.DefaultRegularFamily),
            ComplexScript = new TextFont("Noto Sans Arabic"),
        };
    }

    private static GlyphRun[] GetRuns(ScenePage page)
    {
        return [.. page.Commands(Opcode.DrawGlyphRun).Select(command => (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun])];
    }
}
