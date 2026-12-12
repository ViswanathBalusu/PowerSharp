// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>Tests of the resolution of macro hyperlinks against the VBA project (T33.06.02, FR-VBA-140, FR-VBA-141, PS3309).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-140")]
[Requirement("FR-VBA-141")]
public sealed class MacroHyperlinkResolverTests
{
    private static readonly Guid s_seed = new("5c1b7e02-93d4-4a6f-8e3b-2f4a6d90c1e7");

    // ---- Fixtures ----

    private static VbaProject NewProject(string name = "DeckProject")
    {
        var project = new VbaProject(name);
        project.Modules.AddStandardModule("Module1").SourceCode =
            "Attribute VB_Name = \"Module1\"\r\n"
            + "Public Sub Alpha()\r\n"
            + "End Sub\r\n"
            + "Private Sub Hidden()\r\n"
            + "End Sub\r\n"
            + "Function Shared(ByVal x As Long) As Long\r\n"
            + "End Function\r\n";
        project.Modules.AddStandardModule("Module2").SourceCode =
            "Attribute VB_Name = \"Module2\"\r\n"
            + "Sub Beta()\r\n"
            + "End Sub\r\n"
            + "Sub Shared()\r\n"
            + "End Sub\r\n";
        project.Modules.AddClassModule("Widget").SourceCode =
            "Attribute VB_Name = \"Widget\"\r\n"
            + "Public Sub Method()\r\n"
            + "End Sub\r\n";
        return project;
    }

