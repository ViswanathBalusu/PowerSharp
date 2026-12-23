// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>PSL2006 and PSL2011 on states of the timeline engine, and the operations that they suggest (FR-ANI-950, FR-ANI-951).</summary>
[TestClass]
public sealed class AnimationRenderingRuleTests
{
    [TestMethod]
    [DataRow(100, 1)]
    [DataRow(600, 0)]
    public void Flash_CountsTheFlashesOfALargeShape(int delay, int findings)
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Add(presentation, new Rect2D(new Length(0), new Length(0), new Length(9000000), new Length(5000000)));
        MainSequence main = shape.FindAncestor<Slide>()!.GetOrCreateTiming().MainSequence;
        for (int i = 0; i < 10; i++)
        {
            // Appear, disappear, appear and so on: five flashes, fast or slow.
            AnimationEffect effect = main.AddEffect(shape, Key("appear", i % 2 == 0 ? EffectClass.Entrance : EffectClass.Exit), EffectTrigger.AfterPrevious);
            effect.Timing.Delay = System.TimeSpan.FromMilliseconds(delay);
        }

        FixedPoint(presentation, "PSL2006", findings);
    }

    [TestMethod]
    [DataRow("M 0 0 L 0.9 0", 1)]
    [DataRow("M 0 0 L 0.2 0", 0)]
    public void OffSlide_MeasuresThePath(string path, int findings)
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Add(presentation, new Rect2D(new Length(914400), new Length(914400), new Length(914400), new Length(914400)));
        _ = shape.FindAncestor<Slide>()!.GetOrCreateTiming().MainSequence
            .AddEffect(shape, Key("pathUser", EffectClass.MotionPath), EffectTrigger.OnClick, new EffectOptions { Path = MotionPath.Parse(path) });

        FixedPoint(presentation, "PSL2011", findings);
    }

    private static void FixedPoint(Presentation presentation, string rule, int findings)
    {
        LintFinding[] found = Run(presentation, rule);
        Assert.HasCount(findings, found);
        foreach (LintFinding finding in found)
        {
            Assert.IsNotEmpty(finding.SuggestedOps);
            ApplyResult result = presentation.Apply(finding.SuggestedOps, new ApplyOptions());
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        Assert.IsEmpty(Run(presentation, rule));
    }

    private static LintFinding[] Run(Presentation presentation, string rule)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build();
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true });
        return [.. new DeckLinter(registry).Lint(presentation, options).Findings];
    }

    private static AutoShape Add(Presentation presentation, Rect2D bounds)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "x");
    }

    private static EffectPresetKey Key(string name, EffectClass effectClass)
    {
        return EffectPresets.FindByName(name, effectClass)!.Key;
    }
}
