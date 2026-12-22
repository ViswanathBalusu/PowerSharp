// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Vertical text, columns and overflow (T24.03.06). The rules were measured in pictures of PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class VerticalAndOverflowTests
{
    private const string Cjk = "\u6F22\u5B57";
    private const string Words = "alpha bravo charlie delta echo foxtrot golf hotel india juliet kilo lima mike november oscar papa quebec romeo sierra tango";

    /// <summary>In every mode the column is found by its direction on the page; ideographs and stacked letters stand upright.</summary>
    [TestMethod]
    [Requirement("FR-SCN-132")]
    [DataRow(VerticalTextKind.Horizontal, true, true)]
    [DataRow(VerticalTextKind.Vertical, false, false)]
    [DataRow(VerticalTextKind.Vertical270, false, false)]
    [DataRow(VerticalTextKind.EastAsianVertical, true, false)]
    [DataRow(VerticalTextKind.MongolianVertical, true, false)]
    [DataRow(VerticalTextKind.WordArtVertical, true, true)]
    [DataRow(VerticalTextKind.WordArtVerticalRtl, true, true)]
    public void VerticalText_TurnsTheRightGlyphs(VerticalTextKind direction, bool isCjkUpright, bool isLatinUpright)
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene, 200, 400);
        body.Properties.VerticalType = direction;
        _ = body.Paragraphs[0].AppendRun(Cjk + "ab", Format());

        PlacedGlyph[] glyphs = GetGlyphs(scene.BuildSlide(0));

        Assert.HasCount(4, glyphs);
        CollectionAssert.AreEqual(new[] { isCjkUpright, isCjkUpright, isLatinUpright, isLatinUpright }, glyphs.Select(static glyph => glyph.IsUpright).ToArray());
        bool isVertical = direction != VerticalTextKind.Horizontal;
        Vector2 step = glyphs[1].Origin - glyphs[0].Origin;
        Assert.AreEqual(isVertical, Math.Abs(step.Y) > 1, $"{step}");
        Assert.AreEqual(!isVertical, Math.Abs(step.X) > 1, $"{step}");
    }

    /// <summary>Ideographs, and Latin letters that lie on their side, are centered on one line, whatever their sizes are.</summary>
    [TestMethod]
    [Requirement("FR-SCN-132")]
    public void EastAsianVertical_CentersEveryRunOnTheColumn()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene, 200, 400);
        body.Properties.VerticalType = VerticalTextKind.EastAsianVertical;
        _ = body.Paragraphs[0].AppendRun(Cjk, Format(40));
        _ = body.Paragraphs[0].AppendRun("a", Format(40));
        _ = body.Paragraphs[0].AppendRun("b", Format(10));

        PlacedGlyph[] glyphs = GetGlyphs(scene.BuildSlide(0));

        // The baseline of a turned letter is to the left of the center by half of its ascent less its descent.
        FontFaceMetrics metrics = glyphs[2].Run.Face.Metrics;
        float half = (metrics.Ascender + metrics.Descender) / 2;
        float center = glyphs[2].Origin.X + (40 * half);
        Assert.AreEqual(center, glyphs[3].Origin.X + (10 * half), 0.01f);
        float advance = glyphs[0].Run.Face.GetHorizontalAdvance(glyphs[0].Run.GetGlyphId(0));
        Assert.AreEqual(center, glyphs[0].Origin.X + (40 * advance / 2), 0.01f);
    }

    [TestMethod]
    [Requirement("FR-SCN-133")]
    [DataRow(false)]
    [DataRow(true)]
    public void ThreeColumns_RunInTheirDirection(bool isRightToLeft)
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene, 440, 60);
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Left;
        body.Properties.ColumnCount = 3;
        body.Properties.ColumnSpacing = Length.FromPoints(10);
        body.Properties.RightToLeftColumns = isRightToLeft;
        _ = body.Paragraphs[0].AppendRun(Words, Format(14));

        float[] starts = [.. GetGlyphs(scene.BuildSlide(0)).GroupBy(static glyph => glyph.Run).Select(static run => run.First().Origin.X).Select(static x => MathF.Round(x, 1)).Distinct()];

        // The box starts at 100; its insets are 7.2 and the columns (440 - 14.4 - 20) / 3 wide.
        float[] expected = [107.2f, 252.4f, 397.6f];
        CollectionAssert.AreEqual(isRightToLeft ? expected.Reverse().ToArray() : expected, starts);
    }

    /// <summary>The clip is the text rectangle before the insets; PowerPoint also cuts text that ends with an ellipsis there.</summary>
    [TestMethod]
    [Requirement("FR-SCN-134")]
    [Requirement("RR-SCN-018")]
    [DataRow(TextVerticalOverflow.Overflow, false)]
    [DataRow(TextVerticalOverflow.Clip, true)]
    [DataRow(TextVerticalOverflow.Ellipsis, true)]
    public void VerticalOverflow_ClipsToTheTextRectangle(TextVerticalOverflow overflow, bool isClipped)
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene, 150, 50);
        body.Properties.VerticalOverflow = overflow;
        _ = body.Paragraphs[0].AppendRun(Words, Format(14));

        ScenePage page = scene.BuildSlide(0);

        Command[] clips = page.Commands(Opcode.PushClip);
        Assert.HasCount(isClipped ? 1 : 0, clips);
        if (isClipped)
        {
            PushClipView clip = clips[0].AsPushClip();
            RectangleF bounds = page.DisplayList.Resources.Paths[clip.Path].Bounds;
            Assert.IsTrue(clip.Antialias);
            Assert.AreEqual(50f, bounds.Height, 1e-3f);
            Assert.IsGreaterThan(1000f, bounds.Width);
        }

        string text = string.Concat(GetGlyphs(page).Select(static glyph => glyph.Run).Distinct().Select(static run => run.SourceText));
        Assert.AreEqual(overflow == TextVerticalOverflow.Ellipsis, text.EndsWith('\u2026'), text);
        Assert.AreEqual(overflow == TextVerticalOverflow.Overflow, text.EndsWith("tango", StringComparison.Ordinal), text);
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static TextBody AddText(TestSceneEnvironment scene, double width, double height)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, width, height), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        shape.TextBody.Properties.Anchor = TextAnchor.Top;
        return shape.TextBody;
    }

    private static RunProperties Format(double size = 18)
    {
        return new RunProperties
        {
            Language = "ja-JP",
            Size = Length.FromPoints(size),
            Latin = new TextFont(TestFonts.DefaultRegularFamily),
            EastAsian = new TextFont(TestFonts.DefaultEastAsianFamily),
        };
    }

    // The glyphs on the page: the transform of the commands times that of the glyph.
    private static PlacedGlyph[] GetGlyphs(ScenePage page)
    {
        var result = new List<PlacedGlyph>();
        var transforms = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        foreach (Command command in page.DisplayList.Commands)
        {
            if (command.Opcode == Opcode.PushTransform)
            {
                transforms.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * transforms.Peek());
            }
            else if (command.Opcode == Opcode.PopTransform)
            {
                _ = transforms.Pop();
            }
            else if (command.Opcode == Opcode.DrawGlyphRun)
            {
                var run = (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
                result.AddRange(GlyphRunGeometry.GetGlyphTransforms(run).Select(glyph => glyph * transforms.Peek()).Select(matrix => new PlacedGlyph(run, matrix.Translation, matrix.M11 > 0.5f)));
            }
        }

        return [.. result];
    }

    private sealed record PlacedGlyph(GlyphRun Run, Vector2 Origin, bool IsUpright);
}
