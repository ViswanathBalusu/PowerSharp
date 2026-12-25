// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Highlights, underlines and strikethroughs (chapter 24 section 6.6, T24.03.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DecorationEmitterTests
{
    private const string GreenFill = "<a:uFill><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:uFill>";
    private const string BlueLine = "<a:uLn w=\"25400\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></a:uLn>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string BlackOutline = "<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"000000\"/></a:solidFill></a:ln>";

    /// <summary>Gets every value of <c>ST_TextUnderlineType</c> that draws something.</summary>
    public static IEnumerable<object[]> Underlines =>
        Enumerable.Range((int)TextUnderline.Words, TextUnderline.WavyDouble - TextUnderline.Words + 1).Select(static value => new object[] { (TextUnderline)value });

    [TestMethod]
    [Requirement("FR-SCN-138")]
    [DynamicData(nameof(Underlines))]
    public void Underline_MatchesItsSnapshot(TextUnderline underline)
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddParagraph(scene), "a b c", Red).Underline = underline;

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "Underline." + underline);
    }

    [TestMethod]
    [Requirement("FR-SCN-138")]
    public void Words_SkipsTheSpaces()
    {
        TextLayout? layout = null;
        using TestSceneEnvironment scene = NewScene(element => layout = element.Page.Texts.Single().Layout);
        Append(AddParagraph(scene), "a b c", Red).Underline = TextUnderline.Words;

        _ = scene.BuildSlide(0);

        TextDecoration underline = layout!.GetDecorations().Single();
        Assert.AreEqual(3, underline.Outline.Verbs.ToArray().Count(static verb => verb == PathVerb.MoveTo));
    }

    /// <summary>Measured in PowerPoint: an underline has the fill and the outline of the text, unless <c>a:uFill</c> and <c>a:uLn</c> say something else.</summary>
    [Requirement("RR-TXT-007")]
    [TestMethod]
    [Requirement("FR-SCN-139")]
    [DataRow(Red, "fill FF0000")]
    [DataRow(Red + "<a:uFillTx/>", "fill FF0000")]
    [DataRow(Red + GreenFill, "fill 00FF00")]
    [DataRow(Red + BlueLine, "fill FF0000, stroke 0000FF 2")]
    [DataRow(BlackOutline + Red, "fill FF0000, stroke 000000 1")]
    [DataRow(BlackOutline + Red + "<a:uLnTx/>" + GreenFill, "fill 00FF00, stroke 000000 1")]
    [DataRow(BlackOutline + Red + BlueLine + GreenFill, "fill 00FF00, stroke 0000FF 2")]
    [DataRow(BlackOutline + Red + "<a:uLn><a:noFill/></a:uLn>", "fill FF0000")]
    [DataRow("<a:noFill/>" + GreenFill, "fill 00FF00")]
    [DataRow(Red + "<a:uFill><a:noFill/></a:uFill>", "")]
    public void Underline_HasItsOwnPaintsOrThoseOfTheText(string elements, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        Append(AddParagraph(scene), "One", elements).Underline = TextUnderline.Single;

        Assert.AreEqual(expected, Describe(scene.BuildSlide(0)));
    }

    /// <summary>A strikethrough has the paints of the text, whatever the underline has.</summary>
    [TestMethod]
    [Requirement("FR-SCN-140")]
    [DataRow(TextStrike.Single, 1)]
    [DataRow(TextStrike.Double, 2)]
    public void Strikethrough_CrossesTheTextInItsPaints(TextStrike strike, int bars)
    {
        TextLayout? layout = null;
        using TestSceneEnvironment scene = NewScene(element => layout = element.Page.Texts.Single().Layout);
        Append(AddParagraph(scene), "One", BlackOutline + Red + BlueLine + GreenFill).Strike = strike;

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("fill FF0000, stroke 000000 1", Describe(page));
        TextDecoration bar = layout!.GetDecorations().Single();
        Assert.AreEqual(bars, bar.Outline.Verbs.ToArray().Count(static verb => verb == PathVerb.MoveTo));
        LayoutLine line = layout.Lines.Single();
        Assert.IsLessThan(line.BaselinePt, bar.Outline.Bounds.Bottom);
        Assert.IsGreaterThan(line.BaselinePt - (line.AscentPt / 2), bar.Outline.Bounds.Top);
    }

    [Requirement("RR-TXT-008")]
    [TestMethod]
    [Requirement("FR-SCN-137")]
    public void Highlight_IsBelowAllGlyphsOfTheLineAndHasNoOutline()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddParagraph(scene);
        Append(paragraph, "One ", Red);
        Append(paragraph, "two", BlackOutline + Red).Highlight = ColorSpec.FromSrgb(255, 255, 0);

        ScenePage page = scene.BuildSlide(0);

        Opcode[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode).Where(static code => code is Opcode.FillPath or Opcode.StrokePath or Opcode.DrawGlyphRun)];
        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.DrawGlyphRun, Opcode.DrawGlyphRun }, order);
        Assert.AreEqual("fill FFFF00", Describe(page));
    }

    private static string Describe(ScenePage page)
    {
        var parts = new List<string>();
        foreach (Command command in page.DisplayList.Commands)
        {
            if (command.Opcode == Opcode.FillPath)
            {
                parts.Add("fill " + ToHex(page, command.AsFillPath().Paint));
            }
            else if (command.Opcode == Opcode.StrokePath)
            {
                StrokePathView stroke = command.AsStrokePath();
                parts.Add("stroke " + ToHex(page, stroke.Paint) + " " + ((int)page.DisplayList.Resources.Strokes[stroke.Stroke].Width).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return string.Join(", ", parts);
    }

    private static string ToHex(ScenePage page, PaintId id)
    {
        ColorF color = ((SolidPaint)page.DisplayList.Resources.Paints[id]).Color;
        return string.Concat(new[] { color.R, color.G, color.B }.Select(static part => ((int)((part * 255) + 0.5f)).ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static TestSceneEnvironment NewScene(System.Action<ElementContext>? afterText = null)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing, Links = afterText is null ? null : new TestPart(afterText) };
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
    }

    private static Paragraph AddParagraph(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody.Paragraphs[0];
    }

    private static RunProperties Append(Paragraph paragraph, string text, string elements)
    {
        RunProperties properties = paragraph.AppendRun(text, new RunProperties { Language = "en-US", Latin = new TextFont(TestFonts.DefaultRegularFamily) }).Properties;
        RunXml.Declare(properties, elements);
        return properties;
    }
}
