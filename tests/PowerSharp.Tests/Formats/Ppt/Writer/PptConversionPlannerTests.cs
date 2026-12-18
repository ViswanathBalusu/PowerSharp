// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of the conversion planner and of <see cref="PptConversion.Preview"/> (T22.22.02, FR-PPT-351, IR-PPT-003): the order of the walk, the
/// recording of each element's mapping and losses, the three loss policies, the refusal of <c>Fail</c> before any output byte, the equality of
/// the preview and the save report, and the presentation version that a preview leaves unchanged. The loss rules of T22.22.03 to T22.22.06 do
/// not exist yet, so the tests drive the planner with scripted rules; the expected orders, kinds, counts and ref texts are written out by hand
/// from spec 22 sections 4.16 and 6.8.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-351")]
[Requirement("IR-PPT-003")]
public sealed class PptConversionPlannerTests
{
    private static readonly string[] s_onlyTheDeck = ["Presentation"];

    private static readonly string[] s_walkOrder =
    [
        "Presentation",
        "SlideMaster",
        "SlideLayout",
        "NotesMaster",
        "HandoutMaster",
        "Slide",
        "TextShape:one",
        "GroupShape:group",
        "TextShape:inGroup",
        "TextShape:two",
        "Slide",
        "TextShape:three",
    ];

    /// <summary>A rule whose behaviour a test writes inline.</summary>
    private sealed class ScriptedRule : IPptLossRule
    {
        private readonly Action<object, PptLossRecorder> _plan;

        internal ScriptedRule(Action<object, PptLossRecorder> plan)
        {
            _plan = plan;
        }

        public void Plan(object element, PptLossRecorder recorder)
        {
            _plan(element, recorder);
        }
    }

    /// <summary>A deck with a master, a layout, both notes pages, two slides and a group, and the shapes that the tests put losses on.</summary>
    private sealed class Deck
    {
        internal Deck()
        {
            Presentation = NewPresentation();
            (Master, Layout) = AddMasterAndLayout(Presentation);
            Presentation.SetNotesMaster(new NotesMaster(Presentation));
            Presentation.SetHandoutMaster(new HandoutMaster(Presentation));
            First = AddSlide(Presentation);
            One = AddTextShape(First, "one");
            var group = new GroupShape { Name = "group" };
            First.Shapes.Shapes.Add(group);
            InGroup = new TextShape { Name = "inGroup" };
            group.Shapes.Add(InGroup);
            Two = AddTextShape(First, "two");
            Second = AddSlide(Presentation);
            Three = AddTextShape(Second, "three");
        }

        internal Presentation Presentation { get; }

        internal SlideMaster Master { get; }

        internal SlideLayout Layout { get; }

        internal Slide First { get; }

        internal Slide Second { get; }

        internal TextShape One { get; }

        internal TextShape InGroup { get; }

        internal TextShape Two { get; }

        internal TextShape Three { get; }
    }

    private static string Describe(object element)
    {
        return element is Shape shape ? element.GetType().Name + ":" + shape.Name : element.GetType().Name;
    }

    private static PptSaveOptions Policy(ConversionLossPolicy policy, ConversionReportCollector? collector = null)
    {
        return new PptSaveOptions { LossPolicy = policy, ReportCollector = collector };
    }

    // The scripted losses: a glow and a fill on shape one (the glow twice, from two runs), a clamped level on the first slide, an
    // information-level preset note on shape two, a dropped feature on shape three and a rasterized chart on the second slide.
    private static PptConversionPlanner ScriptedPlanner(Deck deck)
    {
        return new PptConversionPlanner(
        [
            new ScriptedRule((element, recorder) =>
            {
                if (ReferenceEquals(element, deck.One))
                {
                    recorder.Report("PS2241", ConversionLossKind.Approximated, LossSeverity.Major, "effect.glow", "written as a soft shadow", 2);
                    recorder.Report("PS2242", ConversionLossKind.Approximated, LossSeverity.Minor, "fill.gradient.alpha", "opaque stops");
                }
                else if (ReferenceEquals(element, deck.First))
                {
                    recorder.Report("PS2240", ConversionLossKind.Clamped, LossSeverity.Info, "text.level", "written as level 5", 3);
                }
                else if (ReferenceEquals(element, deck.Two))
                {
                    recorder.Report("PS2251", ConversionLossKind.Approximated, LossSeverity.Info, "geometry.preset", "written as custom geometry");
                }
                else if (ReferenceEquals(element, deck.Three))
                {
                    recorder.Report("PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.highlight", "omitted");
                }
                else if (ReferenceEquals(element, deck.Second))
                {
                    recorder.Report("PS2245", ConversionLossKind.Rasterized, LossSeverity.Major, "chart", "written as a picture");
                }
            }),
        ]);
    }

