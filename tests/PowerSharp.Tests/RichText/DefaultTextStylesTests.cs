// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Tests.Formats.Pptx.Text;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.RichText;

/// <summary>Tests of the built-in text styles of new presentations (T11.04.03, SR-TXT-144, FR-TXT-071; the values are those of spec 11 section 6.1.8).</summary>
[TestClass]
public sealed class DefaultTextStylesTests
{
    private static readonly double[] s_bodySizes = [28, 24, 20, 18, 18, 18, 18, 18, 18];

    [TestMethod]
    public void NewDeck_TitleAndBody_HaveTheBuiltInValues()
    {
        (Presentation presentation, SlideMaster master, Slide slide) = NewDeck();
        AutoShape title = Add(slide, PlaceholderType.Title, 0);
        EffectiveRunProperties titleRun = RunOf(title).GetEffective();
        Assert.AreEqual(Length.FromPoints(44), titleRun.Size);
        Assert.AreEqual(master.Theme.Fonts.Major.Latin.Typeface, titleRun.Latin.Typeface);
        Assert.AreEqual(BulletKind.None, title.TextBody!.Paragraphs[0].GetEffective().Bullet.Kind);

        for (int level = 0; level < 9; level++)
        {
            AutoShape body = Add(slide, PlaceholderType.Body, level);
            EffectiveRunProperties run = RunOf(body).GetEffective();
            EffectiveParagraphProperties paragraph = body.TextBody!.Paragraphs[0].GetEffective();
            Assert.AreEqual(Length.FromPoints(s_bodySizes[level]), run.Size, "size " + level);
            Assert.AreEqual(master.Theme.Fonts.Minor.Latin.Typeface, run.Latin.Typeface);
            Assert.AreEqual(new Length(228_600 + (457_200 * level)), paragraph.MarginLeft, "margin " + level);
            Assert.AreEqual(new Length(-228_600), paragraph.Indent);
            Assert.AreEqual(DefaultTextStyles.GetMarginLeft(level), paragraph.MarginLeft);
            Assert.AreEqual(DefaultTextStyles.HangingIndent, paragraph.Indent);
            Assert.AreEqual(BulletKind.Character, paragraph.Bullet.Kind);
        }

        AutoShape box = Add(slide, null, 0);
        Assert.AreEqual(Length.FromPoints(18), RunOf(box).GetEffective().Size);
        for (int level = 0; level < 9; level++)
        {
            Assert.AreEqual(Length.FromPoints(18), master.OtherStyle.GetLevel(level)!.DefaultRunProperties.Size);
            Assert.AreEqual(Length.FromPoints(18), presentation.DefaultTextStyle.GetLevel(level)!.DefaultRunProperties.Size);
        }
    }

    [TestMethod]
    public void Create_GivesEachPresentationAStyleOfItsOwn()
    {
        var first = Presentation.Create();
        var second = Presentation.Create();
        first.DefaultTextStyle.GetLevel(0)!.DefaultRunProperties.Size = Length.FromPoints(10);

        Assert.AreEqual(Length.FromPoints(18), second.DefaultTextStyle.GetLevel(0)!.DefaultRunProperties.Size);
        Assert.AreEqual(Length.FromPoints(18), Presentation.Create().DefaultTextStyle.GetLevel(0)!.DefaultRunProperties.Size);
    }

    [TestMethod]
    public void NewDeck_SavedAndLoaded_KeepsTheStyles()
    {
        (Presentation presentation, _, Slide slide) = NewDeck();
        AutoShape title = Add(slide, PlaceholderType.Title, 0);
        title.Name = "T";
        byte[] saved = TextStyleDeck.Save(presentation);
        CollectionAssert.AreEqual(saved, TextStyleDeck.Save(presentation));

        using Presentation again = TextStyleDeck.Load(saved);
        CollectionAssert.AreEqual(new[] { Length.FromPoints(44) }, TextStyleDeck.Sizes(again.Slides[0], "T"));
        Assert.AreEqual(Length.FromPoints(20), again.Masters[0].BodyStyle.GetLevel(2)!.DefaultRunProperties.Size);
        Assert.AreEqual(Length.FromPoints(18), again.DefaultTextStyle.GetLevel(8)!.DefaultRunProperties.Size);
        string main = TextStyleDeck.Part(saved, "/ppt/presentation.xml");
        Assert.AreEqual("sldMasterIdLst sldIdLst sldSz notesSz defaultTextStyle", TextStyleDeck.Children(main));
    }

    private static (Presentation Presentation, SlideMaster Master, Slide Slide) NewDeck()
    {
        var presentation = Presentation.Create();
        (SlideMaster master, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        DefaultTextStyles.ApplyTo(master);
        Slide slide = RefFixtures.AddSlide(presentation);
        slide.Layout = layout;
        return (presentation, master, slide);
    }

    private static AutoShape Add(Slide slide, PlaceholderType? type, int level)
    {
        AutoShape shape = ShapeDeck.Add(slide, new AutoShape(), type);
        Paragraph paragraph = shape.EnsureTextBody().Paragraphs[0];
        _ = paragraph.AppendRun("text");
        paragraph.Properties.Level = level;
        return shape;
    }

    private static Run RunOf(AutoShape shape)
    {
        return (Run)shape.TextBody!.Paragraphs[0].Items[0];
    }
}
