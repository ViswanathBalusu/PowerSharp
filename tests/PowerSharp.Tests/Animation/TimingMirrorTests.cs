// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Animation.Timeline;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Animation;

/// <summary>The animations of a mirrored slide (T20.13.07).</summary>
[TestClass]
[Requirement("FR-ANI-237")]
public sealed partial class TimingMirrorTests
{
    // One shape with its center in the center of the slide, so that the mirrored slide has it at the same place.
    // It has a fill, because the effects of a shape that shows nothing end as they begin.
    private const string Centered = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"4876800\" y=\"2743200\"/><a:ext cx=\"2438400\" cy=\"1371600\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"336699\"/></a:solidFill></p:spPr></p:sp>";

    // The number of a direction has a bit for each side: 1 top, 2 right, 4 bottom, 8 left. Wheels count their spokes, and a zoom from the bottom has no counterpart.
    private static readonly EffectSubtype[] s_noSides = [EffectSubtype.Wheel1, EffectSubtype.Wheel2, EffectSubtype.Wheel3, EffectSubtype.Wheel4, EffectSubtype.Wheel8, EffectSubtype.InBottom, EffectSubtype.OutBottom];

    public static IEnumerable<object[]> Presets => EffectPresets.All.Where(static preset => preset.Template is not null && preset.Key.Class is EffectClass.Entrance or EffectClass.Exit)
        .SelectMany(static preset => preset.Subtypes.Where(static subtype => subtype.HasTemplate).Select(subtype => new object[] { preset.Key.Class, preset.Key.PresetId, subtype.Id }));

    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void AnEffectOfTheCatalog_GetsTheOtherDirection_AndBack(EffectClass effectClass, int preset, int subtype)
    {
        var key = new EffectPresetKey(effectClass, preset, subtype);
        EffectSubtypeInfo info = EffectPresets.Find(effectClass, preset)!.FindSubtype(subtype)!;
        foreach (MirrorAxis axis in Enum.GetValues<MirrorAxis>())
        {
            using Presentation presentation = Load(key);
            Slide slide = presentation.Slides[0];
            string before = Tail(presentation);
            List<SlidePoint> offsets = Offsets(slide);
            slide.Timing!.Mirror(axis);

            AnimationEffect effect = slide.Timing.MainSequence.Effects[0];
            int expected = Array.IndexOf(s_noSides, info.Name) >= 0 || effectClass == EffectClass.Emphasis ? subtype : MirrorSides(subtype, axis);
            Assert.AreEqual(expected, effect.Node.Timing.PresetSubtype, axis.ToString());

            // The mirrored effect is the one that the catalog makes for the other direction, but for the path of a preset without a direction.
            string mirrored = Tail(presentation);
            bool hasPath = before.Contains("<p:animMotion", StringComparison.Ordinal);
            if (!hasPath)
            {
                using Presentation other = Load(key with { Subtype = expected });
                Assert.AreEqual(Tail(other), mirrored, axis.ToString());
                Assert.AreEqual(expected == subtype, before == mirrored, axis.ToString());
            }

            // What the effect does is the mirror image of what it did, unless it has a side of its own that nobody chose.
            if (expected != subtype || hasPath)
            {
                List<SlidePoint> now = Offsets(slide);
                for (int i = 0; i < offsets.Count; i++)
                {
                    Assert.AreEqual(axis == MirrorAxis.Horizontal ? -offsets[i].X : offsets[i].X, now[i].X, 1e-9, axis + " " + i);
                    Assert.AreEqual(axis == MirrorAxis.Vertical ? -offsets[i].Y : offsets[i].Y, now[i].Y, 1e-9, axis + " " + i);
                }
            }

            slide.Timing.Mirror(axis);
            Assert.AreEqual(before, Tail(presentation), axis.ToString());
        }
    }

    // Every filter that names a side names the other one afterwards.
    [TestMethod]
    [DataRow(EffectType.Wipe, EffectSubtype.Left, MirrorAxis.Horizontal, "wipe(left)", "wipe(right)")]
    [DataRow(EffectType.Wipe, EffectSubtype.Top, MirrorAxis.Vertical, "wipe(up)", "wipe(down)")]
    [DataRow(EffectType.Wipe, EffectSubtype.Top, MirrorAxis.Horizontal, "wipe(up)", "wipe(up)")]
    [DataRow(EffectType.Strips, EffectSubtype.DownLeft, MirrorAxis.Horizontal, "strips(downLeft)", "strips(downRight)")]
    [DataRow(EffectType.Strips, EffectSubtype.DownLeft, MirrorAxis.Vertical, "strips(downLeft)", "strips(upLeft)")]
    [DataRow(EffectType.Peek, EffectSubtype.Left, MirrorAxis.Horizontal, "wipe(right)", "wipe(left)")]
    [DataRow(EffectType.Split, EffectSubtype.VerticalIn, MirrorAxis.Horizontal, "barn(inVertical)", "barn(inVertical)")]
    public void AFilter_GetsTheOtherSide(EffectType type, EffectSubtype subtype, MirrorAxis axis, string before, string after)
    {
        using Presentation presentation = Load(EffectPresets.Resolve(type, subtype, EffectClass.Entrance));
        SlideTiming timing = presentation.Slides[0].Timing!;

        Assert.AreEqual(before, FilterOf(timing));
        timing.Mirror(axis);
        Assert.AreEqual(after, FilterOf(timing));
    }