    private static PptConversionPlan Plan(Deck deck, ConversionLossPolicy policy)
    {
        return ScriptedPlanner(deck).Plan(deck.Presentation, Policy(policy), DocumentFormat.Ppt);
    }

    private static ConversionLoss Find(ConversionReport report, string code, string feature)
    {
        return report.Losses.Single(loss => loss.Code == code && loss.Feature == feature);
    }

    // ---- The walk ----

    [TestMethod]
    public void Plan_WalksTheDeckThePagesAndTheShapesInTheOrderOfThePersistObjects()
    {
        var deck = new Deck();
        var visited = new List<string>();
        var planner = new PptConversionPlanner([new ScriptedRule((element, _) => visited.Add(Describe(element)))]);

        PptConversionPlan plan = planner.Plan(deck.Presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        CollectionAssert.AreEqual(s_walkOrder, visited);
        Assert.AreEqual(12, plan.ElementCount);
        Assert.IsEmpty(plan.Report.Losses);
    }

    [TestMethod]
    public void Plan_EmptyPresentation_VisitsOnlyTheDeck()
    {
        Presentation presentation = NewPresentation();
        var visited = new List<string>();
        var planner = new PptConversionPlanner([new ScriptedRule((element, _) => visited.Add(Describe(element)))]);

        PptConversionPlan plan = planner.Plan(presentation, new PptSaveOptions(), DocumentFormat.Pot);

        CollectionAssert.AreEqual(s_onlyTheDeck, visited);
        Assert.AreEqual(1, plan.ElementCount);
        Assert.AreEqual(DocumentFormat.Pot, plan.Report.TargetFormat);
        Assert.IsNull(plan.Failure);
    }

    [TestMethod]
    public void Plan_CallsEveryRuleInOrderForEveryElement()
    {
        var deck = new Deck();
        var calls = new List<string>();
        var planner = new PptConversionPlanner(
        [
            new ScriptedRule((element, _) => calls.Add("a:" + Describe(element))),
            new ScriptedRule((element, _) => calls.Add("b:" + Describe(element))),
        ]);

        _ = planner.Plan(deck.Presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.HasCount(24, calls);
        Assert.AreEqual("a:Presentation", calls[0]);
        Assert.AreEqual("b:Presentation", calls[1]);
        Assert.AreEqual("a:SlideMaster", calls[2]);
        Assert.AreEqual("b:TextShape:three", calls[23]);
    }

    [TestMethod]
    public void Plan_RecorderGivesTheElementAndItsCanonicalRef()
    {
        var deck = new Deck();
        var seen = new Dictionary<string, string?>();
        var planner = new PptConversionPlanner(
        [
            new ScriptedRule((element, recorder) =>
            {
                Assert.AreSame(element, recorder.Element);
                Assert.AreSame(deck.Presentation, recorder.Presentation);
                Assert.AreEqual(DocumentFormat.Pps, recorder.TargetFormat);
                seen[Describe(element)] = recorder.Reference?.ToString();
            }),
        ]);

        _ = planner.Plan(deck.Presentation, new PptSaveOptions(), DocumentFormat.Pps);

        Assert.AreEqual("deck", seen["Presentation"]);
        Assert.AreEqual(ElementRef.Of(deck.One).ToString(), seen["TextShape:one"]);
        Assert.AreEqual(ElementRef.Of(deck.InGroup).ToString(), seen["TextShape:inGroup"]);
        Assert.AreEqual("slide:" + Id(deck.Second.Id), seen["Slide"], "The second slide is the last page that the walk visits.");
    }

    // ---- ApproximateAndReport ----

    [TestMethod]
    public void ApproximateAndReport_RecordsEveryLossAsGivenWithItsFirstTarget()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.ApproximateAndReport);

        string[] expected = ["PS2240/text.level", "PS2241/effect.glow", "PS2242/fill.gradient.alpha", "PS2245/chart", "PS2250/text.highlight", "PS2251/geometry.preset"];
        CollectionAssert.AreEqual(expected, plan.Report.Losses.Select(static loss => loss.Code + "/" + loss.Feature).ToArray());
        ConversionLoss glow = Find(plan.Report, "PS2241", "effect.glow");
        Assert.AreEqual(ConversionLossKind.Approximated, glow.Kind);
        Assert.AreEqual(LossSeverity.Major, glow.Severity);
        Assert.AreEqual(2, glow.Occurrences);
        Assert.AreEqual("written as a soft shadow", glow.Action);
        Assert.AreEqual(ElementRef.Of(deck.One), glow.Target);
        Assert.AreEqual(ElementRef.Of(deck.Second), Find(plan.Report, "PS2245", "chart").Target);
        Assert.AreEqual(ConversionLossKind.Dropped, Find(plan.Report, "PS2250", "text.highlight").Kind);
        Assert.AreEqual(3, plan.Report.Count(ConversionLossKind.Clamped));
        Assert.AreEqual(1, plan.Report.Count(ConversionLossKind.Rasterized));
        Assert.IsNull(plan.Failure);
    }

