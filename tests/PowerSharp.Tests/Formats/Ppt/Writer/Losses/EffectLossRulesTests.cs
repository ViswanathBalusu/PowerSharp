// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Formats.Ppt.Writer.Losses;

/// <summary>
/// Tests of the shape-effect loss rule (T22.22.03, FR-PPT-354): one fixture for each effect that PPT cannot hold exactly, with the code
/// <c>PS2241</c>, the kind, severity, feature key and action of spec 22 section 4.16 written out by hand. The shape model does not hold effects,
/// 3-D settings or picture effects yet (spec 10, T10.03.01), so the rule is driven by a scripted source.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-354")]
public sealed class EffectLossRulesTests
{
    private static readonly string[] s_order = ["effect.glow", "shadow.preset", "effect.bevel", "effect.lighting"];

    /// <summary>A source whose answers a test sets per shape.</summary>
    private sealed class ScriptedEffects : IPptEffectSource
    {
        internal Dictionary<Shape, PptShapeEffect[]> Effects { get; } = new(ReferenceEqualityComparer.Instance);

        public IReadOnlyList<PptShapeEffect> GetEffects(Shape shape)
        {
            return Effects.GetValueOrDefault(shape) ?? [];
        }
    }

    private static (PptConversionPlan Plan, Shape Shape) Plan(ConversionLossPolicy policy, params PptShapeEffect[] effects)
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Shape shape = AddTextShape(slide, "effects");
        var source = new ScriptedEffects();
        source.Effects.Add(shape, effects);
        var planner = new PptConversionPlanner([new EffectLossRules(source)]);
        return (planner.Plan(presentation, new PptSaveOptions { LossPolicy = policy }, DocumentFormat.Ppt), shape);
    }

    private static void AssertSingle(PptShapeEffect effect, ConversionLossKind kind, LossSeverity severity, string feature, string action)
    {
        (PptConversionPlan plan, _) = Plan(ConversionLossPolicy.ApproximateAndReport, effect);

        Assert.HasCount(1, plan.Report.Losses);
        ConversionLoss loss = plan.Report.Losses[0];
        Assert.AreEqual("PS2241", loss.Code);
        Assert.AreEqual(kind, loss.Kind);
        Assert.AreEqual(severity, loss.Severity);
        Assert.AreEqual(feature, loss.Feature);
        Assert.AreEqual(1, loss.Occurrences);
        Assert.AreEqual(action, loss.Action);
    }

    [TestMethod]
    public void Glow_IsDropped()
    {
        AssertSingle(PptShapeEffect.Glow, ConversionLossKind.Dropped, LossSeverity.Major, "effect.glow", "omitted");
    }

    [TestMethod]
    public void SoftEdge_IsDropped()
    {
        AssertSingle(PptShapeEffect.SoftEdge, ConversionLossKind.Dropped, LossSeverity.Major, "effect.softEdge", "omitted");
    }

    [TestMethod]
    public void Reflection_IsDropped()
    {
        AssertSingle(PptShapeEffect.Reflection, ConversionLossKind.Dropped, LossSeverity.Major, "effect.reflection", "omitted");
    }

    [TestMethod]
    public void InnerShadow_IsDropped()
    {
        AssertSingle(PptShapeEffect.InnerShadow, ConversionLossKind.Dropped, LossSeverity.Major, "effect.innerShadow", "omitted");
    }

    [TestMethod]
    public void PresetShadow_IsApproximatedByAnOffsetShadow()
    {
        AssertSingle(PptShapeEffect.PresetShadow, ConversionLossKind.Approximated, LossSeverity.Minor, "shadow.preset", "written as an offset shadow");
    }

    [TestMethod]
    public void PerspectiveShadow_IsApproximatedByAnOffsetShadow()
    {
        AssertSingle(PptShapeEffect.PerspectiveShadow, ConversionLossKind.Approximated, LossSeverity.Minor, "shadow.perspective", "written as an offset shadow");
    }

    [TestMethod]
    public void Bevel_IsDropped()
    {
        AssertSingle(PptShapeEffect.Bevel, ConversionLossKind.Dropped, LossSeverity.Major, "effect.bevel", "omitted");
    }

    [TestMethod]
    public void Material_IsDropped()
    {
        AssertSingle(PptShapeEffect.Material, ConversionLossKind.Dropped, LossSeverity.Minor, "effect.material", "omitted");
    }

    [TestMethod]
    public void Lighting_IsDropped()
    {
        AssertSingle(PptShapeEffect.Lighting, ConversionLossKind.Dropped, LossSeverity.Minor, "effect.lighting", "omitted");
    }

    [TestMethod]
    public void ArtisticEffect_IsDropped()
    {
        AssertSingle(PptShapeEffect.ArtisticEffect, ConversionLossKind.Dropped, LossSeverity.Major, "effect.artistic", "omitted");
    }

    [TestMethod]
    public void NoEffects_PlanNothing_AndTheDefaultSourceHoldsNone()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        _ = AddTextShape(slide, "plain");
        var planner = new PptConversionPlanner([new EffectLossRules(), new EffectLossRules(new ScriptedEffects())]);

        PptConversionPlan plan = planner.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt);

        Assert.IsEmpty(plan.Report.Losses);
    }

    [TestMethod]
    public void SeveralEffects_AreOneLossEachWithTheirOwnCounts_InTheOrderOfTheFeatures()
    {
        (PptConversionPlan plan, Shape shape) = Plan(
            ConversionLossPolicy.ApproximateAndReport,
            PptShapeEffect.Lighting,
            PptShapeEffect.Glow,
            PptShapeEffect.Bevel,
            PptShapeEffect.Bevel,
            PptShapeEffect.PresetShadow);

        string[] features = plan.GetLosses(shape).Select(loss => loss.Loss.Feature).ToArray();

        CollectionAssert.AreEqual(s_order, features);
        Assert.AreEqual(2, plan.Report.Losses.Single(loss => loss.Feature == "effect.bevel").Occurrences);
    }

    [TestMethod]
    public void DropAndReport_TurnsTheApproximatedShadowIntoAnOmission_AndKeepsTheDrops()
    {
        (PptConversionPlan plan, Shape shape) = Plan(ConversionLossPolicy.DropAndReport, PptShapeEffect.PerspectiveShadow, PptShapeEffect.Glow);

        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "shadow.perspective"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "effect.glow"));
        ConversionLoss shadow = plan.Report.Losses.Single(loss => loss.Feature == "shadow.perspective");
        Assert.AreEqual(ConversionLossKind.Dropped, shadow.Kind);
        Assert.AreEqual("omitted", shadow.Action);
    }

    [TestMethod]
    public void ApproximateAndReport_WritesTheApproximatedShadow_AndOmitsTheGlow()
    {
        (PptConversionPlan plan, Shape shape) = Plan(ConversionLossPolicy.ApproximateAndReport, PptShapeEffect.PresetShadow, PptShapeEffect.Glow);

        Assert.AreEqual(PptMapping.Approximate, plan.GetMapping(shape, "shadow.preset"));
        Assert.AreEqual(PptMapping.Omit, plan.GetMapping(shape, "effect.glow"));
    }

    [TestMethod]
    public void Fail_RefusesAtTheFirstEffect()
    {
        (PptConversionPlan plan, _) = Plan(ConversionLossPolicy.Fail, PptShapeEffect.Reflection, PptShapeEffect.Glow);

        Assert.IsNotNull(plan.Failure);
        Assert.AreEqual("PS2241", plan.Failure.Loss.Code);
        Assert.AreEqual("effect.glow", plan.Failure.Loss.Feature);
    }

    [TestMethod]
    public void Rule_IgnoresElementsThatAreNotShapes()
    {
        Presentation presentation = NewPresentation();
        var rule = new EffectLossRules(new ScriptedEffects());
        var recorder = new PptLossRecorder(presentation, new PptSaveOptions(), DocumentFormat.Ppt);
        recorder.Begin(presentation);

        rule.Plan(presentation, recorder);

        Assert.AreEqual(0, recorder.Count);
    }
}
