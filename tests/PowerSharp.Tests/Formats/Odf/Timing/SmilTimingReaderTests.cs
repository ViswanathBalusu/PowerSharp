// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Timing;

/// <summary>Tests of <see cref="SmilTimingReader"/> (T23.12.01, T23.12.02): containers, times, conditions and the attributes of effects.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-290")]
[Requirement("FR-ODP-291")]
[Requirement("FR-ODP-292")]
[Requirement("FR-ODP-293")]
public sealed class SmilTimingReaderTests
{
    private const string OnClick = "presentation:node-type=\"on-click\" ";

    private static CommonTimeNode ReadEffect(string attributes, out string[] codes)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear(), attributes)));
        using (run)
        {
            codes = run.ShapeCodes;
            return SmilRun.EffectsOf(slide).Single().Timing;
        }
    }

    // The condition as text: event, target, delay in milliseconds.
    private static string Describe(TimeCondition condition, Slide slide)
    {
        string target = condition.Target switch
        {
            null => "-",
            ElementReference { Kind: ElementTargetKind.Slide } => "slide",
            ElementReference { ShapeId: { } id } => "shape" + (slide.Shapes.Shapes[0].Id == id ? "A" : "B"),
            TimeNodeReference => "node",
            _ => "?",
        };
        return (condition.Event?.ToString() ?? "-") + " " + target + " " + (condition.EffectiveDelay.IsIndefinite ? "indefinite" : condition.EffectiveDelay.Milliseconds!.Value.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("0s", "- - 0", "")]
    [DataRow("1.5s", "- - 1500", "")]
    [DataRow("250ms", "- - 250", "")]
    [DataRow("00:02", "- - 2000", "")]
    [DataRow("0:02", "", "PS2321")]
    [DataRow("indefinite", "- - indefinite", "")]
    [DataRow("a.click", "OnClick shapeA 0", "")]
    [DataRow("a.click+0.5s", "OnClick shapeA 500", "")]
    [DataRow("b-1.x.click+2s", "OnClick shapeB 2000", "")]
    [DataRow("e1.begin", "Begin node 0", "")]
    [DataRow("e1.end+0s", "End node 0", "")]
    [DataRow("page.begin", "OnBegin slide 0", "")]
    [DataRow("next", "OnNext slide 0", "")]
    [DataRow("prev+1s", "OnPrevious slide 1000", "")]
    [DataRow("stop-audio+0s", "OnStopAudio slide 0", "")]
    [DataRow("1s;a.click", "- - 1000|OnClick shapeA 0", "")]
    [DataRow("a.click-1s", "OnClick shapeA 0", "PS2321")]
    [DataRow("nobody.click", "", "PS2321")]
    [DataRow("soon", "", "PS2321")]
    public void Read_BeginForms_AreConditions(string begin, string expected, string codes)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(
            SmilRun.Appear().Replace("smil:begin=\"0s\"", "smil:begin=\"" + begin + "\"", StringComparison.Ordinal),
            OnClick + "xml:id=\"e1\"")));
        using (run)
        {
            var set = (SetBehavior)SmilRun.EffectsOf(slide).Single().Children[0];
            Assert.AreEqual(expected, string.Join('|', set.Timing.StartConditions.Select(condition => Describe(condition, slide))));
            Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
        }
    }

    [TestMethod]
    public void Read_MainSequence_IsTheOneOfPowerPoint()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(
            SmilRun.Effect(SmilRun.Appear(), "presentation:node-type=\"with-previous\"", begin: "0s") + SmilRun.Effect(SmilRun.Appear("b-1.x"), OnClick)));
        using (run)
        {
            var main = (SequenceTimeNode)slide.Timing!.Root.Children.Single();
            Assert.AreEqual(TimeNodeType.MainSequence, main.Timing.NodeType);
            Assert.IsTrue(main.Timing.Duration!.Value.IsIndefinite);
            Assert.AreEqual(TriggerEvent.OnNext, main.NextConditions.Single().Event);
            Assert.AreEqual("- - indefinite|OnBegin node 0", string.Join('|', main.Children[0].Timing.StartConditions.Select(condition => Describe(condition, slide))));
            Assert.AreEqual("- - indefinite", string.Join('|', main.Children[1].Timing.StartConditions.Select(condition => Describe(condition, slide))));
            Assert.AreEqual("WithEffect ClickEffect", string.Join(' ', SmilRun.EffectsOf(slide).Select(static effect => effect.Timing.NodeType)));
            Assert.IsEmpty(run.ShapeCodes);
        }
    }

    [TestMethod]
    [DataRow("", "b-1.x.click")]
    [DataRow(" smil:begin=\"b-1.x.click\"", "next")]
    public void Read_InteractiveSequence_IsTriggeredByTheShape(string sequence, string group)
    {
        string groups = SmilRun.Effect(SmilRun.Appear(), begin: group) + SmilRun.Effect(SmilRun.Appear(), begin: group);
        (Slide slide, OdfReadRun run) = SmilRun.Read("<anim:par presentation:node-type=\"timing-root\"><anim:seq presentation:node-type=\"interactive-sequence\"" + sequence + ">" + groups + "</anim:seq></anim:par>");
        using (run)
        {
            InteractiveSequence interactive = slide.Timing!.InteractiveSequences.Single();
            Assert.AreEqual(2, interactive.Effects.Count);
            var node = (SequenceTimeNode)slide.Timing.Root.Children.Single();
            Assert.AreEqual("OnClick shapeB 0", Describe(node.Timing.StartConditions.Single(), slide));
            Assert.AreEqual("- - 0,- - indefinite", string.Join(',', node.Children.Select(child => Describe(child.Timing.StartConditions.Single(), slide))));
            Assert.IsEmpty(run.ShapeCodes);
        }
    }

    [TestMethod]
    public void Read_InteractiveSequenceWithoutItsShape_IsDropped()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read("<anim:par presentation:node-type=\"timing-root\"><anim:seq presentation:node-type=\"interactive-sequence\">" + SmilRun.Effect(SmilRun.Appear(), begin: "gone.click") + "</anim:seq></anim:par>");
        using (run)
        {
            Assert.IsNull(slide.Timing);
            Assert.AreEqual("PS2321", string.Join(' ', run.ShapeCodes));
        }
    }

    [TestMethod]
    [DataRow("smil:fill=\"remove\"", TimeNodeFill.Remove)]
    [DataRow("smil:fill=\"freeze\"", TimeNodeFill.Freeze)]
    [DataRow("smil:fill=\"transition\"", TimeNodeFill.Transition)]
    [DataRow("smil:fill=\"default\"", TimeNodeFill.Freeze)]
    [DataRow("", TimeNodeFill.Freeze)]
    [DataRow("smil:fill=\"auto\"", null)]
    public void Read_Fill_IsItsOwnOrTheDefaultOfTheContainer(string attribute, TimeNodeFill? fill)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(
            "<anim:set " + attribute + " smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"visible\"/>", OnClick + "smil:fillDefault=\"freeze\" smil:restartDefault=\"never\"")));
        using (run)
        {
            CommonTimeNode set = SmilRun.EffectsOf(slide).Single().Children[0].Timing;
            Assert.AreEqual(fill, set.Fill);
            Assert.AreEqual(TimeNodeRestart.Never, set.Restart);
        }
    }

    [TestMethod]
    public void Read_RepeatAndSpeedAttributes_AreTheOnesOfTheNode()
    {
        CommonTimeNode node = ReadEffect(OnClick + "smil:dur=\"2s\" smil:repeatCount=\"2.5\" smil:repeatDur=\"7\" smil:restart=\"whenNotActive\" smil:accelerate=\"0.25\" smil:decelerate=\"0.5\" smil:autoReverse=\"true\" smil:endsync=\"last\"", out string[] codes);
        Assert.AreEqual(TimeValue.FromMilliseconds(2000), node.Duration);
        Assert.AreEqual(RepeatCount.FromCount(2.5), node.RepeatCount);
        Assert.AreEqual(TimeValue.FromMilliseconds(7000), node.RepeatDuration);
        Assert.AreEqual(TimeNodeRestart.WhenNotActive, node.Restart);
        Assert.AreEqual(Ratio.FromPercent(25), node.Accelerate);
        Assert.AreEqual(Ratio.FromPercent(50), node.Decelerate);
        Assert.IsTrue(node.AutoReverse);
        Assert.AreEqual(new RuntimeNodeReference(RuntimeNode.Last), node.EndSync!.Target);
        Assert.IsEmpty(codes);
        node = ReadEffect(OnClick + "smil:dur=\"indefinite\" smil:repeatCount=\"indefinite\" smil:repeatDur=\"indefinite\"", out _);
        Assert.IsTrue(node.Duration!.Value.IsIndefinite);
        Assert.IsTrue(node.RepeatCount!.Value.IsIndefinite);
        Assert.IsTrue(node.RepeatDuration!.Value.IsIndefinite);
    }

    [TestMethod]
    [DataRow("smil:repeatCount=\"-1\"")]
    [DataRow("smil:repeatCount=\"often\"")]
    [DataRow("smil:dur=\"long\"")]
    [DataRow("smil:accelerate=\"2\"")]
    [DataRow("smil:autoReverse=\"maybe\"")]
    public void Read_InvalidTimes_AreReported(string attribute)
    {
        CommonTimeNode node = ReadEffect(OnClick + attribute, out string[] codes);
        Assert.IsNull(node.RepeatCount);
        Assert.IsNull(node.Duration);
        Assert.IsNull(node.Accelerate);
        Assert.IsNull(node.AutoReverse);
        Assert.AreEqual("PS2321", string.Join(' ', codes));
    }

    [TestMethod]
    [DataRow("by-letter", "PT0.1S", IterationUnit.Letter, 100)]
    [DataRow("by-word", "0.25s", IterationUnit.Word, 250)]
    [DataRow("by-paragraph", "PT00H00M01S", IterationUnit.Element, 1000)]
    [DataRow("by-word", "", IterationUnit.Word, 0)]
    public void Read_Iterate_IsAnEffectThatRunsThroughTheText(string type, string interval, IterationUnit unit, int milliseconds)
    {
        string effect = "<anim:par smil:begin=\"next\"><anim:iterate " + OnClick + "smil:targetElement=\"a\" anim:iterate-type=\"" + type + "\" anim:iterate-interval=\"" + interval
            + "\"><anim:set smil:attributeName=\"visibility\" smil:begin=\"0s\" smil:to=\"visible\"/></anim:iterate></anim:par>";
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(effect));
        using (run)
        {
            ParallelTimeNode node = SmilRun.EffectsOf(slide).Single();
            Assert.AreEqual(new TextIteration(unit, false, TimeValue.FromMilliseconds((uint)milliseconds)), node.Timing.Iterate);
            Assert.AreEqual(new ShapeTarget(slide.Shapes.Shapes[0].Id), ((SetBehavior)node.Children[0]).Target);
        }
    }

    [TestMethod]
    [DataRow("presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-fly-in\" presentation:preset-sub-type=\"from-left\"", EffectClass.Entrance, 2, 8, "")]
    [DataRow("presentation:preset-class=\"exit\" presentation:preset-id=\"ooo-exit-disappear\"", EffectClass.Exit, 1, 0, "")]
    [DataRow("presentation:preset-class=\"entrance\" presentation:preset-id=\"my-own\"", EffectClass.Entrance, 0, 0, "PS2322")]
    [DataRow("presentation:preset-class=\"entrance\" presentation:preset-id=\"\"", EffectClass.Entrance, 0, 0, "")]
    [DataRow("presentation:preset-class=\"custom\"", EffectClass.Entrance, 0, 0, "")]
    [DataRow("presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-fly-in\" presentation:preset-sub-type=\"sideways\"", EffectClass.Entrance, 2, 0, "PS2322")]
    public void Read_Preset_IsFoundInTheTable(string attributes, EffectClass effectClass, int preset, int subtype, string codes)
    {
        CommonTimeNode node = ReadEffect(OnClick + attributes, out string[] reported);
        Assert.AreEqual((effectClass, preset, subtype), (node.PresetClass, node.PresetId, node.PresetSubtype));
        Assert.AreEqual(codes, string.Join(' ', reported));
    }

    [TestMethod]
    public void Read_GroupId_IsKept()
    {
        Assert.AreEqual(3u, ReadEffect(OnClick + "presentation:group-id=\"3\"", out _).GroupId);
    }

    [TestMethod]
    [DataRow("<anim:animateColor smil:dur=\"0.001s\" smil:targetElement=\"a\" smil:attributeName=\"dim\" smil:to=\"#ff0000\"/>", AfterAnimationKind.Dim)]
    [DataRow("<anim:set smil:dur=\"0.001s\" smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"hidden\"/>", AfterAnimationKind.HideOnNextClick)]
    [DataRow("<anim:set smil:begin=\"e1.end+0s\" smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"hidden\"/>", AfterAnimationKind.HideAfterAnimation)]
    [DataRow("<anim:set smil:begin=\"1s\" smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"hidden\"/>", AfterAnimationKind.None)]
    public void Read_AfterEffect_IsTheOneOfTheEffect(string element, AfterAnimationKind kind)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear() + element, OnClick + "xml:id=\"e1\" presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-appear\"")));
        using (run)
        {
            var after = AfterAnimation.Read(SmilRun.EffectsOf(slide).Single());
            Assert.AreEqual(kind, after.Kind);
            Assert.AreEqual(kind == AfterAnimationKind.Dim ? ColorSpec.FromSrgb(255, 0, 0) : null, after.Color);
            Assert.IsEmpty(run.ShapeCodes);
        }
    }

    [TestMethod]
    public void Read_AfterEffectInTheNextClick_GoesToItsMaster()
    {
        string first = SmilRun.Effect(SmilRun.Appear(), OnClick + "xml:id=\"e1\"");
        string next = "<anim:par smil:begin=\"next\"><anim:par smil:begin=\"0s\"><anim:set presentation:master-element=\"e1\" smil:targetElement=\"a\" smil:attributeName=\"visibility\" smil:to=\"hidden\"/></anim:par></anim:par>";
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(first + next));
        using (run)
        {
            Assert.AreEqual(AfterAnimationKind.HideOnNextClick, AfterAnimation.Read(SmilRun.EffectsOf(slide).Single()).Kind);
            Assert.HasCount(1, slide.Timing!.Root.Children[0].Children, "the group that is left empty goes");
        }
    }

    [TestMethod]
    [DataRow("Media/ding%20dong.wav", "ding dong.wav", "")]
    [DataRow("Media/gone.wav", null, "PS2321")]
    [DataRow("https://example.invalid/a.wav", null, "PS2321")]
    public void Read_Sound_IsAFileOfThePackage(string href, string? name, string codes)
    {
        using var package = OdfPackageRun.Open(("Media/ding dong.wav", SmilRun.Wav(), "audio/wav"));
        (Slide slide, OdfReadRun run) = SmilRun.Read(
            SmilRun.Main_(SmilRun.Effect(SmilRun.Appear() + "<anim:audio smil:begin=\"e1.begin+0s\" xlink:href=\"" + href + "\"/>", OnClick + "xml:id=\"e1\"")), run: package.Read);
        var sound = EffectSound.Read(SmilRun.EffectsOf(slide).Single()) as StartEffectSound;
        Assert.AreEqual(name, sound?.Name);
        Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
        if (sound is not null)
        {
            CollectionAssert.AreEqual(SmilRun.Wav(), package.Blob(sound.Audio));
        }
    }

    [TestMethod]
    public void Read_StopAudio_StopsTheSoundBefore()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear() + "<anim:command anim:command=\"stop-audio\"/>", OnClick)));
        using (run)
        {
            Assert.IsInstanceOfType<StopPreviousEffectSound>(EffectSound.Read(SmilRun.EffectsOf(slide).Single()));
        }
    }

    [TestMethod]
    public void Read_NothingThatWorks_LeavesTheSlideWithoutTiming()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_("<anim:par smil:begin=\"next\"><anim:par/><anim:audio/></anim:par>"));
        using (run)
        {
            Assert.IsNull(slide.Timing);
        }
    }

    [TestMethod]
    public void Read_MoreNodesThanTheLimit_Stops()
    {
        using var run = new OdfReadRun(limits: ResourceLimits.Server with { MaxTimingNodes = 5 });
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear())), run: run));
        Assert.AreEqual("PS0511", error.Code.Value);
    }
}
