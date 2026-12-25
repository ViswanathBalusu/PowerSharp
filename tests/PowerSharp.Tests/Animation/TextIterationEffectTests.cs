// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using static PowerSharp.Tests.Animation.BuildDeck;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class TextIterationEffectTests
{
    private static readonly TextIteration s_letters = new(IterationUnit.Letter, false, Ratio.FromPercent(10));
    private static readonly TextIteration s_words = new(IterationUnit.Word, false, Ratio.FromPercent(10));

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-192")]
    public void WordsAndLetters_AreWrittenAsInPowerPoint()
    {
        Compare(6, static words => words switch
        {
            ["unit", { } unit, "of", "0"] => (slide, _) =>
            {
                AnimationEffect effect = Add(slide, 2, 0);
                effect.TextIteration = s_letters;
                effect.TextIteration = unit switch { "0" => null, "1" => s_letters, _ => s_words };
            }
            ,
            ["unit", "1", "of", "0", "spin"] => static (slide, preset) => Add(slide, 2, 0, preset: preset).TextIteration = s_letters,
            ["unit", "1", "textbox"] => static (slide, _) => Add(slide, 3, 0).TextIteration = s_letters,
            ["unit", "1", "of", "paragraph", "1", "of", "2"] => static (slide, _) => Add(slide, 2, 2).TextBuild!.Effects[1].TextIteration = s_letters,
            ["unit", "1", "switched", "to", "2"] => static (slide, _) =>
            {
                AnimationEffect effect = Add(slide, 2, 0);
                effect.TextIteration = s_letters;
                Show(effect, 2);
            }
            ,
            _ => null,
        });
    }

    // What PowerPoint gave as the delay of the effect after one of 500 ms, with 10% of it between two parts (corpus/animation/presets/README.md).
    [TestMethod]
    [Requirement("FR-ANI-192")]
    [DataRow("Hello", IterationUnit.Letter, 700)]
    [DataRow("Hello World", IterationUnit.Letter, 950)]
    [DataRow("Hello, world! 3.5 a-b", IterationUnit.Letter, 1350)]
    [DataRow("One two three", IterationUnit.Word, 600)]
    [DataRow("Hello, world", IterationUnit.Word, 600)]
    [DataRow("Hello, world! 3.5 a-b", IterationUnit.Word, 750)]
    [DataRow("a-b", IterationUnit.Word, 500)]
    [DataRow("don't", IterationUnit.Word, 500)]
    [DataRow("3.5 x", IterationUnit.Word, 550)]
    [DataRow("1,000 x", IterationUnit.Word, 550)]
    [DataRow("x (y) z", IterationUnit.Word, 700)]
    [DataRow("a/b", IterationUnit.Word, 600)]
    [DataRow("a...", IterationUnit.Word, 550)]
    public void TheNextEffect_WaitsForTheLastPart(string text, IterationUnit unit, int expected)
    {
        using Presentation presentation = TargetDeck.Create("", text);
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        AnimationEffect effect = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        AnimationEffect next = sequence.AddEffect(slide.Shapes.FindById(4)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.AfterPrevious);

        effect.TextIteration = new TextIteration(unit, false, Ratio.FromPercent(10));
        Assert.AreEqual(expected, EffectNodes.DelayOf((TimeNode)next.Node.Parent!));

        // Repeats and the way back count with the parts: 2 x 2 times.
        effect.Timing.Repeat = EffectRepeat.Count(2);
        effect.Timing.AutoReverse = true;
        Assert.AreEqual(4 * expected, EffectNodes.DelayOf((TimeNode)next.Node.Parent!));

        effect.TextIteration = null;
        Assert.AreEqual(2000, EffectNodes.DelayOf((TimeNode)next.Node.Parent!));
    }

    [TestMethod]
    public void AnAbsoluteTime_IsTheTimeBetweenTwoParts()
    {
        using Presentation presentation = TargetDeck.Create("", "One two", "three");
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        AnimationEffect effect = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick, new EffectOptions { TextIteration = new TextIteration(IterationUnit.Word, true, TimeValue.FromMilliseconds(300)) });
        AnimationEffect next = sequence.AddEffect(slide.Shapes.FindById(4)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.AfterPrevious);

        Assert.AreEqual(1100, EffectNodes.DelayOf((TimeNode)next.Node.Parent!));
        Assert.AreEqual((IterationUnit.Word, true), (effect.TextIteration!.Unit, effect.TextIteration.Backwards));
    }

    // PowerPoint 16.0 build 20625 calls a file corrupted when its p:iterate has no interval.
    [TestMethod]
    [Requirement("FR-ANI-047")]
    public void TheDefaultInterval_IsWritten()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick, new EffectOptions { TextIteration = TextIteration.WithDefaultInterval(IterationUnit.Word) });

        string xml = Formats.Pptx.Animation.AnimationDeck.Tail(Formats.Pptx.Animation.AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml");

        StringAssert.Contains(xml, "<p:iterate type=\"wd\"><p:tmPct val=\"10000\"/></p:iterate>", StringComparison.Ordinal);
    }
}
