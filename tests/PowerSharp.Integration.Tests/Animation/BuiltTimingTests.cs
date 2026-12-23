// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Integration.Tests.Animation;

/// <summary>A timing that is built through the public model alone is valid markup and comes back equal (T20.01.02).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-ANI-003")]
[Requirement("FR-ANI-003")]
[Requirement("FR-ANI-073")]
[Requirement("SR-ANI-018")]
public sealed class BuiltTimingTests
{
    private static readonly string[] s_skipped = ["Parent", "Presentation", "Preserved", "HasPreserved", "Behaviors"];

    [TestMethod]
    public void ATimingWithEveryKind_IsValid_AndComesBackEqual()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        MediaAsset sound = presentation.Media.Add(CreateWave());
        Build(slide, sound);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        XElement timing = Read(output);
        Assert.AreEqual(string.Empty, string.Join('\n', TimingSchema.Validate(timing)));
        string[] kinds = ["par", "seq", "excl", "anim", "animClr", "animEffect", "animMotion", "animRot", "animScale", "cmd", "set", "audio", "video", "iterate", "endSync", "rtn", "tn", "bldP", "bldDgm", "bldOleChart", "bldAsOne", "bldChart", "tmpl"];
        CollectionAssert.IsSubsetOf(kinds, timing.Descendants().Select(static element => element.Name.LocalName).ToArray());

