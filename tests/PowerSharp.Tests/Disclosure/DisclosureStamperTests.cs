// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Disclosure;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-163")]
[Requirement("RR-ENH-003")]
public sealed class DisclosureStamperTests
{
    [TestMethod]
    public void TheText_StandsOnTheSlidesOfTheModelAlone()
    {
        using Presentation deck = ProvenanceDecks.Generated();

        AutoShape shape = DisclosureStamper.Stamp(deck).Single();

        Assert.IsTrue(deck.Slides[0].Shapes.Shapes.Contains(shape));
        Assert.IsFalse(deck.Slides[1].Shapes.Descendants().Any(DisclosureStamper.IsStamp));
        Assert.AreEqual("Contains AI-generated content", shape.TextBody!.GetPlainText());
        Assert.IsTrue(shape.IsDecorative);
        RunProperties run = shape.TextBody.Paragraphs[0].Runs.Single().Properties;
        Assert.AreEqual(Length.FromPoints(8), run.Size);
        Assert.AreEqual(new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1).WithAlpha(Ratio.FromPercent(70))), run.Fill);
        Assert.AreEqual(TextAlignment.Right, shape.TextBody.Paragraphs[0].Properties.Alignment);
    }

    [TestMethod]
    public void EveryPosition_IsInsideTheSlide()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        foreach (RectAlignment position in Enum.GetValues<RectAlignment>())
        {
            AutoShape shape = DisclosureStamper.Stamp(deck, new DisclosureOptions { Position = position, Margin = Length.FromInches(50), FontSize = Length.FromPoints(400) }).Single();

            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            Assert.IsTrue(frame.X >= Length.Zero && frame.Y >= Length.Zero && frame.X + frame.Width <= deck.SlideSize.Width && frame.Y + frame.Height <= deck.SlideSize.Height, position.ToString());
        }
    }

    [TestMethod]
    public void StampingAgain_IsTheSameAsStampingOnce()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        AutoShape first = DisclosureStamper.Stamp(deck).Single();
        byte[] once = ObjectDecks.Save(deck);

        Assert.AreSame(first, DisclosureStamper.Stamp(deck).Single());
        CollectionAssert.AreEqual(once, ObjectDecks.Save(deck));

        // A renamed text box is still found, also in the saved file.
        first.Name = "Footnote";
        using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));
        AutoShape again = DisclosureStamper.Stamp(loaded, new DisclosureOptions { Text = "Enth\u00E4lt KI-Inhalte" }).Single();
        Assert.AreEqual("Enth\u00E4lt KI-Inhalte", again.TextBody!.GetPlainText());
        Assert.AreEqual(1, loaded.Slides[0].Shapes.Descendants().Count(DisclosureStamper.IsStamp));
    }

    [TestMethod]
    public void Removing_TakesThemAllAway()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        int shapes = deck.Slides[0].Shapes.Descendants().Count();
        _ = DisclosureStamper.Stamp(deck);

        Assert.AreEqual(1, DisclosureStamper.Remove(deck));
        Assert.AreEqual(0, DisclosureStamper.Remove(deck));
        Assert.AreEqual(shapes, deck.Slides[0].Shapes.Descendants().Count());
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        DisclosureOptions[] wrong =
        [
            new() { Text = " " }, new() { Text = "a\nb" }, new() { Text = new string('a', 501) }, new() { Position = (RectAlignment)99 }, new() { Margin = new Length(-1) },
            new() { FontSize = Length.Zero }, new() { Opacity = Ratio.Zero }, new() { Opacity = Ratio.FromPercent(101) },
        ];
        using Presentation deck = ProvenanceDecks.Generated();
        foreach (DisclosureOptions options in wrong)
        {
            _ = Assert.Throws<ArgumentException>(() => DisclosureStamper.Stamp(deck, options));
        }
    }
}
