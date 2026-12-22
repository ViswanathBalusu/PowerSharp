// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.HeaderFooter;

/// <summary>T07.06.03: footer and header text, date items and the slide number field (FR-DOM-123 to FR-DOM-125, FR-DOM-129), checked in the generated text bodies.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-123")]
[Requirement("FR-DOM-124")]
[Requirement("FR-DOM-125")]
[Requirement("FR-DOM-129")]
public sealed class HeaderFooterTextTests
{
    private static readonly Guid s_seed = new("0a1b2c3d-0000-4000-8000-000000000001");

    [TestMethod]
    public void FooterText_Set_ShowsTheFooterAndPutsTheTextIntoIt()
    {
        (Presentation presentation, Slide slide) = Deck();
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        Assert.IsNull(slide.HeaderFooter.FooterText);

        slide.HeaderFooter.FooterText = "Confidential\r\nSecond";

        TextBody body = Body(slide);
        Assert.AreEqual(2, body.Paragraphs.Count);
        Assert.AreEqual("Confidential", ((Run)body.Paragraphs[0].Items.Single()).Text);
        Assert.AreEqual("Second", ((Run)body.Paragraphs[1].Items.Single()).Text);
        Assert.AreEqual("Confidential\nSecond", slide.HeaderFooter.FooterText);
        Assert.AreEqual(1, history.ChangeSets.Count);
        _ = history.Undo();
        Assert.IsFalse(slide.HeaderFooter.IsFooterVisible);

        slide.HeaderFooter.FooterText = "x";
        slide.HeaderFooter.FooterText = null;
        Assert.IsFalse(slide.HeaderFooter.IsFooterVisible);
    }

    [TestMethod]
    public void FooterText_InvalidCharacter_ChangesNothing()
    {
        (_, Slide slide) = Deck();

        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.HeaderFooter.FooterText = "a\u0001");

        Assert.IsFalse(slide.HeaderFooter.IsFooterVisible);
    }

    [TestMethod]
    [DataRow(0, "10/12/2026")]
    [DataRow(2, "Monday, October 12, 2026")]
    [DataRow(5, "12-Oct-26")]
    [DataRow(8, "10/12/2026 4:28 PM")]
    [DataRow(11, "16:28:34")]
    public void DateTime_Automatic_WritesOneFieldWithTheValueOfNow(int format, string expected)
    {
        (_, Slide slide) = Deck();
        FieldType type = format == 0 ? FieldType.DateTime : FieldType.DateTimeFormat(format);

        slide.HeaderFooter.DateTime = DateTimeItem.Auto(type, "en-GB");

        var field = (TextField)Body(slide).Paragraphs.Single().Items.Single();
        Assert.AreEqual(format == 0 ? "datetime" : "datetime" + format.ToString(System.Globalization.CultureInfo.InvariantCulture), field.Type.Token);
        Assert.AreEqual(expected, field.CachedText);
        Assert.AreEqual("en-GB", field.Properties.Language);
        Assert.AreNotEqual(Guid.Empty, field.Id);
        Assert.AreEqual(DateTimeItem.Auto(type, "en-GB"), slide.HeaderFooter.DateTime);
    }

    [TestMethod]
    public void DateTime_Fixed_WritesTextWithoutAField()
    {
        (_, Slide slide) = Deck();
        slide.HeaderFooter.DateTime = DateTimeItem.Auto(FieldType.DateTimeFormat(1));

        slide.HeaderFooter.DateTime = DateTimeItem.Fixed("Spring 2027");

        Assert.AreEqual("Spring 2027", ((Run)Body(slide).Paragraphs.Single().Items.Single()).Text);
        Assert.AreEqual(DateTimeItem.Fixed("Spring 2027"), slide.HeaderFooter.DateTime);
        slide.HeaderFooter.DateTime = null;
        Assert.IsFalse(slide.HeaderFooter.IsDateTimeVisible);
    }

    [TestMethod]
    public void DateTime_TwoPresentationsOfOneSeed_GiveTheSameFieldGuid()
    {
        var ids = new Guid[2];
        for (int i = 0; i < ids.Length; i++)
        {
            (_, Slide slide) = Deck();
            slide.HeaderFooter.DateTime = DateTimeItem.Auto(FieldType.DateTime);
            ids[i] = ((TextField)Body(slide).Paragraphs[0].Items[0]).Id;
        }

        Assert.AreEqual(ids[0], ids[1]);
    }

    [TestMethod]
    public void DateTimeItem_NotADateField_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => DateTimeItem.Auto(FieldType.SlideNumber));
    }

    [TestMethod]
    public void SlideNumber_Shown_HoldsASlideNumberFieldAlsoWhenTheLayoutHasNone()
    {
        (_, Slide slide) = Deck();

        slide.HeaderFooter.SetSlideNumberVisible(true);

        var field = (TextField)Body(slide).Paragraphs.Single().Items.Single();
        Assert.AreEqual(FieldType.SlideNumber, field.Type);
        Assert.AreEqual("1", field.CachedText);
    }

    [TestMethod]
    public void HeaderText_OfASlide_Throws()
    {
        (_, Slide slide) = Deck();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => slide.HeaderFooter.HeaderText);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => slide.HeaderFooter.HeaderText = "x");
    }

    private static TextBody Body(Slide slide)
    {
        return ((AutoShape)slide.Shapes.Shapes.Single()).TextBody!;
    }

    // A slide bound to a layout that offers a footer, a date and a slide number without text.
    private static (Presentation Presentation, Slide Slide) Deck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = new TestClock(new DateTimeOffset(2026, 10, 12, 16, 28, 34, TimeSpan.Zero)) });
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        foreach (PlaceholderType type in (PlaceholderType[])[PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber])
        {
            layout.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(type, (uint)type) });
        }

        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Layout = layout;
        return (presentation, slide);
    }
}
