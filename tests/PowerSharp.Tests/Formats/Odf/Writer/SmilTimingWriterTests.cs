// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Timing;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>Tests of <see cref="SmilTimingWriter"/> and <see cref="OdfTransitionWriter"/> (T23.12.06): timing trees come back equal, and what SMIL does not have is reported.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-386")]
[Requirement("FR-ODP-411")]
public sealed class SmilTimingWriterTests
{
    private static readonly EffectPresetKey s_fade = new(EffectClass.Entrance, 10);
    private static readonly EffectPresetKey s_appear = new(EffectClass.Entrance, 1);
    private static readonly EffectPresetKey s_spin = new(EffectClass.Emphasis, 8);

    private static string ValuesOf(XElement element, XNamespace ns, params ReadOnlySpan<string> names)
    {
        var values = new List<string>();
        foreach (string name in names)
        {
            values.Add(element.Attribute(ns + name)!.Value);
        }

        return string.Join(' ', values);
    }

    private static void AssertRoundTrip(Action<SmilRun> arrange, string codes = "", OdfExtensions extensions = OdfExtensions.LibreOffice)
    {
        using var run = new SmilRun(extensions);
        arrange(run);
        (Slide back, OdfReadRun read) = run.RoundTrip();
        Assert.AreEqual(string.Empty, SmilRun.Compare(run.Slide, back));
        Assert.AreEqual(codes, string.Join(' ', run.Codes));
        Assert.IsEmpty(read.ShapeCodes);
    }

    // ---- 25 timings that come back equal: 14 presets and 11 structures ----

