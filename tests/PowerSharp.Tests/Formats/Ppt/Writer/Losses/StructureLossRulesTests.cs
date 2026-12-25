// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Formats.Ppt.Writer.Losses;

/// <summary>
/// Tests of the structural loss rules of the conversion to PPT (T22.22.06, FR-PPT-363, FR-PPT-364, FR-PPT-365, FR-PPT-367, FR-PPT-368,
/// FR-PPT-369): one group per rule, each checking the code, kind, severity, feature key, occurrences, first target and the mapping under the
/// loss policies. The expected values are written out by hand from spec 22 section 4.16 and the code table of section 8. Sections, embedded fonts
/// and the theme are not in the document model of this build, so those three rules are driven through a fake structure source.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-363")]
[Requirement("FR-PPT-364")]
[Requirement("FR-PPT-365")]
[Requirement("FR-PPT-367")]
[Requirement("FR-PPT-368")]
[Requirement("FR-PPT-369")]
public sealed class StructureLossRulesTests
{
    private static readonly string[] s_modernThenThreaded = ["PS2253/comment.modernProperties", "PS2253/comment.threaded"];

    private static readonly string[] s_colorThenHistory = ["hyperlink.colorSource", "hyperlink.history"];

    /// <summary>A structure source whose answers a test sets.</summary>
    private sealed class FakeStructure : IPptStructureSource
    {
        internal int Sections { get; set; }

        internal List<PptEmbeddedFontFact> Fonts { get; } = [];

        internal bool ThemeFeatures { get; set; }

        public int GetSectionCount(Presentation presentation)
        {
            return Sections;
        }

        public IReadOnlyList<PptEmbeddedFontFact> GetEmbeddedFonts(Presentation presentation)
        {
            return Fonts;
        }

        public bool HasThemeFeaturesBeyondSchemeColorsAndFonts(Presentation presentation)
        {
            return ThemeFeatures;
        }
    }

    private static PptConversionPlan Plan(Presentation presentation, PptSaveOptions? options = null, IPptStructureSource? source = null)
    {
        var planner = new PptConversionPlanner([source is null ? new StructureLossRules() : new StructureLossRules(source)]);
        return planner.Plan(presentation, options ?? new PptSaveOptions(), DocumentFormat.Ppt);
    }

    private static ConversionLoss Only(PptConversionPlan plan)
    {
        return plan.Report.Losses.Single();
    }

    private static CommentAuthor Author(Presentation presentation)
    {
        return presentation.CommentAuthors.FindByName("Ada") ?? presentation.CommentAuthors.Add("Ada", "A");
    }

    private static Comment AddComment(Slide slide, CommentStorage storage, string text = "text")
    {
        return slide.Comments.Add(Author(slide.HomePresentation), text, new CommentOptions { Storage = storage });
    }

    private static Hyperlink Web(Func<Hyperlink, Hyperlink>? change = null)
    {
        var link = Hyperlink.ToUrl("https://example.com/");
        return change is null ? link : change(link);
    }

    // ---- Sections, FR-PPT-363 ----

