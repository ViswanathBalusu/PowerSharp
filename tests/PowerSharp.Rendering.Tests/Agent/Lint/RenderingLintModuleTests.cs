// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>
/// The rendering lint module (T38.04.07, FR-AIX-051, FR-AIX-160): it gives its layout measurement service to the rules it creates and states
/// that it provides layout only when it has one; without the service the linter skips the layout rules with a note. The tests use a fake
/// service and a fake rule, because the rules PSL3820 to PSL3827 and the service on the scene builder come with their own tasks (S38.12).
/// The fake rule borrows the code PSL3820; what it reports has nothing to do with the meaning of the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-051")]
[Requirement("FR-AIX-160")]
public sealed class RenderingLintModuleTests
{
    private const string LayoutRule = "PSL3820";
    private const string CoreRule = "PSL3801";

    private static readonly string[] s_expectedRefs = ["slide:256/shape:4", "slide:257/shape:4"];
    private static readonly Guid s_seed = new("0e5d7c2a-93b4-4c1f-8a60-5b2f41d9c377");

    // ---- The module ----

    [TestMethod]
    public void Module_WithAService_ProvidesLayoutAndKeepsTheService()
    {
        var service = new FakeMeasurement();

        var module = new RenderingLintModule(service);

        Assert.AreEqual("PowerSharp.Rendering", module.Name);
        Assert.AreEqual(RenderingLintModule.ModuleName, module.Name);
        Assert.IsTrue(module.ProvidesLayout);
        Assert.AreSame(service, module.Measurement);
        Assert.IsTrue(new LintRuleRegistryBuilder().Add(module).Build().IsLayoutAvailable);
        Assert.AreEqual(0, service.Calls);
    }

    [TestMethod]
    public void Module_WithoutAService_ProvidesNoLayout()
    {
        var module = new RenderingLintModule();

        Assert.AreEqual("PowerSharp.Rendering", module.Name);
        Assert.IsFalse(module.ProvidesLayout);
        Assert.IsNull(module.Measurement);
        Assert.IsFalse(new LintRuleRegistryBuilder().Add(module).Build().IsLayoutAvailable);
    }

    [TestMethod]
    public void Module_GivesTheServiceToItsRulesAndCreatesThemOnce()
    {
        var service = new FakeMeasurement();
        int created = 0;
        ILayoutMeasurement? received = null;

        var module = new RenderingLintModule(
            service,
            measurement =>
            {
                created++;
                received = measurement;
                return [new FakeLayoutRule(measurement)];
            });

        Assert.AreEqual(1, created);
        Assert.AreSame(service, received);
        Assert.AreEqual(LayoutRule, module.Rules.Single().Descriptor.Id);
        Assert.IsTrue(module.Rules.Single().Descriptor.RequiresLayout);
        Assert.AreEqual(1, created);
    }

