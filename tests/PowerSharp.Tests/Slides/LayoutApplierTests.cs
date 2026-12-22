// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// T07.09.04: ApplyLayout and Reset (spec 07 section 6.3). The expected markers are those that PowerPoint 16.0 build 20625 saved after <c>CustomLayout</c> was set on slides of its default
/// template; it does not add names that the layout author gave.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-028")]
public sealed class LayoutApplierTests
{
    private const string Title = "ctrTitle;subTitle@1";
    private const string Content = "title;obj@1";
    private const string TwoContent = "title;obj/half@1;obj/half@2";
    private const string Comparison = "title;body@1;obj/half@2;body/quarter@3;obj/quarter@4";
    private const string TitleOnly = "title";

    [TestMethod]
    [DataRow(Content, TitleOnly, "T|c", "title:T; obj@4294967295:c")]
    [DataRow(Content, TitleOnly, "T|", "title:T")]
    [DataRow(TwoContent, Content, "T|l|r", "title:T; obj@1:l; obj/half@4294967295:r")]
    [DataRow(Content, TwoContent, "T|c", "title:T; obj/half@1:c; obj/half@2:")]
    [DataRow(Title, Content, "T|sub", "title:T; obj@1:sub")]
    [DataRow(Content, Comparison, "T|c", "title:T; body@1:; obj/half@2:c; body/quarter@3:; obj/quarter@4:")]
    [DataRow(Content, "", "T|c", "title@4294967295:T; obj@4294967295:c")]
    [DataRow(Content, Content, "T|c", "title:T; obj@1:c")]
    [DataRow(Content, "title;body|@7", "T|c", "title:T; body|@7:c")]
    public void ApplyLayout_PairsKeepsRemovesAndAddsAsPowerPointDoes(string from, string to, string text, string expected)
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout target = SlideEditDeck.AddLayout(presentation, to);
        Slide slide = Add(presentation, SlideEditDeck.AddLayout(presentation, from), text);
        long version = presentation.Version;

        slide.ApplyLayout(target);