    [TestMethod]
    public void EveryMotionPathOfTheCatalog_IsMirrored_AndBack()
    {
        foreach (EffectPreset preset in EffectPresets.All.Where(static preset => preset.Key.Class == EffectClass.MotionPath && preset.Template is not null))
        {
            foreach (MirrorAxis axis in Enum.GetValues<MirrorAxis>())
            {
                using Presentation presentation = Load(preset.Key);
                SlideTiming timing = presentation.Slides[0].Timing!;
                string before = Tail(presentation);
                MotionPath path = PathOf(timing);
                timing.Mirror(axis);

                MotionPath mirrored = PathOf(timing);
                Assert.AreEqual(path.PointCount, mirrored.PointCount);
                foreach ((SlidePoint old, SlidePoint now) in path.Segments.SelectMany(static segment => segment.Points).Zip(mirrored.Segments.SelectMany(static segment => segment.Points)))
                {
                    Assert.AreEqual(axis == MirrorAxis.Horizontal ? (0 - old.X, old.Y) : (old.X, 0 - old.Y), (now.X, now.Y), preset.Name);
                }

                timing.Mirror(axis);
                Assert.AreEqual(before, Tail(presentation), preset.Name + " " + axis);
            }
        }
    }

    // The table names two paths of the catalog as mirror images; the points of the two say so too, up to the rounding of the application to three decimals.
    [TestMethod]
    public void APathOfTheCatalog_GetsTheNumberOfItsMirrorImage()
    {
        int swapped = 0;
        foreach (EffectPreset preset in EffectPresets.All.Where(static preset => preset.Key.Class == EffectClass.MotionPath && preset.Template is not null))
        {
            foreach (MirrorAxis axis in Enum.GetValues<MirrorAxis>())
            {
                int other = EffectPresets.MirrorOf(EffectClass.MotionPath, preset.Key.PresetId, axis);
                if (other == preset.Key.PresetId)
                {
                    continue;
                }

                swapped++;
                Assert.AreEqual(preset.Key.PresetId, EffectPresets.MirrorOf(EffectClass.MotionPath, other, axis));
                SlidePoint[] mirrored = [.. DefaultPathOf(preset).Mirror(axis).Segments.SelectMany(static segment => segment.Points)];
                SlidePoint[] wanted = [.. DefaultPathOf(EffectPresets.Find(EffectClass.MotionPath, other)!).Segments.SelectMany(static segment => segment.Points)];
                Assert.HasCount(wanted.Length, mirrored);
                for (int i = 0; i < wanted.Length; i++)
                {
                    Assert.AreEqual(wanted[i].X, mirrored[i].X, 0.0035, preset.Name);
                    Assert.AreEqual(wanted[i].Y, mirrored[i].Y, 0.0035, preset.Name);
                }
            }
        }

        Assert.AreEqual(22, swapped);
    }

    [TestMethod]
    [DataRow("M 0 0 L 0.25 0 E", "M 0 0 L -0.25 0 E")]
    [DataRow("M -0.46736 0.92887  C -0.37517 0.88508  -0.02552 0.75279  0.0000 0.0000", "M 0.46736 0.92887  C 0.37517 0.88508  0.02552 0.75279  0.0000 0.0000")]
    [DataRow("m 0 0 l 1E-3 2e-2 z", "m 0 0 l -1E-3 2e-2 z")]
    [DataRow("M0,0L.5,-.5Z", "M0,0L-.5,-.5Z")]
    [DataRow("M 0 0 L +0.25 0", "M 0 0 L -0.25 0")]
    public void APath_KeepsTheFormOfItsText(string text, string expected)
    {
        var path = MotionPath.Parse(text);
        MotionPath mirrored = path.Mirror(MirrorAxis.Horizontal);

        Assert.AreEqual(expected, mirrored.ToString());
        Assert.AreEqual(MotionPath.Parse(expected), mirrored);
        Assert.AreSame(path, mirrored.Mirror(MirrorAxis.Horizontal));
        Assert.AreEqual(path, mirrored.Mirror(MirrorAxis.Vertical).Mirror(MirrorAxis.Horizontal).Mirror(MirrorAxis.Vertical));
    }

