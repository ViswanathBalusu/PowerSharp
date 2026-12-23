// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// The lint engine (T38.04.01) with fake rules: rules of registered modules run per slide or deck with the enable, severity, threshold and
/// scope options, and the report does not depend on registration order. The fake rules borrow codes of the registry; what they report has
/// nothing to do with the meaning of the code. Slide IDs of the fixtures start at 256 and shape IDs at 2.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-050")]
[Requirement("FR-AIX-160")]
[Requirement("FR-AIX-161")]
public sealed class DeckLinterTests
{
    // Codes of the registry with their default severities.
    private const string WarningRule = "PSL3801";
    private const string InfoRule = "PSL3803";
    private const string ErrorRule = "PSL3810";
    private const string LayoutRule = "PSL3820";
    private const string FontRule = "PSL3824";

    // The message templates of the registry for two of them.
    private const string WarningMessage = "Slide has no title (title placeholder empty or missing).";
    private const string InfoMessage = "Duplicate slide titles.";

    private static readonly LintRuleSettings s_on = new() { Enabled = true };
    private static readonly LintRuleSettings s_off = new() { Enabled = false };

    // ---- Running rules ----

    [TestMethod]
    public void Lint_RunsSlideRulesPerSlideAndDeckRulesOnce()
    {
        using Presentation presentation = NewDeck(3);
        presentation.Slides[1].Hidden = true;
        var slideRule = new FakeRule(WarningRule, LintRuleTarget.Slide, static context => context.Report(ElementRef.Of(context.Slide)));
        var deckRule = new FakeRule(InfoRule, LintRuleTarget.Deck, static context => context.Report(ElementRef.Deck));

        LintReport report = NewLinter(slideRule, deckRule).Lint(presentation);

        CollectionAssert.AreEqual(
            new[]
            {
                "PSL3803 Info deck: " + InfoMessage,
                "PSL3801 Warning slide:256: " + WarningMessage,
                "PSL3801 Warning slide:257: " + WarningMessage,
                "PSL3801 Warning slide:258: " + WarningMessage,
            },
            Lines(report));
        Assert.AreEqual(3, slideRule.Calls);
        Assert.AreEqual(1, deckRule.Calls);
        Assert.IsEmpty(report.Notes);
        Assert.IsFalse(report.IsLayoutAvailable);
        Assert.AreEqual(presentation.Version, report.Version);
    }