    [TestMethod]
    public void Module_WithoutAService_GivesItsRulesAServiceThatSaysWhatIsMissing()
    {
        ILayoutMeasurement? received = null;

        var module = new RenderingLintModule(null, measurement =>
        {
            received = measurement;
            return [new FakeLayoutRule(measurement)];
        });

        Assert.IsNotNull(received);
        Assert.IsFalse(module.ProvidesLayout);
        using Presentation presentation = NewDeck(1);
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => received.MeasureSlide(presentation.Slides[0], CancellationToken.None));
        Assert.Contains("RenderingLintModule", exception.Message);
    }

    [TestMethod]
    public void Module_WithoutARuleFactory_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new RenderingLintModule(new FakeMeasurement(), null!));
    }

    // ---- Running through the linter ----

    [TestMethod]
    public void Lint_WithAService_RunsTheLayoutRuleOnTheMeasurementOfEachSlide()
    {
        using Presentation presentation = NewDeck(2);
        var service = new FakeMeasurement();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().Add(FakeModule(service)).Build());

        LintReport report = linter.Lint(presentation);

        Assert.IsTrue(report.IsLayoutAvailable);
        Assert.IsEmpty(report.Notes);
        Assert.HasCount(2, report.Findings);

        // The fake service reports 12.5 points and 2 lines of overflow for a slide, and 0 for a text that fits.
        foreach (LintFinding finding in report.Findings)
        {
            Assert.AreEqual(LayoutRule, finding.RuleId);
            CollectionAssert.AreEqual(new[] { new LintValue("overflowPoints", 12.5), new LintValue("overflowLines", 2) }, finding.Values.ToArray());
        }

        CollectionAssert.AreEqual(s_expectedRefs, report.Findings.Select(static finding => finding.Ref.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { presentation.Slides[0], presentation.Slides[1] }, service.Measured.ToArray());
    }

    [TestMethod]
    public void Lint_WithAService_PassesTheCancellationTokenOfTheRunOn()
    {
        using Presentation presentation = NewDeck(1);
        var service = new FakeMeasurement();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().Add(FakeModule(service)).Build());
        using var source = new CancellationTokenSource();

        _ = linter.Lint(presentation, null, source.Token);

        Assert.IsTrue(service.Tokens.Single().CanBeCanceled);
    }

    [TestMethod]
    public void Lint_WithoutAService_SkipsTheLayoutRulesWithOneNoteEach()
    {
        using Presentation presentation = NewDeck(2);
        var service = new FakeMeasurement();
        var coreRule = new CoreFakeRule();
        var module = new RenderingLintModule(null, measurement => [new FakeLayoutRule(measurement)]);
        LintRuleRegistry registry = new LintRuleRegistryBuilder().Add(module).Add(new CoreFakeModule(coreRule)).Build();

        LintReport report = new DeckLinter(registry).Lint(presentation);

        Assert.IsFalse(report.IsLayoutAvailable);
        LintNote note = report.Notes.Single();
        Assert.AreEqual(LintNoteKind.LayoutUnavailable, note.Kind);
        Assert.AreEqual(LayoutRule, note.RuleId);
        Assert.Contains("PowerSharp.Rendering", note.Message);
        Assert.Contains("measurement service", note.Message);

        // The other rules are not held back.
        Assert.HasCount(2, report.Findings);
        Assert.IsTrue(report.Findings.All(static finding => finding.RuleId == CoreRule));
        Assert.AreEqual(2, coreRule.Calls);
        Assert.AreEqual(0, service.Calls);
    }

    [TestMethod]
    public void Lint_WithTheRenderingModuleOfTheProduct_NeedsNoMeasurementUntilARuleIsThere()
    {
        using Presentation presentation = NewDeck(1);

        LintReport withService = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(new FakeMeasurement())).Build()).Lint(presentation);
        LintReport without = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build()).Lint(presentation);

        Assert.IsTrue(withService.IsLayoutAvailable);
        Assert.IsFalse(without.IsLayoutAvailable);
        Assert.IsTrue(without.Notes.All(static note => note.Kind == LintNoteKind.LayoutUnavailable));
    }

    // ---- Fixtures ----

    private static Presentation NewDeck(int slides)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        for (int i = 0; i < slides; i++)
        {
            var slide = new Slide(presentation);
            presentation.PageIds.AssignNewId(slide);
            presentation.Slides.AttachLast(slide);
        }

        return presentation;
    }

    private static RenderingLintModule FakeModule(FakeMeasurement service)
    {
        return new RenderingLintModule(service, measurement => [new FakeLayoutRule(measurement)]);
    }

    /// <summary>A service that measures every slide the same: one text shape whose text overflows by 12.5 points and 2 lines.</summary>
    private sealed class FakeMeasurement : ILayoutMeasurement
    {
        public int Calls { get; private set; }

        public List<Slide> Measured { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken)
        {
            Calls++;
            Measured.Add(slide);
            Tokens.Add(cancellationToken);
            var reference = ElementRef.Parse("slide:" + slide.Id.ToString(CultureInfo.InvariantCulture) + "/shape:4");
            var bounds = new RectangleF(10, 20, 200, 50);
            var text = new TextMeasurement(
                new RectangleF(10, 20, 200, 62.5f),
                bounds,
                12.5,
                2,
                5,
                runs: [new TextRunMeasurement(ElementRef.Parse("slide:" + slide.Id.ToString(CultureInfo.InvariantCulture) + "/shape:4/text@0..10"), 18, false, new ColorF(0, 0, 0, 1), [new ColorF(1, 1, 1, 1)])]);
            return new SlideMeasurement(new SizeF(960, 540), [new ElementMeasurement(reference, bounds, bounds, 0, text)]);
        }
    }

    /// <summary>A layout rule: it reports the overflow of every measured text of the slide, which is what PSL3820 will do.</summary>
    private sealed class FakeLayoutRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(LayoutRule, LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            SlideMeasurement slide = measurement.MeasureSlide(context.Slide, context.CancellationToken);
            foreach (ElementMeasurement element in slide.Elements)
            {
                if (element.Text is { OverflowPoints: > 0 } text)
                {
                    context.Report(element.Ref, values: [new("overflowPoints", text.OverflowPoints), new("overflowLines", text.OverflowLines)]);
                }
            }
        }
    }

    private sealed class CoreFakeRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(CoreRule, LintRuleTarget.Slide);

        public int Calls { get; private set; }

        public void Check(LintContext context)
        {
            Calls++;
            context.Report(ElementRef.Of(context.Slide));
        }
    }

    private sealed class CoreFakeModule(ILintRule rule) : ILintRuleModule
    {
        public string Name => "core.fake";

        public IReadOnlyList<ILintRule> Rules { get; } = [rule];
    }
}