    [TestMethod]
    public void ApproximateAndReport_MappingsOfTheElements_AreApproximateOrOmit()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.ApproximateAndReport);

        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(deck.One, "effect.glow"));
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(deck.One, "fill.gradient.alpha"));
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(deck.One, "line.dash"), "A feature without a loss is exact.");
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(deck.Two, "effect.glow"), "A loss of another element does not leak.");
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.Three, "text.highlight"));
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(deck.First, "text.level"));
        Assert.HasCount(2, plan.GetLosses(deck.One));
        Assert.IsEmpty(plan.GetLosses(deck.InGroup));
        Assert.IsEmpty(plan.GetLosses(deck.Presentation));
    }

    // ---- DropAndReport ----

    [TestMethod]
    public void DropAndReport_ReplacesApproximationsByOmission()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.DropAndReport);

        ConversionLoss glow = Find(plan.Report, "PS2241", "effect.glow");
        Assert.AreEqual(ConversionLossKind.Dropped, glow.Kind);
        Assert.AreEqual("omitted", glow.Action);
        Assert.AreEqual(2, glow.Occurrences);
        Assert.AreEqual(LossSeverity.Major, glow.Severity, "The omission keeps the severity the rule gave.");
        Assert.AreEqual(ConversionLossKind.Dropped, Find(plan.Report, "PS2242", "fill.gradient.alpha").Kind);
        ConversionLoss chart = Find(plan.Report, "PS2245", "chart");
        Assert.AreEqual(ConversionLossKind.Dropped, chart.Kind, "A rasterized chart is an approximation too.");
        Assert.AreEqual("omitted", chart.Action);
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.One, "effect.glow"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.One, "fill.gradient.alpha"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.Second, "chart"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.Three, "text.highlight"));
    }

    [TestMethod]
    public void DropAndReport_KeepsClampsAndInformationLevelNotes()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.DropAndReport);

        ConversionLoss level = Find(plan.Report, "PS2240", "text.level");
        Assert.AreEqual(ConversionLossKind.Clamped, level.Kind, "A value outside the binary range cannot be left out.");
        Assert.AreEqual("written as level 5", level.Action);
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(deck.First, "text.level"));
        ConversionLoss preset = Find(plan.Report, "PS2251", "geometry.preset");
        Assert.AreEqual(ConversionLossKind.Approximated, preset.Kind, "An information-level note only says how the value was written.");
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(deck.Two, "geometry.preset"));
    }

    [TestMethod]
    [DataRow(ConversionLossKind.Approximated)]
    [DataRow(ConversionLossKind.Flattened)]
    [DataRow(ConversionLossKind.Rasterized)]
    [DataRow(ConversionLossKind.Linked)]
    public void DropAndReport_EveryApproximatingKindAboveInfoIsOmitted(ConversionLossKind kind)
    {
        var deck = new Deck();
        var planner = new PptConversionPlanner(
        [
            new ScriptedRule((element, recorder) =>
            {
                if (ReferenceEquals(element, deck.One))
                {
                    recorder.Report("PS2246", kind, LossSeverity.Minor, "media.video", "written as it is");
                }
            }),
        ]);

        PptConversionPlan plan = planner.Plan(deck.Presentation, Policy(ConversionLossPolicy.DropAndReport), DocumentFormat.Ppt);

        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(deck.One, "media.video"));
        Assert.AreEqual(ConversionLossKind.Dropped, plan.Report.Losses.Single().Kind);
    }

    // ---- Fail ----

    [TestMethod]
    public void Fail_PlanNamesTheFirstLossAboveInfoInTheOrderOfTheWalkAndStillReportsEverything()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.Fail);

        Assert.IsNotNull(plan.Failure);
        Assert.AreEqual("PS2241", plan.Failure.Loss.Code, "The info-level clamp on the first slide is not a failure; the glow on its first shape is.");
        Assert.AreEqual("effect.glow", plan.Failure.Loss.Feature);
        Assert.AreEqual(ElementRef.Of(deck.One), plan.Failure.Target);
        Assert.HasCount(6, plan.Report.Losses);
    }

    [TestMethod]
    public void Fail_SaveThrowsFeatureNotSupportedWithTheCodeAndTheTargetAndWritesNothing()
    {
        var deck = new Deck();
        var collector = new ConversionReportCollector();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var output = new MemoryStream();

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() =>
        {
            // The order of the save: plan first, write only when the plan passed.
            PptConversionPlan plan = ScriptedPlanner(deck).PlanForSave(deck.Presentation, Policy(ConversionLossPolicy.Fail, collector), DocumentFormat.Ppt, scope);
            output.WriteByte(plan.ElementCount > 0 ? (byte)1 : (byte)0);
        });

        Assert.AreEqual("PS2241", exception.Code.Value);
        StringAssert.Contains(exception.Message, "effect.glow");
        StringAssert.Contains(exception.Message, ".ppt");
        Assert.AreEqual(ElementRef.Of(deck.One).ToString(), (string?)exception.Data[PptConversionPlanner.ElementRefDataKey]);
        Assert.AreEqual("Ppt", (string?)exception.Data[PptErrors.FormatDataKey]);
        Assert.AreEqual(0L, output.Length, "Nothing is written when the plan fails.");
        Assert.AreEqual(0L, output.Position);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2241", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
        Assert.AreEqual(ElementRef.Of(deck.One).ToString(), reported.ElementRef);
    }

    [TestMethod]
    public void Fail_SaveStillDeliversTheWholeReportToTheCollector()
    {
        var deck = new Deck();
        var collector = new ConversionReportCollector();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => ScriptedPlanner(deck).PlanForSave(deck.Presentation, Policy(ConversionLossPolicy.Fail, collector), DocumentFormat.Ppt, scope));

        Assert.IsNotNull(collector.Report);
        Assert.HasCount(6, collector.Report.Losses);
        Assert.AreEqual(DocumentFormat.Ppt, collector.Report.TargetFormat);
    }

    [TestMethod]
    public void Fail_OnlyInformationLevelLosses_DoNotFail()
    {
        var deck = new Deck();
        var planner = new PptConversionPlanner(
        [
            new ScriptedRule((element, recorder) =>
            {
                if (ReferenceEquals(element, deck.Two))
                {
                    recorder.Report("PS2251", ConversionLossKind.Approximated, LossSeverity.Info, "geometry.preset", "written as custom geometry");
                }
            }),
        ]);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        PptConversionPlan plan = planner.PlanForSave(deck.Presentation, Policy(ConversionLossPolicy.Fail), DocumentFormat.Ppt, scope);
        output.WriteByte(1);

        Assert.IsNull(plan.Failure);
        Assert.AreEqual(1L, output.Length, "A save with information-level notes only goes on to write.");
        Assert.AreEqual(1, plan.Report.Losses.Count);
    }

    [TestMethod]
    public void Fail_DroppedLossFails()
    {
        var deck = new Deck();
        PptConversionPlan onlyDropped = new PptConversionPlanner(
        [
            new ScriptedRule((element, recorder) =>
            {
                if (ReferenceEquals(element, deck.Three))
                {
                    recorder.Report("PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.highlight", "omitted");
                }
            }),
        ]).Plan(deck.Presentation, Policy(ConversionLossPolicy.Fail), DocumentFormat.Ppt);

        Assert.AreEqual("PS2250", onlyDropped.Failure?.Loss.Code);
        Assert.AreEqual(ElementRef.Of(deck.Three), onlyDropped.Failure?.Target);
    }

    // ---- Preview and save agree ----

    [TestMethod]
    [DataRow(ConversionLossPolicy.ApproximateAndReport)]
    [DataRow(ConversionLossPolicy.DropAndReport)]
    public void PreviewAndSave_GiveTheSameReport(ConversionLossPolicy policy)
    {
        var deck = new Deck();
        PptConversionPlanner planner = ScriptedPlanner(deck);
        var collector = new ConversionReportCollector();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ConversionReport preview = PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, Policy(policy), planner);
        _ = planner.PlanForSave(deck.Presentation, Policy(policy, collector), DocumentFormat.Ppt, scope);

        Assert.IsNotNull(collector.Report);
        Assert.AreEqual(preview.ToJson(), collector.Report.ToJson());
        Assert.HasCount(6, preview.Losses);
    }

    [TestMethod]
    public void PreviewAndSave_UnderFail_GiveTheSameReport()
    {
        var deck = new Deck();
        PptConversionPlanner planner = ScriptedPlanner(deck);
        var collector = new ConversionReportCollector();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        PptSaveOptions options = Policy(ConversionLossPolicy.Fail, collector);

        ConversionReport preview = PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, options, planner);
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => planner.PlanForSave(deck.Presentation, options, DocumentFormat.Ppt, scope));

        Assert.IsNotNull(collector.Report);
        Assert.AreEqual(preview.ToJson(), collector.Report.ToJson());
        Assert.HasCount(6, preview.Losses);
    }

    [TestMethod]
    public void PublicPreview_AgreesWithTheSaveOfTheLibraryPlanner()
    {
        var deck = new Deck();
        deck.Presentation.SourceFormat = DocumentFormat.Pptx;
        var collector = new ConversionReportCollector();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ConversionReport preview = PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt);
        _ = PptConversionPlanner.Default.PlanForSave(deck.Presentation, Policy(ConversionLossPolicy.ApproximateAndReport, collector), DocumentFormat.Ppt, scope);

        Assert.AreEqual(collector.Report!.ToJson(), preview.ToJson());
        Assert.AreEqual(DocumentFormat.Pptx, preview.SourceFormat);
        Assert.AreEqual(DocumentFormat.Ppt, preview.TargetFormat);
    }

    // ---- Preview does not mutate ----

    [TestMethod]
    public void Preview_LeavesThePresentationVersionAndTheDocumentUnchanged()
    {
        var deck = new Deck();
        long version = deck.Presentation.Version;
        int slides = deck.Presentation.Slides.Count;
        int shapes = deck.First.Shapes.Descendants().Count();
        uint firstId = deck.First.Id;

        ConversionReport report = PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, Policy(ConversionLossPolicy.DropAndReport), ScriptedPlanner(deck));
        _ = PptConversion.Preview(deck.Presentation, DocumentFormat.Pps, Policy(ConversionLossPolicy.Fail), ScriptedPlanner(deck));
        _ = PptConversion.Preview(deck.Presentation, DocumentFormat.Pot);

        Assert.HasCount(6, report.Losses);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(slides, deck.Presentation.Slides.Count);
        Assert.AreEqual(shapes, deck.First.Shapes.Descendants().Count());
        Assert.AreEqual(firstId, deck.First.Id);
    }

    [TestMethod]
    public void Plan_RecordsTheVersionAndTellsWhetherItIsStillCurrent()
    {
        var deck = new Deck();

        PptConversionPlan plan = Plan(deck, ConversionLossPolicy.ApproximateAndReport);

        Assert.AreEqual(deck.Presentation.Version, plan.ModelVersion);
        Assert.IsTrue(plan.IsCurrent(deck.Presentation));
        deck.One.Name = "renamed";
        Assert.IsFalse(plan.IsCurrent(deck.Presentation), "A mutation after the plan makes it stale.");
    }

    [TestMethod]
    public void Preview_DeliversNoCollectorReportAndNoDiagnostics()
    {
        var deck = new Deck();
        var collector = new ConversionReportCollector();

        _ = PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, Policy(ConversionLossPolicy.ApproximateAndReport, collector), ScriptedPlanner(deck));

        Assert.IsNull(collector.Report, "A preview is not a save: nothing is delivered.");
    }

    // ---- The save reports each pair once ----

    [TestMethod]
    public void Save_ReportsEachLossOnceAsADiagnosticAndDeliversTheReport()
    {
        var deck = new Deck();
        var collector = new ConversionReportCollector();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        PptConversionPlan plan = ScriptedPlanner(deck).PlanForSave(deck.Presentation, Policy(ConversionLossPolicy.ApproximateAndReport, collector), DocumentFormat.Ppt, scope);

        Assert.AreSame(plan.Report, collector.Report);
        string[] expected = ["PS2240", "PS2241", "PS2242", "PS2245", "PS2250", "PS2251"];
        CollectionAssert.AreEqual(expected, sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).ToArray());
    }

    // ---- Arguments, options and cancellation ----

    [TestMethod]
    public void Arguments_AreChecked()
    {
        var deck = new Deck();
        PptConversionPlanner planner = ScriptedPlanner(deck);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptConversion.Preview(null!, DocumentFormat.Ppt));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => planner.Plan(null!, new PptSaveOptions(), DocumentFormat.Ppt));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => planner.Plan(deck.Presentation, null!, DocumentFormat.Ppt));
        ArgumentException notPpt = Assert.ThrowsExactly<ArgumentException>(() => PptConversion.Preview(deck.Presentation, DocumentFormat.Pptx));
        Assert.AreEqual("targetFormat", notPpt.ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt95));
        ArgumentException policy = Assert.ThrowsExactly<ArgumentException>(
            () => PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, new PptSaveOptions { LossPolicy = (ConversionLossPolicy)99 }));
        Assert.AreEqual("LossPolicy", policy.ParamName);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => planner.PlanForSave(deck.Presentation, new PptSaveOptions(), DocumentFormat.Ppt, null!));
    }

    [TestMethod]
    public void Plan_CancelledToken_StopsTheWalk()
    {
        var deck = new Deck();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PptConversion.Preview(deck.Presentation, DocumentFormat.Ppt, null, cancellationToken: cancellation.Token));
    }

    [TestMethod]
    public void Recorder_InvalidLoss_IsRejectedWhenReported()
    {
        var deck = new Deck();
        var planner = new PptConversionPlanner(
        [
            new ScriptedRule((_, recorder) => recorder.Report("not-a-code", ConversionLossKind.Dropped, LossSeverity.Minor, "x", "omitted")),
        ]);

        _ = Assert.ThrowsExactly<ArgumentException>(() => planner.Plan(deck.Presentation, new PptSaveOptions(), DocumentFormat.Ppt));
    }
}
