// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// The title and placeholder rules PSL3801 to PSL3803 (T38.04.02), run through <see cref="DeckLinter"/> with the core registry. Slide IDs of
/// the fixtures start at 256 and shape IDs at 2. Each rule also has fixtures in the lint harness (<see cref="LintTestKit"/>), which applies what a finding suggests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-050")]
[Requirement("FR-AIX-052")]
public sealed class TitleRulesTests
{
    // The message templates of the code registry.
    private const string NoTitle = "Slide has no title (title placeholder empty or missing).";
    private const string EmptyPlaceholder = "Empty placeholder left on a slide.";
    private const string DuplicateTitle = "Duplicate slide titles.";

    private static readonly LintRuleSettings s_on = new() { Enabled = true };

    // Only the three rules of this task run, so that rules of other tasks in the core registry do not show up in the findings.
    private static readonly LintOptions s_options = new LintOptions { OnlyEnabledRules = true }
        .WithRule("PSL3801", s_on)
        .WithRule("PSL3802", s_on)
        .WithRule("PSL3803", s_on);

    // ---- PSL3801 ----

    [TestMethod]
    public void NoTitle_SlideWithoutATitlePlaceholder_IsReportedOnTheSlide()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Body, "Hello", 1);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("PSL3801", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        Assert.AreEqual("slide:256", finding.Ref.ToString());
        Assert.AreEqual(NoTitle + " The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.", finding.Message);
        Assert.IsEmpty(finding.Values);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void NoTitle_SlideWithoutShapes_IsReported()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = RefFixtures.AddSlide(presentation);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("PSL3801", finding.RuleId);
        Assert.AreEqual("slide:256", finding.Ref.ToString());
    }

    [TestMethod]
    public void NoTitle_SlidesWithTitleText_AreNotReported()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = AddPlaceholder(RefFixtures.AddSlide(presentation), PlaceholderType.Title, "Q3 review");
        _ = AddPlaceholder(RefFixtures.AddSlide(presentation), PlaceholderType.CenteredTitle, "Welcome");

        // The title may come after other shapes, and a title of a field alone counts through its cached text.
        Slide third = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(third, PlaceholderType.Body, "Body", 1);
        RefFixtures.TextShape fieldTitle = AddPlaceholder(third, PlaceholderType.Title);
        fieldTitle.EnsureTextBody().Paragraphs[0].AppendField(FieldType.SlideNumber).CachedText = "7";

        // Math is content the model cannot read as text, but it is not a missing title.
        Slide fourth = AddTitledSlide(presentation, null);
        var mathTitle = (RefFixtures.TextShape)TitleOf(fourth);
        mathTitle.EnsureTextBody().Paragraphs[0].InsertItem(0, MathItem.FromContent(new MathZone()));

        Assert.IsEmpty(Run(presentation).Where(static finding => finding.RuleId == "PSL3801"));
    }

    [TestMethod]
    public void NoTitle_TitlePlaceholderWithoutText_IsReportedWithTheRefOfThePlaceholder()
    {
        using Presentation presentation = RefFixtures.NewPresentation();

        // No text body at all.
        _ = AddPlaceholder(RefFixtures.AddSlide(presentation), PlaceholderType.Title);

        // An empty paragraph, a run of white space (space, tab, no-break space, zero-width space), a line break and a field without cached text.
        _ = AddTitledSlide(presentation, string.Empty);
        _ = AddTitledSlide(presentation, " \t\u00A0\u200B ");
        Slide lineBreak = AddTitledSlide(presentation, null);
        ((RefFixtures.TextShape)TitleOf(lineBreak)).EnsureTextBody().Paragraphs[0].AppendLineBreak();
        Slide field = AddTitledSlide(presentation, null);
        ((RefFixtures.TextShape)TitleOf(field)).EnsureTextBody().Paragraphs[0].AppendField(FieldType.SlideNumber).CachedText = string.Empty;

        LintFinding[] findings = [.. Run(presentation).Where(static finding => finding.RuleId == "PSL3801")];

        Assert.HasCount(5, findings);
        for (int i = 0; i < findings.Length; i++)
        {
            string slide = "slide:" + (256 + i).ToString(CultureInfo.InvariantCulture);
            Assert.AreEqual(slide, findings[i].Ref.ToString());
            Assert.AreEqual(slide + "/shape:2", findings[i].Values.Single().Text);
            Assert.AreEqual("titlePlaceholder", findings[i].Values.Single().Name);
            Assert.AreEqual(
                NoTitle + " The title placeholder " + slide + "/shape:2 has no text. Fill it with the slide title.",
                findings[i].Message);
        }
    }

    [TestMethod]
    public void NoTitle_FirstTitleInPaintOrderIsTheTitle_ALaterOneDoesNotStandInForAnEmptyFirstOne()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Title);
        _ = AddPlaceholder(slide, PlaceholderType.Title, "Second");

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3801");

        Assert.AreEqual("slide:256/shape:2", finding.Values.Single().Text);
    }

    [TestMethod]
    public void NoTitle_HiddenSlidesAreLinted()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide hidden = RefFixtures.AddSlide(presentation);
        hidden.Hidden = true;

        Assert.AreEqual("slide:256", Run(presentation).Single(static finding => finding.RuleId == "PSL3801").Ref.ToString());
    }

    // ---- PSL3802 ----

    [TestMethod]
    public void EmptyPlaceholder_BodyWithoutText_IsReportedOnTheShape()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Body, index: 1);
        _ = AddPlaceholder(slide, PlaceholderType.Body, "Filled", 2);

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3802");

        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        Assert.AreEqual("slide:256/shape:2", finding.Ref.ToString());
        Assert.AreEqual(
            EmptyPlaceholder + " The body placeholder (index 1) has no content. Fill it, or delete it if the slide does not need it.",
            finding.Message);
        Assert.AreEqual("placeholderType", finding.Values[0].Name);
        Assert.AreEqual("body", finding.Values[0].Text);
        Assert.AreEqual("index", finding.Values[1].Name);
        Assert.AreEqual(1d, finding.Values[1].Number);

        var delete = (DeleteElementOperation)finding.SuggestedOps.Single();
        Assert.AreEqual("slide:256/shape:2", delete.Targets.Single());
        Assert.IsFalse(delete.OverrideLocks);
    }

    [TestMethod]
    public void EmptyPlaceholder_EmptyTitle_SaysThatDeletingItLeavesNoTitle()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = AddPlaceholder(RefFixtures.AddSlide(presentation), PlaceholderType.CenteredTitle);

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3802");

        Assert.AreEqual(
            EmptyPlaceholder + " The ctrTitle placeholder (index 0) has no text. Fill it with the slide title: deleting it would leave the slide without a title.",
            finding.Message);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void EmptyPlaceholder_ThatALockProtects_IsReportedWithoutASuggestion()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        AddPlaceholder(RefFixtures.AddSlide(presentation), PlaceholderType.Body, index: 1).Locks = ShapeLockFlags.Select;

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3802");

        Assert.IsEmpty(finding.SuggestedOps);
    }

    // ---- The fixtures of the harness ----

    [TestMethod]
    public void MissingTitle_Fixtures_AreReportedAndNot()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3801", Positive = static () => Deck(null), Negative = static () => Deck("Plan", "Result") });
    }

    [TestMethod]
    public void EmptyPlaceholders_Fixtures_AreReportedAndTheFixClears()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3802",
            Positive = static () => Deck("Plan", "Result"),
            Negative = static () =>
            {
                Presentation presentation = Deck("Plan", "Result");
                foreach (AutoShape shape in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<AutoShape>())
                {
                    shape.EnsureTextBody().Paragraphs[0].AppendRun("Filled");
                }

                return presentation;
            },
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void DuplicateTitles_Fixtures_AreReportedAndNot()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3803", Positive = static () => Deck("Plan", "plan "), Negative = static () => Deck("Plan", "Result") });
    }

    [TestMethod]
    public void EmptyPlaceholder_WhiteSpaceOnly_AndNoBodyAtAll_AreEmpty()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Object, " \t ", 1);
        _ = AddPlaceholder(slide, PlaceholderType.Subtitle, index: 2);
        RefFixtures.TextShape lines = AddPlaceholder(slide, PlaceholderType.Body, index: 3);
        _ = lines.EnsureTextBody().Paragraphs[0].AppendLineBreak();

        // A shape of a kind that cannot hold a text body yet has no text either.
        var autoShape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Chart, 4) };
        slide.Shapes.Shapes.Add(autoShape);

        LintFinding[] findings = [.. Run(presentation).Where(static finding => finding.RuleId == "PSL3802")];

        Assert.AreEqual("slide:256/shape:2 slide:256/shape:3 slide:256/shape:4 slide:256/shape:5", Join(findings, static finding => finding.Ref.ToString()));
        Assert.AreEqual("obj subTitle body chart", Join(findings, static finding => finding.Values[0].Text));
        Assert.AreEqual("1 2 3 4", Join(findings, static finding => finding.Values[1].ToString()));
    }

    [TestMethod]
    public void EmptyPlaceholder_PlaceholdersWithContent_AreNotReported()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = AddPlaceholder(slide, PlaceholderType.Title, "Title");

        // A picture, table, chart, SmartArt and media in a placeholder are content, whatever the text body says.
        ShapeKind[] graphics = [ShapeKind.Picture, ShapeKind.Table, ShapeKind.Chart, ShapeKind.SmartArt, ShapeKind.Video, ShapeKind.OleObject];
        PlaceholderType[] types = [PlaceholderType.Picture, PlaceholderType.Table, PlaceholderType.Chart, PlaceholderType.Diagram, PlaceholderType.Media, PlaceholderType.Object];
        for (int i = 0; i < graphics.Length; i++)
        {
            slide.Shapes.Shapes.Add(new KindShape(graphics[i]) { Placeholder = new Placeholder(types[i], (uint)(i + 1)) });
        }

        // Text, a field with cached text and a math item are content.
        RefFixtures.TextShape field = AddPlaceholder(slide, PlaceholderType.Body, index: 10);
        field.EnsureTextBody().Paragraphs[0].AppendField(FieldType.DateTime).CachedText = "1/2/2027";
        RefFixtures.TextShape math = AddPlaceholder(slide, PlaceholderType.Body, index: 11);
        math.EnsureTextBody().Paragraphs[0].InsertItem(0, MathItem.FromContent(new MathZone()));

        Assert.IsEmpty(Run(presentation).Where(static finding => finding.RuleId == "PSL3802"));
    }

    [TestMethod]
    public void EmptyPlaceholder_DateFooterSlideNumberAndHeader_AreNeverReported()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PlaceholderType[] singletons = [PlaceholderType.DateTime, PlaceholderType.SlideNumber, PlaceholderType.Footer, PlaceholderType.Header, PlaceholderType.SlideImage];
        foreach (PlaceholderType type in singletons)
        {
            _ = AddPlaceholder(slide, type);
        }

        Assert.IsEmpty(Run(presentation).Where(static finding => finding.RuleId == "PSL3802"));
    }

    [TestMethod]
    public void EmptyPlaceholder_ShapesThatAreNotPlaceholders_AreNotReported_AndAnEmptyPictureSlotIs()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        _ = RefFixtures.AddTextShape(slide, "Label");

        // An empty picture placeholder is a p:sp until a picture fills it; a token the schema lacks is kept in the finding.
        _ = AddPlaceholder(slide, PlaceholderType.Picture, index: 13);
        RefFixtures.TextShape cameo = RefFixtures.AddTextShape(slide);
        cameo.Placeholder = Placeholder.FromTypeToken("cameo", 7);

        LintFinding[] findings = [.. Run(presentation).Where(static finding => finding.RuleId == "PSL3802")];

        Assert.AreEqual("pic cameo", Join(findings, static finding => finding.Values[0].Text));
        Assert.AreEqual("slide:256/shape:3", findings[0].Ref.ToString());
        Assert.AreEqual("slide:256/shape:4", findings[1].Ref.ToString());
    }

    // ---- PSL3803 ----

    [TestMethod]
    public void DuplicateTitles_LaterSlidesOfTheSameTitle_AreReportedWithTheFirstAsTheOriginal()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = AddTitledSlide(presentation, "Overview");
        _ = AddTitledSlide(presentation, "Plan");
        _ = AddTitledSlide(presentation, "  overview ");
        _ = AddTitledSlide(presentation, "OVERVIEW");
        _ = AddTitledSlide(presentation, string.Empty);
        _ = AddTitledSlide(presentation, "   ");
        _ = RefFixtures.AddSlide(presentation);
        _ = AddTitledSlide(presentation, "Plan and more");
        Slide hidden = AddTitledSlide(presentation, "plan");
        hidden.Hidden = true;

        LintFinding[] findings = [.. Run(presentation).Where(static finding => finding.RuleId == "PSL3803")];

        Assert.AreEqual("slide:258 slide:259 slide:264", Join(findings, static finding => finding.Ref.ToString()));
        Assert.AreEqual(DiagnosticSeverity.Info, findings[0].Severity);
        Assert.AreEqual(
            DuplicateTitle + " The title 'overview' is also the title of the slide at position 1, which comes first; 3 slides share it. Give the slide a title that tells it apart.",
            findings[0].Message);
        Assert.AreEqual(
            DuplicateTitle + " The title 'OVERVIEW' is also the title of the slide at position 1, which comes first; 3 slides share it. Give the slide a title that tells it apart.",
            findings[1].Message);
        Assert.AreEqual(
            DuplicateTitle + " The title 'plan' is also the title of the slide at position 2, which comes first; 2 slides share it. Give the slide a title that tells it apart.",
            findings[2].Message);
        Assert.AreEqual("title position firstPosition firstSlide slidesWithTitle", string.Join(' ', findings[2].Values.Select(static value => value.Name)));
        Assert.AreEqual(9d, findings[2].Values[1].Number);
        Assert.AreEqual(2d, findings[2].Values[2].Number);
        Assert.AreEqual("slide:257", findings[2].Values[3].Text);
        Assert.AreEqual(2d, findings[2].Values[4].Number);
        Assert.IsEmpty(findings[2].SuggestedOps);
    }

    [TestMethod]
    public void DuplicateTitles_LineBreaksParagraphsAndRunsOfWhiteSpace_AreOneSpace()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = AddTitledSlide(presentation, "Q3 results");
        Slide second = AddTitledSlide(presentation, null);
        Paragraph paragraph = ((RefFixtures.TextShape)TitleOf(second)).EnsureTextBody().Paragraphs[0];
        _ = paragraph.AppendRun("Q3");
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("  ");
        _ = paragraph.AppendRun("results");
        Slide third = AddTitledSlide(presentation, null);
        TextBody body = ((RefFixtures.TextShape)TitleOf(third)).EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("Q3 ");
        _ = body.AddParagraph("results");
        _ = AddTitledSlide(presentation, "Q3results");

        LintFinding[] findings = [.. Run(presentation).Where(static finding => finding.RuleId == "PSL3803")];

        Assert.AreEqual("slide:257 slide:258", Join(findings, static finding => finding.Ref.ToString()));
        Assert.AreEqual("Q3 results", findings[0].Values[0].Text);
    }

    [TestMethod]
    public void DuplicateTitles_TitlesOfMathAlone_AreNotCompared()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = AddTitledSlide(presentation, null);
            ((RefFixtures.TextShape)TitleOf(slide)).EnsureTextBody().Paragraphs[0].InsertItem(0, MathItem.FromContent(new MathZone()));
        }

        Assert.IsEmpty(Run(presentation).Where(static finding => finding.RuleId == "PSL3803"));
    }

    [TestMethod]
    public void DuplicateTitles_ComparisonDoesNotDependOnTheCultureOfTheProcess()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");
            using Presentation presentation = RefFixtures.NewPresentation();
            _ = AddTitledSlide(presentation, "Idea");

            // The same letters in other case match, in Turkish too; the dotless i of Turkish is another letter than I.
            _ = AddTitledSlide(presentation, "idea");
            _ = AddTitledSlide(presentation, "\u0131dea");

            LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3803");

            Assert.AreEqual("slide:257", finding.Ref.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void DuplicateTitles_TheScopeSelectsWhichSlidesAreReported_NotWhichTitlesAreCompared()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        for (int i = 0; i < 3; i++)
        {
            _ = AddTitledSlide(presentation, "Agenda");
        }

        LintOptions third = s_options with { Scope = [ElementRef.Parse("slide:258")] };
        LintOptions first = s_options with { Scope = [ElementRef.Parse("slide:256")] };

        LintFinding finding = Run(presentation, third).Single(static finding => finding.RuleId == "PSL3803");
        Assert.AreEqual("slide:258", finding.Ref.ToString());
        Assert.AreEqual(3d, finding.Values[4].Number);
        Assert.IsEmpty(Run(presentation, first).Where(static finding => finding.RuleId == "PSL3803"));
    }

    [TestMethod]
    public void DuplicateTitles_LongTitles_AreComparedInFull_AndShownTruncated()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        string common = new('A', 70);
        _ = AddTitledSlide(presentation, common + "1");
        _ = AddTitledSlide(presentation, common + "2");
        _ = AddTitledSlide(presentation, common + "1");

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3803");

        Assert.AreEqual("slide:258", finding.Ref.ToString());
        string shown = new string('A', 64) + "\u2026";
        Assert.AreEqual(shown, finding.Values[0].Text);
        Assert.StartsWith(DuplicateTitle + " The title '" + shown + "' is also", finding.Message);
    }

    [TestMethod]
    public void DuplicateTitles_TitleTextIsAValue_NotTemplateNorRawText()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        string title = "bad\u202Etext {position}";
        _ = AddTitledSlide(presentation, title);
        _ = AddTitledSlide(presentation, title);

        LintFinding finding = Run(presentation).Single(static finding => finding.RuleId == "PSL3803");

        Assert.Contains("The title 'bad\\u202Etext {position}' is also", finding.Message);
        Assert.AreEqual("bad\\u202Etext {position}", finding.Values[0].Text);
    }

    // ---- The rules in the registry and the engine ----

    [TestMethod]
    public void CoreRegistry_HasTheThreeRules_WithTheirTargetsAndSeverities()
    {
        (string Id, LintRuleTarget Target, DiagnosticSeverity Severity)[] expected =
        [
            ("PSL3801", LintRuleTarget.Slide, DiagnosticSeverity.Warning),
            ("PSL3802", LintRuleTarget.Slide, DiagnosticSeverity.Info),
            ("PSL3803", LintRuleTarget.Deck, DiagnosticSeverity.Info),
        ];
        foreach ((string id, LintRuleTarget target, DiagnosticSeverity severity) in expected)
        {
            Assert.IsTrue(LintRuleRegistry.Core.TryGetRule(id, out LintRuleDescriptor? rule), id);
            Assert.AreEqual(target, rule.Target);
            Assert.AreEqual(severity, rule.DefaultSeverity);
            Assert.IsFalse(rule.RequiresLayout);
            Assert.IsTrue(rule.EnabledByDefault);
            Assert.IsEmpty(rule.Thresholds);
        }

        Assert.IsFalse(LintRuleRegistry.Core.IsLayoutAvailable);
        Assert.IsTrue(LintRuleRegistry.Core.Modules.Any(static module => module.Name == "PowerSharp"));
    }

    [TestMethod]
    public void Options_SeverityOverrideAndDisabling_Apply()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        _ = RefFixtures.AddSlide(presentation);

        LintOptions error = s_options.WithRule("PSL3801", new LintRuleSettings { Enabled = true, Severity = DiagnosticSeverity.Error });
        LintOptions off = s_options.WithRule("PSL3801", new LintRuleSettings { Enabled = false });

        Assert.AreEqual(DiagnosticSeverity.Error, Run(presentation, error).Single().Severity);
        Assert.IsEmpty(Run(presentation, off));
    }

    [TestMethod]
    public void Lint_OfADeckOfThousandsOfSlides_ReportsExactlyWhatTheDefinitionsSay()
    {
        // A fifth of the slides have no title; the others cycle through 50 titles. The linear passes of the rules must still get every count right.
        using Presentation presentation = RefFixtures.NewPresentation();
        const int Slides = 3000;
        var titles = new List<string>();
        for (int i = 0; i < Slides; i++)
        {
            Slide slide = RefFixtures.AddSlide(presentation);
            if (i % 5 == 0)
            {
                _ = AddPlaceholder(slide, PlaceholderType.Body, "Body " + i.ToString(CultureInfo.InvariantCulture), 1);
                _ = AddPlaceholder(slide, PlaceholderType.Object, index: 2);
            }
            else
            {
                string title = "Topic " + (i % 50).ToString(CultureInfo.InvariantCulture);
                titles.Add(title);
                _ = AddPlaceholder(slide, PlaceholderType.Title, title);
            }
        }

        LintReport report = new DeckLinter().Lint(presentation, s_options with { MaxFindingsPerRule = 100_000 });

        Assert.IsEmpty(report.Notes);
        int untitled = Slides / 5;
        Assert.AreEqual(untitled, report.Findings.Count(static finding => finding.RuleId == "PSL3801"));
        Assert.AreEqual(untitled, report.Findings.Count(static finding => finding.RuleId == "PSL3802"));
        Assert.AreEqual(titles.Count - titles.Distinct().Count(), report.Findings.Count(static finding => finding.RuleId == "PSL3803"));
    }

    // ---- Helpers ----

    // Slides of the layout "Title and Content" as a new deck has them: the body stays empty, and so does a title that is null.
    private static Presentation Deck(params string?[]? titles)
    {
        var presentation = Presentation.Create();
        foreach (string? title in titles ?? [null])
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[1]);
            if (title is not null)
            {
                _ = ((AutoShape)TitleOf(slide)).EnsureTextBody().Paragraphs[0].AppendRun(title);
            }
        }

        return presentation;
    }

    private static LintFinding[] Run(Presentation presentation, LintOptions? options = null)
    {
        LintReport report = new DeckLinter().Lint(presentation, options ?? s_options);
        Assert.IsEmpty(report.Notes);
        return [.. report.Findings];
    }

    private static string Join(LintFinding[] findings, Func<LintFinding, string?> select)
    {
        return string.Join(' ', findings.Select(select));
    }

    private static RefFixtures.TextShape AddPlaceholder(Slide slide, PlaceholderType type, string? text = null, uint? index = null)
    {
        RefFixtures.TextShape shape = RefFixtures.AddTextShape(slide, "Placeholder");
        shape.Placeholder = new Placeholder(type, index);
        if (text is not null)
        {
            _ = shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        return shape;
    }

    // Adds a slide with a title placeholder; text null gives a text body with one empty paragraph.
    private static Slide AddTitledSlide(Presentation presentation, string? text)
    {
        Slide slide = RefFixtures.AddSlide(presentation);
        RefFixtures.TextShape title = AddPlaceholder(slide, PlaceholderType.Title);
        TextBody body = title.EnsureTextBody();
        if (text is not null)
        {
            _ = body.Paragraphs[0].AppendRun(text);
        }

        return slide;
    }

    private static Shape TitleOf(Slide slide)
    {
        return slide.Shapes.Descendants().First(static shape => shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle });
    }

    /// <summary>A shape of another kind than text, such as a picture or a chart frame of the chapters that are not modeled yet.</summary>
    private sealed class KindShape(ShapeKind kind) : Shape
    {
        public override ShapeKind Kind => kind;
    }
}