    private static Presentation NewPresentation(VbaProject? project)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        presentation.VbaProject = project;
        return presentation;
    }

    private static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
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
        return id.ToString(CultureInfo.InvariantCulture);
    }

    // ---- Resolve ----

    [TestMethod]
    public void Resolve_UnqualifiedName_FindsPublicProcedureCaseInsensitively()
    {
        VbaProject project = NewProject();

        VbaMacro? alpha = MacroHyperlinkResolver.Resolve(project, "ALPHA");
        VbaMacro? beta = MacroHyperlinkResolver.Resolve(project, "beta");

        Assert.IsNotNull(alpha);
        Assert.AreEqual("Alpha", alpha.Name);
        Assert.AreEqual("Module1", alpha.ModuleName);
        Assert.IsNotNull(beta);
        Assert.AreEqual("Module2", beta.ModuleName);
    }

    [TestMethod]
    public void Resolve_QualifiedNames_MatchModuleAndProject()
    {
        VbaProject project = NewProject();

        Assert.AreEqual("Module1", MacroHyperlinkResolver.Resolve(project, "Module1.Shared")?.ModuleName);
        Assert.AreEqual("Module2", MacroHyperlinkResolver.Resolve(project, "module2.shared")?.ModuleName);
        Assert.AreEqual("Module2", MacroHyperlinkResolver.Resolve(project, "DeckProject.Module2.Shared")?.ModuleName);
        Assert.AreEqual("Module1", MacroHyperlinkResolver.Resolve(project, "deckproject.MODULE1.alpha")?.ModuleName);
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "OtherProject.Module1.Alpha"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Module2.Alpha"));
    }

    [TestMethod]
    public void Resolve_UnqualifiedNameDeclaredTwice_TakesTheFirstModuleInOrder()
    {
        VbaMacro? macro = MacroHyperlinkResolver.Resolve(NewProject(), "Shared");

        Assert.IsNotNull(macro);
        Assert.AreEqual("Module1", macro.ModuleName);
        Assert.IsTrue(macro.IsFunction);
    }

    [TestMethod]
    public void Resolve_IgnoresADocumentPrefixAndSurroundingBlanks()
    {
        VbaProject project = NewProject();

        Assert.AreEqual("Alpha", MacroHyperlinkResolver.Resolve(project, "'My Deck.pptm'!Module1.Alpha")?.Name);
        Assert.AreEqual("Beta", MacroHyperlinkResolver.Resolve(project, "Deck.pptm!Beta")?.Name);
        Assert.AreEqual("Alpha", MacroHyperlinkResolver.Resolve(project, "  Module1.Alpha  ")?.Name);
    }

    [TestMethod]
    public void Resolve_PrivateClassAndUnknownProcedures_DoNotResolve()
    {
        VbaProject project = NewProject();

        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Hidden"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Module1.Hidden"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Method"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Widget.Method"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Missing"));
        Assert.IsNull(MacroHyperlinkResolver.Resolve(project, "Missing.Alpha"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(".Alpha")]
    [DataRow("Module1.")]
    [DataRow("DeckProject..Alpha")]
    [DataRow("A.B.C.D")]
    [DataRow("DeckProject.Module1.Sub.Alpha")]
    [DataRow("'Deck.pptm'!")]
    public void Resolve_MalformedNames_DoNotResolve(string name)
    {
        Assert.IsNull(MacroHyperlinkResolver.Resolve(NewProject(), name));
    }

    [TestMethod]
    public void Resolve_WithoutAProject_ResolvesNothingAndRejectsNullNames()
    {
        Assert.IsNull(MacroHyperlinkResolver.Resolve(null, "Alpha"));
        Assert.Throws<ArgumentNullException>(() => MacroHyperlinkResolver.Resolve(NewProject(), null!));
    }

    // ---- Validate ----

    [TestMethod]
    public void Validate_ValidAndUnknownTargets_ReportsOnlyTheUnknownOneWithPS3309()
    {
        Presentation presentation = NewPresentation(NewProject());
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape valid = AddShape(slide, Hyperlink.RunMacro("Module1.Alpha"));
        AutoShape unknown = AddShape(slide, Hyperlink.RunMacro("Module1.Gone"));

        IReadOnlyList<HyperlinkUse> unresolved = MacroHyperlinkResolver.Validate(presentation);

        Assert.HasCount(1, unresolved);
        Assert.AreSame(unknown, unresolved[0].Container);
        Assert.AreEqual(HyperlinkTrigger.Click, unresolved[0].Trigger);
        Assert.AreEqual("Module1.Gone", unresolved[0].Value.MacroName);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS3309", sink.Diagnostics[0].Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual("slide:" + Id(slide.Id) + "/shape:" + Id(unknown.Id), sink.Diagnostics[0].ElementRef);
        Assert.AreEqual(Hyperlink.RunMacro("Module1.Alpha"), valid.ClickAction);
    }

    [TestMethod]
    public void Validate_ChecksHoverActionsAndTextLinksAndLeavesTheModelUnchanged()
    {
        Presentation presentation = NewPresentation(NewProject());
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        var missing = Hyperlink.RunMacro("Nope");
        AutoShape hovered = AddShape(slide, hover: missing);
        var text = new TextShape();
        slide.Shapes.Shapes.Add(text);
        Run run = text.EnsureTextBody().Paragraphs[0].AppendRun("go");
        run.Properties.ClickHyperlink = Hyperlink.RunMacro("Module2.Beta");
        Run broken = text.EnsureTextBody().Paragraphs[0].AppendRun("broken");
        broken.Properties.ClickHyperlink = Hyperlink.RunMacro("Module2.Alpha");

        IReadOnlyList<HyperlinkUse> unresolved = MacroHyperlinkResolver.Validate(presentation);

        Assert.HasCount(2, unresolved);
        Assert.AreSame(hovered, unresolved[0].Container);
        Assert.AreEqual(HyperlinkTrigger.Hover, unresolved[0].Trigger);
        Assert.AreSame(broken, unresolved[1].Container);
        Assert.AreEqual(2, sink.Diagnostics.Count);
        Assert.IsTrue(sink.Diagnostics.All(static d => d.Code.ToString() == "PS3309"));
        Assert.AreSame(missing, hovered.HoverAction);
        Assert.AreEqual(Hyperlink.RunMacro("Module2.Alpha"), broken.Properties.ClickHyperlink);
    }

    [TestMethod]
    public void Validate_IgnoresLinksThatAreNotMacroLinks()
    {
        Presentation presentation = NewPresentation(NewProject());
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AddShape(slide, Hyperlink.ToUrl("https://example.com/"), Hyperlink.NextSlide);
        AddShape(slide, Hyperlink.None);

        Assert.IsEmpty(MacroHyperlinkResolver.Validate(presentation));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Validate_PresentationWithoutAProject_ReportsEveryMacroLink()
    {
        Presentation presentation = NewPresentation(null);
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AddShape(slide, Hyperlink.RunMacro("Module1.Alpha"));
        AddShape(slide, Hyperlink.RunMacro("Beta"));

        IReadOnlyList<HyperlinkUse> unresolved = MacroHyperlinkResolver.Validate(presentation);

        Assert.HasCount(2, unresolved);
        Assert.AreEqual(2, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Validate_WithoutAReporterStillReturnsTheUnresolvedLinks()
    {
        Presentation presentation = NewPresentation(NewProject());
        Slide slide = AddSlide(presentation);
        AddShape(slide, Hyperlink.RunMacro("Missing"));

        Assert.HasCount(1, MacroHyperlinkResolver.Validate(presentation));
        Assert.IsEmpty(MacroHyperlinkResolver.Validate(NewPresentation(null)));
    }

    [TestMethod]
    public void Validate_NullPresentation_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => MacroHyperlinkResolver.Validate(null!));
    }

    // ---- RemoveModule ----

    [TestMethod]
    public void RemoveModule_ResetsTheLinksOfTheModuleAndKeepsTheOthers()
    {
        VbaProject project = NewProject();
        Presentation presentation = NewPresentation(project);
        Slide slide = AddSlide(presentation);
        AutoShape qualified = AddShape(slide, Hyperlink.RunMacro("Module2.Beta"));
        AutoShape unqualified = AddShape(slide, hover: Hyperlink.RunMacro("beta"));
        AutoShape other = AddShape(slide, Hyperlink.RunMacro("Module1.Alpha"));
        AutoShape web = AddShape(slide, Hyperlink.ToUrl("https://example.com/"));

        IReadOnlyList<HyperlinkUse> reset = MacroHyperlinkResolver.RemoveModule(presentation, "MODULE2");

        Assert.IsNull(project.Modules.Find("Module2"));
        Assert.HasCount(2, reset);
        Assert.AreSame(qualified, reset[0].Container);
        Assert.AreEqual("Module2.Beta", reset[0].Value.MacroName);
        Assert.AreSame(unqualified, reset[1].Container);
        Assert.AreSame(Hyperlink.None, qualified.ClickAction);
        Assert.AreSame(Hyperlink.None, unqualified.HoverAction);
        Assert.AreEqual(Hyperlink.RunMacro("Module1.Alpha"), other.ClickAction);
        Assert.AreEqual(Hyperlink.ToUrl("https://example.com/"), web.ClickAction);
    }

    [TestMethod]
    public void RemoveModule_KeepsAnUnqualifiedLinkThatAnotherModuleStillResolves()
    {
        VbaProject project = NewProject();
        Presentation presentation = NewPresentation(project);
        Slide slide = AddSlide(presentation);
        var shared = Hyperlink.RunMacro("Shared");
        AutoShape unqualified = AddShape(slide, shared);
        AutoShape qualified = AddShape(slide, Hyperlink.RunMacro("Module1.Shared"));

        IReadOnlyList<HyperlinkUse> reset = MacroHyperlinkResolver.RemoveModule(presentation, "Module1");

        // "Shared" now resolves to the procedure of Module2; the link that named Module1 has lost its target.
        Assert.HasCount(1, reset);
        Assert.AreSame(qualified, reset[0].Container);
        Assert.AreSame(shared, unqualified.ClickAction);
        Assert.AreSame(Hyperlink.None, qualified.ClickAction);
        Assert.AreEqual("Module2", MacroHyperlinkResolver.Resolve(project, "Shared")?.ModuleName);
    }

    [TestMethod]
    public void RemoveModule_ReachesLinksOnMastersAndInText()
    {
        VbaProject project = NewProject();
        Presentation presentation = NewPresentation(project);
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        AutoShape onMaster = AddShape(master, Hyperlink.RunMacro("Module1.Alpha"));
        Slide slide = AddSlide(presentation);
        var text = new TextShape();
        slide.Shapes.Shapes.Add(text);
        Run run = text.EnsureTextBody().Paragraphs[0].AppendRun("go");
        run.Properties.ClickHyperlink = Hyperlink.RunMacro("Alpha");

        IReadOnlyList<HyperlinkUse> reset = MacroHyperlinkResolver.RemoveModule(presentation, "Module1");

        Assert.HasCount(2, reset);
        Assert.AreSame(Hyperlink.None, run.Properties.ClickHyperlink);
        Assert.AreSame(Hyperlink.None, onMaster.ClickAction);
    }

    [TestMethod]
    public void RemoveModule_ThenValidate_ReportsNothingForTheResetLinks()
    {
        Presentation presentation = NewPresentation(NewProject());
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AddShape(slide, Hyperlink.RunMacro("Module2.Beta"));

        _ = MacroHyperlinkResolver.RemoveModule(presentation, "Module2");

        Assert.IsEmpty(MacroHyperlinkResolver.Validate(presentation));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void RemoveModule_ModuleWithoutLinks_RemovesItAndResetsNothing()
    {
        VbaProject project = NewProject();
        Presentation presentation = NewPresentation(project);
        Slide slide = AddSlide(presentation);
        AutoShape other = AddShape(slide, Hyperlink.RunMacro("Module1.Alpha"));

        Assert.IsEmpty(MacroHyperlinkResolver.RemoveModule(presentation, "Widget"));

        Assert.IsNull(project.Modules.Find("Widget"));
        Assert.AreEqual(Hyperlink.RunMacro("Module1.Alpha"), other.ClickAction);
    }

    [TestMethod]
    public void RemoveModule_MissingModuleOrNoProject_DoesNothing()
    {
        VbaProject project = NewProject();
        Presentation presentation = NewPresentation(project);

        Assert.IsEmpty(MacroHyperlinkResolver.RemoveModule(presentation, "Missing"));
        Assert.HasCount(3, project.Modules);
        Assert.IsEmpty(MacroHyperlinkResolver.RemoveModule(NewPresentation(null), "Module1"));
    }

    [TestMethod]
    public void RemoveModule_DocumentModule_ThrowsAndChangesNothing()
    {
        VbaProject project = NewProject();
        project.Modules.AddLoaded(new VbaDocumentModule("ThisPresentation", "Public Sub Doc()\r\nEnd Sub\r\n", 1));
        Presentation presentation = NewPresentation(project);
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, Hyperlink.RunMacro("Module1.Alpha"));

        Assert.Throws<InvalidOperationException>(() => MacroHyperlinkResolver.RemoveModule(presentation, "ThisPresentation"));

        Assert.IsNotNull(project.Modules.Find("ThisPresentation"));
        Assert.AreEqual(Hyperlink.RunMacro("Module1.Alpha"), shape.ClickAction);
    }

    [TestMethod]
    public void RemoveModule_NullArguments_Throw()
    {
        Presentation presentation = NewPresentation(NewProject());

        Assert.Throws<ArgumentNullException>(() => MacroHyperlinkResolver.RemoveModule(null!, "Module1"));
        Assert.Throws<ArgumentNullException>(() => MacroHyperlinkResolver.RemoveModule(presentation, null!));
    }

    // ---- Test shape ----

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