        output.Position = 0;
        using var again = Presentation.Load(output);
        string expected = Describe(slide.Timing!);
        Assert.IsGreaterThan(4000, expected.Length);
        Assert.AreEqual(expected, Describe(again.Slides[0].Timing!));
    }

    // A sub node is written without an ID unless a condition names it, in the tree as well as in the template of a build.
    [TestMethod]
    public void ASubNodeThatAConditionNames_KeepsItsId()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        MediaAsset sound = presentation.Media.Add(CreateWave());
        uint id = slide.Shapes.Shapes[0].Id;
        SlideTiming timing = slide.GetOrCreateTiming();
        ParallelTimeNode inTree = AddWithSound();
        ParallelTimeNode inTemplate = AddWithSound();
        uint treeSound = inTree.Timing.SubNodes[0].Timing.Id;
        uint templateSound = inTemplate.Timing.SubNodes[0].Timing.Id;
        Assert.IsTrue(timing.Root.Timing.Children.Remove(inTemplate));
        var text = new ParagraphBuild(id) { Build = ParagraphBuildKind.Paragraph };
        text.Templates.Add(new ParagraphBuildTemplate(inTemplate, 1));
        timing.Builds.Add(text);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        output.Position = 0;
        using var again = Presentation.Load(output);
        SlideTiming loaded = again.Slides[0].Timing!;

        TimeNode effect = loaded.Root.Timing.Children.Single();
        Assert.AreEqual(new TimeNodeReference(treeSound), effect.Timing.EndConditions[0].Target);
        Assert.AreSame(effect.Timing.SubNodes[0], loaded.FindNode(treeSound));
        Assert.AreNotEqual(treeSound, effect.Timing.SubNodes[1].Timing.Id);
        TimeNode template = ((ParagraphBuild)loaded.Builds[0]).Templates[0].Effect;
        Assert.AreEqual(new TimeNodeReference(templateSound), template.Timing.EndConditions[0].Target);
        Assert.AreEqual(templateSound, template.Timing.SubNodes[0].Timing.Id);

        ParallelTimeNode AddWithSound()
        {
            var effect = new ParallelTimeNode();
            timing.Root.Timing.Children.Add(effect);
            effect.Timing.SubNodes.Add(new MediaTimeNode(MediaNodeKind.Audio) { Target = new SoundTarget(sound.Data, "tone.wav") });
            effect.Timing.SubNodes.Add(new SetBehavior { Target = new ShapeTarget(id) });
            effect.Timing.EndConditions.Add(new TimeCondition(TriggerEvent.End, target: new TimeNodeReference(effect.Timing.SubNodes[0].Timing.Id)));
            return effect;
        }
    }

    private static void Build(Slide slide, MediaAsset sound)
    {
        uint id = slide.Shapes.Shapes[0].Id;
        var shape = new ShapeTarget(id);
        SlideTiming timing = slide.GetOrCreateTiming();
        var main = new SequenceTimeNode { Concurrent = true, PreviousAction = PreviousAction.SkipTimed, NextAction = NextAction.Seek };
        main.Timing.NodeType = TimeNodeType.MainSequence;
        main.Timing.Duration = TimeValue.Indefinite;
        main.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious, TimeValue.Zero, ElementReference.ForSlide()));
        main.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, ElementReference.ForSlide()));
        timing.Root.Timing.Children.Add(main);

        var effect = new ParallelTimeNode();
        main.Timing.Children.Add(effect);
        CommonTimeNode common = effect.Timing;
        (common.PresetId, common.PresetClass, common.PresetSubtype, common.GroupId, common.NodeType) = (10, EffectClass.Entrance, 0, 0, TimeNodeType.ClickEffect);
        (common.Duration, common.RepeatCount, common.Speed, common.Accelerate, common.Decelerate) = (TimeValue.FromMilliseconds(500), RepeatCount.FromCount(2.5), Ratio.FromPercent(50), Ratio.FromPercent(20), Ratio.FromPercent(30));
        (common.AutoReverse, common.Restart, common.Fill, common.TimeFilter) = (true, TimeNodeRestart.WhenNotActive, TimeNodeFill.Hold, "0,0; 1,1");
        foreach (TriggerEvent trigger in Enum.GetValues<TriggerEvent>().Where(static value => value is not (TriggerEvent.Unknown or TriggerEvent.OnMediaBookmark)))
        {
            common.StartConditions.Add(new TimeCondition(trigger, TimeValue.FromMilliseconds(5), ElementReference.ForShape(id)));
        }

        common.StartConditions.Add(new TimeCondition(delay: TimeValue.Indefinite));
        common.EndConditions.Add(new TimeCondition(TriggerEvent.End, target: new TimeNodeReference(main.Timing.Id)));
        common.EndConditions.Add(new TimeCondition(target: ElementReference.ForInk(id)));
        common.EndSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));
        common.Iterate = new TextIteration(IterationUnit.Word, true, TimeValue.FromMilliseconds(40));

        AnimateBehavior animate = common.Behaviors.AddAnimate(new ShapeTarget(id, new ParagraphRangeSubTarget(0, 1)));
        (animate.CalcMode, animate.ValueType, animate.Additive) = (AnimateCalcMode.Linear, AnimateValueType.Number, BehaviorAdditive.Base);
        animate.AttributeNames.Add(AnimatedAttribute.PptX);
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.Start, new StringVariant("#ppt_x")));
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.FromFraction(0.25), new BoolVariant(true)));
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.FromFraction(0.5), new FloatVariant(0.1f), "$*2"));
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.FromFraction(0.75), new IntVariant(-3)));
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.End, new ColorVariant(ColorSpec.FromSrgb(1, 2, 3))));
        AnimateColorBehavior color = common.Behaviors.AddColor(new ShapeTarget(id, new BackgroundSubTarget()));
        (color.ColorSpace, color.Direction) = (ColorAnimationSpace.Hsl, ColorAnimationDirection.CounterClockwise);
        (color.ByOffset, color.FromColor, color.ToColor) = (new HslOffset(Angle.Quarter, Ratio.Zero, Ratio.FromPercent(-10)), ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSrgb(4, 5, 6));
        AnimateEffectBehavior filter = common.Behaviors.AddEffect(new ShapeTarget(id, new CharacterRangeSubTarget(1, 3)));
        (filter.Transition, filter.Filter, filter.Progress) = (FilterTransition.In, FilterSpec.Create(FilterKind.Fade), new FloatVariant(0.5f));
        AnimateMotionBehavior motion = common.Behaviors.AddMotion(new ShapeTarget(id, new SubShapeSubTarget(9)));
        (motion.Origin, motion.Path, motion.PathEditMode, motion.PointTypes) = (MotionOrigin.Layout, MotionPath.Parse("M 0 0 L 0.25 0 E"), MotionPathEditMode.Relative, "AA");
        motion.RotationCenter = new SlidePoint(0.125, 0);
        common.Behaviors.AddRotation(new ShapeTarget(id, new OleChartSubTarget(OleChartElementKind.Series, 1))).By = Angle.Half;
        common.Behaviors.AddScale(new ShapeTarget(id, new ChartElementSubTarget(0, null, ChartBuildStep.Series))).To = new ScalePoint(Ratio.FromPercent(150), Ratio.FromPercent(50));
        CommandBehavior command = common.Behaviors.AddCommand(new ShapeTarget(id, new DiagramElementSubTarget(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), DiagramBuildStep.Background)));
        (command.Kind, command.Command) = (CommandKind.Call, MediaCommand.TogglePause.ToString());
        common.Behaviors.AddSet(shape).ToValue = new StringVariant("visible");
        common.SubNodes.Add(new MediaTimeNode(MediaNodeKind.Audio) { IsNarration = false, Volume = Ratio.FromPercent(80), Target = new SoundTarget(sound.Data, "tone.wav") });

        var exclusive = new ExclusiveTimeNode();
        exclusive.Timing.Iterate = new TextIteration(IterationUnit.Letter, false, Ratio.FromPercent(10));
        main.Timing.Children.Add(exclusive);
        timing.Root.Timing.Children.Add(new MediaTimeNode(MediaNodeKind.Video) { FullScreen = true, Mute = true, NumberOfSlides = 3, ShowWhenStopped = false, Target = new InkTarget(id) });

        var text = new ParagraphBuild(id) { Build = ParagraphBuildKind.Paragraph, Level = 2, AnimateBackground = true, AutoUpdateBackground = false, Reverse = true, AutoAdvance = TimeValue.FromMilliseconds(100), UiExpand = true };
        text.Templates.Add(new ParagraphBuildTemplate(new ParallelTimeNode(), 1));
        timing.Builds.Add(text);
        timing.Builds.Add(new LegacyDiagramBuild(id, 1) { Build = LegacyDiagramBuildKind.BreadthByLevel });
        timing.Builds.Add(new OleChartBuild(id, 2) { Build = OleChartBuildKind.SeriesElement, AnimateBackground = false });
        timing.Builds.Add(new GraphicBuild(id, 3));
        timing.Builds.Add(new GraphicBuild(id, 4) { Chart = new ChartBuildProperties(ChartBuildKind.Category, false) });
        timing.Builds.Add(new GraphicBuild(id, 5) { Diagram = new DiagramBuildProperties(DiagramBuildKind.LevelOne, true) });
    }

    private static XElement Read(MemoryStream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        using Stream part = zip.GetEntry("ppt/slides/slide1.xml")!.Open();
        XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
        return XDocument.Load(part).Descendants(p + "timing").Single();
    }

    // Every public property of the model, down to its values.
    private static string Describe(object value)
    {
        var text = new StringBuilder();
        Describe(value, 0, text);
        return text.ToString();
    }

    private static void Describe(object? value, int depth, StringBuilder text)
    {
        if (value is not (ModelNode or ModelCollection<TimeNode> or ModelCollection<BuildEntry> or ModelCollection<ParagraphBuildTemplate>))
        {
            _ = text.Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append('\n');
            return;
        }

        _ = text.Append(value.GetType().Name).Append('\n');
        foreach (PropertyInfo property in value.GetType().GetProperties().Where(static property => property.GetIndexParameters().Length == 0 && !s_skipped.Contains(property.Name)))
        {
            // The file has no ID for a sub node that no condition names, as in PowerPoint; it gets another one when it is loaded.
            if (property.Name == nameof(CommonTimeNode.Id) && value is CommonTimeNode { Parent: TimeNode { Parent: TimeNode owner } node } && owner.Timing.SubNodes.Contains(node))
            {
                continue;
            }

            _ = text.Append(' ', depth + 1).Append(property.Name).Append(": ");
            Describe(property.GetValue(value), depth + 1, text);
        }

        foreach (object item in value as IEnumerable ?? Array.Empty<object>())
        {
            _ = text.Append(' ', depth + 1).Append("- ");
            Describe(item, depth + 1, text);
        }
    }

    private static byte[] CreateWave()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(44);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((short)1);
        writer.Write((short)8);
        writer.Write("data"u8);
        writer.Write(8);
        writer.Write(new byte[8]);
        writer.Flush();
        return stream.ToArray();
    }
}