    [TestMethod]
    public void Sections_AreDroppedAndReportedOnTheDeckWithPS2254()
    {
        Presentation presentation = NewPresentation();
        var source = new FakeStructure { Sections = 3 };

        PptConversionPlan plan = Plan(presentation, source: source);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2254", loss.Code);
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        Assert.AreEqual("section", loss.Feature);
        Assert.AreEqual(3, loss.Occurrences);
        Assert.AreEqual("omitted", loss.Action);
        Assert.AreEqual("deck", loss.Target?.ToString());
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(presentation, "section"));
    }

    [TestMethod]
    public void Sections_None_PlanNothing()
    {
        Assert.IsEmpty(Plan(NewPresentation(), source: new FakeStructure()).Report.Losses);
    }

    [TestMethod]
    public void Sections_WithTheLossPolicyFail_FailWithTheCode()
    {
        PptConversionPlan plan = Plan(
            NewPresentation(),
            new PptSaveOptions { LossPolicy = ConversionLossPolicy.Fail },
            new FakeStructure { Sections = 1 });

        Assert.AreEqual("PS2254", plan.Failure?.Loss.Code);
    }

    // ---- Threaded comments, FR-PPT-364 ----

    [TestMethod]
    public void ThreadedComments_ModernCommentsWithRepliesAreFlattenedWithPS2253()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Comment thread = AddComment(first, CommentStorage.Modern);
        _ = thread.AddReply(thread.Author, "one");
        _ = thread.AddReply(thread.Author, "two");
        Comment other = AddComment(second, CommentStorage.Modern, "other");
        _ = other.AddReply(other.Author, "three");
        _ = AddComment(second, CommentStorage.Modern, "no replies");

        PptConversionPlan plan = Plan(presentation);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2253", loss.Code);
        Assert.AreEqual(ConversionLossKind.Flattened, loss.Kind);
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        Assert.AreEqual("comment.threaded", loss.Feature);
        Assert.AreEqual(2, loss.Occurrences, "Two threads have replies; the third comment has none.");
        Assert.AreEqual("replies appended as quoted text", loss.Action);
        Assert.AreEqual(ElementRef.Of(first), loss.Target);
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(first, "comment.threaded"));
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(second, "comment.modernProperties"));
    }

    [TestMethod]
    public void ThreadedComments_UnderDropAndReport_OmitTheReplies()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment thread = AddComment(slide, CommentStorage.Modern);
        _ = thread.AddReply(thread.Author, "reply");

        PptConversionPlan plan = Plan(presentation, new PptSaveOptions { LossPolicy = ConversionLossPolicy.DropAndReport });

        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(slide, "comment.threaded"));
        Assert.AreEqual(ConversionLossKind.Dropped, Only(plan).Kind);
    }

    [TestMethod]
    public void ThreadedComments_LegacyCommentsAndPlainModernCommentsLoseNothing()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment legacy = AddComment(slide, CommentStorage.Legacy);
        _ = AddComment(slide, CommentStorage.Modern, "plain modern");

        Assert.IsEmpty(Plan(presentation).Report.Losses);

        // The reply is written as a comment, but not that it is a reply.
        _ = legacy.AddReply(legacy.Author, "legacy reply");
        ConversionLoss loss = Only(Plan(presentation));
        Assert.AreEqual(("PS2253", "comment.replyLink", ConversionLossKind.Approximated, LossSeverity.Minor), (loss.Code, loss.Feature, loss.Kind, loss.Severity));
    }

    [TestMethod]
    [DataRow(ConversionLossPolicy.ApproximateAndReport, "Question\n> A: one\n> A: two\n> lines")]
    [DataRow(ConversionLossPolicy.DropAndReport, "Question")]
    public void ThreadedComments_AreWrittenAsOneCommentWithQuotedReplies(ConversionLossPolicy policy, string expected)
    {
        using var presentation = Presentation.Create();
        Comment thread = AddComment(presentation.Slides.Add(presentation.Masters[0].Layouts[0]), CommentStorage.Modern, "Question");
        _ = thread.AddReply(thread.Author, "one");
        _ = thread.AddReply(thread.Author, "two\nlines");
        using var output = new MemoryStream();

        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { LossPolicy = policy } });
        output.Position = 0;
        using var loaded = Presentation.Load(output);

        Assert.AreEqual(expected.Replace("A:", thread.Author.Name + ":", StringComparison.Ordinal), loaded.Slides[0].Comments.Single().Text);
    }

    [TestMethod]
    public void ThreadedComments_ModernOnlyProperties_AreDroppedWithPS2253()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        Comment resolved = AddComment(slide, CommentStorage.Modern);
        resolved.Status = CommentStatus.Resolved;
        Comment anchored = AddComment(slide, CommentStorage.Modern);
        anchored.Anchor = new ShapeAnchor(shape.Id, null);
        Comment task = AddComment(slide, CommentStorage.Modern);
        task.DueDate = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
        Comment answered = AddComment(slide, CommentStorage.Modern);
        Comment reply = answered.AddReply(answered.Author, "closed by a reply");
        reply.Status = CommentStatus.Closed;
        _ = AddComment(slide, CommentStorage.Modern, "nothing special");

        PptConversionPlan plan = Plan(presentation);

        string[] features = [.. plan.Report.Losses.Select(static loss => loss.Code + "/" + loss.Feature)];
        CollectionAssert.AreEqual(s_modernThenThreaded, features);
        ConversionLoss properties = plan.Report.Losses.Single(static loss => loss.Feature == "comment.modernProperties");
        Assert.AreEqual(ConversionLossKind.Dropped, properties.Kind);
        Assert.AreEqual(LossSeverity.Minor, properties.Severity);
        Assert.AreEqual(4, properties.Occurrences);
        Assert.AreEqual(ElementRef.Of(slide), properties.Target);
        Assert.AreEqual(1, plan.Report.Losses.Single(static loss => loss.Feature == "comment.threaded").Occurrences);
    }

    // ---- Custom XML, FR-PPT-365 ----

    [TestMethod]
    public void CustomXml_PartsAreDroppedWithPS2259()
    {
        Presentation presentation = NewPresentation();
        _ = presentation.CustomXmlParts.Add("<a xmlns=\"urn:x\"/>");
        _ = presentation.CustomXmlParts.Add("<b xmlns=\"urn:y\"/>");

        PptConversionPlan plan = Plan(presentation);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2259", loss.Code);
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(LossSeverity.DataLoss, loss.Severity);
        Assert.AreEqual("customXml", loss.Feature);
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual("deck", loss.Target?.ToString());
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(presentation, "customXml"));
    }

    [TestMethod]
    public void CustomXml_NoParts_PlanNothingAndPlanningDoesNotChangeTheVersion()
    {
        Presentation presentation = NewPresentation();
        long version = presentation.Version;

        PptConversionPlan plan = Plan(presentation);

        Assert.IsEmpty(plan.Report.Losses);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsTrue(plan.IsCurrent(presentation));
    }

    [TestMethod]
    public void CustomXml_IsPlannedByTheDefaultPlanner()
    {
        Presentation presentation = NewPresentation();
        _ = presentation.CustomXmlParts.Add("<a xmlns=\"urn:x\"/>");

        PptConversionPlan plan = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.IsTrue(plan.Report.Losses.Any(static loss => loss.Code == "PS2259" && loss.Feature == "customXml"));
    }

    // ---- Embedded fonts, FR-PPT-367 ----

    [TestMethod]
    public void EmbeddedFonts_WithoutEmbedFonts_AreAllDroppedWithPS2258()
    {
        var source = new FakeStructure();
        source.Fonts.Add(new PptEmbeddedFontFact("Alpha", true));
        source.Fonts.Add(new PptEmbeddedFontFact("Beta", false));
        Presentation presentation = NewPresentation();

        PptConversionPlan plan = Plan(presentation, new PptSaveOptions { EmbedFonts = false }, source);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2258", loss.Code);
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
        Assert.AreEqual("font.embedded", loss.Feature);
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(presentation, "font.embedded"));
    }

    [TestMethod]
    public void EmbeddedFonts_WithEmbedFonts_OnlyTheFontsWithoutPermissionAreDropped()
    {
        var source = new FakeStructure();
        source.Fonts.Add(new PptEmbeddedFontFact("Alpha", true));
        source.Fonts.Add(new PptEmbeddedFontFact("Beta", false));

        PptConversionPlan plan = Plan(NewPresentation(), new PptSaveOptions { EmbedFonts = true }, source);

        Assert.AreEqual(1, Only(plan).Occurrences);
    }

    [TestMethod]
    public void EmbeddedFonts_WithEmbedFontsAndPermission_LoseNothing()
    {
        var source = new FakeStructure();
        source.Fonts.Add(new PptEmbeddedFontFact("Alpha", true));

        Assert.IsEmpty(Plan(NewPresentation(), new PptSaveOptions { EmbedFonts = true }, source).Report.Losses);
    }

    // ---- Placeholder types, FR-PPT-368 ----

    [TestMethod]
    public void PlaceholderTypes_ATypeOutsideTheSchema_IsWrittenAsContentWithPS2256()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape { Placeholder = Placeholder.FromTypeToken("cameo", 1) };
        slide.Shapes.Shapes.Add(shape);

        PptConversionPlan plan = Plan(presentation);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2256", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
        Assert.AreEqual("placeholder.type", loss.Feature);
        Assert.AreEqual(1, loss.Occurrences);
        Assert.AreEqual(ElementRef.Of(shape), loss.Target);
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "placeholder.type"));
    }

    [TestMethod]
    [DataRow(true, true, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    public void Footer_WithoutRoundTripRecordsAndWithoutOneOfTheMaster_IsDropped(bool writesRoundTripRecords, bool hasMasterFooter, bool isLost)
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        if (!hasMasterFooter)
        {
            Assert.IsTrue(master.Shapes.Shapes.Remove(master.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderType.Footer)));
        }

        Slide slide = presentation.Slides.Add(master.Layouts[0]);
        slide.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(PlaceholderType.Footer, 11) });

        PptConversionPlan plan = Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = writesRoundTripRecords }, new FakeStructure());

        Assert.AreEqual(isLost ? "PS2256 placeholder.headerFooter Dropped" : string.Empty, string.Join(',', plan.Report.Losses.Select(static loss => $"{loss.Code} {loss.Feature} {loss.Kind}")));
    }

    [TestMethod]
    public void PlaceholderTypes_AVerticalPlaceholderWithoutAVerticalPlacement_IsWrittenHorizontal()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var chart = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Chart, 2, PlaceholderOrientation.Vertical) };
        var footer = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Footer, 3, PlaceholderOrientation.Vertical) };
        slide.Shapes.Shapes.Add(chart);
        slide.Shapes.Shapes.Add(footer);

        PptConversionPlan plan = Plan(presentation, new PptSaveOptions { LossPolicy = ConversionLossPolicy.DropAndReport });

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2256", loss.Code);
        Assert.AreEqual("placeholder.orientation", loss.Feature);
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual(ElementRef.Of(chart), loss.Target);
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(chart, "placeholder.orientation"), "Drop and report replaces the approximation by omission.");
    }

    [TestMethod]
    public void PlaceholderTypes_WithABinaryEquivalent_LoseNothing()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PlaceholderType[] types = [PlaceholderType.Title, PlaceholderType.Body, PlaceholderType.Object, PlaceholderType.CenteredTitle, PlaceholderType.Picture, PlaceholderType.SlideNumber];
        foreach (PlaceholderType type in types)
        {
            slide.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(type) });
        }

        slide.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title, null, PlaceholderOrientation.Vertical) });
        slide.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(PlaceholderType.Body, null, PlaceholderOrientation.Vertical) });
        slide.Shapes.Shapes.Add(new AutoShape { Placeholder = new Placeholder(PlaceholderType.Object, null, PlaceholderOrientation.Vertical) });
        slide.Shapes.Shapes.Add(new AutoShape());

        Assert.IsEmpty(Plan(presentation).Report.Losses);
    }

    // ---- Hyperlink options, FR-PPT-368 ----

    [TestMethod]
    public void HyperlinkOptions_ATargetFrameIsDroppedWithPS2257()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape { ClickAction = Web(static link => link with { TargetFrame = "_blank" }) };
        slide.Shapes.Shapes.Add(shape);

        PptConversionPlan plan = Plan(presentation);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2257", loss.Code);
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
        Assert.AreEqual("hyperlink.targetFrame", loss.Feature);
        Assert.AreEqual(1, loss.Occurrences);
        Assert.AreEqual(ElementRef.Of(shape), loss.Target);
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "hyperlink.targetFrame"));
    }

    [TestMethod]
    public void HyperlinkOptions_HistoryAndColorSourceOfShapeAndTextLinks_AreCountedPerOption()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        shape.HoverAction = Web(static link => link with { History = false });
        Paragraph paragraph = shape.EnsureTextBody().Paragraphs[0];
        Run run = paragraph.AppendRun("text");
        run.Properties.ClickHyperlink = Web(static link => link with { History = false, ColorSource = HyperlinkColorSource.Text });
        Run plain = paragraph.AppendRun("plain");
        plain.Properties.ClickHyperlink = Web();

        PptConversionPlan plan = Plan(presentation);

        string[] features = [.. plan.Report.Losses.Select(static loss => loss.Feature)];
        CollectionAssert.AreEqual(s_colorThenHistory, features);
        Assert.AreEqual(2, plan.Report.Losses.Single(static loss => loss.Feature == "hyperlink.history").Occurrences);
        Assert.AreEqual(1, plan.Report.Losses.Single(static loss => loss.Feature == "hyperlink.colorSource").Occurrences);
        Assert.AreEqual(ElementRef.Of(shape), plan.Report.Losses[0].Target);
    }

    [TestMethod]
    public void HyperlinkOptions_WithABinaryField_LoseNothing()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Shapes.Shapes.Add(new AutoShape
        {
            ClickAction = Web(static link => link with { Tooltip = "Tip", HighlightClick = true, EndSounds = true }),
            HoverAction = Hyperlink.NextSlide,
        });
        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.None });

        Assert.IsEmpty(Plan(presentation).Report.Losses);
    }

    [TestMethod]
    public void HyperlinkOptions_OnAGroupAreCountedOnceNotOnTheGroupAndItsChildren()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        group.Shapes.Add(new AutoShape { ClickAction = Web(static link => link with { TargetFrame = "_top" }) });

        PptConversionPlan plan = Plan(presentation);

        Assert.AreEqual(1, Only(plan).Occurrences);
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(group, "hyperlink.targetFrame"));
    }

    // ---- Disabled round-trip records, FR-PPT-369 ----

    [TestMethod]
    public void RoundTripRecordsOff_ThemeFeaturesAreReducedAndReportedOnceAtInfoLevel()
    {
        Presentation presentation = NewPresentation();
        _ = AddMasterAndLayout(presentation);
        var source = new FakeStructure { ThemeFeatures = true };

        PptConversionPlan plan = Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = false, LossPolicy = ConversionLossPolicy.Fail }, source);

        ConversionLoss loss = Only(plan);
        Assert.AreEqual("PS2264", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(LossSeverity.Info, loss.Severity);
        Assert.AreEqual("theme.roundTrip", loss.Feature);
        Assert.AreEqual(1, loss.Occurrences);
        Assert.AreEqual("deck", loss.Target?.ToString());
        Assert.IsNull(plan.Failure, "An information-level loss does not fail the save.");
    }

    [TestMethod]
    public void RoundTripRecordsOn_OrAPlainTheme_PlanNothing()
    {
        Presentation presentation = NewPresentation();

        Assert.IsEmpty(Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = true }, new FakeStructure { ThemeFeatures = true }).Report.Losses);
        Assert.IsEmpty(Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = false }, new FakeStructure { ThemeFeatures = false }).Report.Losses);
    }

    // ---- The model source ----

    [TestMethod]
    public void ModelSource_FindsNoSectionsFontsOrThemeFeaturesYet()
    {
        Presentation presentation = NewPresentation();
        PptModelStructureSource source = PptModelStructureSource.Instance;

        Assert.AreEqual(0, source.GetSectionCount(presentation));
        Assert.IsEmpty(source.GetEmbeddedFonts(presentation));
        Assert.IsFalse(source.HasThemeFeaturesBeyondSchemeColorsAndFonts(presentation));
    }
}