    [TestMethod]
    public void APathWithoutSpacesBetweenItsCommands_KeepsItsForm()
    {
        var path = MotionPath.Parse("M0 0L+0.1 -0.2L-0.3,-0.4");
        MotionPath mirrored = path.Mirror(MirrorAxis.Vertical);

        Assert.AreEqual("M0 0L+0.1 0.2L-0.3,0.4", mirrored.ToString());
        Assert.AreEqual(new SlidePoint(0.1, 0.2), mirrored.Segments[1].Points[0]);
        Assert.AreEqual(new SlidePoint(-0.3, 0.4), mirrored.Segments[2].Points[0]);
        Assert.AreEqual(mirrored, MotionPath.Parse(mirrored.ToString()));
        Assert.AreEqual("M0 0L+0.1 -0.2L-0.3,-0.4", mirrored.Mirror(MirrorAxis.Vertical).ToString());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => path.Mirror((MirrorAxis)2));
    }

    [TestMethod]
    public void PointsAndTheTurnOfAMotion_AreMirrored()
    {
        const string Motion = "<p:animMotion origin=\"layout\" path=\"M 0 0 L 0.25 0.1 E\" pathEditMode=\"relative\" rAng=\"600000\"><p:cBhvr><p:cTn id=\"5\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr><p:by x=\"10000\" y=\"20000\"/><p:from x=\"0\" y=\"5000\"/><p:to x=\"-30000\" y=\"40000\"/><p:rCtr x=\"12500\" y=\"0\"/></p:animMotion>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingFixtures.Timing(Motion), shapes: Centered));
        SlideTiming timing = presentation.Slides[0].Timing!;
        string before = Tail(presentation);
        timing.Mirror(MirrorAxis.Horizontal);

        var motion = (AnimateMotionBehavior)timing.FindNode(5)!;
        Assert.AreEqual((new SlidePoint(-0.1, 0.2), new SlidePoint(0, 0.05), new SlidePoint(0.3, 0.4), new SlidePoint(-0.125, 0)), (motion.ByPoint!.Value, motion.FromPoint!.Value, motion.ToPoint!.Value, motion.RotationCenter!.Value));
        Assert.AreEqual(-10, motion.PathRotation!.Value.Degrees, 1e-9);
        Assert.AreEqual("M 0 0 L -0.25 0.1 E", motion.Path!.ToString());
        timing.Mirror(MirrorAxis.Horizontal);
        Assert.AreEqual(before, Tail(presentation));
    }

    [TestMethod]
    public void AnEffectWithOtherValues_KeepsThemAndItsDirection()
    {
        using Presentation presentation = Load(EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Left, EffectClass.Entrance));
        SlideTiming timing = presentation.Slides[0].Timing!;
        AnimateBehavior behavior = timing.MainSequence.Effects[0].Node.Timing.Behaviors.OfType<AnimateBehavior>().First();
        behavior.Keyframes.Replace(0, behavior.Keyframes[0] with { Value = new StringVariant("0-#ppt_w") });
        string before = Tail(presentation);
        timing.Mirror(MirrorAxis.Horizontal);

        Assert.AreEqual(before, Tail(presentation));
    }

    [TestMethod]
    public void TheEffectOfATemplate_IsMirroredToo()
    {
        const string Template = "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\" build=\"p\"><p:tmplLst><p:tmpl lvl=\"1\"><p:tnLst><p:par><p:cTn presetID=\"22\" presetClass=\"entr\" presetSubtype=\"8\" fill=\"hold\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
            + "<p:set><p:cBhvr><p:cTn dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set>"
            + "<p:animEffect transition=\"in\" filter=\"wipe(left)\"><p:cBhvr><p:cTn dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr></p:animEffect></p:childTnLst></p:cTn></p:par></p:tnLst></p:tmpl></p:tmplLst></p:bldP></p:bldLst>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingFixtures.Timing(TimingFixtures.Effect(5), Template).Replace("></p:spTgt>", "/>", StringComparison.Ordinal), shapes: Centered));
        string before = Tail(presentation);
        presentation.Slides[0].Timing!.Mirror(MirrorAxis.Horizontal);

        Assert.AreEqual(before.Replace("wipe(left)", "wipe(right)", StringComparison.Ordinal).Replace("presetSubtype=\"8\"", "presetSubtype=\"2\"", StringComparison.Ordinal), Tail(presentation));
        presentation.Slides[0].Timing!.Mirror(MirrorAxis.Horizontal);
        Assert.AreEqual(before, Tail(presentation));
    }

    // Every kind with every option: the words of its options change places, and nothing else does.
    [TestMethod]
    public void EveryTransition_GetsTheOtherDirection_AndBack()
    {
        int changed = 0;
        foreach ((string xml, TransitionKind kind, TransitionOptions options) in TransitionCases.Ecma().Concat(TransitionCases.PowerPoint2010()))
        {
            foreach (MirrorAxis axis in Enum.GetValues<MirrorAxis>())
            {
                TransitionOptions mirrored = options.Mirror(axis);
                string expected = Words().Replace(options.ToString(), match => MirrorWord(match.Value, axis));
                if (kind == TransitionKind.Unknown || options is PresetTransitionOptions)
                {
                    continue;
                }

                Assert.AreEqual(expected, mirrored.ToString(), xml);
                Assert.AreEqual(options, mirrored.Mirror(axis), xml);
                changed += mirrored == options ? 0 : 1;
            }
        }

        Assert.IsGreaterThan(60, changed);
        Assert.AreEqual(new PresetTransitionOptions(true, false), new PresetTransitionOptions(false, false).Mirror(MirrorAxis.Horizontal));
        Assert.AreEqual(new PresetTransitionOptions(true, false), new PresetTransitionOptions(true, true).Mirror(MirrorAxis.Vertical));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NoTransitionOptions().Mirror((MirrorAxis)5));
    }

    [TestMethod]
    [DataRow("<p:transition spd=\"slow\"><p:push/></p:transition>", "<p:push dir=\"r\"/>")]
    [DataRow("<p:transition><p:cover dir=\"ld\"/></p:transition>", "<p:cover dir=\"rd\"/>")]
    public void TheTransitionOfThePage_IsMirroredWithItsTiming(string transition, string expected)
    {
        string timing = TimingFixtures.Timing(TimingFixtures.Effect(5));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(transition + timing, shapes: Centered));
        string before = Tail(presentation);
        presentation.Slides[0].Timing!.Mirror(MirrorAxis.Horizontal);

        Assert.Contains(expected, Tail(presentation));
        presentation.Slides[0].Timing!.Mirror(MirrorAxis.Horizontal);
        Assert.AreEqual(before, Tail(presentation));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides[0].Timing!.Mirror((MirrorAxis)7));
    }

    // A deck of a file with one effect that the library made.
    private static Presentation Load(EffectPresetKey key)
    {
        using Presentation made = AnimationDeck.Load(AnimationDeck.Build(string.Empty, shapes: Centered));
        Slide slide = made.Slides[0];
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.Shapes[0], key, EffectTrigger.OnClick);
        return AnimationDeck.Load(AnimationDeck.Save(made));
    }

    private static string Tail(Presentation presentation)
    {
        return AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
    }

    private static string FilterOf(SlideTiming timing)
    {
        return timing.MainSequence.Effects[0].Node.Timing.Behaviors.OfType<AnimateEffectBehavior>().Single().Filter!.ToString();
    }

    private static MotionPath PathOf(SlideTiming timing)
    {
        return timing.MainSequence.Effects[0].Node.Timing.Behaviors.OfType<AnimateMotionBehavior>().Single().Path!;
    }

    private static MotionPath DefaultPathOf(EffectPreset preset)
    {
        return MotionPath.Parse(preset.Template!.Path!);
    }

    private static List<SlidePoint> Offsets(Slide slide)
    {
        var timeline = SlideTimeline.Compile(slide);
        return [.. Enumerable.Range(0, 11).Select(i => timeline.At(1, 50 * i).Offset)];
    }

    private static int MirrorSides(int subtype, MirrorAxis axis)
    {
        (int first, int second) = axis == MirrorAxis.Horizontal ? (2, 8) : (1, 4);
        return (subtype & ~(first | second)) | ((subtype & first) != 0 ? second : 0) | ((subtype & second) != 0 ? first : 0);
    }

    private static string MirrorWord(string word, MirrorAxis axis)
    {
        return axis == MirrorAxis.Horizontal
            ? word switch { "Left" => "Right", "Right" => "Left", _ => word }
            : word switch { "Up" => "Down", "Down" => "Up", _ => word };
    }

    // The sides in the values of the options, "Direction = LeftUp", but not in their names.
    [GeneratedRegex("(?<== (Left|Right)?)(Left|Right|Up|Down)(?=[A-Z ,])")]
    private static partial Regex Words();
}
