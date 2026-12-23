// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Ranges of a text at (100, 100) whose characters are 10 points wide and whose lines are 24 points high.</summary>
[TestClass]
[Requirement("RR-ANI-007")]
[Requirement("RR-ANI-008")]
public sealed class AnimatedTextTests
{
    [TestMethod]
    public void HiddenParagraph_KeepsItsRoom()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("one two\nthree\nfour", height: 72);
        (string Text, double X, double Y)[] all = AnimatedSceneProbe.Texts(Build(deck, null));

        (string Text, double X, double Y)[] shown = AnimatedSceneProbe.Texts(Build(deck, new TargetAnimationState { TextRanges = [Hidden(8, 5)] }));

        Assert.HasCount(3, all);
        Assert.AreSequenceEqual(new[] { all[0], all[2] }, shown);
        Assert.AreEqual(all[0].Y + 48, shown[1].Y, 0.01);
    }

    [TestMethod]
    public void RangeInsideAParagraph_IsCutOutAtItsCharacters()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("one two six");

        (string Text, double X, double Y)[] shown = AnimatedSceneProbe.Texts(Build(deck, new TargetAnimationState { TextRanges = [Hidden(4, 3)] }));

        // Seven characters stand before the space that follows the hidden word.
        Assert.AreEqual("one | six", string.Join('|', shown.Select(static run => run.Text)));
        Assert.AreEqual(100, shown[0].X, 0.01);
        Assert.AreEqual(170, shown[1].X, 0.01);
    }

    [TestMethod]
    public void Range_IsScaledAboutItsOwnCenter()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("one two\nthree", height: 48);
        double baseline = AnimatedSceneProbe.Texts(Build(deck, null))[1].Y;

        (string Text, double X, double Y)[] shown = AnimatedSceneProbe.Texts(Build(deck, new TargetAnimationState { TextRanges = [new TextRangeState(8, 5) { ScaleX = 2, ScaleY = 2 }] }));

        // The paragraph is 50 points wide with its center at 125, and its line is centered at 136.
        Assert.AreEqual(100, shown[0].X, 0.01);
        Assert.AreEqual(75, shown[1].X, 0.01);
        Assert.AreEqual(136 + (2 * (baseline - 136)), shown[1].Y, 0.01);
    }

    [TestMethod]
    public void ColorAndOpacity_BelongToTheRange()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("one two\nthree", height: 48);
        var state = new TextRangeState(0, 7) { Opacity = 0.5, Colors = new AnimatedColors(null, null, new Rgba32(0, 255, 0, 255), null) };

        ScenePage page = Build(deck, new TargetAnimationState { TextRanges = [state] });

        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        ColorF[] colors = AnimatedSceneProbe.TextColors(page);
        Assert.HasCount(2, colors);
        Assert.AreEqual(new ColorF(0, 1, 0, 1), colors[0]);
        Assert.AreEqual(AnimatedSceneProbe.TextColors(Build(deck, null))[1], colors[1]);
    }

    [TestMethod]
    public void HiddenText_LeavesOnlyTheShape()
    {
        using var deck = new FitTestDeck();
        AutoShape shape = Filled(deck, "abc");

        ScenePage page = Build(deck, new TargetAnimationState { TextRanges = [Hidden(0, 3)] });

        Assert.IsEmpty(AnimatedSceneProbe.Texts(page));
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.IsNotNull(shape);
        Assert.AreEqual(1, image.AlphaOfRed(150, 110), 0.01);
    }

    [TestMethod]
    public void HiddenBackground_LeavesOnlyTheText()
    {
        using var deck = new FitTestDeck();
        _ = Filled(deck, "abc");

        ScenePage page = Build(deck, new TargetAnimationState { Background = new BackgroundAnimationState { IsVisible = false } });

        Assert.HasCount(1, AnimatedSceneProbe.Texts(page));
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(0, image.AlphaOfRed(150, 110), 0.01);
    }

    [TestMethod]
    public void OpacityOfTheBackground_IsNotThatOfTheText()
    {
        using var deck = new FitTestDeck();
        _ = Filled(deck, "abc");

        ScenePage page = Build(deck, new TargetAnimationState { Background = new BackgroundAnimationState { Opacity = 0.25 } });

        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(0.25, image.AlphaOfRed(150, 110), 0.01);
        int depth = 0;
        foreach (Command command in page.DisplayList.Commands)
        {
            depth += command.Opcode switch { Opcode.PushLayer => 1, Opcode.PopLayer => -1, _ => 0 };
            Assert.IsFalse(command.Opcode == Opcode.DrawGlyphRun && depth > 0);
        }
    }

    [TestMethod]
    public void BulletOfAHiddenParagraph_IsHiddenToo()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("one\ntwo", height: 48);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Character("-");
        }

        int all = AnimatedSceneProbe.Texts(Build(deck, null)).Length;
        (string Text, double X, double Y)[] shown = AnimatedSceneProbe.Texts(Build(deck, new TargetAnimationState { TextRanges = [Hidden(4, 3)] }));

        Assert.AreEqual(4, all);
        Assert.AreEqual("-|one", string.Join('|', shown.Select(static run => run.Text)));
    }

    private static TextRangeState Hidden(int start, int length)
    {
        return new TextRangeState(start, length) { IsVisible = false };
    }

    private static AutoShape Filled(FitTestDeck deck, string text)
    {
        var shape = (AutoShape)deck.AddTextBox(text).Owner!;
        shape.Format.Fill = Formatting.Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        return shape;
    }

    private static ScenePage Build(FitTestDeck deck, TargetAnimationState? state)
    {
        using var session = RenderSession.Create(deck.Presentation, state is null ? new RenderOptions() : AnimatedSceneProbe.Options((deck.Slide.Shapes.Shapes[0], state)), deck.Fonts);
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }
}
