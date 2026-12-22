// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Sections;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of saving a subset of the slides (<see cref="SlideSubsetPlanner"/>, T21.09.06, FR-PPTX-009): the slides that <c>SaveOptions.Slides</c> selects are kept in the order of the
/// presentation with their comments, the sections and custom shows are trimmed, and a hyperlink to a slide or custom show that is not written is written as no action, all without
/// changing the model. The expected slide orders, section and show contents, numbers and XML are worked out by hand from each fixture; the presentation part is checked through
/// <see cref="PresentationPartWriter"/> and the hyperlinks through <see cref="HyperlinkMapper"/> with the bindings of the plan.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-009")]
public sealed class SlideSubsetTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string SlideType = R + "/slide";
    private const string PresentationPart = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_reversedShowSlides = ["rId3", "rId1"];

    // ---- the slides ---------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_WithoutASelection_WritesEverySlide()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.Add("B", slides[2]);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[2], slides[0]]);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, null);

        Assert.IsFalse(plan.IsSubset);
        CollectionAssert.AreEqual(slides, plan.Slides.ToArray());
        Assert.AreEqual("A=[0,1] B=[2]", Text(plan.Sections, SectionTestSupport.Label(slides)));
        Assert.AreEqual("Show=[2,0]", Text(plan.CustomShows, SectionTestSupport.Label(slides)));
        Assert.IsTrue(plan.Includes(show));
        Assert.IsEmpty(plan.ResetHyperlinks);
    }

    [TestMethod]
    public void Plan_WithAllSlidesInAnotherOrder_IsNotASubsetAndKeepsThePresentationOrder()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[2], slides[0], slides[1]]);

        Assert.IsFalse(plan.IsSubset);
        CollectionAssert.AreEqual(slides, plan.Slides.ToArray());
    }

    [TestMethod]
    public void Plan_Selection_KeepsTheOrderOfThePresentationWhateverTheOrderOfTheList()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 5);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[3], slides[1]]);

        Assert.IsTrue(plan.IsSubset);
        CollectionAssert.AreEqual(new[] { slides[1], slides[3] }, plan.Slides.ToArray());
        Assert.IsTrue(plan.Includes(slides[1]));
        Assert.IsTrue(plan.Includes(slides[3]));
        Assert.IsFalse(plan.Includes(slides[0]));
        Assert.IsFalse(plan.Includes(slides[2]));
        Assert.IsFalse(plan.Includes(slides[4]));
    }

    [TestMethod]
    public void Plan_EmptySelection_WritesNoSlide()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.AddEmpty("Empty", 1);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, []);

        Assert.IsTrue(plan.IsSubset);
        Assert.IsEmpty(plan.Slides);

        // A had slides and has none; the section that was empty stays.
        Assert.AreEqual("Empty=[]", Text(plan.Sections, SectionTestSupport.Label(slides)));
    }

    [TestMethod]
    public void Plan_Selection_DoesNotChangeThePresentation()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.Add("B", slides[2]);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[0], slides[2], slides[3]]);
        AutoShape shape = AddShape(slides[0], Hyperlink.ToSlide(slides[1]));
        Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);
        long version = presentation.Version;

        _ = SlideSubsetPlanner.Plan(presentation, [slides[3]]);

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual("0 1 2 3", SectionTestSupport.Order(presentation, labels));
        Assert.AreEqual("A=[0,1] B=[2,3]", SectionTestSupport.Sections(presentation, labels));
        CollectionAssert.AreEqual(new[] { slides[0], slides[2], slides[3] }, show.Slides.ToArray());
        Assert.AreSame(slides[1], shape.ClickAction!.TargetSlide);
        Assert.AreEqual(1, presentation.CustomShows.Count);
    }

    [TestMethod]
    public void Plan_InvalidSelection_Throws()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
        Presentation other = SectionTestSupport.NewPresentation();
        Slide foreign = SectionTestSupport.AddSlide(other);
        Slide removed = SectionTestSupport.AddSlide(presentation);
        Assert.IsTrue(presentation.Slides.DetachItem(removed));

        Assert.ThrowsExactly<ArgumentException>(() => SlideSubsetPlanner.Plan(presentation, [slides[0], null!]));
        Assert.ThrowsExactly<ArgumentException>(() => SlideSubsetPlanner.Plan(presentation, [slides[0], slides[0]]));
        Assert.ThrowsExactly<ArgumentException>(() => SlideSubsetPlanner.Plan(presentation, [foreign]));
        Assert.ThrowsExactly<ArgumentException>(() => SlideSubsetPlanner.Plan(presentation, [removed]));
        Assert.ThrowsExactly<ArgumentNullException>(() => SlideSubsetPlanner.Plan(null!, null));
    }

    // ---- comments (and notes, which belong to their slide) ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void CommentsOf_SelectedSlide_GivesItsCommentsAndAnOmittedSlideGivesNone()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment first = slides[0].Comments.Add(author, "one", new CommentOptions { Storage = CommentStorage.Modern });
        Comment second = slides[0].Comments.Add(author, "two", new CommentOptions { Storage = CommentStorage.Modern });
        _ = slides[1].Comments.Add(author, "three", new CommentOptions { Storage = CommentStorage.Modern });

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0], slides[2]]);

        CollectionAssert.AreEqual(new[] { first, second }, plan.CommentsOf(slides[0]).ToArray());
        Assert.IsEmpty(plan.CommentsOf(slides[1]));
        Assert.IsEmpty(plan.CommentsOf(slides[2]));
        Assert.AreEqual(1, slides[1].Comments.Count);
    }

    // ---- sections -----------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_Sections_AreTrimmedToTheSelectedSlides()
    {
        (Presentation presentation, Slide[] slides) = SectionedPresentation();
        Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

        // A=[0,1] B=[2,3] C=[] D=[4]; slides 1 and 4 are saved: B had slides and has none, C was empty and stays.
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[4], slides[1]]);

        Assert.AreEqual("A=[1] C=[] D=[4]", Text(plan.Sections, labels));
        Assert.AreEqual("A=[0,1] B=[2,3] C=[] D=[4]", SectionTestSupport.Sections(presentation, labels));
        Assert.AreSame(presentation.Sections[0], plan.Sections[0].Section);
    }

    [TestMethod]
    public void Plan_KeepEmptiedGroups_KeepsASectionThatLostAllItsSlides()
    {
        (Presentation presentation, Slide[] slides) = SectionedPresentation();

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[4], slides[1]], keepEmptiedGroups: true);

        Assert.AreEqual("A=[1] B=[] C=[] D=[4]", Text(plan.Sections, SectionTestSupport.Label(slides)));
    }

    [TestMethod]
    public void Plan_WithoutSections_HasNoSectionAndCreatesNone()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[1]]);

        Assert.IsEmpty(plan.Sections);
        Assert.IsNull(presentation.SectionsOrNull);
    }

    // ---- custom shows -------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_CustomShows_AreTrimmedAndAShowThatLostAllItsSlidesIsLeftOut()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 5);
        CustomShow x = presentation.CustomShows.Add("X", [slides[0], slides[2], slides[2], slides[4], slides[1]]);
        CustomShow y = presentation.CustomShows.Add("Y", [slides[3]]);
        CustomShow z = presentation.CustomShows.Add("Z", []);
        Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[4], slides[2]]);

        Assert.AreEqual("X=[2,2,4] Z=[]", Text(plan.CustomShows, labels));
        Assert.IsTrue(plan.Includes(x));
        Assert.IsFalse(plan.Includes(y));
        Assert.IsTrue(plan.Includes(z));
        Assert.AreEqual(5, x.Slides.Count);
        Assert.AreEqual(3, presentation.CustomShows.Count);
    }

    // ---- hyperlinks ---------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ResetHyperlinks_ListsTheLinksOfWrittenPagesThatPointToWhatIsLeftOut()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
        CustomShow kept = presentation.CustomShows.Add("Kept", [slides[0], slides[2]]);
        CustomShow dropped = presentation.CustomShows.Add("Dropped", [slides[1]]);

        // Slide 0 is saved with its links; slide 1 is not saved, so its own links are not looked at.
        AutoShape toOmitted = AddShape(slides[0], Hyperlink.ToSlide(slides[1]));
        AutoShape toSaved = AddShape(slides[0], Hyperlink.ToSlide(slides[2]));
        AutoShape toKeptShow = AddShape(slides[0], Hyperlink.ToCustomShow(kept, returnAfter: false));
        AutoShape toDroppedShow = AddShape(slides[0], hover: Hyperlink.ToCustomShow(dropped, returnAfter: true));
        AutoShape toWeb = AddShape(slides[0], Hyperlink.ToUrl("https://example.org/"));
        _ = AddShape(slides[1], Hyperlink.ToSlide(slides[3]));
        _ = toSaved;
        _ = toKeptShow;
        _ = toWeb;

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0], slides[2]]);

        Assert.HasCount(2, plan.ResetHyperlinks);
        Assert.AreSame(toOmitted, plan.ResetHyperlinks[0].Container);
        Assert.AreEqual(HyperlinkTrigger.Click, plan.ResetHyperlinks[0].Trigger);
        Assert.AreSame(toDroppedShow, plan.ResetHyperlinks[1].Container);
        Assert.AreEqual(HyperlinkTrigger.Hover, plan.ResetHyperlinks[1].Trigger);

        // The model keeps its links.
        Assert.AreSame(slides[1], toOmitted.ClickAction!.TargetSlide);
        Assert.AreSame(dropped, toDroppedShow.HoverAction!.TargetCustomShow);
    }

    [TestMethod]
    public void ResetHyperlinks_AlsoLooksAtMastersAndLayouts()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
        SlideMaster master = AddMaster(presentation);
        AutoShape onMaster = AddShape(master, Hyperlink.ToSlide(slides[1]));

        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0]]);

        Assert.HasCount(1, plan.ResetHyperlinks);
        Assert.AreSame(onMaster, plan.ResetHyperlinks[0].Container);
    }

    [TestMethod]
    public void CreateHyperlinkBindings_WritesALinkToWhatIsLeftOutAsNoActionAndOtherLinksAsBefore()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
        CustomShow kept = presentation.CustomShows.Add("Kept", [slides[0]]);
        CustomShow dropped = presentation.CustomShows.Add("Dropped", [slides[1]]);
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0], slides[2]]);
        HyperlinkPartBindings bindings = plan.CreateHyperlinkBindings(slide => PartName.Parse("/ppt/slides/slide" + (slide.Index + 1).ToString(CultureInfo.InvariantCulture) + ".xml"));

        // A jump to a saved slide uses an internal relationship to the part of the slide.
        WrittenLink toSaved = WriteLink(Hyperlink.ToSlide(slides[2]), bindings);
        Assert.AreEqual("<a:hlinkClick r:id=\"rId1\" action=\"ppaction://hlinksldjump\" />", toSaved.Inner);
        Assert.AreEqual(1, toSaved.Relationships.Count);
        Assert.AreEqual(SlideType, toSaved.Relationships.Single().Type);
        Assert.AreEqual(PartName.Parse("/ppt/slides/slide3.xml"), toSaved.Relationships.Single().ResolvedTarget);

        // A jump to a slide that is left out is no action and has no relationship; the tooltip stays.
        WrittenLink toOmitted = WriteLink(Hyperlink.ToSlide(slides[1]) with { Tooltip = "Gone" }, bindings);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" tooltip=\"Gone\" />", toOmitted.Inner);
        Assert.AreEqual(0, toOmitted.Relationships.Count);

        // A custom show link writes the file identifier of a saved show and no action for a show that is left out, which a link without a tooltip or other content writes as no element (SR-DOM-084).
        WrittenLink toKeptShow = WriteLink(Hyperlink.ToCustomShow(kept, returnAfter: true), bindings);
        StringAssert.Contains(toKeptShow.Inner, "action=\"ppaction://customshow?id=" + kept.Id.ToString(CultureInfo.InvariantCulture) + "&amp;return=true\"");
        WrittenLink toDroppedShow = WriteLink(Hyperlink.ToCustomShow(dropped, returnAfter: false), bindings);
        Assert.AreEqual(string.Empty, toDroppedShow.Inner);
        Assert.AreEqual("<a:hlinkClick r:id=\"\" action=\"ppaction://noaction\" tooltip=\"Gone\" />", WriteLink(Hyperlink.ToCustomShow(dropped, returnAfter: false) with { Tooltip = "Gone" }, bindings).Inner);
    }

    // ---- slide show range ---------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(2, 5, 1, 3)]
    [DataRow(3, 4, 2, 2)]
    [DataRow(5, 99, 3, 3)]
    [DataRow(1, 6, 1, 3)]
    public void MapShowRange_Slides_CountsTheSavedSlides(int start, int end, int expectedStart, int expectedEnd)
    {
        // Six slides, the second, third and fifth are saved (0-based positions 1, 2 and 4).
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 6);
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[1], slides[2], slides[4]]);

        SlideShowRange mapped = plan.MapShowRange(SlideShowRange.FromSlides(start, end));

        Assert.AreEqual(SlideShowRangeKind.Slides, mapped.Kind);
        Assert.AreEqual(expectedStart, mapped.Start);
        Assert.AreEqual(expectedEnd, mapped.End);
    }

    [TestMethod]
    public void MapShowRange_RangeOfSlidesThatAreAllLeftOut_BecomesAll()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 6);
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[1], slides[2], slides[4]]);

        Assert.AreEqual(SlideShowRangeKind.All, plan.MapShowRange(SlideShowRange.FromSlides(1, 1)).Kind);
        Assert.AreEqual(SlideShowRangeKind.All, plan.MapShowRange(SlideShowRange.FromSlides(6, 6)).Kind);
        Assert.AreEqual(SlideShowRangeKind.All, plan.MapShowRange(SlideShowRange.All).Kind);
    }

    [TestMethod]
    public void MapShowRange_CustomShow_IsKeptWhenTheShowIsWrittenAndResetOtherwise()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
        CustomShow kept = presentation.CustomShows.Add("Kept", [slides[0]]);
        CustomShow dropped = presentation.CustomShows.Add("Dropped", [slides[1]]);
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0]]);

        SlideShowRange keptRange = plan.MapShowRange(SlideShowRange.FromCustomShow(kept));
        Assert.AreEqual(SlideShowRangeKind.CustomShow, keptRange.Kind);
        Assert.AreSame(kept, keptRange.Show);
        Assert.AreEqual(SlideShowRangeKind.All, plan.MapShowRange(SlideShowRange.FromCustomShow(dropped)).Kind);
    }

    // ---- the presentation part ----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PresentationPart_WithASubset_ListsOnlyTheSelectedSlidesAndTrimsTheCustomShows()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
        CustomShow trimmed = presentation.CustomShows.Add("Trimmed", [slides[3], slides[2], slides[1], slides[0]]);
        CustomShow gone = presentation.CustomShows.Add("Gone", [slides[1], slides[3]]);
        _ = gone;
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[2], slides[0]]);

        // The part has a relationship to each slide, rId1 to rId4; the ones to the slides that are left out are dropped, the others keep their identifier.
        ImmutableArray<Relationship> existing =
        [
            SlideRelationship("rId1", 1),
            SlideRelationship("rId2", 2),
            SlideRelationship("rId3", 3),
            SlideRelationship("rId4", 4),
        ];
        PresentationPartRelationships relationships = PresentationPartWriter.PlanRelationships(
            presentation,
            PartName.Parse(PresentationPart),
            existing,
            page => SlidePart(slides, (Slide)page),
            subset: plan);

        Assert.AreEqual("rId1 slides/slide1.xml|rId3 slides/slide3.xml", string.Join('|', relationships.Relationships.Select(static r => r.Id + " " + r.Target)));
        Assert.IsTrue(relationships.TryGetId(slides[0], out string? first));
        Assert.AreEqual("rId1", first);
        Assert.IsTrue(relationships.TryGetId(slides[2], out string? third));
        Assert.AreEqual("rId3", third);
        Assert.IsFalse(relationships.TryGetId(slides[1], out _));
        Assert.IsFalse(relationships.TryGetId(slides[3], out _));

        string xml = Write(presentation, relationships, plan);
        var root = XElement.Parse(xml[Declaration.Length..]);
        XNamespace p = P;
        XNamespace r = R;
        string[] listed = root.Element(p + "sldIdLst")!.Elements(p + "sldId")
            .Select(static e => (string)e.Attribute("id")! + "/" + (string)e.Attribute(XName.Get("id", R))!)
            .ToArray();
        CollectionAssert.AreEqual(new[] { Id(slides[0]) + "/rId1", Id(slides[2]) + "/rId3" }, listed);

        // Both shows are written in the order of the presentation with the saved slides only; "Gone" lost every slide and is not written. The slides keep the order of the show.
        XElement[] shows = root.Element(p + "custShowLst")!.Elements(p + "custShow").ToArray();
        Assert.HasCount(1, shows);
        Assert.AreEqual("Trimmed", (string)shows[0].Attribute("name")!);
        Assert.AreEqual(trimmed.Id.ToString(CultureInfo.InvariantCulture), (string)shows[0].Attribute("id")!);
        CollectionAssert.AreEqual(s_reversedShowSlides, shows[0].Element(p + "sldLst")!.Elements(p + "sld").Select(e => (string)e.Attribute(r + "id")!).ToArray());
    }

    [TestMethod]
    public void PresentationPart_WithASubsetThatLeavesNoShowSlides_WritesNoCustomShowList()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
        for (int level = 0; level < 9; level++)
        {
            presentation.DefaultTextStyle.ClearLevel(level); // the built-in style of new presentations is not of interest here
        }

        _ = presentation.CustomShows.Add("Only", [slides[1]]);
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(presentation, [slides[0]]);
        PresentationPartRelationships relationships = PresentationPartWriter.PlanRelationships(
            presentation, PartName.Parse(PresentationPart), [], page => SlidePart(slides, (Slide)page), subset: plan);

        string xml = Write(presentation, relationships, plan);

        Assert.AreEqual(
            Declaration + "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst /><p:sldIdLst><p:sldId id=\"" + Id(slides[0])
            + "\" r:id=\"rId1\" /></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\" /><p:notesSz cx=\"6858000\" cy=\"9144000\" /></p:presentation>",
            xml);
    }

    [TestMethod]
    public void PresentationPart_WithoutASubset_ListsEverySlide()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
        _ = presentation.CustomShows.Add("Show", [slides[1]]);
        PresentationPartRelationships relationships = PresentationPartWriter.PlanRelationships(
            presentation, PartName.Parse(PresentationPart), [], page => SlidePart(slides, (Slide)page));

        string xml = Write(presentation, relationships, null);

        StringAssert.Contains(xml, "<p:sldIdLst><p:sldId id=\"" + Id(slides[0]) + "\" r:id=\"rId1\" /><p:sldId id=\"" + Id(slides[1]) + "\" r:id=\"rId2\" /></p:sldIdLst>");
        StringAssert.Contains(xml, "<p:custShowLst><p:custShow name=\"Show\" id=\"0\"><p:sldLst><p:sld r:id=\"rId2\" /></p:sldLst></p:custShow></p:custShowLst>");
    }

    [TestMethod]
    public void PresentationPart_PlanOfAnotherPresentation_Throws()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Presentation other = SectionTestSupport.NewPresentation();
        SlideSubsetPlan plan = SlideSubsetPlanner.Plan(other, null);
        PresentationPartRelationships relationships = PresentationPartWriter.PlanRelationships(
            presentation, PartName.Parse(PresentationPart), [], static _ => throw new InvalidOperationException("No page is expected."));

        Assert.ThrowsExactly<ArgumentException>(() => PresentationPartWriter.PlanRelationships(
            presentation, PartName.Parse(PresentationPart), [], static _ => throw new InvalidOperationException("No page is expected."), subset: plan));
        Assert.ThrowsExactly<ArgumentException>(() => new PresentationPartWriter(presentation, relationships, OoxmlConformance.Transitional, subset: plan));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------

    // A=[0,1] B=[2,3] C=[] D=[4] over five slides.
    private static (Presentation Presentation, Slide[] Slides) SectionedPresentation()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, 5);
        _ = presentation.Sections.Add("A", slides[0]);
        _ = presentation.Sections.Add("B", slides[2]);
        _ = presentation.Sections.Add("D", slides[4]);
        _ = presentation.Sections.AddEmpty("C", 2);
        return (presentation, slides);
    }

    // The planned sections as "A=[0,1] B=[2]" with the labels of the slides.
    private static string Text(ImmutableArray<PlannedSection> sections, Dictionary<Slide, int> labels)
    {
        return string.Join(' ', sections.Select(section => section.Section.Name + "=[" + string.Join(',', section.Slides.Select(slide => labels[slide])) + "]"));
    }

    private static string Text(ImmutableArray<PlannedCustomShow> shows, Dictionary<Slide, int> labels)
    {
        return string.Join(' ', shows.Select(show => show.Show.Name + "=[" + string.Join(',', show.Slides.Select(slide => labels[slide])) + "]"));
    }

    private static string Id(Slide slide)
    {
        return slide.Id.ToString(CultureInfo.InvariantCulture);
    }

    private static AutoShape AddShape(SlideBase page, Hyperlink? click = null, Hyperlink? hover = null)
    {
        var shape = new AutoShape { ClickAction = click, HoverAction = hover };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static SlideMaster AddMaster(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachRangeAt(presentation.Masters.Count, [master]);
        return master;
    }

    // The part of a slide: slide1.xml for the first slide of the presentation, and so on.
    private static PartName SlidePart(Slide[] slides, Slide slide)
    {
        return PartName.Parse("/ppt/slides/slide" + (Array.IndexOf(slides, slide) + 1).ToString(CultureInfo.InvariantCulture) + ".xml");
    }

    private static Relationship SlideRelationship(string id, int number)
    {
        string name = "slide" + number.ToString(CultureInfo.InvariantCulture) + ".xml";
        return new Relationship(id, SlideType, "slides/" + name, TargetMode.Internal) { ResolvedTarget = PartName.Parse("/ppt/slides/" + name) };
    }

    private static string Write(Presentation presentation, PresentationPartRelationships relationships, SlideSubsetPlan? plan)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var output = new MemoryStream();
        new PresentationPartWriter(presentation, relationships, OoxmlConformance.Transitional, subset: plan).Write(output, scope);
        sink.AssertNone(DiagnosticSeverity.Warning);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private sealed record WrittenLink(string Inner, RelationshipCollection Relationships);

    // Writes one hyperlink slot with the host over the relationships of a slide part, and returns the element and the relationships that the host added.
    private static WrittenLink WriteLink(Hyperlink link, HyperlinkPartBindings bindings)
    {
        const string SlidePartName = "/ppt/slides/slide9.xml";
        var relationships = new RelationshipCollection(PartName.Parse(SlidePartName));
        var host = new RelationshipHyperlinkHost(relationships, bindings);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePartName))
        {
            var namespaces = new NamespaceOrder("a", A);
            HyperlinkMapper.RegisterNamespaces(namespaces, link);
            writer.StartRoot("root", namespaces);
            _ = HyperlinkMapper.Write(writer, link, null, HyperlinkTrigger.Click, HyperlinkOwnerKind.Shape, host);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int open = text.IndexOf('>', Declaration.Length);
        string inner = text[open - 1] == '/' ? string.Empty : text[(open + 1)..text.LastIndexOf("</a:root>", StringComparison.Ordinal)];
        return new WrittenLink(inner, relationships);
    }
}
