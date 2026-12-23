// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>
/// The rendering rules of chapter 11 that no other scene test covers (T11.24.04), on the display list of minimal decks. The other rules are cited on the tests of
/// <c>Scene/Text</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextRenderingRuleTests
{
    [TestMethod]
    [Requirement("RR-TXT-001")]
    public void ARunThatDeclaresNoSize_IsDrawnAtItsEffectiveSize()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        Run run = paragraph.AppendRun("size", new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) });

        GlyphRun drawn = Glyphs(scene.BuildSlide(0)).Single();

        Assert.IsNull(run.Properties.Size);
        Assert.AreEqual((float)run.GetEffective().Size.ToPoints(), drawn.EmSize, 0.01f);
    }

    [TestMethod]
    [Requirement("RR-TXT-002")]
    public void AnEmptyParagraph_HasNoBulletAndTheHeightOfItsEndProperties()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene);
        body.Properties.Anchor = TextAnchor.Top;
        body.Paragraphs[0].EndProperties.Size = Length.FromPoints(10);
        body.Paragraphs[0].Properties.Bullet = new Bullet.Character("\u2022");
        Paragraph second = body.AddParagraph((string?)null);
        second.Properties.Bullet = new Bullet.None();
        _ = second.AppendRun("text", Format());

        GlyphRun low = Glyphs(scene.BuildSlide(0)).Single();
        body.Paragraphs[0].EndProperties.Size = Length.FromPoints(60);
        GlyphRun high = Glyphs(scene.BuildSlide(0)).Single();

        Assert.AreEqual("text", low.SourceText);
        Assert.IsGreaterThan(low.Origin.Y + 40, high.Origin.Y);
    }

    [TestMethod]
    [Requirement("RR-TXT-009")]
    public void HyperlinkedText_HasTheHyperlinkColourAndAnUnderline()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        _ = paragraph.AppendRun("plain ", Format());
        ScenePage without = scene.BuildSlide(0);
        Run link = paragraph.AppendRun("link", Format());
        link.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");
        RunProperties themed = Format();
        themed.Fill = Formatting.Fill.Solid(ColorSpec.FromScheme(SchemeColor.Hyperlink));
        _ = paragraph.AppendRun("themed", themed);

        ScenePage page = scene.BuildSlide(0);

        (GlyphRun Run, ColorF Color)[] runs = Colored(page);
        Assert.HasCount(3, runs);
        Assert.AreNotEqual(runs[0].Color, runs[1].Color);
        Assert.AreEqual(runs[2].Color, runs[1].Color);
        Assert.IsGreaterThan(without.DisplayList.Commands.Length + 1, page.DisplayList.Commands.Length);
    }

    [TestMethod]
    [Requirement("RR-TXT-013")]
    public void KumimojiDigitsInVerticalText_StandSideBySide()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene);
        body.Properties.VerticalType = VerticalTextKind.EastAsianVertical;
        RunProperties format = Format();
        _ = body.Paragraphs[0].AppendRun("12", format);
        int turned = scene.BuildSlide(0).Commands(Opcode.PushTransform).Length;

        body.Paragraphs[0].Runs.Single().Properties.Kumimoji = true;
        ScenePage cell = scene.BuildSlide(0);

        // A cell stands upright: its run is turned back against the text by a transform of its own.
        Assert.AreEqual(turned + 1, cell.Commands(Opcode.PushTransform).Length);
    }

    [TestMethod]
    [Requirement("RR-TXT-014")]
    public void CapsAll_DrawsCapitalsAndKeepsTheText()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        Run run = paragraph.AppendRun("abc", Format());
        run.Properties.Caps = TextCaps.All;
        GlyphRun drawn = Glyphs(scene.BuildSlide(0)).Single();

        run.Properties.Caps = null;
        run.Text = "ABC";
        GlyphRun capitals = Glyphs(scene.BuildSlide(0)).Single();
        run.Text = "abc";
        GlyphRun lower = Glyphs(scene.BuildSlide(0)).Single();

        CollectionAssert.AreEqual(capitals.GlyphIds.ToArray(), drawn.GlyphIds.ToArray());
        CollectionAssert.AreNotEqual(lower.GlyphIds.ToArray(), drawn.GlyphIds.ToArray());
        Assert.AreEqual("abc", run.Text);
    }

    [TestMethod]
    [Requirement("RR-TXT-015")]
    public void AnEmptyPlaceholder_DrawsNoPromptText()
    {
        using var scene = new TestSceneEnvironment(slides: 0) { Fonts = TestFonts.Provider };
        _ = SceneDeckFactory.TitlePlaceholder(scene, text: null);

        Assert.IsEmpty(Glyphs(scene.BuildSlide(0)));
    }

    [TestMethod]
    [Requirement("RR-TXT-016")]
    public void ProofingMarks_AreNotDrawn()
    {
        using TestSceneEnvironment scene = NewScene();
        Run run = AddText(scene).Paragraphs[0].AppendRun("speling", Format());
        ScenePage before = scene.BuildSlide(0);
        run.Properties.SpellingError = true;
        run.Properties.Dirty = true;
        run.Properties.SmartTagClean = false;
        run.Properties.SmartTagId = 1;

        ScenePage after = scene.BuildSlide(0);

        CollectionAssert.AreEqual(
            before.DisplayList.Commands.ToArray().Select(static command => command.Opcode).ToArray(),
            after.DisplayList.Commands.ToArray().Select(static command => command.Opcode).ToArray());
        Assert.AreEqual(before.DisplayList.Resources.Paints.AsSpan().Length, after.DisplayList.Resources.Paints.AsSpan().Length);
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static TextBody AddText(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 300), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody;
    }

    private static RunProperties Format()
    {
        return new RunProperties { Language = "en-US", Size = Length.FromPoints(20), Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }

    private static GlyphRun[] Glyphs(ScenePage page)
    {
        return [.. Colored(page).Select(static run => run.Run)];
    }

    private static (GlyphRun Run, ColorF Color)[] Colored(ScenePage page)
    {
        return [.. page.Commands(Opcode.DrawGlyphRun)
            .Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads))
            .Select(view => (
                (GlyphRun)page.DisplayList.Resources.GlyphRuns[view.GlyphRun],
                ((SolidPaint)page.DisplayList.Resources.Paints[view.FillPaint!.Value]).Color))];
    }
}
