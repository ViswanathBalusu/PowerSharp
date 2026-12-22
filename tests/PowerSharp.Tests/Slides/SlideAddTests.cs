// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// T07.09.01: adding and inserting slides. The expected names, markers and text bodies are those of the slides that PowerPoint 16.0 build 20625 adds for the same layouts,
/// measured with footers off and on.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-021")]
[Requirement("FR-DOM-022")]
[Requirement("FR-DOM-023")]
public sealed class SlideAddTests
{
    private const string Items = ";dt/half@10;ftr/quarter@11;sldNum/quarter@12";

    [TestMethod]
    [DataRow("ctrTitle;subTitle@1", "Title 1=ctrTitle; Subtitle 2=subTitle@1", 3)]
    [DataRow("title;obj@1", "Title 1=title; Content Placeholder 2=obj@1", 3)]
    [DataRow("title;body@1", "Title 1=title; Text Placeholder 2=body@1", 3)]
    [DataRow("title;obj/half@1;obj/half@2", "Title 1=title; Content Placeholder 2=obj/half@1; Content Placeholder 3=obj/half@2", 4)]
    [DataRow("title;body@1;obj/half@2;body/quarter@3;obj/quarter@4",
        "Title 1=title; Text Placeholder 2=body@1; Content Placeholder 3=obj/half@2; Text Placeholder 4=body/quarter@3; Content Placeholder 5=obj/quarter@4", 6)]
    [DataRow("title", "Title 1=title", 2)]
    [DataRow("", "", 1)]
    [DataRow("title;obj@1;body/half@2", "Title 1=title; Content Placeholder 2=obj@1; Text Placeholder 3=body/half@2", 4)]
    [DataRow("title;pic@1;body/half@2", "Title 1=title; Picture Placeholder 2=pic@1 no text; Text Placeholder 3=body/half@2", 4)]
    [DataRow("title;body|@1", "Title 1=title; Vertical Text Placeholder 2=body|@1", 3)]
    [DataRow("title|;body|@1", "Vertical Title 1=title|; Vertical Text Placeholder 2=body|@1", 3)]
    [DataRow("chart/quarter@15;clipArt/quarter@16;media/quarter@17;dgm/quarter@18;tbl/quarter@19",
        "Chart Placeholder 1=chart/quarter@15 no text; Online Image Placeholder 2=clipArt/quarter@16 no text; Media Placeholder 3=media/quarter@17 no text; "
        + "SmartArt Placeholder 4=dgm/quarter@18 no text; Table Placeholder 5=tbl/quarter@19 no text", 6)]
    public void Add_GivesThePlaceholdersThatPowerPointGives(string layoutPlaceholders, string expected, int firstItem)
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, layoutPlaceholders + Items);

        Slide without = presentation.Slides.Add(layout);
        presentation.Masters[0].HeaderFooter = new HeaderFooterFlags { Header = false };
        Slide with = presentation.Slides.Add(layout);

        Assert.AreEqual(expected, SlideEditDeck.Describe(without));
        // The items of this deck are named by its author, which the names of copied items keep.
        string[] all = [.. with.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.TypeToken)];
        Assert.AreEqual("dt ftr sldNum", string.Join(' ', all[^3..]));
        Assert.AreEqual(firstItem + 2, all.Length);
        Assert.AreSame(layout, with.Layout);
        foreach (Shape shape in without.Shapes.Shapes)
        {
            Assert.IsNull(shape.DeclaredTransform);
            Assert.IsFalse(shape.Placeholder!.Value.HasCustomPrompt);
            Assert.AreEqual(ShapeLockFlags.Grouping, shape.Locks);
            Assert.IsTrue(((ITextBodyOwner)shape).TextBody is not { } body || (body.Paragraphs.Count == 1 && body.Paragraphs[0].Items.Count == 0), "The prompt is not copied.");
        }
    }

    [TestMethod]
    [DataRow(true, false, false, "dt")]
    [DataRow(false, true, false, "ftr")]
    [DataRow(false, false, true, "sldNum")]
    [DataRow(false, false, false, "")]
    public void Add_FlagsOfTheLayout_WinOverThoseOfTheMaster(bool date, bool footer, bool number, string expected)
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, Items);
        presentation.Masters[0].HeaderFooter = new HeaderFooterFlags();
        layout.HeaderFooter = new HeaderFooterFlags(SlideNumber: number, Header: true, Footer: footer, DateTime: date);

        Slide slide = presentation.Slides.Add(layout);

        Assert.AreEqual(expected, string.Join(' ', slide.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.TypeToken)));
    }

    // Measured in PowerPoint with a layout whose content placeholder was added after its footer items.
    [TestMethod]
    public void Add_KeepsTheOrderOfTheLayout_ItemsIncluded()
    {
        Presentation presentation = SlideEditDeck.New();
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, "title" + Items + ";obj|@13");
        layout.HeaderFooter = new HeaderFooterFlags();

        Slide slide = presentation.Slides.Add(layout);

        Assert.AreEqual("title dt ftr sldNum obj", string.Join(' ', slide.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.TypeToken)));
        Assert.AreEqual("Vertical Content Placeholder 5", slide.Shapes.Shapes[4].Name);
    }

    [TestMethod]
    public void Insert_FillsTheFieldsOfTheItemsForThePositionAndTheDay()
    {
        Presentation presentation = SlideEditDeck.New();
        presentation.FirstSlideNumber = 5;
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, Items);
        layout.HeaderFooter = new HeaderFooterFlags();
        _ = presentation.Slides.Add(layout);
        _ = presentation.Slides.Add(layout);

        Slide slide = presentation.Slides.Insert(1, layout);

        Assert.AreEqual("10/12/2006|Prompt|6", string.Join('|', slide.Shapes.Shapes.Select(static shape => string.Concat(((ITextBodyOwner)shape).TextBody!.Paragraphs[0].Items.Select(
            static item => item is TextField field ? field.CachedText : ((Run)item).Text)))));
    }

    [TestMethod]
    [Requirement("FR-DOM-006")]
    [Requirement("FR-DOM-020")]
    public void Add_TakesTheNextIdNeverUsedAndACreationIdAndIsOneUndoStep()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide[] slides = SlideEditDeck.AddSlides(presentation, 2);
        presentation.Slides.Remove(slides[1]);
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        Slide added = presentation.Slides.Add(presentation.Layouts[0]);

        Assert.AreEqual(258u, added.Id);
        Assert.IsNotNull(added.CreationId);
        Assert.AreNotEqual(slides[0].CreationId, added.CreationId);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(added, presentation.FindById(258));
        _ = history.Undo();
        Assert.AreEqual("256", SlideEditDeck.Ids(presentation));
        Assert.IsFalse(history.CanUndo);
        _ = history.Redo();
        Assert.AreEqual("256 258", SlideEditDeck.Ids(presentation));
        Assert.IsEmpty(presentation.ValidateModel());
    }

    [TestMethod]
    [Requirement("FR-DOM-148")]
    public void Insert_JoinsTheSectionOfTheSlideBeforeIt()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide[] slides = SlideEditDeck.AddSlides(presentation, 2);
        Section first = presentation.Sections.Add("First", slides[0]);
        Section second = presentation.Sections.Add("Second", slides[1]);

        Assert.AreSame(first, presentation.Slides.Insert(0, presentation.Layouts[0]).Section);
        Assert.AreSame(first, presentation.Slides.Insert(2, presentation.Layouts[0]).Section);
        Assert.AreSame(second, presentation.Slides.Add(presentation.Layouts[0]).Section);
    }

    [TestMethod]
    public void WrongArguments_ChangeNothing()
    {
        Presentation presentation = SlideEditDeck.New();
        _ = SlideEditDeck.AddSlides(presentation, 1);
        SlideLayout layout = presentation.Layouts[0];
        Presentation other = SlideEditDeck.New();
        SlideLayout foreign = SlideEditDeck.AddLayout(other, "title");
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.Insert(-1, layout));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.Insert(2, layout));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Slides.Add(null!));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Slides.Add(foreign)).Message, "Importer", StringComparison.Ordinal);
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Slides.Add(new SlideLayout(presentation)));
        presentation.Slides.Limits = new ResourceLimits { MaxSlides = 1 };
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Slides.Add(layout));

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual("256", SlideEditDeck.Ids(presentation));
    }

    [TestMethod]
    public void Add_ToALoadedDeck_IsSavedAndLoadedAgainWithoutRepairs()
    {
        using var presentation = Presentation.Load(new RepairDeck().Build().Build());
        PresentationHistory history = SlideEditDeck.History(presentation);
        Slide added = presentation.Slides.Insert(1, presentation.Layouts[1]);

        using Presentation again = Reload(presentation);
        Assert.AreEqual("256 258 257", SlideEditDeck.Ids(again));
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        Assert.AreEqual(added.CreationId, again.Slides[1].CreationId);
        Assert.AreEqual(presentation.Layouts[1].Id, again.Slides[1].Layout!.Id);

        _ = history.Undo();
        using Presentation undone = Reload(presentation);
        Assert.AreEqual("256 257", SlideEditDeck.Ids(undone));
        Assert.AreEqual(0, undone.LoadReport.Repairs.Count);
    }

    internal static Presentation Reload(Presentation presentation)
    {
        return Presentation.Load(Save(presentation));
    }

    internal static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