    [TestMethod]
    [DataRow(EffectClass.Entrance, 1, 0)]
    [DataRow(EffectClass.Entrance, 2, 8)]
    [DataRow(EffectClass.Entrance, 3, 10)]
    [DataRow(EffectClass.Entrance, 10, 0)]
    [DataRow(EffectClass.Entrance, 15, 0)]
    [DataRow(EffectClass.Entrance, 21, 4)]
    [DataRow(EffectClass.Entrance, 22, 1)]
    [DataRow(EffectClass.Entrance, 31, 0)]
    [DataRow(EffectClass.Entrance, 51, 0)]
    [DataRow(EffectClass.Exit, 1, 0)]
    [DataRow(EffectClass.Exit, 2, 4)]
    [DataRow(EffectClass.Emphasis, 6, 0)]
    [DataRow(EffectClass.Emphasis, 8, 0)]
    [DataRow(EffectClass.MotionPath, 1, 0)]
    public void Write_Preset_ComesBackEqual(EffectClass effectClass, int preset, int subtype)
    {
        AssertRoundTrip(run => run.Main.AddEffect(run.AddShape(), new EffectPresetKey(effectClass, preset, subtype), EffectTrigger.OnClick), extensions: OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
    }

    [TestMethod]
    [DataRow(BehaviorAdditive.Sum, "sum", "")]
    [DataRow(BehaviorAdditive.Replace, "replace", "")]
    [DataRow(BehaviorAdditive.Base, null, "")]
    [DataRow(BehaviorAdditive.None, null, "")]
    [DataRow(BehaviorAdditive.Multiply, null, "PS2354")]
    public void Write_Additive_OnlyTheTwoValuesOfOdfAreWritten(BehaviorAdditive additive, string? expected, string codes)
    {
        using var run = new SmilRun();
        AnimationEffect effect = run.Main.AddEffect(run.AddShape(), s_spin, EffectTrigger.OnClick);
        effect.Node.Children.OfType<BehaviorNode>().First().Additive = additive;

        XElement written = run.Write().Descendants().First(static element => element.Name.LocalName == "animateTransform");

        Assert.AreEqual(expected, (string?)written.Attribute(SmilRun.Smil + "additive"));
        Assert.AreEqual(codes, string.Join(' ', run.Codes));
    }

    [TestMethod]
    public void Write_TriggersOfTheMainSequence_ComeBackEqual()
    {
        AssertRoundTrip(static run =>
        {
            AutoShape a = run.AddShape();
            AutoShape b = run.AddShape();
            _ = run.Main.AddEffect(a, s_fade, EffectTrigger.OnClick);
            _ = run.Main.AddEffect(b, s_fade, EffectTrigger.WithPrevious);
            _ = run.Main.AddEffect(a, s_spin, EffectTrigger.AfterPrevious);
            _ = run.Main.AddEffect(b, s_spin, EffectTrigger.OnClick);
        });
    }

    [TestMethod]
    public void Write_FirstEffectAfterThePageAppears_ComesBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.AfterPrevious));
    }

    [TestMethod]
    public void Write_InteractiveSequence_ComesBackEqual()
    {
        AssertRoundTrip(static run =>
        {
            AutoShape a = run.AddShape();
            AutoShape b = run.AddShape();
            InteractiveSequence sequence = run.Slide.GetOrCreateTiming().AddInteractiveSequence(a);
            _ = sequence.AddEffect(b, s_fade, EffectTrigger.OnClick);
            _ = sequence.AddEffect(b, s_spin, EffectTrigger.OnClick);
            _ = run.Main.AddEffect(a, s_fade, EffectTrigger.OnClick);
        });
    }

    [TestMethod]
    public void Write_Paragraphs_ComeBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_appear, EffectTrigger.OnClick).TextBuild!.ShowByLevel(1));
    }

    [TestMethod]
    public void Write_Dim_ComesBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.OnClick).AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(255, 0, 0)));
    }

    [TestMethod]
    public void Write_HideOnNextClick_ComesBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.OnClick).AfterAnimation = AfterAnimation.HideOnNextClick);
    }

    [TestMethod]
    public void Write_HideAfterAnimation_ComesBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.OnClick).AfterAnimation = AfterAnimation.HideAfterAnimation);
    }

    [TestMethod]
    public void Write_Sounds_ComeBackEqual()
    {
        AssertRoundTrip(static run =>
        {
            AutoShape a = run.AddShape();
            run.Main.AddEffect(a, s_fade, EffectTrigger.OnClick).Sound = new StartEffectSound(run.Presentation.Media.Add(SmilRun.Wav(), "audio/wav").Data, "ding.wav");
            run.Main.AddEffect(a, s_spin, EffectTrigger.OnClick).Sound = new StopPreviousEffectSound();
        });
    }

    [TestMethod]
    public void Write_Repetition_ComesBackEqual()
    {
        AssertRoundTrip(static run =>
        {
            CommonTimeNode node = run.Main.AddEffect(run.AddShape(), s_spin, EffectTrigger.OnClick).Node.Timing;
            node.RepeatCount = RepeatCount.FromCount(2.5);
            node.AutoReverse = true;
            node.Accelerate = Ratio.FromPercent(20);
            node.Decelerate = Ratio.FromPercent(30);
            node.Restart = TimeNodeRestart.WhenNotActive;
            node.RepeatDuration = TimeValue.FromMilliseconds(7000);
        });
    }

    [TestMethod]
    public void Write_TextByWord_ComesBackEqual()
    {
        AssertRoundTrip(static run => run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.OnClick).TextIteration = new TextIteration(IterationUnit.Word, false, TimeValue.FromMilliseconds(120)));
    }

    [TestMethod]
    public void Write_MediaCommands_ComeBackEqual()
    {
        AssertRoundTrip(static run =>
        {
            AutoShape shape = run.AddShape();
            foreach ((int preset, string command) in new[] { (1, "playFrom(0.0)"), (2, "togglePause"), (3, "stop") })
            {
                SequenceTimeNode main = CanonicalNodes.MainSequence(run.Slide.GetOrCreateTiming());
                CanonicalNodes.InsertClickGroup(main, main.Children.Count, CanonicalNodes.MediaCall(shape.Id, preset, command, TimeValue.FromMilliseconds(1)));
            }
        });
    }

    // ---- what is written ----

    [TestMethod]
    public void Write_Effect_IsTheMarkupOfLibreOffice()
    {
        using var run = new SmilRun();
        AutoShape shape = run.AddShape();
        _ = run.Main.AddEffect(shape, s_fade, EffectTrigger.OnClick);
        XElement root = run.Write().Elements(SmilRun.Anim + "par").Single();
        Assert.AreEqual("timing-root", root.Attribute(SmilRun.PresentationNs + "node-type")!.Value);
        XElement main = root.Elements(SmilRun.Anim + "seq").Single();
        Assert.AreEqual("main-sequence", main.Attribute(SmilRun.PresentationNs + "node-type")!.Value);
        Assert.AreEqual("next", main.Elements().Single().Attribute(SmilRun.Smil + "begin")!.Value);
        XElement effect = main.Descendants().Single(static e => e.Attribute(SmilRun.PresentationNs + "preset-id") is not null);
        Assert.AreEqual("on-click entrance ooo-entrance-fade-in", ValuesOf(effect, SmilRun.PresentationNs, "node-type", "preset-class", "preset-id"));
        XElement filter = effect.Elements(SmilRun.Anim + "transitionFilter").Single();
        Assert.AreEqual("0.5s id1 fade crossfade", ValuesOf(filter, SmilRun.Smil, "dur", "targetElement", "type", "subtype"));
        Assert.AreEqual("id1", run.Writer.FindId(shape));
        Assert.IsNull(run.Writer.FindId(run.Slide));
    }

    [TestMethod]
    public void ForSlide_SlideWithoutAnimation_WritesNothing()
    {
        using var run = new SmilRun();
        _ = run.AddShape();
        Assert.IsEmpty(run.Write().Elements(SmilRun.Anim + "par"));
        _ = run.Slide.GetOrCreateTiming();
        Assert.IsEmpty(run.Write().Elements(SmilRun.Anim + "par"));
    }

    [TestMethod]
    public void Write_Twice_IsTheSame()
    {
        static string Page()
        {
            using var run = new SmilRun();
            _ = run.Main.AddEffect(run.AddShape(), s_appear, EffectTrigger.OnClick).TextBuild!;
            return run.Write().ToString();
        }

        Assert.AreEqual(Page(), Page());
    }

    // ---- what SMIL does not have ----

    [TestMethod]
    public void Write_SpeedAndFilterOfTime_AreApproximatedAndReported()
    {
        using var run = new SmilRun();
        AnimationEffect effect = run.Main.AddEffect(run.AddShape(), s_spin, EffectTrigger.OnClick);
        CommonTimeNode behavior = effect.Node.Timing.Behaviors[0].Timing;
        behavior.Duration = TimeValue.FromMilliseconds(2000);
        behavior.Speed = Ratio.FromPercent(200);
        behavior.TimeFilter = "0,0; .5,1; 1,1";
        XElement transform = run.Write().Descendants(SmilRun.Anim + "animateTransform").Single();
        Assert.AreEqual("1s", transform.Attribute(SmilRun.Smil + "dur")!.Value, "twice as fast takes half the time");
        Assert.AreEqual("PS2354 PS2354", string.Join(' ', run.Codes));
        Assert.AreEqual("animation.speed animation.time-filter", string.Join(' ', run.Profile.GetOmissions().Select(static loss => loss.Feature)));
    }

    [TestMethod]
    public void Write_IterationByShareFromTheEnd_IsATimeAndReported()
    {
        using var run = new SmilRun();
        run.Main.AddEffect(run.AddShape(), s_fade, EffectTrigger.OnClick).TextIteration = new TextIteration(IterationUnit.Letter, true, Ratio.FromPercent(10));
        XElement iterate = run.Write().Descendants(SmilRun.Anim + "iterate").Single();
        Assert.AreEqual("PT0.05S", iterate.Attribute(SmilRun.Anim + "iterate-interval")!.Value, "10% of half a second");
        Assert.AreEqual("PS2354", string.Join(' ', run.Codes));
    }

    // ---- transitions ----

    [TestMethod]
    public void Map_EveryExactRow_ComesBack()
    {
        using var run = new SmilRun();
        var writer = new OdfTransitionWriter(run.Profile, run.Scope);
        foreach (SlideTransitionRow row in SlideTransitionTable.Rows.Where(static row => !row.IsApproximated))
        {
            SlideTransition transition = run.Slide.GetOrCreateTransition();
            transition.Set(row.Kind, row.Options);
            transition.Speed = TransitionSpeed.Slow;
            transition.AdvanceAfter = TimeSpan.FromSeconds(3.5);
            string properties = string.Join(' ', writer.Map(transition).Properties.Select(static p => (p.Namespace == PowerSharp.Formats.Odf.Xml.OdfNamespace.Smil ? "smil:" : "presentation:") + p.LocalName + "=\"" + p.Value + "\""));
            (Slide back, OdfReadRun read) = SmilRun.Read(string.Empty, properties);
            using (read)
            {
                Assert.AreEqual((row.Kind, row.Options, TransitionSpeed.Slow, 3.5), (back.Transition!.Kind, back.Transition.Options, back.Transition.Speed, back.Transition.AdvanceAfter!.Value.TotalSeconds), properties);
            }
        }

        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Map_WithoutTheExtension_WritesNoSubtypeOfLibreOffice()
    {
        using var run = new SmilRun(OdfExtensions.None);
        var writer = new OdfTransitionWriter(run.Profile, run.Scope);
        SlideTransition transition = run.Slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Comb, new OrientationOptions(TransitionOrientation.Horizontal));
        Assert.AreEqual("fast pushWipe fromRight", string.Join(' ', writer.Map(transition).Properties.Select(static p => p.Value)));
        Assert.AreEqual("PS2355", string.Join(' ', run.Codes));
    }

    [TestMethod]
    public void Map_CutAndNoTransition_WriteNothing()
    {
        using var run = new SmilRun();
        var writer = new OdfTransitionWriter(run.Profile, run.Scope);
        Assert.AreSame(OdfSlideTransition.None, writer.Map(null));
        SlideTransition transition = run.Slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Cut, new ThroughBlackOptions(false));
        Assert.AreSame(OdfSlideTransition.None, writer.Map(transition));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Map_ExactDurationAndEndOfSound_AreInTheTimingTree()
    {
        using var run = new SmilRun();
        SlideTransition transition = run.Slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        transition.Duration = TimeSpan.FromMilliseconds(1250);
        transition.Sound = new StopPreviousSound();
        SmilPageTransition page = new OdfTransitionWriter(run.Profile, run.Scope).Map(transition).Page!;
        XElement written = run.Write(page);
        Assert.AreEqual("id1", written.Attribute(XNamespace.Xml + "id")!.Value);
        XElement group = written.Element(SmilRun.Anim + "par")!.Element(SmilRun.Anim + "par")!;
        Assert.AreEqual("id1.begin", group.Attribute(SmilRun.Smil + "begin")!.Value);
        (Slide back, OdfReadRun read) = SmilRun.Read(written.Element(SmilRun.Anim + "par")!.ToString().Replace("id1", "page", StringComparison.Ordinal));
        using (read)
        {
            Assert.AreEqual((TransitionKind.Push, 1.25), (back.Transition!.Kind, back.Transition.Duration!.Value.TotalSeconds));
            Assert.IsInstanceOfType<StopPreviousSound>(back.Transition.Sound);
        }
    }

    [TestMethod]
    public void Map_LoopedSoundAndNoClick_AreReported()
    {
        using var run = new SmilRun();
        SlideTransition transition = run.Slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Wipe);
        transition.AdvanceOnClick = false;
        transition.Sound = new StartTransitionSound(run.Presentation.Media.Add(SmilRun.Wav(), "audio/wav").Data, "bell.wav", Loop: true);
        AutomaticStyleProperty sound = new OdfTransitionWriter(run.Profile, run.Scope, static (_, name) => "Media/" + name).Map(transition).Properties.Single(static p => p.IsElement);
        Assert.AreEqual("Media/bell.wav", sound.Element!.GetAttribute(PowerSharp.Formats.Odf.Xml.OdfNamespace.Xlink, "href"));
        Assert.AreEqual("PS2355 PS2355", string.Join(' ', run.Codes));
    }
}
