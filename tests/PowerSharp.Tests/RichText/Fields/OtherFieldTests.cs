// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Slides;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>T11.05.03: header, footer and unknown fields.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-166")]
[Requirement("FR-TXT-167")]
public sealed class OtherFieldTests
{
    [TestMethod]
    public void Footer_ShowsTheFooterOfItsSlide_OrItsCachedText()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, "title;ftr@11");
        Slide slide = presentation.Slides.Add(layout);
        TextField field = Add(slide, FieldType.Footer);
        Assert.AreEqual("cached", field.Evaluate(FieldContext.For(slide)));

        slide.HeaderFooter.FooterText = "Confidential";

        Assert.AreEqual("Confidential", field.Evaluate(FieldContext.For(slide)));
        slide.HeaderFooter.FooterText = string.Empty;
        Assert.AreEqual("cached", field.Evaluate(FieldContext.For(slide)));
    }

    [TestMethod]
    public void Header_ShowsTheHeaderOfItsNotes_OrItsCachedText()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = SlideEditDeck.AddSlides(presentation, 1)[0];
        var notes = new NotesSlide(presentation);
        slide.Notes = notes;
        TextField field = Add(notes, FieldType.Header);
        Assert.AreEqual("cached", field.Evaluate(FieldContext.For(notes)));
        var header = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Header) };
        notes.Shapes.Shapes.Add(header);

        notes.HeaderFooter.HeaderText = "Speaker";

        Assert.AreEqual("Speaker", field.Evaluate(FieldContext.For(notes)));
        Assert.AreEqual("cached", Add(slide, FieldType.Header).Evaluate(FieldContext.For(slide)), "A slide has no header.");
    }

    [TestMethod]
    public void UnknownType_ShowsItsCachedText_AndIsReportedOncePerToken()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = SlideEditDeck.AddSlides(presentation, 1)[0];
        CollectingDiagnosticsSink diagnostics = SlideEditDeck.Collect(presentation);
        var context = FieldContext.For(slide);

        Assert.AreEqual("cached", Add(slide, new FieldType("custom")).Evaluate(context));
        Assert.AreEqual("cached", Add(slide, new FieldType("custom")).Evaluate(context));
        Assert.AreEqual("cached", Add(slide, new FieldType("other")).Evaluate(context));

        Assert.HasCount(2, diagnostics.Diagnostics);
        Assert.IsTrue(diagnostics.Diagnostics.All(static diagnostic => diagnostic.Code.ToString() == "PS1106"));
    }

    [TestMethod]
    public void UnknownType_IsSavedAndLoadedUnchanged()
    {
        using var presentation = Presentation.Load(PowerSharp.Testing.Builders.MinimalPptx.Transitional());
        TextField field = Add(presentation.Slides[0], new FieldType("custom"));

        using Presentation again = SlideAddTests.Reload(presentation);

        TextField read = again.Slides[0].Shapes.Shapes.OfType<AutoShape>().SelectMany(static shape => shape.TextBody?.Paragraphs.SelectMany(static p => p.Items) ?? []).OfType<TextField>().Single();
        Assert.AreEqual("custom", read.Type.Token);
        Assert.AreEqual(field.Id, read.Id);
        Assert.AreEqual("cached", read.Evaluate(FieldContext.For(again.Slides[0])));
    }

    private static TextField Add(SlideBase page, FieldType type)
    {
        var shape = new AutoShape();
        page.Shapes.Shapes.Add(shape);
        TextField field = TextBodyOwner.Ensure(shape).Paragraphs[0].AppendField(type);
        field.CachedText = "cached";
        return field;
    }
}
