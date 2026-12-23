// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>The fields of an <c>AnimationInfoAtom</c> ([MS-PPT] 2.8.2).</summary>
internal readonly record struct LegacyAnimationAtom
{
    /// <summary>The number of bytes of the atom.</summary>
    internal const int Length = 28;

    private readonly byte[] _bytes;

    /// <summary>Initializes the fields.</summary>
    /// <param name="bytes">The content of the atom; bytes that are missing count as 0.</param>
    internal LegacyAnimationAtom(byte[] bytes)
    {
        _bytes = bytes.Length >= Length ? bytes : [.. bytes, .. new byte[Length - bytes.Length]];
    }

    /// <summary>What starts and stops with the animation. Each flag has two bits, of which the first one counts.</summary>
    [Flags]
    internal enum AtomFlags : uint
    {
        None = 0,
        Reverse = 1,
        Automatic = 1 << 2,
        Sound = 1 << 4,
        StopSound = 1 << 6,
        Play = 1 << 8,
        Synchronous = 1 << 10,
        Hide = 1 << 12,
        AnimateBackground = 1 << 14,
    }

    internal ReadOnlySpan<byte> DimColor => _bytes.AsSpan(0, 4);

    internal AtomFlags Flags => (AtomFlags)BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(4));

    internal uint SoundIdRef => BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(8));

    internal int DelayTime => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(12));

    internal short OrderId => BinaryPrimitives.ReadInt16LittleEndian(_bytes.AsSpan(16));

    internal ushort SlideCount => BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(18));

    internal byte BuildType => _bytes[20];

    internal byte Effect => _bytes[21];

    internal byte Direction => _bytes[22];

    internal byte AfterEffect => _bytes[23];

    internal byte TextUnit => _bytes[24];

    internal byte OleVerb => _bytes[25];

    internal bool Has(AtomFlags flag)
    {
        return (Flags & flag) != 0;
    }
}

/// <summary>
/// Converts the animation settings of PowerPoint 97, one <c>AnimationInfoAtom</c> for each shape, to a main sequence (FR-PPT-202, spec 22 section 6.7, T22.14.03).
/// </summary>
/// <remarks>The result is what PowerPoint makes of the same settings; docs/research/ppt-legacy-animation.md has the evidence.</remarks>
internal static class LegacyAnimationConverter
{
    private const byte NoBuild = 0;
    private const byte OneBuild = 1;
    private const byte FirstLevelBuild = 2;
    private const byte LastLevelBuild = 6;
    private const byte FirstChartBuild = 7;
    private const byte LastChartBuild = 10;
    private const int AppearPreset = 1;

    /// <summary>Converts the settings of the shapes of a page. A page without any gets no timing.</summary>
    /// <param name="context">The load.</param>
    /// <param name="page">The page, whose shapes and texts have been read.</param>
    /// <param name="shapes">The shapes, in the order of the drawing.</param>
    internal static void Convert(PptLoadContext context, SlideBase page, IReadOnlyList<AnimatedShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shapes);

        // A shape with the order -2 or the build "follow master" animates as the placeholder of the master does, which newer versions do by themselves.
        (Shape Shape, LegacyAnimationAtom Atom)[] items =
        [
            .. shapes
                .Where(static item => item.Atom is not null && item.Shape.HasId)
                .Select(static item => (item.Shape, Atom: new LegacyAnimationAtom(item.Atom!)))
                .Where(static item => item.Atom.OrderId >= 0 && (item.Atom.BuildType is >= OneBuild and <= LastChartBuild || CanPlay(item.Shape, item.Atom)))
                .OrderBy(static item => item.Atom.OrderId),
        ];
        if (items.Length == 0)
        {
            return;
        }

        var timing = SlideTiming.Create();
        PageAnimationMapper.SetTiming(page, timing);
        var steps = new Steps(context, page, timing);
        foreach ((Shape shape, LegacyAnimationAtom atom) in items)
        {
            if (atom.BuildType != NoBuild)
            {
                steps.AddEntrance(shape, atom);
            }

            if (CanPlay(shape, atom))
            {
                steps.AddPlay(shape, atom);
            }
        }

