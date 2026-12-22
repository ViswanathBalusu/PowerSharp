// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Slides;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>T11.05.01: the field context and slide numbers (spec 11 section 6.4.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-162")]
[Requirement("FR-TXT-172")]
public sealed class SlideNumberFieldTests
{
    [TestMethod]
    [DataRow(0, "0 1 2")]
    [DataRow(1, "1 2 3")]
    [DataRow(10, "10 11 12")]
    public void Slides_CountFromTheFirstNumber_HiddenOnesIncluded(int first, string expected)
    {
        Presentation presentation = SlideEditDeck.New();
        _ = SlideEditDeck.AddSlides(presentation, 3);
        presentation.FirstSlideNumber = first;
        presentation.Slides[1].Hidden = true;

        Assert.AreEqual(expected, string.Join(' ', presentation.Slides.Select(Number)));
    }

    [TestMethod]
    public void ReorderedSlide_ShowsItsNewNumber_AndItsNotesShowTheSame()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = SlideEditDeck.AddSlides(presentation, 3)[0];
        slide.Notes = new NotesSlide(presentation);

        presentation.Slides.Move(slide, 2);

        Assert.AreEqual("3", Number(slide));
        Assert.AreEqual("3", Number(slide.Notes));
        Assert.AreEqual(3, FieldContext.For(slide.Notes).SlideCount);
    }

    [TestMethod]
    public void Templates_ShowThePlaceholder()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, "title");

        foreach (SlideBase page in new SlideBase[] { presentation.Masters[0], layout, new NotesMaster(presentation), new HandoutMaster(presentation) })
        {
            Assert.AreEqual("\u2039#\u203A", Number(page), page.Kind.ToString());
        }
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FieldContext.For(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TextField(FieldType.SlideNumber).Evaluate(null!));
    }

    private static string Number(SlideBase page)
    {
        var shape = new AutoShape();
        page.Shapes.Shapes.Add(shape);
        TextField field = TextBodyOwner.Ensure(shape).Paragraphs[0].AppendField(FieldType.SlideNumber);
        field.CachedText = "cached";
        string text = field.Evaluate(FieldContext.For(page));
        Assert.AreEqual("cached", field.CachedText);
        return text;
    }
}
