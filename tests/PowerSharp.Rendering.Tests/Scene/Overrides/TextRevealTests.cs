// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Animation;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.OverriddenElements;

/// <summary>Texts of which a part is seen (T24.18.03, FR-SCN-430). A character is 10 points wide and a line 24 points high.</summary>
[TestClass]
[Requirement("FR-SCN-430")]
public sealed class TextRevealTests
{
    private const string Text = "one two\nthree\nfour";

    [TestMethod]
    [DataRow(TextRevealUnit.Paragraph, 0, "")]
    [DataRow(TextRevealUnit.Paragraph, 2, "one two|three")]
    [DataRow(TextRevealUnit.Paragraph, 9, "one two|three|four")]
    [DataRow(TextRevealUnit.Word, 1, "one")]
    [DataRow(TextRevealUnit.Word, 3, "one two|three")]
    [DataRow(TextRevealUnit.Letter, 5, "one tw")]
    [DataRow(TextRevealUnit.Letter, 8, "one two|th")]
    public void VisibleParts_AreWhereTheWholeTextHasThem(TextRevealUnit unit, int count, string expected)
    {
        using FitTestDeck deck = CreateDeck(Text);
        (string Text, double X, double Y)[] all = AnimatedSceneProbe.Texts(Build(deck, null));

        (string Text, double X, double Y)[] shown = AnimatedSceneProbe.Texts(Build(deck, new TextReveal(unit, count)));

        Assert.AreEqual(expected, string.Join('|', shown.Select(static run => run.Text.TrimEnd())));
        for (int i = 0; i < shown.Length; i++)
        {
            Assert.AreEqual(all[i].X, shown[i].X, 0.01);
            Assert.AreEqual(all[i].Y, shown[i].Y, 0.01);
        }
    }

    [TestMethod]
    public void EmptyParagraph_CountsAsAParagraph()
    {
        using FitTestDeck deck = CreateDeck("one\n\ntwo");

        Assert.HasCount(1, AnimatedSceneProbe.Texts(Build(deck, new TextReveal(TextRevealUnit.Paragraph, 2))));
        Assert.HasCount(2, AnimatedSceneProbe.Texts(Build(deck, new TextReveal(TextRevealUnit.Paragraph, 3))));
    }

    [TestMethod]
    public void PartInProgress_HasItsOpacity()
    {
        using FitTestDeck deck = CreateDeck(Text);

        ScenePage page = Build(deck, new TextReveal(TextRevealUnit.Paragraph, 1, 0.25f));

        Assert.AreEqual("one two|three", string.Join('|', AnimatedSceneProbe.Texts(page).Select(static run => run.Text)));
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
    }

    [TestMethod]
    public void LastPartInProgress_HidesNothing()
    {
        using FitTestDeck deck = CreateDeck(Text);

        Assert.HasCount(3, AnimatedSceneProbe.Texts(Build(deck, new TextReveal(TextRevealUnit.Paragraph, 2, 0.5f))));
    }

    private static FitTestDeck CreateDeck(string text)
    {
        var deck = new FitTestDeck();
        _ = deck.AddTextBox(text, height: 72);
        return deck;
    }

    private static ScenePage Build(FitTestDeck deck, TextReveal? reveal)
    {
        Shape shape = deck.Slide.Shapes.Shapes[0];
        using var session = RenderSession.Create(deck.Presentation, VisibilityTransformOverrideTests.Options((shape, new ElementOverride(Reveal: reveal))), deck.Fonts);
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }
}
