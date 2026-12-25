// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Formats.Ppt.Writer.Losses;

/// <summary>
/// Tests of the text loss rules (T22.22.03, FR-PPT-352, FR-PPT-353, SR-PPT-003): one fixture for the level clamp and for each run property
/// that PPT cannot hold, with the codes, kinds, severities, feature keys and occurrence counts of spec 22 section 4.16 written out by hand.
/// The fixtures of the fill, outline and effects drive the rule with a scripted source; one more reads the text model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-352")]
[Requirement("FR-PPT-353")]
public sealed class TextLossRulesTests
{
    private static readonly string[] s_mixedOrder = ["text.level", "text.highlight", "text.caps", "text.strike.double"];

    /// <summary>A source that reads the extras of a run from its bookmark: the bookmark is the name of the flag.</summary>
    private sealed class BookmarkExtras : IPptRunExtrasSource
    {
        public PptRunExtras GetExtras(RunProperties properties)
        {
            return properties.Bookmark is { } name && Enum.TryParse(name, out PptRunExtras extras) ? extras : PptRunExtras.None;
        }
    }

    private static PptConversionPlan Plan(Action<TextBody> build, ConversionLossPolicy policy = ConversionLossPolicy.ApproximateAndReport)
    {
        return PlanDeck(build, policy).Plan;
    }