    [TestMethod]
    public void Lint_OfAnEmptyDeck_RunsOnlyDeckRules()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        var slideRule = new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide);
        var deckRule = new FakeRule(InfoRule, LintRuleTarget.Deck, static _ => { });

        LintReport report = NewLinter(slideRule, deckRule).Lint(presentation);

        Assert.IsEmpty(report.Findings);
        Assert.AreEqual(0, slideRule.Calls);
        Assert.AreEqual(1, deckRule.Calls);
    }

    [TestMethod]
    public void Lint_WithTheCoreRegistry_Runs()
    {
        using Presentation presentation = NewDeck(1);

        var linter = new DeckLinter();

        Assert.AreSame(LintRuleRegistry.Core, linter.Registry);
        Assert.AreSame(RefResolver.Default, linter.Resolver);
        Assert.AreEqual(presentation.Version, linter.Lint(presentation).Version);
    }

    [TestMethod]
    public void Context_ShowsTheSlideToSlideRulesOnly()
    {
        using Presentation presentation = NewDeck(1);
        var options = new LintOptions();
        var slideRule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            context =>
            {
                Assert.AreSame(presentation, context.Presentation);
                Assert.AreSame(presentation.Slides[0], context.Slide);
                Assert.AreSame(options, context.Options);
            });
        var deckRule = new FakeRule(InfoRule, LintRuleTarget.Deck, static context => _ = context.Slide);

        LintReport report = NewLinter(slideRule, deckRule).Lint(presentation, options);

        LintNote note = report.Notes.Single();
        Assert.AreEqual(InfoRule, note.RuleId);
        Assert.IsInstanceOfType<InvalidOperationException>(note.Exception);
    }

    // ---- Order ----

    [TestMethod]
    [Requirement("FR-AIX-162")]
    public void Findings_AreInDeckOrderWhateverTheRegistrationOrder()
    {
        using Presentation presentation = NewDeck(0);

        // The slide with the larger ID comes first in the deck.
        var first = new Slide(presentation);
        presentation.PageIds.AssignNewId(first);
        _ = RefFixtures.AddSlide(presentation);
        presentation.Slides.AttachLast(first);
        Shape[] shapes = [.. Enumerable.Range(0, 10).Select(_ => RefFixtures.AddTextShape(first))];
        (SlideMaster master, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        FakeRule[] rules =
        [
            new(
                WarningRule,
                LintRuleTarget.Deck,
                context =>
                {
                    context.Report(ElementRef.Of(layout));
                    context.Report(ElementRef.Of(master));
                    context.Report(ElementRef.Of(first));
                    context.Report(ElementRef.Parse("notes:256"));
                    context.Report(ElementRef.Parse("section:1"));
                    context.Report(ElementRef.Deck);
                }),
            new(
                ErrorRule,
                LintRuleTarget.Slide,
                context =>
                {
                    if (context.Slide == first)
                    {
                        context.Report(ElementRef.Of(shapes[8]), "First.");
                        context.Report(ElementRef.Of(shapes[8]), "Again.");
                        context.Report(ElementRef.Of(shapes[0]));
                    }

                    context.Report(ElementRef.Of(context.Slide));
                }),
        ];
        uint low = shapes[0].Id;
        uint high = shapes[8].Id;
        Assert.AreEqual(1, low.ToString(CultureInfo.InvariantCulture).Length);
        Assert.AreEqual(2, high.ToString(CultureInfo.InvariantCulture).Length);

        LintReport report = NewLinter(rules).Lint(presentation);
        LintReport reversed = NewLinter([.. rules.Reverse()]).Lint(presentation);

        CollectionAssert.AreEqual(
            new[]
            {
                "PSL3801 deck",
                "PSL3801 section:1",
                "PSL3810 slide:257",
                "PSL3801 slide:256",
                "PSL3810 slide:256",
                "PSL3810 slide:256/shape:" + RefFixtures.Id(low),
                "PSL3810 slide:256/shape:" + RefFixtures.Id(high),
                "PSL3810 slide:256/shape:" + RefFixtures.Id(high),
                "PSL3801 notes:256",
                "PSL3801 master:" + RefFixtures.Id(master.Id),
                "PSL3801 layout:" + RefFixtures.Id(layout.Id),
            },
            report.Findings.Select(static finding => finding.RuleId + " " + finding.Ref).ToArray());
        Assert.EndsWith(" First.", report.Findings[6].Message);
        Assert.EndsWith(" Again.", report.Findings[7].Message);
        CollectionAssert.AreEqual(Lines(report), Lines(reversed));
    }

    // ---- Options: enable, severity, thresholds ----

    [TestMethod]
    public void Options_EnableAndDisableRules()
    {
        using Presentation presentation = NewDeck(1);
        DeckLinter linter = NewLinter(
            new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide),
            new FakeRule(InfoRule, LintRuleTarget.Slide, ReportSlide, enabledByDefault: false),
            new FakeRule(ErrorRule, LintRuleTarget.Slide, ReportSlide));
        LintOptions options = LintOptions.Default;

        CollectionAssert.AreEqual(new[] { WarningRule, ErrorRule }, RuleIds(linter.Lint(presentation)));
        CollectionAssert.AreEqual(new[] { ErrorRule }, RuleIds(linter.Lint(presentation, options.WithRule(WarningRule, s_off))));
        CollectionAssert.AreEqual(new[] { WarningRule, InfoRule, ErrorRule }, RuleIds(linter.Lint(presentation, options.WithRule(InfoRule, s_on))));

        LintOptions only = options.WithRule(InfoRule, s_on).WithRule(ErrorRule, new LintRuleSettings { Severity = DiagnosticSeverity.Info }) with { OnlyEnabledRules = true };
        CollectionAssert.AreEqual(new[] { InfoRule }, RuleIds(linter.Lint(presentation, only)));
    }

    [TestMethod]
    public void Options_OverrideTheSeverity()
    {
        using Presentation presentation = NewDeck(1);
        DeckLinter linter = NewLinter(new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide), new FakeRule(ErrorRule, LintRuleTarget.Slide, ReportSlide));

        LintReport report = linter.Lint(presentation, LintOptions.Default.WithRule(WarningRule, new LintRuleSettings { Severity = DiagnosticSeverity.Error }));

        Assert.AreEqual(DiagnosticSeverity.Error, report.Findings[0].Severity);
        Assert.AreEqual(DiagnosticSeverity.Warning, linter.Lint(presentation).Findings[0].Severity);
        Assert.AreEqual(DiagnosticSeverity.Error, report.Findings[1].Severity);
    }

    [TestMethod]
    public void Options_OverrideThresholds()
    {
        using Presentation presentation = NewDeck(1);
        DeckLinter linter = NewLinter(NewFontRule(10.5));

        LintFinding finding = linter.Lint(presentation).Findings.Single();
        Assert.AreEqual(new LintValue("fontSize", 10.5), finding.Values.Single());
        CollectionAssert.AreEqual(new[] { new LintValue("minFontSize", 12), new LintValue("slack", 0) }, finding.Thresholds.ToArray());
        Assert.EndsWith(" The text has 10.5 pt, below 12 pt.", finding.Message);

        LintOptions stricter = LintOptions.Default.WithRule(FontRule, Thresholds(("minFontSize", 18)));
        Assert.EndsWith(" below 18 pt.", linter.Lint(presentation, stricter).Findings.Single().Message);
        Assert.IsEmpty(linter.Lint(presentation, LintOptions.Default.WithRule(FontRule, Thresholds(("minFontSize", 10)))).Findings);

        // The bounds are allowed.
        Assert.IsEmpty(linter.Lint(presentation, LintOptions.Default.WithRule(FontRule, Thresholds(("minFontSize", 1)))).Findings);
        Assert.HasCount(1, linter.Lint(presentation, LintOptions.Default.WithRule(FontRule, Thresholds(("minFontSize", 100)))).Findings);
    }

    [TestMethod]
    [DataRow("minFontSize", 0.5, "must be from 1 to 100, but is 0.5")]
    [DataRow("minFontSize", 101, "must be from 1 to 100, but is 101")]
    [DataRow("minFontSize", double.NaN, "must be from 1 to 100, but is NaN")]
    [DataRow("minfontsize", 12, "has no threshold 'minfontsize'; it has minFontSize, slack.")]
    public void Options_WithAWrongThreshold_AreRefused(string name, double value, string expected)
    {
        using Presentation presentation = NewDeck(1);
        FakeRule rule = NewFontRule(10);

        // Also when the rule is off, so that the mistake does not stay hidden.
        LintOptions options = LintOptions.Default.WithRule(FontRule, Thresholds((name, value)) with { Enabled = false });

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => NewLinter(rule).Lint(presentation, options));
        Assert.Contains(expected, exception.Message);
        Assert.AreEqual(0, rule.Calls);
    }

    [TestMethod]
    public void Options_WithWrongValues_AreRefused()
    {
        LintOptions options = LintOptions.Default;
        var undefined = new LintRuleSettings { Severity = (DiagnosticSeverity)9 };
        (LintOptions Options, string Expected)[] cases =
        [
            (options.WithRule("title", s_on), "'title' is not a lint rule code"),
            (options.WithRule("PSA3801", s_on), "'PSA3801' is not a lint rule code"),
            (options.WithRule(WarningRule, undefined), "severity of PSL3801"),
            (options with { Rules = new Dictionary<string, LintRuleSettings> { [WarningRule] = null! } }, "settings of PSL3801"),
            (options.WithRule(WarningRule, new LintRuleSettings { Thresholds = null! }), "settings of PSL3801"),
            (options with { Rules = null! }, "Rules"),
            (options with { Scope = [null!] }, "scope"),
            (options with { MaxFindingsPerRule = 0 }, "MaxFindingsPerRule"),
            (options with { Limits = null! }, "Limits"),
            (options with { Diagnostics = null! }, "Diagnostics"),
            (options with { TimeProvider = null! }, "TimeProvider"),
        ];
        using Presentation presentation = NewDeck(1);
        foreach ((LintOptions wrong, string expected) in cases)
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(() => NewLinter().Lint(presentation, wrong));
            Assert.Contains(expected, exception.Message);
        }

        options.Validate();
        Assert.IsEmpty(options.Rules);
    }

    [TestMethod]
    public void Options_ForARuleThatIsNotRegistered_AreNoted()
    {
        using Presentation presentation = NewDeck(1);
        DeckLinter linter = NewLinter(new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide));
        LintOptions options = LintOptions.Default.WithRule(LayoutRule, s_on).WithRule(InfoRule, Thresholds(("max", 3))).WithRule(ErrorRule, s_off);

        LintReport report = linter.Lint(presentation, options);

        Assert.HasCount(1, report.Findings);
        CollectionAssert.AreEqual(
            new[] { (LintNoteKind.RuleNotRegistered, InfoRule), (LintNoteKind.RuleNotRegistered, LayoutRule) },
            report.Notes.Select(static note => (note.Kind, note.RuleId!)).ToArray());
    }

    // ---- Options: scope ----

    [TestMethod]
    public void Scope_RestrictsSlidesAndFindings()
    {
        using Presentation presentation = NewDeck(3);
        Slide second = presentation.Slides[1];
        _ = RefFixtures.AddTextShape(second);
        Shape shape = RefFixtures.AddTextShape(second);
        _ = presentation.Sections.Add("Intro", presentation.Slides[0]);
        _ = presentation.Sections.Add("Details", second);
        string shapeRef = ElementRef.Of(shape).ToString();
        _ = presentation.Slides[0].EnsureNotes();
        var slideRule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            static context =>
            {
                context.Report(ElementRef.Of(context.Slide));
                foreach (Shape item in context.Slide.Shapes.Shapes)
                {
                    context.Report(ElementRef.Of(item));
                }

                context.Report(ElementRef.Parse("notes:" + RefFixtures.Id(context.Slide.Id)));
            });
        var deckRule = new FakeRule(InfoRule, LintRuleTarget.Deck, static context => context.Report(ElementRef.Deck));
        DeckLinter linter = NewLinter(slideRule, deckRule);
        string firstShape = ElementRef.Of(second.Shapes.Shapes[0]).ToString();

        (string[] Scope, string[] Expected, int SlideCalls)[] cases =
        [
            ([], ["deck", "slide:256", "notes:256", "slide:257", firstShape, shapeRef, "notes:257", "slide:258", "notes:258"], 3),
            (["deck"], ["deck", "slide:256", "notes:256", "slide:257", firstShape, shapeRef, "notes:257", "slide:258", "notes:258"], 3),
            (["slide:256"], ["slide:256", "notes:256"], 1),
            (["notes:256"], ["notes:256"], 1),
            ([shapeRef], [shapeRef], 1),
            (["section:2"], ["slide:257", firstShape, shapeRef, "notes:257", "slide:258", "notes:258"], 2),
            (["slide:258", "slide:256"], ["slide:256", "notes:256", "slide:258", "notes:258"], 2),
        ];
        foreach ((string[] scope, string[] expected, int slideCalls) in cases)
        {
            slideRule.Calls = 0;
            LintReport report = linter.Lint(presentation, new LintOptions { Scope = [.. scope.Select(ElementRef.Parse)] });

            string name = string.Join(' ', scope);
            CollectionAssert.AreEqual(expected, report.Findings.Select(static finding => finding.Ref.ToString()).ToArray(), name);
            Assert.AreEqual(slideCalls, slideRule.Calls, name);
            Assert.IsEmpty(report.Notes, name);
        }
    }

    [TestMethod]
    public void Context_TellsWhatIsInScope()
    {
        using Presentation presentation = NewDeck(1);
        Shape shape = RefFixtures.AddTextShape(presentation.Slides[0]);
        var rule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            context =>
            {
                Assert.IsTrue(context.IsInScope(ElementRef.Of(shape)));
                Assert.AreEqual(context.Options.Scope is null, context.IsInScope(ElementRef.Of(context.Slide)));
            });

        Assert.IsEmpty(NewLinter(rule).Lint(presentation).Notes);
        Assert.IsEmpty(NewLinter(rule).Lint(presentation, new LintOptions { Scope = [ElementRef.Of(shape)] }).Notes);
        Assert.AreEqual(2, rule.Calls);
    }

    [TestMethod]
    public void Scope_ThatAddressesNothing_IsNoted()
    {
        using Presentation presentation = NewDeck(1);
        DeckLinter linter = NewLinter(new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide));

        LintReport report = linter.Lint(
            presentation,
            new LintOptions { Scope = [ElementRef.Parse("slide:900"), ElementRef.Parse("section:7"), ElementRef.Parse("slide:256"), ElementRef.Parse("slide:900")] });

        Assert.HasCount(1, report.Findings);
        Assert.HasCount(2, report.Notes);
        Assert.IsTrue(report.Notes.All(static item => item.Kind == LintNoteKind.ScopeNotFound));
        Assert.AreEqual("section:7", report.Notes[0].Ref!.ToString());
        LintNote note = report.Notes[1];
        Assert.AreEqual("slide:900", note.Ref!.ToString());
        Assert.IsNull(note.RuleId);
        Assert.StartsWith("The scope ref slide:900 addresses nothing", note.ToString());
    }

    // ---- Rules that need layout ----

    [TestMethod]
    public void LayoutRules_AreSkippedWithANote_WhenNoModuleProvidesLayout()
    {
        using Presentation presentation = NewDeck(2);
        var rule = new FakeRule(LayoutRule, LintRuleTarget.Slide, ReportSlide, requiresLayout: true);
        var core = new FakeModule("core", [new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide)]);

        LintReport without = new DeckLinter(Build(core, new FakeModule("rendering", [rule]))).Lint(presentation);

        Assert.AreEqual(0, rule.Calls);
        Assert.HasCount(2, without.Findings);
        Assert.IsFalse(without.IsLayoutAvailable);
        LintNote note = without.Notes.Single();
        Assert.AreEqual(LintNoteKind.LayoutUnavailable, note.Kind);
        Assert.AreEqual(LayoutRule, note.RuleId);

        LintReport off = new DeckLinter(Build(core, new FakeModule("rendering", [rule]))).Lint(presentation, LintOptions.Default.WithRule(LayoutRule, s_off));
        Assert.IsEmpty(off.Notes);

        LintReport with = new DeckLinter(Build(core, new FakeModule("rendering", [rule], providesLayout: true))).Lint(presentation);
        Assert.HasCount(4, with.Findings);
        Assert.IsTrue(with.IsLayoutAvailable);
        Assert.IsEmpty(with.Notes);
    }

    // ---- Failures ----

    [TestMethod]
    public void ARuleThatThrows_IsNotedAndTheOthersGoOn()
    {
        using Presentation presentation = NewDeck(3);
        var failing = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            static context =>
            {
                context.Report(ElementRef.Of(context.Slide));
                if (context.Slide.Id != 257)
                {
                    throw new FormatException("secret text of slide " + RefFixtures.Id(context.Slide.Id));
                }
            });
        var other = new FakeRule(ErrorRule, LintRuleTarget.Slide, ReportSlide);
        var deck = new FakeRule(InfoRule, LintRuleTarget.Deck, static _ => throw new OperationCanceledException());

        LintReport report = NewLinter(failing, other, deck).Lint(presentation);

        CollectionAssert.AreEqual(new[] { ErrorRule, WarningRule, ErrorRule, ErrorRule }, RuleIds(report));
        Assert.HasCount(2, report.Notes);
        Assert.IsTrue(report.Notes.All(static note => note.Kind == LintNoteKind.RuleFailed));
        LintNote slides = report.Notes[0];
        Assert.AreEqual(WarningRule, slides.RuleId);
        Assert.AreEqual("slide:256", slides.Ref!.ToString());
        Assert.AreEqual("secret text of slide 256", slides.Exception!.Message);
        Assert.StartsWith("The rule PSL3801 failed on 2 slides, first on slide:256, with FormatException;", slides.Message);
        Assert.DoesNotContain("secret", slides.Message);
        Assert.AreEqual(ElementRef.Deck, report.Notes[1].Ref);
        Assert.StartsWith("The rule PSL3803 failed on the deck with OperationCanceledException;", report.Notes[1].Message);
    }

    [TestMethod]
    public void ARuleThatChangesThePresentation_IsNoted()
    {
        using Presentation presentation = NewDeck(1);
        var rule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            static context =>
            {
                context.Report(ElementRef.Of(context.Slide));
                context.Slide.Hidden = true;
            });

        LintReport report = NewLinter(rule).Lint(presentation);

        Assert.IsEmpty(report.Findings);
        LintNote note = report.Notes.Single();
        Assert.AreEqual(LintNoteKind.RuleFailed, note.Kind);
        Assert.IsNull(note.Exception);
        Assert.Contains("failed on slide:256 because the presentation changed", note.Message);
    }

    [TestMethod]
    public void Misuse_OfTheContext_FailsTheRule()
    {
        using Presentation presentation = NewDeck(1);
        Action<LintContext>[] misuses =
        [
            static context => context.Report(null!),
            static context => context.Report(ElementRef.Deck, values: [null!]),
            static context => context.Report(ElementRef.Deck, values: [new("size", 1), new("size", 2)]),
            static context => context.Report(ElementRef.Deck, suggestedOps: [null!]),
            static context => context.GetThreshold("missing"),
            static context => context.GetThreshold(null!),
            static context => context.IsInScope(null!),
        ];
        foreach (Action<LintContext> misuse in misuses)
        {
            // The scope does not cover the deck: a defect of the rule shows whatever the options say.
            LintReport report = NewLinter(new FakeRule(InfoRule, LintRuleTarget.Deck, misuse)).Lint(presentation, new LintOptions { Scope = [ElementRef.Parse("slide:256")] });
            Assert.IsInstanceOfType<ArgumentException>(report.Notes.Single().Exception);
        }
    }

    [TestMethod]
    public void Context_IsClosedAfterTheCheck()
    {
        using Presentation presentation = NewDeck(1);
        LintContext? kept = null;
        LintReport report = NewLinter(new FakeRule(InfoRule, LintRuleTarget.Deck, context => kept = context)).Lint(presentation);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept!.Report(ElementRef.Deck));
        Assert.IsEmpty(report.Findings);
    }

    // ---- Limits and cancellation ----

    [TestMethod]
    public void MaxFindingsPerRule_KeepsTheFirstAndNotesTheRest()
    {
        using Presentation presentation = NewDeck(3);
        var rule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            static context =>
            {
                context.Report(ElementRef.Of(context.Slide), "One.");
                context.Report(ElementRef.Of(context.Slide), "Two.");
            });
        DeckLinter linter = NewLinter(rule, new FakeRule(ErrorRule, LintRuleTarget.Slide, ReportSlide));

        LintReport report = linter.Lint(presentation, new LintOptions { MaxFindingsPerRule = 3 });

        Assert.AreEqual(
            "slide:256 One.|slide:256 Two.|slide:257 One.",
            string.Join('|', report.Findings.Where(static finding => finding.RuleId == WarningRule).Select(static finding => finding.Ref + finding.Message[^5..])));
        Assert.HasCount(6, report.Findings);
        LintNote note = report.Notes.Single();
        Assert.AreEqual(LintNoteKind.FindingsTruncated, note.Kind);
        Assert.StartsWith("The rule PSL3801 reported 6 findings; the report has the first 3.", note.Message);
        Assert.IsEmpty(linter.Lint(presentation, new LintOptions { MaxFindingsPerRule = 6 }).Notes);
    }

    [TestMethod]
    public void Cancellation_EndsTheRunWithTheTokenOfTheCaller()
    {
        using Presentation presentation = NewDeck(3);
        using var source = new CancellationTokenSource();
        var rule = new FakeRule(
            WarningRule,
            LintRuleTarget.Slide,
            context =>
            {
                if (context.Slide.Id == 257)
                {
                    source.Cancel();
                    context.CancellationToken.ThrowIfCancellationRequested();
                }
            });
        DeckLinter linter = NewLinter(rule);

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => linter.Lint(presentation, cancellationToken: source.Token));

        Assert.AreEqual(source.Token, exception.CancellationToken);
        Assert.AreEqual(2, rule.Calls);

        // A token that is cancelled from the start runs no rule, and the presentation stays usable.
        _ = Assert.Throws<OperationCanceledException>(() => linter.Lint(presentation, cancellationToken: source.Token));
        Assert.AreEqual(2, rule.Calls);
        Assert.IsEmpty(linter.Lint(presentation, LintOptions.Default.WithRule(WarningRule, s_off)).Notes);
    }

    [TestMethod]
    public void MaxDuration_EndsTheRunWithPs0512()
    {
        using Presentation presentation = NewDeck(3);
        var clock = new TestClock();
        var rule = new FakeRule(WarningRule, LintRuleTarget.Slide, _ => clock.Advance(TimeSpan.FromSeconds(3)));
        var options = new LintOptions { Limits = new ResourceLimits { MaxDuration = TimeSpan.FromSeconds(5) }, TimeProvider = clock };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => NewLinter(rule).Lint(presentation, options));

        Assert.AreEqual(LimitIds.MaxDuration, exception.LimitId);
        Assert.AreEqual(2, rule.Calls);
    }

    [TestMethod]
    public void Lint_RefusesNullAndDisposedPresentations()
    {
        Presentation presentation = NewDeck(1);
        presentation.Dispose();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DeckLinter().Lint(null!));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => new DeckLinter().Lint(presentation));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DeckLinter(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DeckLinter(LintRuleRegistry.Core, null!));
    }

    // ---- Findings ----

    [TestMethod]
    public void Report_FillsTheMessageWithSafeValues()
    {
        using Presentation presentation = NewDeck(1);
        var operation = new FakeOperation();
        string text = "bad\u202Etext\u0007";
        var rule = new FakeRule(
            InfoRule,
            LintRuleTarget.Deck,
            context => context.Report(
                ElementRef.Deck,
                "The title '{title}' is on {count} slides, limit {limit}, not {other}.",
                [new("title", text), new("count", 2.5)],
                [operation]),
            thresholds: [new LintThreshold("limit", 1, 0, 10, "The number of slides that may share a title.")]);

        LintFinding finding = NewLinter(rule).Lint(presentation).Findings.Single();

        Assert.AreEqual(InfoMessage + " The title 'bad\\u202Etext\\u0007' is on 2.5 slides, limit 1, not {other}.", finding.Message);
        Assert.AreEqual("bad\\u202Etext\\u0007", finding.Values[0].Text);
        Assert.IsNull(finding.Values[0].Number);
        Assert.AreSame(operation, finding.SuggestedOps.Single());
    }

    [TestMethod]
    public void Values_AreTruncatedAndEscapedOnce()
    {
        // 64 characters that each take six when escaped, and one more that is cut.
        var value = new LintValue("text", new string('\u0007', 65));

        Assert.AreEqual(string.Concat(Enumerable.Repeat("\\u0007", 64)) + "\u2026", value.Text);
        using Presentation presentation = NewDeck(1);
        LintFinding finding = NewLinter(new FakeRule(InfoRule, LintRuleTarget.Deck, context => context.Report(ElementRef.Deck, "{text}", [value]))).Lint(presentation).Findings.Single();
        Assert.AreEqual(InfoMessage + " " + value.Text, finding.Message);
    }

    [TestMethod]
    public void Values_RefuseWrongNamesAndNumbers()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new LintValue("Font size", 1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new LintValue(null!, 1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new LintValue("text", null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintValue("size", double.PositiveInfinity));
        Assert.AreEqual("0", new LintValue("size", -0.0).ToString());
    }

    // ---- Descriptors and the registry ----

    [TestMethod]
    public void Descriptor_TakesItsCatalogEntryFromTheRegistry()
    {
        var descriptor = new LintRuleDescriptor(ErrorRule, LintRuleTarget.Slide);

        Assert.AreEqual("MissingAltText", descriptor.Info.Name);
        Assert.AreEqual(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.AreEqual(ErrorRule, descriptor.ToString());
        Assert.IsTrue(descriptor.EnabledByDefault);
        Assert.IsFalse(descriptor.RequiresLayout);
        Assert.IsEmpty(descriptor.Thresholds);
    }

    [TestMethod]
    [DataRow("PSL9999")]
    [DataRow("PS0512")]
    [DataRow("psl3801")]
    [DataRow("")]
    public void Descriptor_RefusesCodesThatAreNotLintRules(string id)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new LintRuleDescriptor(id, LintRuleTarget.Deck));
    }

    [TestMethod]
    public void Descriptor_RefusesWrongTargetsAndThresholds()
    {
        var threshold = new LintThreshold("size", 1, 0, 2, "A size.");

        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new LintRuleDescriptor(null!, LintRuleTarget.Deck));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintRuleDescriptor(InfoRule, (LintRuleTarget)2));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new LintRuleDescriptor(InfoRule, LintRuleTarget.Deck, [null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new LintRuleDescriptor(InfoRule, LintRuleTarget.Deck, [threshold, new("other", 1, 0, 2, "Other."), threshold]));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new LintThreshold("Size", 1, 0, 2, "A size."));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new LintThreshold("size", 1, 0, 2, string.Empty));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintThreshold("size", 3, 0, 2, "A size."));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintThreshold("size", double.NaN, 0, 2, "A size."));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintThreshold("size", 1, double.NegativeInfinity, 2, "A size."));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new LintThreshold("size", 1, 0, double.NaN, "A size."));
    }

    [TestMethod]
    public void Registry_ListsModulesAndRules()
    {
        var first = new FakeModule("b", [new FakeRule(ErrorRule, LintRuleTarget.Slide, ReportSlide), new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide)]);
        var second = new FakeModule("a", [new FakeRule(InfoRule, LintRuleTarget.Deck, static _ => { })], providesLayout: true);

        LintRuleRegistry registry = Build(first, second);

        CollectionAssert.AreEqual(new ILintRuleModule[] { first, second }, registry.Modules.ToArray());
        CollectionAssert.AreEqual(new[] { WarningRule, InfoRule, ErrorRule }, registry.Rules.Select(static rule => rule.Id).ToArray());
        Assert.IsTrue(registry.IsLayoutAvailable);
        Assert.IsTrue(registry.TryGetRule(InfoRule, out LintRuleDescriptor? rule));
        Assert.AreEqual(LintRuleTarget.Deck, rule.Target);
        Assert.IsFalse(registry.TryGetRule(FontRule, out _));
        Assert.IsFalse(LintRuleRegistry.Core.IsLayoutAvailable);
    }

    [TestMethod]
    public void RegistryBuilder_ListsEveryProblem()
    {
        var module = new FakeModule("text", [new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide), null!]);
        LintRuleRegistryBuilder builder = new LintRuleRegistryBuilder()
            .Add(module)
            .Add(module)
            .Add(new FakeModule("text", [new FakeRule(WarningRule, LintRuleTarget.Slide, ReportSlide)]))
            .Add(new FakeModule(string.Empty, null!));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.Build);

        string expected = """
            The lint rule modules do not combine:
            Rule 1 of the module 'text' is null or has no descriptor.
            The module 'text' is added twice.
            Two modules are named 'text'.
            The rule PSL3801 is registered twice: by the module 'text' and by the module 'text'.
            The module at position 3 has no name.
            The module at position 3 has no rule list.
            """;
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), exception.Message);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => builder.Add(null!));
    }

    // ---- Helpers ----

    private static Presentation NewDeck(int slides)
    {
        Presentation presentation = RefFixtures.NewPresentation();
        for (int i = 0; i < slides; i++)
        {
            _ = RefFixtures.AddSlide(presentation);
        }

        return presentation;
    }

    private static DeckLinter NewLinter(params ILintRule[] rules)
    {
        // One module per rule, so that the order of the rules is the registration order of modules too.
        return new DeckLinter(Build([.. rules.Select(static (rule, index) => new FakeModule("module" + index.ToString(CultureInfo.InvariantCulture), [rule]))]));
    }

    private static LintRuleRegistry Build(params ILintRuleModule[] modules)
    {
        var builder = new LintRuleRegistryBuilder();
        foreach (ILintRuleModule module in modules)
        {
            _ = builder.Add(module);
        }

        return builder.Build();
    }

    private static FakeRule NewFontRule(double fontSize)
    {
        return new FakeRule(
            FontRule,
            LintRuleTarget.Slide,
            context =>
            {
                if (fontSize < context.GetThreshold("minFontSize") - context.GetThreshold("slack"))
                {
                    context.Report(ElementRef.Of(context.Slide), "The text has {fontSize} pt, below {minFontSize} pt.", [new("fontSize", fontSize)]);
                }
            },
            thresholds: [new LintThreshold("minFontSize", 12, 1, 100, "The smallest size, in points."), new LintThreshold("slack", 0, 0, 1, "The tolerance, in points.")]);
    }

    private static LintRuleSettings Thresholds(params (string Name, double Value)[] values)
    {
        return new LintRuleSettings { Thresholds = values.ToDictionary(static item => item.Name, static item => item.Value) };
    }

    private static void ReportSlide(LintContext context)
    {
        context.Report(ElementRef.Of(context.Slide));
    }

    private static string[] Lines(LintReport report)
    {
        return [.. report.Findings.Select(static finding => finding.ToString())];
    }

    private static string[] RuleIds(LintReport report)
    {
        return [.. report.Findings.Select(static finding => finding.RuleId)];
    }

    private sealed class FakeRule(
        string id,
        LintRuleTarget target,
        Action<LintContext> check,
        IReadOnlyList<LintThreshold>? thresholds = null,
        bool requiresLayout = false,
        bool enabledByDefault = true) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(id, target, thresholds, requiresLayout, enabledByDefault);

        public int Calls { get; set; }

        public void Check(LintContext context)
        {
            Calls++;
            check(context);
        }
    }

    private sealed class FakeModule(string name, IReadOnlyList<ILintRule> rules, bool providesLayout = false) : ILintRuleModule
    {
        public string Name { get; } = name;

        public IReadOnlyList<ILintRule> Rules { get; } = rules;

        public bool ProvidesLayout { get; } = providesLayout;
    }

    private sealed record FakeOperation() : DeckOperation("fakeFix");
}