        steps.Finish(shapes);
    }

    // The flag is for media and OLE objects; other shapes have it from their click action.
    private static bool CanPlay(Shape shape, LegacyAnimationAtom atom)
    {
        return atom.Has(LegacyAnimationAtom.AtomFlags.Play) && shape is MediaFrame or OleObjectFrame;
    }

    private sealed class Steps(PptLoadContext context, SlideBase page, SlideTiming timing)
    {
        private readonly List<GroupBuilder.Entry> _entries = [];
        private readonly List<BuildEntry> _builds = [];
        private readonly List<(ParallelTimeNode Effect, AfterAnimation? After, EffectSound? Sound)> _endings = [];

        internal void AddEntrance(Shape shape, LegacyAnimationAtom atom)
        {
            if (!LegacyEffectTable.TryGet(atom.Effect, atom.Direction, out LegacyEffect effect))
            {
                DocumentReports.Report(context.Reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, 0, "animEffect");
            }

            IterationUnit? unit = atom.TextUnit switch { 1 => IterationUnit.Word, 2 => IterationUnit.Letter, _ => null };
            int duration = unit is { } known ? effect.DurationOf(known) : effect.Duration;
            EffectTrigger trigger = TriggerOf(atom);
            if (shape is ChartFrame chart && atom.BuildType is >= FirstChartBuild and <= LastChartBuild && chart.Chart.Series.Count > 0)
            {
                Flush();
                IReadOnlyList<AnimationEffect> parts = timing.MainSequence.AddEffects(
                    chart,
                    ChartBuildKind.Series + (atom.BuildType - FirstChartBuild),
                    new EffectPresetKey(EffectClass.Entrance, effect.IsInstant ? AppearPreset : effect.PresetId, effect.Subtype),
                    trigger,
                    new EffectOptions { Delay = DelayOf(atom), Duration = effect.IsInstant ? null : TimeSpan.FromMilliseconds(duration) });
                foreach (AnimationEffect part in parts)
                {
                    _endings.Add(((ParallelTimeNode)part.Node, AfterOf(atom), SoundOf(atom)));
                }

                return;
            }

            ParagraphBuild? build = null;
            bool hasBackground = atom.Has(LegacyAnimationAtom.AtomFlags.AnimateBackground);
            List<(ShapeSubTarget? Sub, bool IsHead)> plan = [(null, true)];
            if (shape is AutoShape text)
            {
                build = CreateBuild(text, atom, hasBackground, ref plan);
                _builds.Add(build);
            }
            else if (shape is ChartFrame or SmartArtFrame)
            {
                _builds.Add(new GraphicBuild(shape.Id, 0));
            }

            foreach ((ShapeSubTarget? part, bool isHead) in plan)
            {
                ParallelTimeNode node = CreateEffect(effect, duration, new ShapeTarget(shape.Id, part), part is BackgroundSubTarget ? null : unit, DelayOf(atom));
                node.Timing.GroupId = shape is AutoShape or ChartFrame or SmartArtFrame ? 0u : null;
                _entries.Add(new GroupBuilder.Entry(node, isHead ? trigger : EffectTrigger.WithPrevious));
                _endings.Add((node, AfterOf(atom), SoundOf(atom)));
            }

            if (page is SlideMaster && shape is AutoShape { TextBody: { } body } && build is { Build: ParagraphBuildKind.Paragraph })
            {
                AddTemplates(build, body, plan, sub => CreateEffect(effect, duration, new ShapeTarget(shape.Id, sub), unit, DelayOf(atom)), trigger);
            }
        }

        // The slides get the animation of the master from templates, one for each level of the text.
        private static void AddTemplates(
            ParagraphBuild build, TextBody body, List<(ShapeSubTarget? Sub, bool IsHead)> plan, Func<ShapeSubTarget?, ParallelTimeNode> create, EffectTrigger trigger)
        {
            var levels = new HashSet<int>();
            foreach ((ShapeSubTarget? sub, bool isHead) in plan)
            {
                if (sub is ParagraphRangeSubTarget range && range.Start < body.Paragraphs.Count && (body.Paragraphs[(int)range.Start].Properties.Level ?? 0) is var level && levels.Add(level))
                {
                    ParallelTimeNode node = create(null);
                    node.Timing.NodeType = !isHead ? TimeNodeType.WithEffect : trigger == EffectTrigger.OnClick ? TimeNodeType.ClickEffect : TimeNodeType.AfterEffect;
                    build.Templates.Add(new ParagraphBuildTemplate(node, (uint)level + 1));
                }
            }
        }

        internal void AddPlay(Shape shape, LegacyAnimationAtom atom)
        {
            ParallelTimeNode node;
            if (shape is MediaFrame frame)
            {
                node = CanonicalNodes.MediaCall(shape.Id, 1, "playFrom(0.0)", TimeValue.FromMilliseconds(1));
                AddMedia(frame, atom);
            }
            else
            {
                node = CanonicalNodes.MediaCall(shape.Id, atom.OleVerb, atom.OleVerb.ToString(CultureInfo.InvariantCulture), TimeValue.FromMilliseconds(1));
                node.Timing.PresetClass = EffectClass.OleVerb;
                ((CommandBehavior)node.Children[0]).Kind = CommandKind.Verb;
            }

            node.Timing.StartConditions.Replace(0, new TimeCondition(delay: TimeValue.FromMilliseconds((uint)(DelayOf(atom) ?? TimeSpan.Zero).TotalMilliseconds)));
            _entries.Add(new GroupBuilder.Entry(node, TriggerOf(atom)));
        }

        internal void Finish(IReadOnlyList<AnimatedShape> shapes)
        {
            Flush();

            // The builds are in the order of the shapes, the effects in the order of the animation.
            uint[] ids = [.. shapes.Where(static item => item.Shape.HasId).Select(static item => item.Shape.Id)];
            foreach (BuildEntry build in _builds.OrderBy(build => Array.IndexOf(ids, build.ShapeId)))
            {
                timing.Builds.Insert(timing.Builds.Count, build);
            }

            foreach ((ParallelTimeNode effect, AfterAnimation? after, EffectSound? sound) in _endings)
            {
                // Both name the effect by its ID, which it has in the timing only.
                after?.Write(effect);
                EffectSound.Write(effect, sound);
            }
        }

        private void Flush()
        {
            if (_entries.Count > 0)
            {
                SequenceTimeNode sequence = timing.MainSequence.GetOrAddNode();
                var groups = new GroupBuilder(sequence);
                groups.Entries.AddRange(_entries);
                groups.Apply();
                _entries.Clear();
                foreach (TimeNode click in sequence.Children)
                {
                    SetDelays(click);
                }
            }
        }

        // PowerPoint counts no time for a text that comes by words or letters when another shape follows; between the paragraphs of a shape it counts the time of one word or letter.
        private static void SetDelays(TimeNode click)
        {
            long start = 0;
            TimeNode? previous = null;
            foreach (TimeNode group in click.Children)
            {
                if (previous is not null && (ShapeOf(previous) == ShapeOf(group) || !previous.Children.Any(static effect => effect.Timing.Iterate is not null)))
                {
                    start += EffectNodes.EndOf(previous);
                }

                EffectNodes.SetDelay(group, start);
                previous = group;
            }

            static uint? ShapeOf(TimeNode group)
            {
                return EffectNodes.ShapeOf(group.Children[0]);
            }
        }

        private static ParagraphBuild CreateBuild(AutoShape shape, LegacyAnimationAtom atom, bool hasBackground, ref List<(ShapeSubTarget? Sub, bool IsHead)> plan)
        {
            var build = new ParagraphBuild(shape.Id, 0) { AutoUpdateBackground = false, AnimateBackground = hasBackground ? true : null };
            if (atom.BuildType is >= FirstLevelBuild and <= LastLevelBuild && TimingMaintenance.HasText(shape))
            {
                int level = atom.BuildType - FirstLevelBuild + 1;
                bool isReverse = atom.Has(LegacyAnimationAtom.AtomFlags.Reverse);
                build.Build = ParagraphBuildKind.Paragraph;
                build.Level = level > 1 ? (uint)level : null;
                build.Reverse = isReverse ? true : null;
                build.AutoAdvance = DelayOf(atom) is { } delay ? TimeValue.FromMilliseconds((uint)delay.TotalMilliseconds) : null;
                plan = ShapeTextBuild.Plan(shape, TextBuildKind.ByLevel, level, isReverse, hasBackground, isExit: false);
            }
            else if (!hasBackground && TimingMaintenance.HasBackground(shape) && TimingMaintenance.HasText(shape))
            {
                plan = [(TextTargets.WholeText, true)];
            }

            return build;
        }

        private static ParallelTimeNode CreateEffect(LegacyEffect effect, int duration, ShapeTarget target, IterationUnit? unit, TimeSpan? delay)
        {
            // PowerPoint keeps the number of the random effects, and 0 for effects that it no longer has, on a plain appearance, which comes at the end of the time that others take.
            bool isInstant = effect.IsInstant;
            EffectPreset preset = EffectPresets.Find(EffectClass.Entrance, isInstant ? AppearPreset : effect.PresetId)!;
            var time = TimeValue.FromMilliseconds((uint)duration);
            ParallelTimeNode node = TemplateExpander.Expand(preset, effect.Subtype, target, new EffectOptions
            {
                Delay = delay,
                Duration = isInstant ? null : TimeSpan.FromMilliseconds(duration),
                TextIteration = unit is not { } known ? null : isInstant && effect.PresetId != 0 ? new TextIteration(known, false, time) : new TextIteration(known, false, Ratio.One),
            });
            if (isInstant)
            {
                node.Timing.PresetId = effect.PresetId;
                node.Children[0].Timing.StartConditions.Replace(0, new TimeCondition(delay: TimeValue.FromMilliseconds((uint)duration - 1)));
            }
            return node;
        }

        private static EffectTrigger TriggerOf(LegacyAnimationAtom atom)
        {
            return atom.Has(LegacyAnimationAtom.AtomFlags.Automatic) ? EffectTrigger.AfterPrevious : EffectTrigger.OnClick;
        }

        // The time counts for an automatic animation only.
        private static TimeSpan? DelayOf(LegacyAnimationAtom atom)
        {
            return atom.Has(LegacyAnimationAtom.AtomFlags.Automatic) ? TimeSpan.FromMilliseconds(Math.Max(0, atom.DelayTime)) : null;
        }

        private static AfterAnimation? AfterOf(LegacyAnimationAtom atom)
        {
            return atom.AfterEffect switch
            {
                1 when SlideShowSettingsMapper.ReadColor(atom.DimColor) is { } color => AfterAnimation.Dim(color),
                2 => AfterAnimation.HideOnNextClick,
                3 => AfterAnimation.HideAfterAnimation,
                _ => null,
            };
        }

        private EffectSound? SoundOf(LegacyAnimationAtom atom)
        {
            if (atom.Has(LegacyAnimationAtom.AtomFlags.Sound) && context.Sounds.GetBlob(atom.SoundIdRef) is { } audio)
            {
                return new StartEffectSound(audio, context.Sounds.GetName(atom.SoundIdRef) ?? string.Empty);
            }

            return atom.Has(LegacyAnimationAtom.AtomFlags.StopSound) ? new StopPreviousEffectSound() : null;
        }

        private void AddMedia(MediaFrame frame, LegacyAnimationAtom atom)
        {
            MediaTimeNode media = CanonicalNodes.Media(frame.MediaKind == MediaKind.Video ? MediaNodeKind.Video : MediaNodeKind.Audio, frame.Id);
            PptMediaFlags flags = context.Media.FlagsOf(frame);
            media.ShowWhenStopped = atom.Has(LegacyAnimationAtom.AtomFlags.Hide) ? false : null;
            media.NumberOfSlides = atom.SlideCount is > 1 and not ushort.MaxValue ? atom.SlideCount : null;
            media.Timing.RepeatCount = (flags & PptMediaFlags.Loop) != 0 ? RepeatCount.Indefinite : null;
            media.Timing.Fill = (flags & PptMediaFlags.Rewind) != 0 ? TimeNodeFill.Remove : TimeNodeFill.Hold;
            timing.Root.Children.Add(media);
        }
    }
}