    private static (PptConversionPlan Plan, object Shape) PlanDeck(Action<TextBody> build, ConversionLossPolicy policy)
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "text");
        build(shape.EnsureTextBody());
        var planner = new PptConversionPlanner([new TextLossRules(new BookmarkExtras())]);
        PptConversionPlan plan = planner.Plan(presentation, new PptSaveOptions { LossPolicy = policy }, DocumentFormat.Ppt);
        return (plan, shape);
    }

    private static Run Add(TextBody body, Action<RunProperties> declare, int paragraph = 0)
    {
        var properties = new RunProperties();
        declare(properties);
        return body.Paragraphs[paragraph].AppendRun("x", properties);
    }

    private static ConversionLoss Single(PptConversionPlan plan)
    {
        Assert.HasCount(1, plan.Report.Losses);
        return plan.Report.Losses[0];
    }

    private static void AssertLoss(ConversionLoss loss, string code, ConversionLossKind kind, LossSeverity severity, string feature, int occurrences, string action)
    {
        Assert.AreEqual(code, loss.Code);
        Assert.AreEqual(kind, loss.Kind);
        Assert.AreEqual(severity, loss.Severity);
        Assert.AreEqual(feature, loss.Feature);
        Assert.AreEqual(occurrences, loss.Occurrences);
        Assert.AreEqual(action, loss.Action);
    }

    // ---- Levels (FR-PPT-352) ----

    [TestMethod]
    public void Level_OneToFive_PlansNothing()
    {
        PptConversionPlan plan = Plan(body =>
        {
            body.Paragraphs[0].Level = 0;
            for (int level = 1; level <= 4; level++)
            {
                body.AddParagraph("p").Level = level;
            }
        });

        Assert.IsEmpty(plan.Report.Losses);
    }

    [TestMethod]
    public void Level_SixToNine_AreClampedToFiveWithOneLossAndTheCount()
    {
        PptConversionPlan plan = Plan(body =>
        {
            body.Paragraphs[0].Level = 4;
            body.AddParagraph("six").Level = 5;
            body.AddParagraph("seven").Level = 6;
            body.AddParagraph("eight").Level = 7;
            body.AddParagraph("nine").Level = 8;
            body.AddParagraph("nine again").Level = 8;
        });

        AssertLoss(Single(plan), "PS2240", ConversionLossKind.Clamped, LossSeverity.Info, "text.level", 5, "written as level 5");
    }

    [TestMethod]
    public void Level_DoesNotFailAndIsStillWritten_UnderEveryPolicy()
    {
        foreach (ConversionLossPolicy policy in new[] { ConversionLossPolicy.ApproximateAndReport, ConversionLossPolicy.DropAndReport, ConversionLossPolicy.Fail })
        {
            (PptConversionPlan plan, object shape) = PlanDeck(body => body.Paragraphs[0].Level = 8, policy);

            Assert.IsNull(plan.Failure, policy.ToString());
            Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "text.level"), policy.ToString());
        }
    }

    // ---- Font size (SR-PPT-003) ----

    [TestMethod]
    public void FontSize_WholePoints_PlansNothing()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Size = new Length(18 * Length.EmuPerPoint)));

        Assert.IsEmpty(plan.Report.Losses);
    }

    [TestMethod]
    public void FontSize_FractionOfAPoint_IsReportedBecauseTheSizeChanges()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.Size = new Length(1050 * Length.EmuPerCentipoint));
            Add(body, p => p.Size = new Length(1200 * Length.EmuPerCentipoint));
            Add(body, p => p.Size = new Length(1801 * Length.EmuPerCentipoint));
        });

        AssertLoss(Single(plan), "PS2240", ConversionLossKind.Clamped, LossSeverity.Info, "text.fontSize", 2, "rounded to a whole point");
    }

    // ---- Run properties without a binary equivalent (FR-PPT-353) ----

    [TestMethod]
    public void Highlight_IsDropped()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Highlight = ColorSpec.FromSrgb(255, 255, 0)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.highlight", 1, "omitted");
    }

    [TestMethod]
    public void GradientTextFill_IsApproximatedByTheFirstStop()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Bookmark = nameof(PptRunExtras.GradientFill)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.gradient", 1, "written as the color of the first stop");
    }

    [TestMethod]
    public void PictureTextFill_IsApproximatedBySolidColor()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Bookmark = nameof(PptRunExtras.PictureFill)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.picture", 1, "written as a solid color");
    }

    [TestMethod]
    public void PatternTextFill_IsApproximatedByTheForegroundColor()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Bookmark = nameof(PptRunExtras.PatternFill)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.pattern", 1, "written as the foreground color of the pattern");
    }

    [TestMethod]
    public void TextOutline_IsDropped()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Bookmark = nameof(PptRunExtras.Outline)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.outline", 1, "omitted");
    }

    [TestMethod]
    public void TextEffects_AreDropped()
    {
        PptConversionPlan plan = Plan(body => Add(body, p => p.Bookmark = nameof(PptRunExtras.Effects)));

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.effect", 1, "omitted");
    }

    [TestMethod]
    public void CharacterSpacing_NonZero_IsDropped_AndZeroIsNot()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.Spacing = new Length(300 * Length.EmuPerCentipoint));
            Add(body, p => p.Spacing = new Length(-150 * Length.EmuPerCentipoint));
            Add(body, p => p.Spacing = Length.Zero);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.spacing", 2, "omitted");
    }

    [TestMethod]
    public void Kerning_IsNotedAtInformationLevel()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.KerningMinSize = new Length(1200 * Length.EmuPerCentipoint));
            Add(body, p => p.KerningMinSize = Length.Zero);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Info, "text.kerning", 2, "omitted");
    }

    [TestMethod]
    public void Caps_SmallAllAndUnknown_AreDropped_AndNoneIsNot()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.Caps = TextCaps.Small);
            Add(body, p => p.Caps = TextCaps.All);
            Add(body, p => p.SetUnknownCaps("tiny"));
            Add(body, p => p.Caps = TextCaps.None);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Major, "text.caps", 3, "omitted");
    }

    [TestMethod]
    public void Strikethrough_IsDropped_BecauseTheFormatHasNone()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.Strike = TextStrike.Double);
            Add(body, p => p.Strike = TextStrike.Single);
            Add(body, p => p.Strike = TextStrike.None);
            Add(body, p => p.SetUnknownStrike("triple"));
        });

        Assert.HasCount(2, plan.Report.Losses);
        AssertLoss(plan.Report.Losses[0], "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.strike", 1, "omitted: the format has no strikethrough");
        AssertLoss(plan.Report.Losses[1], "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.strike.double", 1, "omitted: the format has no strikethrough");
    }

    // ---- Margins and tab stops (T22.19.08) ----

    [TestMethod]
    public void Margins_OtherThanTheFirstOfTheLevel_AreReported()
    {
        PptConversionPlan plan = Plan(body =>
        {
            body.Paragraphs[0].Properties.MarginLeft = Length.FromPoints(20);
            body.AddParagraph("the same").Properties.MarginLeft = Length.FromPoints(20);
            body.AddParagraph("other margin").Properties.MarginLeft = Length.FromPoints(30);
            Paragraph indented = body.AddParagraph("other indent");
            (indented.Properties.MarginLeft, indented.Properties.Indent) = (Length.FromPoints(20), Length.FromPoints(-10));
            Paragraph second = body.AddParagraph("other level");
            (second.Level, second.Properties.MarginLeft) = (1, Length.FromPoints(50));
        });

        AssertLoss(
            Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.margin", 2, "written with the margin and indent of the first paragraph of the level");
    }

    [TestMethod]
    public void TabStops_OtherThanTheFirst_AreReported()
    {
        PptConversionPlan plan = Plan(body =>
        {
            body.Paragraphs[0].Properties.SetTabStops([new TabStop(Length.FromInches(1), TabAlignment.Left)]);
            body.AddParagraph("the same").Properties.SetTabStops([new TabStop(Length.FromInches(1), TabAlignment.Left)]);
            body.AddParagraph("other").Properties.SetTabStops([new TabStop(Length.FromInches(2), TabAlignment.Left)]);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.tabs", 1, "written with the tab stops of the first paragraph that has some");
    }

    // ---- Fill, outline and effects of the text model (T22.19.08) ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GradientText_IsReported_ExceptInWordArt(bool isWordArt)
    {
        Presentation presentation = NewPresentation();
        TextShape shape = AddTextShape(AddSlide(presentation), "text");
        TextBody body = shape.EnsureTextBody();
        _ = Add(body, static p => p.Fill = Fill.LinearGradient(
            Angle.Zero, new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 255))));
        if (isWordArt)
        {
            body.Properties.FromWordArt = true;
            body.Properties.Warp = new TextWarp(TextWarpPreset.Plain);
        }

        PptConversionPlan plan = new PptConversionPlanner([new TextLossRules()]).Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        if (isWordArt)
        {
            Assert.IsEmpty(plan.Report.Losses);
        }
        else
        {
            AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.gradient", 1, "written as the color of the first stop");
        }
    }

    [TestMethod]
    [DataRow(false, "text.caps,text.kerning,text.spacing,text.strike")]
    [DataRow(true, "")]
    public void PropertiesThatAShapeHasForItsText_AreReported_ExceptInWordArt(bool isWordArt, string features)
    {
        Presentation presentation = NewPresentation();
        TextShape shape = AddTextShape(AddSlide(presentation), "text");
        TextBody body = shape.EnsureTextBody();
        _ = Add(body, static p =>
        {
            p.Caps = TextCaps.Small;
            p.KerningMinSize = Length.FromPoints(12);
            p.Spacing = Length.FromPoints(2);
            p.Strike = TextStrike.Single;
        });
        if (isWordArt)
        {
            body.Properties.FromWordArt = true;
            body.Properties.Warp = new TextWarp(TextWarpPreset.Plain);
        }

        PptConversionPlan plan = new PptConversionPlanner([new TextLossRules()]).Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.AreEqual(features, string.Join(',', plan.Report.Losses.Select(static loss => loss.Feature).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void Underline_OtherThanSingle_IsApproximatedBySingle()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.Underline = TextUnderline.Double);
            Add(body, p => p.Underline = TextUnderline.Wavy);
            Add(body, p => p.Underline = TextUnderline.Words);
            Add(body, p => p.SetUnknownUnderline("spiral"));
            Add(body, p => p.Underline = TextUnderline.Single);
            Add(body, p => p.Underline = TextUnderline.None);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Approximated, LossSeverity.Minor, "text.underline", 4, "written as a single underline");
    }

    [TestMethod]
    public void Baseline_BeyondOneHundredPercent_IsClamped_AndTheLimitsAreNot()
    {
        PptConversionPlan plan = Plan(body =>
        {
            Add(body, p => p.SetBaselineFromFile(Ratio.FromPercent(150)));
            Add(body, p => p.SetBaselineFromFile(Ratio.FromPercent(-101)));
            Add(body, p => p.SetBaselineFromFile(Ratio.FromPercent(100)));
            Add(body, p => p.SetBaselineFromFile(Ratio.FromPercent(-100)));
            Add(body, p => p.SetBaselineFromFile(Ratio.FromPercent(30)));
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Clamped, LossSeverity.Minor, "text.baseline", 2, "limited to 100 % of the font size");
    }

    // ---- Where the rule looks ----

    [TestMethod]
    public void Plan_ReadsFieldsLineBreaksAndTheListStyleDefaults()
    {
        PptConversionPlan plan = Plan(body =>
        {
            var highlight = new RunProperties { Highlight = ColorSpec.FromSrgb(1, 2, 3) };
            body.Paragraphs[0].AppendField(FieldType.SlideNumber, highlight);
            body.Paragraphs[0].AppendLineBreak(highlight);
            body.ListStyle.GetOrCreateLevel(2).DefaultRunProperties.Highlight = ColorSpec.FromSrgb(4, 5, 6);
            body.ListStyle.GetOrCreateDefaultLevel().DefaultRunProperties.Highlight = ColorSpec.FromSrgb(7, 8, 9);
        });

        AssertLoss(Single(plan), "PS2250", ConversionLossKind.Dropped, LossSeverity.Minor, "text.highlight", 4, "omitted");
    }

    [TestMethod]
    public void Plan_IgnoresShapesWithoutATextBody()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        _ = AddTextShape(slide, "no body");
        var planner = new PptConversionPlanner([new TextLossRules()]);

        PptConversionPlan plan = planner.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.IsEmpty(plan.Report.Losses);
    }

    [TestMethod]
    public void Plan_ReportsTheLossesOnTheShape_InTheOrderOfTheFeatures()
    {
        (PptConversionPlan plan, object shape) = PlanDeck(
            body =>
            {
                body.Paragraphs[0].Level = 7;
                Add(body, p =>
                {
                    p.Caps = TextCaps.All;
                    p.Highlight = ColorSpec.FromSrgb(255, 255, 0);
                    p.Strike = TextStrike.Double;
                });
            },
            ConversionLossPolicy.ApproximateAndReport);

        string[] features = plan.GetLosses(shape).Select(loss => loss.Loss.Feature).ToArray();

        CollectionAssert.AreEqual(s_mixedOrder, features);
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "text.caps"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "text.strike.double"));
        Assert.AreEqual(PptMapping.Exact, plan.GetMapping(shape, "text.underline"));
    }

    // ---- Policies (FR-PPT-351) ----

    [TestMethod]
    public void DropAndReport_TurnsApproximationsIntoOmissions_ButKeepsTheClamps()
    {
        (PptConversionPlan plan, object shape) = PlanDeck(
            body =>
            {
                body.Paragraphs[0].Level = 6;
                Add(body, p =>
                {
                    p.Underline = TextUnderline.Double;
                    p.SetBaselineFromFile(Ratio.FromPercent(200));
                });
            },
            ConversionLossPolicy.DropAndReport);

        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "text.underline"));
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "text.baseline"));
        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "text.level"));
        ConversionLoss underline = plan.Report.Losses.Single(loss => loss.Feature == "text.underline");
        Assert.AreEqual(ConversionLossKind.Dropped, underline.Kind);
        Assert.AreEqual("omitted", underline.Action);
    }

    [TestMethod]
    public void Fail_RefusesAtTheFirstRunPropertyAboveInformationLevel()
    {
        (PptConversionPlan plan, _) = PlanDeck(
            body =>
            {
                body.Paragraphs[0].Level = 8;
                Add(body, p => p.KerningMinSize = new Length(1200 * Length.EmuPerCentipoint));
                Add(body, p => p.Caps = TextCaps.Small);
            },
            ConversionLossPolicy.Fail);

        Assert.IsNotNull(plan.Failure);
        Assert.AreEqual("PS2250", plan.Failure.Loss.Code);
        Assert.AreEqual("text.caps", plan.Failure.Loss.Feature);
    }

    [TestMethod]
    public void Fail_AcceptsLevelsKerningAndRounding_BecauseTheyAreInformationLevel()
    {
        (PptConversionPlan plan, _) = PlanDeck(
            body =>
            {
                body.Paragraphs[0].Level = 8;
                Add(body, p =>
                {
                    p.KerningMinSize = new Length(1200 * Length.EmuPerCentipoint);
                    p.Size = new Length(1050 * Length.EmuPerCentipoint);
                });
            },
            ConversionLossPolicy.Fail);

        Assert.IsNull(plan.Failure);
        Assert.HasCount(3, plan.Report.Losses);
    }

    [TestMethod]
    public void Default_Planner_PlansTextLosses()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "deep");
        shape.EnsureTextBody().Paragraphs[0].Level = 5;

        PptConversionPlan plan = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        ConversionLoss loss = plan.Report.Losses.Single(l => l.Feature == "text.level");
        Assert.AreEqual("PS2240", loss.Code);
        Assert.AreEqual(1, loss.Occurrences);
    }
}