        Assert.AreEqual(expected, Describe(slide));
        Assert.AreSame(target, slide.Layout);
        Assert.AreEqual(version + 1, presentation.Version);
        CollectionAssert.Contains(target.DependentSlides.ToArray(), slide);
        Assert.IsEmpty(presentation.ValidateModel());
    }

    [TestMethod]
    public void ApplyLayout_KeepsTheLookOfAPlaceholderWithoutCounterpart()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout from = SlideEditDeck.AddLayout(presentation, Content);
        Place(from.Shapes.Shapes[1], 838_200, 1_825_625, 10_515_600, 4_351_338);
        ((AutoShape)from.Shapes.Shapes[1]).Format.Fill = new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x00, 0xFF, 0x00)));
        Slide slide = Add(presentation, from, "T|c");

        slide.ApplyLayout(SlideEditDeck.AddLayout(presentation, TitleOnly));

        var kept = (AutoShape)slide.Shapes.Shapes[1];
        Assert.AreEqual("838200, 1825625, 10515600, 4351338", Frame(kept));
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x00, 0xFF, 0x00))), kept.Format.Fill);
        Assert.IsNull(kept.GetPlaceholderParent());
    }

    [TestMethod]
    public void ApplyLayout_WithoutTheDefaults_KeepsPlacesAndEmptyPlaceholders()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = Add(presentation, SlideEditDeck.AddLayout(presentation, TwoContent), "T|l|");
        SlideLayout to = SlideEditDeck.AddLayout(presentation, Content);
        Place(to.Shapes.Shapes[1], 10, 20, 30, 40);
        Place(slide.Shapes.Shapes[1], 1, 2, 3, 4);

        slide.ApplyLayout(to, new ApplyLayoutOptions { ResetPositions = false, RemoveEmptyUnmatched = false });

        Assert.AreEqual("title:T; obj@1:l; obj/half@2:", Describe(slide));
        Assert.AreEqual("1, 2, 3, 4", Frame(slide.Shapes.Shapes[1]));
        slide.ApplyLayout(to);
        Assert.IsNull(slide.Shapes.Shapes[1].Transform);
        Assert.AreEqual("title:T; obj@1:l", Describe(slide));
    }

    [TestMethod]
    public void ApplyLayout_RebindsTheItemsOfTheFooterAndNeverAddsThem()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout from = SlideEditDeck.AddLayout(presentation, "title;dt/half@10;ftr/quarter@11;sldNum/quarter@12");
        Slide with = Add(presentation, from, "T");
        with.HeaderFooter.FooterText = "ours";
        with.HeaderFooter.SetSlideNumberVisible(true);
        SlideLayout moved = SlideEditDeck.AddLayout(presentation, "title;sldNum/quarter@4;dt/half@5");

        with.ApplyLayout(moved);

        Assert.AreEqual("title:T; ftr/quarter@4294967295:ours; sldNum/quarter@4:old", Describe(with));
        with.ApplyLayout(from);
        Assert.AreEqual("title:T; ftr/quarter@11:ours; sldNum/quarter@12:old", Describe(with));
    }

    [TestMethod]
    public void ApplyLayout_PicturesAndTablesKeepTheirProportionsInTheNewPlace()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = Add(presentation, SlideEditDeck.AddLayout(presentation, Content), "T|");
        slide.Shapes.Shapes.RemoveAt(1);
        var picture = new PictureFrame { Placeholder = Placeholder.FromTypeToken("obj", 1, PlaceholderOrientation.Horizontal, PlaceholderSize.Full, hasCustomPrompt: false) };
        slide.Shapes.Shapes.Add(picture);
        Place(picture, 0, 0, 200, 100);
        SlideLayout to = SlideEditDeck.AddLayout(presentation, TwoContent);
        Place(to.Shapes.Shapes[1], 1000, 1000, 400, 400);

        slide.ApplyLayout(to);

        Assert.AreEqual("1000, 1100, 400, 200", Frame(picture));
        Assert.AreEqual(1u, picture.Placeholder!.Value.Index);
    }

    [TestMethod]
    [Requirement("FR-DOM-029")]
    public void ApplyLayout_OfAnotherPresentation_NamesTheImporter()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide slide = SlideEditDeck.AddSlides(presentation, 1)[0];
        SlideLayout foreign = SlideEditDeck.AddLayout(SlideEditDeck.New(), "title");
        long version = presentation.Version;

        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => slide.ApplyLayout(foreign)).Message, "Importer", StringComparison.Ordinal);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => slide.ApplyLayout(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.ApplyLayout(new SlideLayout(presentation)));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-DOM-030")]
    public void Reset_RemovesOverridesKeepsTextAndAddsWhatIsMissing_AndUndoTakesItBack()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, TwoContent);
        Place(layout.Shapes.Shapes[1], 10, 20, 30, 40);
        Slide slide = Add(presentation, layout, "T|c|");
        slide.Shapes.Shapes.RemoveAt(2);
        var body = (AutoShape)slide.Shapes.Shapes[1];
        Place(body, 1, 2, 3, 4);
        body.Geometry = PresetGeometry.Create(PresetShape.Ellipse);
        body.Format.Fill = new SolidFill(ColorSpec.FromSrgb(new Rgb24(0xFF, 0x00, 0x00)));
        body.Format.Line = new LineProperties(width: new Length(5));
        body.TextBody!.Properties.Anchor = TextAnchor.Bottom;
        RunProperties run = ((Run)body.TextBody.Paragraphs[0].Items[0]).Properties;
        run.Bold = true;
        AutoShape free = slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(1), new Length(2), new Length(3), new Length(4)), "free");
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        slide.Reset();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual("title:T; obj/half@1:c; obj/half@2:; -:free", Describe(slide));
        Assert.IsNull(body.Transform);
        Assert.IsNull(body.Geometry);
        Assert.IsNull(body.Format.Fill);
        Assert.IsNull(body.Format.Line);
        Assert.IsNull(body.TextBody.Properties.Anchor);
        Assert.AreEqual(true, run.Bold);
        Assert.IsNotNull(free.Transform);
        _ = history.Undo();
        Assert.AreEqual("title:T; obj/half@1:c; -:free", Describe(slide));
        Assert.AreEqual("1, 2, 3, 4", Frame(body));
        Assert.AreEqual(TextAnchor.Bottom, body.TextBody.Properties.Anchor);
        Assert.AreSame(layout, slide.Layout);
    }

    private static Slide Add(Presentation presentation, SlideLayout layout, string texts)
    {
        Slide slide = presentation.Slides.Add(layout);
        string[] parts = texts.Split('|');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0)
            {
                _ = ((AutoShape)slide.Shapes.Shapes[i]).TextBody!.Paragraphs[0].AppendRun(parts[i]);
            }
        }

        return slide;
    }

    private static string Describe(Slide slide)
    {
        return string.Join("; ", slide.Shapes.Shapes.Select(static shape =>
        {
            string text = string.Concat(((ITextBodyOwner)shape).TextBody!.Paragraphs.SelectMany(static p => p.Items).Select(static item => item is TextField field ? field.CachedText : ((Run)item).Text));
            return (shape.Placeholder is not { } marker ? "-" : marker.TypeToken + (marker.Orientation == PlaceholderOrientation.Vertical ? "|" : string.Empty)
                + (marker.Size == PlaceholderSize.Full ? string.Empty : "/" + marker.Size.ToString().ToLowerInvariant())
                + (marker.Index is { } index ? "@" + index : string.Empty)) + ":" + text;
        }));
    }

    private static string Frame(Shape shape)
    {
        DeclaredTransform transform = shape.Transform!;
        return $"{transform.Offset!.Value.X.Emu}, {transform.Offset.Value.Y.Emu}, {transform.Extent!.Value.Width.Emu}, {transform.Extent.Value.Height.Emu}";
    }

    private static void Place(Shape shape, long x, long y, long width, long height)
    {
        shape.Transform = Transform(x, y, width, height);
    }

    private static DeclaredTransform Transform(long x, long y, long width, long height)
    {
        return new DeclaredTransform(new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)), null, null, null);
    }
}
