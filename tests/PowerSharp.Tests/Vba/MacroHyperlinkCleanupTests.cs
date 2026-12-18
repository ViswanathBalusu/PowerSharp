// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of <see cref="MacroHyperlinkCleanup"/> (T33.05.02; FR-VBA-100, FR-VBA-101): which links count as macro actions, that a plan reports each
/// as one more occurrence of the one PS3306, and that the model is reset only on request. The expected values are literals of this class.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-100")]
[Requirement("FR-VBA-101")]
public sealed class MacroHyperlinkCleanupTests
{
    private static readonly Guid s_seed = new("a41c0d36-5e72-4b8f-9a13-7c2e6f08d5b4");

    // ---- finding ----

    [TestMethod]
    public void Find_ShapeMacroLink_IsListed()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, click: Hyperlink.RunMacro("Module1.Alpha"));
        _ = AddShape(slide, click: Hyperlink.ToUrl("https://example.org/"));

        var plan = MacroHyperlinkCleanup.Find(presentation);

        Assert.AreEqual(1, plan.Count);
        Assert.AreSame(shape, plan.Links[0].Container);
        Assert.AreEqual(HyperlinkTrigger.Click, plan.Links[0].Trigger);
    }

    [TestMethod]
    public void Find_ActionButtonWithMacroOnClickAndHover_ListsBothTriggers()
    {
        // The model has no type of its own for an action button: it is a shape whose click or hover action is a macro (spec 07 section 6.11).
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape button = AddShape(slide, click: Hyperlink.RunMacro("Start"), hover: Hyperlink.RunMacro("Preview"));

        var plan = MacroHyperlinkCleanup.Find(presentation);

        Assert.AreEqual(2, plan.Count);
        Assert.IsTrue(plan.Links.All(use => ReferenceEquals(use.Container, button)));
        CollectionAssert.AreEqual(
            new[] { HyperlinkTrigger.Click, HyperlinkTrigger.Hover },
            plan.Links.Select(static use => use.Trigger).ToArray());
    }

    [TestMethod]
    public void Find_TextLinksOnMastersAndLayouts_AreListed()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var text = new TextShape();
        slide.Shapes.Shapes.Add(text);
        Run run = text.EnsureTextBody().Paragraphs[0].AppendRun("go");
        run.Properties.ClickHyperlink = Hyperlink.RunMacro("Alpha");
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        AutoShape onMaster = AddShape(master, click: Hyperlink.RunMacro("Beta"));

        var plan = MacroHyperlinkCleanup.Find(presentation);

        Assert.AreEqual(2, plan.Count);
        Assert.IsTrue(plan.Links.Any(use => ReferenceEquals(use.Container, run)));
        Assert.IsTrue(plan.Links.Any(use => ReferenceEquals(use.Container, onMaster)));
    }

    [TestMethod]
    public void Find_LinksThatAreNotMacros_AreNotListed()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, click: Hyperlink.None, hover: Hyperlink.RunProgram("calc.exe"));
        _ = AddShape(slide, click: Hyperlink.NextSlide, hover: Hyperlink.OpenFile("notes.txt"));
        _ = AddShape(slide, click: Hyperlink.Unknown(RawActionOfAnotherKind, null));

        Assert.AreEqual(0, MacroHyperlinkCleanup.Find(presentation).Count);
    }

    [TestMethod]
    [DataRow("ppaction://macro", true)]
    [DataRow("PPACTION://MACRO?name=Gone", true)]
    [DataRow("ppaction://macros", false)]
    [DataRow("ppaction://macroless?name=x", false)]
    [DataRow("ppaction://hlinkshowjump?jump=nextslide", false)]
    public void Find_RawMacroActionWithoutAName_IsAMacroActionOnlyForTheMacroScheme(string rawAction, bool expected)
    {
        Presentation presentation = NewPresentation();
        _ = AddShape(AddSlide(presentation), click: Hyperlink.Unknown(rawAction, null));

        Assert.AreEqual(expected ? 1 : 0, MacroHyperlinkCleanup.Find(presentation).Count);
    }

    [TestMethod]
    public void Find_PresentationWithoutLinks_IsEmptyAndNullIsRefused()
    {
        Assert.AreEqual(0, MacroHyperlinkCleanup.Find(NewPresentation()).Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroHyperlinkCleanup.Find(null!));
    }

    // ---- reporting ----

    [TestMethod]
    public void Plan_AfterTheProjectWasReported_AddsOccurrencesAndNoSecondPs3306()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide, click: Hyperlink.RunMacro("Alpha"));
        _ = AddShape(slide, click: Hyperlink.RunMacro("Beta"), hover: Hyperlink.RunMacro("Gamma"));
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroFreeSaveAction action = MacroFreeSavePolicy.Decide(DocumentFormat.Pptx, NewProject(), VbaRemovalPolicy.RemoveWithWarning, scope, "/ppt/vbaProject.bin");
        var plan = MacroHyperlinkCleanup.Plan(presentation, scope, "/ppt/vbaProject.bin");
        scope.Complete();

        Assert.AreEqual(MacroFreeSaveAction.Remove, action);
        Assert.AreEqual(3, plan.Count);
        Assert.AreEqual("PS3306", sink.Diagnostics.Single().Code.Value, "one PS3306 reaches the sink (FR-VBA-100)");
        DiagnosticSummaryEntry entry = scope.Summary!.Entries.Single(static e => e.Code.Value == "PS3306");
        Assert.AreEqual(4, entry.Count, "the project and each of the three macro actions (FR-VBA-101)");
    }

    [TestMethod]
    public void Plan_WithoutMacroActions_ReportsNothing()
    {
        Presentation presentation = NewPresentation();
        _ = AddShape(AddSlide(presentation), click: Hyperlink.NextSlide);
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        var plan = MacroHyperlinkCleanup.Plan(presentation, scope);
        scope.Complete();

        Assert.AreEqual(0, plan.Count);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Plan_WithoutAPriorReport_DeliversOnePs3306WithTheElementOfTheFirstLink()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape first = AddShape(slide, click: Hyperlink.RunMacro("Alpha"));
        _ = AddShape(slide, click: Hyperlink.RunMacro("Beta"));
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        _ = MacroHyperlinkCleanup.Plan(presentation, scope);
        scope.Complete();

        Diagnostic only = sink.Diagnostics.Single();
        Assert.AreEqual("PS3306", only.Code.Value);
        Assert.AreEqual("slide:" + Id(slide.Id) + "/shape:" + Id(first.Id), only.ElementRef);
        Assert.AreEqual(2, scope.Summary!.Entries.Single().Count);
    }

    [TestMethod]
    public void Plan_NullArguments_Throw()
    {
        using OperationScope scope = NewScope(out _);

        Assert.ThrowsExactly<ArgumentNullException>(() => MacroHyperlinkCleanup.Plan(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroHyperlinkCleanup.Plan(NewPresentation(), null!));
    }

    // ---- the model stays as it is, the writer sees no action ----

    [TestMethod]
    public void Plan_LeavesTheModelUnchanged_AndEffectiveGivesNoActionForTheMacroLinks()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var macro = Hyperlink.RunMacro("Alpha");
        var url = Hyperlink.ToUrl("https://example.org/");
        AutoShape button = AddShape(slide, click: macro, hover: url);
        using OperationScope scope = NewScope(out _);

        var plan = MacroHyperlinkCleanup.Plan(presentation, scope);

        Assert.AreSame(macro, button.ClickAction, "the save does not change the model");
        Assert.AreSame(url, button.HoverAction);
        Assert.AreSame(Hyperlink.None, plan.Effective(button, HyperlinkTrigger.Click, button.ClickAction));
        Assert.AreSame(url, plan.Effective(button, HyperlinkTrigger.Hover, button.HoverAction));
        Assert.IsNull(plan.Effective(button, HyperlinkTrigger.Hover, null));
    }

    [TestMethod]
    public void Effective_ASlotThatIsNotInThePlanOrNoLongerMacro_IsReturnedAsStored()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape listed = AddShape(slide, click: Hyperlink.RunMacro("Alpha"));
        AutoShape other = AddShape(slide);
        var plan = MacroHyperlinkCleanup.Find(presentation);

        var added = Hyperlink.RunMacro("Late");
        Assert.AreSame(added, plan.Effective(other, HyperlinkTrigger.Click, added), "a slot added after the plan is not in it");
        Assert.AreSame(Hyperlink.NextSlide, plan.Effective(listed, HyperlinkTrigger.Click, Hyperlink.NextSlide), "a slot now holding another action is kept");
        Assert.ThrowsExactly<ArgumentNullException>(() => plan.Effective(null!, HyperlinkTrigger.Click, null));
    }

    [TestMethod]
    public void ResetInModel_ShapeLinkActionButtonAndTextLink_BecomeNoActionAndOthersStay()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape linked = AddShape(slide, click: Hyperlink.RunMacro("Alpha") with { Tooltip = "Runs Alpha" });
        AutoShape button = AddShape(slide, click: Hyperlink.RunMacro("Start"), hover: Hyperlink.RunMacro("Preview"));
        var url = Hyperlink.ToUrl("https://example.org/");
        AutoShape web = AddShape(slide, click: url);
        var text = new TextShape();
        slide.Shapes.Shapes.Add(text);
        Run run = text.EnsureTextBody().Paragraphs[0].AppendRun("go");
        run.Properties.ClickHyperlink = Hyperlink.RunMacro("Beta");
        var plan = MacroHyperlinkCleanup.Find(presentation);

        int reset = plan.ResetInModel();

        Assert.AreEqual(4, reset);
        Assert.AreSame(Hyperlink.None, linked.ClickAction);
        Assert.AreSame(Hyperlink.None, button.ClickAction);
        Assert.AreSame(Hyperlink.None, button.HoverAction);
        Assert.AreSame(Hyperlink.None, run.Properties.ClickHyperlink);
        Assert.AreSame(url, web.ClickAction);
        Assert.AreEqual(0, MacroHyperlinkCleanup.Find(presentation).Count);
        Assert.AreEqual(0, plan.ResetInModel(), "a second reset finds nothing");
    }

    // ---- fixtures ----

    private const string RawActionOfAnotherKind = "ppaction://program";

    private static VbaProject NewProject()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = "Attribute VB_Name = \"Module1\"\r\nSub Alpha()\r\nEnd Sub\r\n";
        return project;
    }

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static AutoShape AddShape(SlideBase page, Hyperlink? click = null, Hyperlink? hover = null)
    {
        var shape = new AutoShape { ClickAction = click, HoverAction = hover };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static string Id(uint id)
    {
        return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
