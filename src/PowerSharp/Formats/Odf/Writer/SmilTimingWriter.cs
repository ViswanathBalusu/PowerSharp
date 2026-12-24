// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes the timing of slides as SMIL trees (FR-ODP-386), as LibreOffice writes them, with the tables that the reader uses in the other direction.
/// </summary>
/// <remarks>
/// <para>
/// <b>IDs.</b> <see cref="ForSlide"/> gives <c>id&lt;n&gt;</c> to everything of the slide that its timing refers to, counted through the document in the order of the
/// timing trees. It is called before the slide is written; the writers of shapes and paragraphs then ask <see cref="FindId"/> for the <c>xml:id</c>.
/// </para>
/// <para>
/// <b>Losses.</b> SMIL has no speed, no time filter, no iteration from the end and no part of a chart or a diagram. What is written instead, or left out, is reported
/// as PS2354 once for each slide and kind (FR-ODP-411). The node that plays the medium of a frame is not animation: the frame carries it.
/// </para>
/// </remarks>
internal sealed class SmilTimingWriter
{
    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private readonly Func<BlobId, string, string?>? _addSound;
    private readonly Dictionary<ModelNode, string> _ids = new(ReferenceEqualityComparer.Instance);
    private int _lastId;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="profile">The target profile, which receives what is left out.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <param name="addSound">Adds the sound of an effect to the package and returns its path, or <see langword="null"/> when sounds are not written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public SmilTimingWriter(OdfTargetProfile profile, OperationScope scope, Func<BlobId, string, string?>? addSound = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
        _addSound = addSound;
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Finds the <c>xml:id</c> of a slide, a shape or a paragraph.</summary>
    /// <param name="node">The slide, shape or paragraph.</param>
    /// <returns>The ID, or <see langword="null"/> when no timing refers to it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public string? FindId(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _ids.GetValueOrDefault(node);
    }

    /// <summary>Makes the callback that writes the timing of a slide, for <see cref="PageSource.Animations"/>, and gives IDs to what it refers to.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="theme">Resolves the colors.</param>
    /// <param name="transition">The transition that goes into the timing tree as well, from <see cref="OdfTransitionWriter"/>, or <see langword="null"/>.</param>
    /// <returns>The callback, or <see langword="null"/> when the slide has nothing to write.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> or <paramref name="theme"/> is <see langword="null"/>.</exception>
    public PageShapeWriter? ForSlide(Slide slide, OdfThemeResolver theme, SmilPageTransition? transition = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(theme);
        if (transition is not null)
        {
            _ = IdOf(slide);
        }

        TimeNode[] nodes = [.. slide.Timing is { HasRoot: true } timing ? timing.Root.Children.Where(static node => !IsFrameMedium(node)) : []];
        if (nodes.Length == 0 && transition is null)
        {
            return null;
        }

        var page = new Page(this, slide, theme);
        foreach (TimeNode node in nodes)
        {
            page.Prepare(node);
        }

        return (xml, _) => page.Write(xml, nodes, transition);
    }

    private static bool IsFrameMedium(TimeNode node)
    {
        return node is MediaTimeNode;
    }

    private string IdOf(ModelNode node)
    {
        if (!_ids.TryGetValue(node, out string? id))
        {
            id = "id" + (++_lastId).ToString(CultureInfo.InvariantCulture);
            _ids.Add(node, id);
        }

        return id;
    }

    // What a behavior animates: an element with an ID, and the part of it.
    private readonly record struct Target(string? Id, string? SubItem = null);

    private sealed class Page(SmilTimingWriter owner, Slide slide, OdfThemeResolver theme)
    {
        private readonly HashSet<uint> _referenced = [];

        // Gives the IDs in the order of the tree, and finds the nodes that conditions name.
        public void Prepare(TimeNode node)
        {
            CommonTimeNode timing = node.Timing;
            foreach (TimeCondition condition in (timing.StartConditionsOrNull ?? Enumerable.Empty<TimeCondition>()).Concat(timing.EndConditionsOrNull ?? Enumerable.Empty<TimeCondition>()))
            {
                if (condition.Target is TimeNodeReference reference)
                {
                    _ = _referenced.Add(reference.TimeNodeId);
                }
                else if (condition.Target is ElementReference { ShapeId: { } id } && slide.Shapes.FindById(id) is { } shape)
                {
                    _ = owner.IdOf(shape);
                }
            }

            if (node is BehaviorNode behavior)
            {
                _ = TargetsOf(behavior.GetEffectiveTarget(), isReported: false);
            }

            foreach (TimeNode child in node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
            {
                Prepare(child);
            }

            if (AfterAnimation.Read(node).Kind == AfterAnimationKind.HideAfterAnimation || EffectSound.Read(node) is not null)
            {
                _ = _referenced.Add(timing.Id);
            }
        }

        public void Write(XmlWriter xml, TimeNode[] nodes, SmilPageTransition? transition)
        {
            Start(xml, "par");
            Presentation(xml, "node-type", "timing-root");
            Smil(xml, "dur", "indefinite");
            Smil(xml, "restart", "never");
            if (transition is not null)
            {
                WriteTransition(xml, transition);
            }

            foreach (TimeNode node in nodes)
            {
                owner._scope.Cancellation.ThrowIfCancellationRequested();
                switch (node)
                {
                    case SequenceTimeNode { Timing.NodeType: TimeNodeType.MainSequence } main:
                        WriteSequence(xml, main, "main-sequence", null);
                        break;
                    case SequenceTimeNode { Timing.NodeType: TimeNodeType.InteractiveSequence } interactive:
                        if (CanonicalNodes.TriggerOf(interactive) is { Event: TriggerEvent.OnClick, Target: ElementReference { Kind: ElementTargetKind.Shape, BookmarkName: null, ShapeId: { } id } }
                            && slide.Shapes.FindById(id) is { } trigger)
                        {
                            WriteSequence(xml, interactive, "interactive-sequence", owner.IdOf(trigger));
                        }
                        else
                        {
                            Report("trigger");
                        }

                        break;
                    default:
                        WriteNode(xml, node, null);
                        break;
                }
            }

            xml.WriteEndElement();
        }

        private static void Start(XmlWriter xml, string localName)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Anim, localName);
        }

        private static void Anim(XmlWriter xml, string localName, string? value)
        {
            Put(xml, OdfNamespace.Anim, localName, value);
        }

        private static void Smil(XmlWriter xml, string localName, string? value)
        {
            Put(xml, OdfNamespace.Smil, localName, value);
        }

        private static void Presentation(XmlWriter xml, string localName, string? value)
        {
            Put(xml, OdfNamespace.Presentation, localName, value);
        }

        private static void Put(XmlWriter xml, OdfNamespace ns, string localName, string? value)
        {
            if (value is not null)
            {
                MasterPageWriter.Attribute(xml, ns, localName, value);
            }
        }

        private void Report(string what)
        {
            owner.Losses.Report(DiagnosticDescriptors.AnimationApproximated2, "odf.animation:" + OdfNumber.Format((long)slide.Id) + ":" + what);
            owner._profile.Omit("PS2354", "animation." + what);
        }

        private void WriteTransition(XmlWriter xml, SmilPageTransition transition)
        {
            Start(xml, "par");
            Smil(xml, "begin", owner.IdOf(slide) + ".begin");
            if (transition.Type is not null)
            {
                Start(xml, "transitionFilter");
                Smil(xml, "dur", transition.Duration is { } duration ? OdfClockValue.Format(duration) : null);
                Smil(xml, "type", transition.Type);
                Smil(xml, "subtype", transition.Subtype);
                Smil(xml, "direction", transition.IsReverse ? "reverse" : null);
                Smil(xml, "fadeColor", transition.FadeColor);
                xml.WriteEndElement();
            }

            if (transition.StopsSound)
            {
                Start(xml, "command");
                Anim(xml, "command", "stop-audio");
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        private void WriteSequence(XmlWriter xml, SequenceTimeNode sequence, string nodeType, string? trigger)
        {
            CommonTimeNode timing = sequence.Timing;
            Start(xml, "seq");
            WriteId(xml, timing);
            Presentation(xml, "node-type", nodeType);
            WriteTimes(xml, sequence, begin: null);
            for (int i = 0; i < sequence.Children.Count; i++)
            {
                TimeNode group = sequence.Children[i];
                WriteNode(xml, group, null, GroupStart(group, timing.Id, isFirst: i == 0, trigger));
            }

            xml.WriteEndElement();
        }

        // The reverse of the reader: a group that waits for a click has an indefinite delay, and the first group of an interactive sequence none.
        private string? GroupStart(TimeNode group, uint sequence, bool isFirst, string? trigger)
        {
            TimeCondition[] conditions = [.. group.Timing.StartConditionsOrNull ?? Enumerable.Empty<TimeCondition>()];
            return conditions switch
            {
                [{ Event: null, Target: null, EffectiveDelay: var delay }] when delay == (trigger is not null && isFirst ? TimeValue.Zero : TimeValue.Indefinite) => trigger is null ? "next" : trigger + ".click",
                [{ Event: null, Target: null, EffectiveDelay.IsIndefinite: true }, { Event: TriggerEvent.OnBegin, Target: TimeNodeReference start }] when isFirst && start.TimeNodeId == sequence => "0s",
                _ => Conditions(conditions),
            };
        }

        private void WriteId(XmlWriter xml, CommonTimeNode timing)
        {
            if (_referenced.Contains(timing.Id))
            {
                xml.WriteAttributeString("xml", "id", null, owner.IdOf(timing));
            }
        }

        private void WriteNode(XmlWriter xml, TimeNode node, TimeNode? effect, string? start = null)
        {
            if (node is BehaviorNode behavior)
            {
                WriteBehavior(xml, behavior, effect, start);
                return;
            }

            if (node is MediaTimeNode)
            {
                Report("media");
                return;
            }

            CommonTimeNode timing = node.Timing;
            if (node is ExclusiveTimeNode)
            {
                Report("exclusive");
            }

            bool isEffect = node is ParallelTimeNode && (timing.PresetClass is not null || timing.NodeType is TimeNodeType.ClickEffect or TimeNodeType.WithEffect or TimeNodeType.AfterEffect);
            TextIteration? iterate = node is SequenceTimeNode ? null : timing.Iterate;
            Start(xml, node is SequenceTimeNode ? "seq" : iterate is null ? "par" : "iterate");
            WriteId(xml, timing);
            WriteTimes(xml, node, start ?? Conditions(timing.StartConditionsOrNull ?? Enumerable.Empty<TimeCondition>()));
            Presentation(xml, "node-type", timing.NodeType switch
            {
                TimeNodeType.ClickEffect => "on-click",
                TimeNodeType.WithEffect => "with-previous",
                TimeNodeType.AfterEffect => "after-previous",
                _ => null,
            });
            if (isEffect)
            {
                WritePreset(xml, timing);
            }

            if (iterate is not null)
            {
                WriteIteration(xml, node, iterate);
            }

            foreach (TimeNode child in node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>())
            {
                WriteNode(xml, child, isEffect ? node : effect);
            }

            if (isEffect)
            {
                WriteAfterEffect(xml, node);
                WriteSound(xml, node);
            }

            xml.WriteEndElement();
        }

        private static void WritePreset(XmlWriter xml, CommonTimeNode timing)
        {
            EffectClass effectClass = timing.PresetClass ?? EffectClass.Unknown;
            Presentation(xml, "preset-class", effectClass switch
            {
                EffectClass.Entrance => "entrance",
                EffectClass.Exit => "exit",
                EffectClass.Emphasis => "emphasis",
                EffectClass.MotionPath => "motion-path",
                EffectClass.OleVerb => "ole-action",
                EffectClass.MediaCall => "media-call",
                _ => "custom",
            });
            int preset = timing.PresetId ?? 0;
            string? name = AnimationPresetTable.FindName(effectClass, preset);
            Presentation(xml, "preset-id", name);
            if (name is not null)
            {
                Presentation(xml, "preset-sub-type", AnimationPresetTable.FormatSubtype(effectClass, preset, timing.PresetSubtype ?? 0));
            }

            Presentation(xml, "group-id", timing.GroupId is { } group ? OdfNumber.Format((long)group) : null);
        }

        private void WriteIteration(XmlWriter xml, TimeNode node, TextIteration iterate)
        {
            if (iterate.Backwards)
            {
                Report("iterate-backwards");
            }

            Target[] targets = TargetsOf(BehaviorTargets.Resolve(node), isReported: true);
            Smil(xml, "targetElement", targets.Length > 0 ? targets[0].Id : null);
            Anim(xml, "iterate-type", iterate.Unit switch
            {
                IterationUnit.Word => "by-word",
                IterationUnit.Letter => "by-letter",
                _ => "by-paragraph",
            });

            // A part of the duration of the effect. LibreOffice takes only a time.
            TimeSpan interval = iterate.IntervalTime?.Time ?? TimeSpan.Zero;
            if (iterate.IntervalTime is null)
            {
                double longest = (node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).Max(static child => (double?)EffectNodes.ActiveDurationOf(child)) ?? 0;
                interval = TimeSpan.FromMilliseconds(Math.Round(longest * (iterate.IntervalFraction ?? TextIteration.DefaultIntervalFraction).ToFraction()));
            }

            Anim(xml, "iterate-interval", OdfDuration.Format(interval));
        }

        private void WriteTimes(XmlWriter xml, TimeNode node, string? begin)
        {
            CommonTimeNode timing = node.Timing;
            Smil(xml, "begin", begin);
            Smil(xml, "end", Conditions(timing.EndConditionsOrNull ?? Enumerable.Empty<TimeCondition>()));
            if (node is CommandBehavior)
            {
                // A command happens at once: ODF gives it no other times. PowerPoint has the length of the medium.
                if (owner._profile.WritesRoundTripMarkers)
                {
                    Put(xml, OdfNamespace.PowerSharp, "duration", Time(timing.Duration));
                }

                return;
            }

            double speed = timing.Speed?.ToFraction() ?? 1;
            if (speed != 1)
            {
                Report("speed");
            }

            Smil(xml, "dur", timing.Duration is { IsIndefinite: false, Milliseconds: { } milliseconds } && speed > 0 ? OdfClockValue.Format(TimeSpan.FromMilliseconds(Math.Round(milliseconds / speed))) : Time(timing.Duration));
            Smil(xml, "fill", timing.Fill switch
            {
                TimeNodeFill.Remove => "remove",
                TimeNodeFill.Freeze => "freeze",
                TimeNodeFill.Hold => "hold",
                TimeNodeFill.Transition => "transition",
                _ => null,
            });
            Smil(xml, "restart", timing.Restart switch
            {
                TimeNodeRestart.Always => "always",
                TimeNodeRestart.WhenNotActive => "whenNotActive",
                TimeNodeRestart.Never => "never",
                _ => null,
            });
            Smil(xml, "endsync", timing.EndSync?.Target is RuntimeNodeReference sync ? sync.Node switch
            {
                RuntimeNode.First => "first",
                RuntimeNode.Last => "last",
                _ => "all",
            } : null);
            Smil(xml, "repeatCount", timing.RepeatCount is { } repeat ? repeat.IsIndefinite ? "indefinite" : OdfNumber.Format(repeat.Count!.Value) : null);
            Smil(xml, "repeatDur", Time(timing.RepeatDuration));
            Smil(xml, "accelerate", timing.Accelerate is { } accelerate ? OdfNumber.Format(accelerate.ToFraction()) : null);
            Smil(xml, "decelerate", timing.Decelerate is { } decelerate ? OdfNumber.Format(decelerate.ToFraction()) : null);
            Smil(xml, "autoReverse", timing.AutoReverse == true ? "true" : null);
            if (timing.TimeFilter is not null)
            {
                Report("time-filter");
            }
        }

        private static string? Time(TimeValue? value)
        {
            return value is not { } time ? null : time.Time is { } span ? OdfClockValue.Format(span) : "indefinite";
        }

        private string? Conditions(IEnumerable<TimeCondition> conditions)
        {
            var texts = new List<string>();
            foreach (TimeCondition condition in conditions)
            {
                if (ConditionOf(condition) is { } text)
                {
                    texts.Add(text);
                }
                else
                {
                    Report("condition");
                }
            }

            return texts.Count == 0 ? null : string.Join(';', texts);
        }

        private string? ConditionOf(TimeCondition condition)
        {
            if (condition.EventToken is null)
            {
                return condition.Target is null ? Time(condition.EffectiveDelay) : null;
            }

            string? source = null;
            string? word = condition.Event switch
            {
                TriggerEvent.Begin or TriggerEvent.OnBegin => "begin",
                TriggerEvent.End or TriggerEvent.OnEnd => "end",
                TriggerEvent.OnClick => "click",
                TriggerEvent.OnDoubleClick => "dblclick",
                TriggerEvent.OnMouseOver => "mouseover",
                TriggerEvent.OnMouseOut => "mouseout",
                TriggerEvent.OnNext => "next",
                TriggerEvent.OnPrevious => "prev",
                TriggerEvent.OnStopAudio => "stop-audio",
                _ => null,
            };
            switch (condition.Target)
            {
                case null:
                case ElementReference { Kind: ElementTargetKind.Slide }:
                    break;
                case TimeNodeReference reference when slide.Timing!.FindNode(reference.TimeNodeId) is { } node && word is "begin" or "end":
                    source = owner.IdOf(node.Timing);
                    break;
                case ElementReference { Kind: ElementTargetKind.Shape, BookmarkName: null, ShapeId: { } id } when slide.Shapes.FindById(id) is { } shape:
                    source = owner.IdOf(shape);
                    break;
                default:
                    return null;
            }

            if (word is null || condition.EffectiveDelay.Time is not { } offset)
            {
                return null;
            }

            return (source is null ? word : source + "." + word) + (offset > TimeSpan.Zero ? "+" + OdfClockValue.Format(offset) : string.Empty);
        }

        // An effect of several paragraphs has the behavior once for each: ODF has no ranges.
        private Target[] TargetsOf(AnimationTarget? target, bool isReported)
        {
            switch (target)
            {
                case SlideTarget:
                    return [new Target(owner.IdOf(slide))];
                case InkTarget ink when slide.Shapes.FindById(ink.ShapeId) is { } shape:
                    return [new Target(owner.IdOf(shape))];
                case ShapeTarget { Sub: ParagraphRangeSubTarget range } text when slide.Shapes.FindById(text.ShapeId) is ITextBodyOwner { TextBody: { } body }:
                    var paragraphs = new List<Target>();
                    for (uint i = range.Start; i <= range.End && i < body.Paragraphs.Count; i++)
                    {
                        paragraphs.Add(new Target(owner.IdOf(body.Paragraphs[(int)i])));
                    }

                    return [.. paragraphs];
                case ShapeTarget part when slide.Shapes.FindById(part.ShapeId) is { } shape:
                    if (isReported && part.Sub is not (null or BackgroundSubTarget) && !ReferenceEquals(part.Sub, TextTargets.WholeText) && !part.Sub.Equals(TextTargets.WholeText))
                    {
                        Report("target-part");
                    }

                    return [new Target(owner.IdOf(shape), part.Sub switch
                    {
                        BackgroundSubTarget => "background",
                        CharacterRangeSubTarget or ParagraphRangeSubTarget => "text",
                        _ => null,
                    })];
                default:
                    return [];
            }
        }

        private void WriteBehavior(XmlWriter xml, BehaviorNode behavior, TimeNode? effect, string? start)
        {
            Target[] targets = TargetsOf(behavior.GetEffectiveTarget(), isReported: true);
            Action<XmlWriter>? write = Describe(behavior, out string element);
            if (targets.Length == 0 || write is null)
            {
                Report(targets.Length == 0 ? "target" : "behavior");
                return;
            }

            // The iteration has the target of what it holds.
            bool isInherited = effect?.Timing.Iterate is not null && targets.Length == 1;
            string? begin = start ?? Conditions(behavior.Timing.StartConditionsOrNull ?? Enumerable.Empty<TimeCondition>());
            if (begin is null && behavior is SetBehavior { ToValue: StringVariant { Value: "hidden" } })
            {
                // Without it a hiding is what happens after the effect.
                begin = "0s";
            }

            foreach (Target target in targets)
            {
                Start(xml, element);
                if (ReferenceEquals(target.Id, targets[0].Id))
                {
                    WriteId(xml, behavior.Timing);
                }

                WriteTimes(xml, behavior, begin);
                if (!isInherited || target.SubItem is not null)
                {
                    Smil(xml, "targetElement", target.Id);
                }

                Anim(xml, "sub-item", target.SubItem);

                // ODF has two of the values. "base" and "none" are what happens without the attribute.
                Smil(xml, "additive", behavior.Additive switch
                {
                    BehaviorAdditive.Sum => "sum",
                    BehaviorAdditive.Replace => "replace",
                    _ => null,
                });
                if (behavior.Additive is BehaviorAdditive.Base or BehaviorAdditive.None or BehaviorAdditive.Multiply && owner._profile.WritesRoundTripMarkers)
                {
                    Put(xml, OdfNamespace.PowerSharp, "additive", behavior.Additive switch { BehaviorAdditive.Base => "base", BehaviorAdditive.None => "none", _ => "multiply" });
                }
                else if (behavior.Additive == BehaviorAdditive.Multiply)
                {
                    Report("additive");
                }

                Smil(xml, "accumulate", behavior.Accumulate switch
                {
                    BehaviorAccumulate.Always => "sum",
                    BehaviorAccumulate.None => "none",
                    _ => null,
                });
                write(xml);
                xml.WriteEndElement();
            }
        }

        // The element of a behavior and what writes its own attributes, or null when ODF has nothing for it.
        private Action<XmlWriter>? Describe(BehaviorNode behavior, out string element)
        {
            element = "animate";
            switch (behavior)
            {
                case SetBehavior { ToValue: { } value }:
                    element = "set";
                    return RowOf(behavior) is { } set && TextOf(value, set) is { } to
                        ? xml =>
                        {
                            Smil(xml, "attributeName", set.Name);
                            Smil(xml, "to", to);
                        }
                        : null;
                case AnimateBehavior animate:
                    return RowOf(behavior) is { } row ? Describe(animate, row) : null;
                case AnimateColorBehavior color:
                    element = "animateColor";
                    return RowOf(behavior) is { Kind: OdfAnimatedValueKind.Color } colored ? Describe(color, colored) : null;
                case AnimateMotionBehavior motion:
                    element = "animateMotion";
                    return Describe(motion);
                case AnimateScaleBehavior scale:
                    element = "animateTransform";
                    return scale.To is null && scale.By is null ? null : Transform("scale", Point(scale.From), Point(scale.To), Point(scale.By));
                case AnimateRotationBehavior rotation:
                    element = "animateTransform";
                    return rotation.To is null && rotation.By is null ? null : Transform("rotate", Degrees(rotation.From), Degrees(rotation.To), Degrees(rotation.By));
                case AnimateEffectBehavior { Filter.Kind: FilterKind.Image, PropertyList: { } list } when list.Split(':', StringSplitOptions.TrimEntries) is ["opacity", var opacity] && OdfNumber.TryParseDouble(opacity, out double share):
                    // PowerPoint makes an object transparent with a filter of a picture.
                    element = "set";
                    return xml =>
                    {
                        Smil(xml, "attributeName", "opacity");
                        Smil(xml, "to", OdfNumber.Format(share));
                    };
                case AnimateEffectBehavior filter:
                    element = "transitionFilter";
                    return Describe(filter);
                case CommandBehavior command:
                    element = "command";
                    return Describe(command);
                default:
                    return null;
            }
        }

        private static AnimatedAttributeRow? RowOf(BehaviorNode behavior)
        {
            return behavior.AttributeNames.Count == 0 ? null : AnimatedAttributeTable.Find(behavior.AttributeNames[0]);
        }

        private string? TextOf(AnimVariant? value, AnimatedAttributeRow row)
        {
            if (row.Kind == OdfAnimatedValueKind.Color)
            {
                return value is ColorVariant color ? Hex(color.Value) : value is StringVariant { Value: var hex } && OdfColor.TryParse(hex, out Rgb24 known) ? OdfColor.Format(known) : null;
            }

            string? text = value switch
            {
                BoolVariant flag => flag.Value ? "true" : "false",
                IntVariant number => OdfNumber.Format((long)number.Value),
                FloatVariant number when float.IsFinite(number.Value) => OdfNumber.Format(double.Parse(number.Value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
                StringVariant words => words.Value,
                _ => null,
            };
            return text is null ? null : SmilAnimationValues.ToOdf(text, row);
        }

        private string? Hex(ColorSpec? color)
        {
            return color is null ? null : OdfColor.Format(theme.ResolveColor(color));
        }

        private Action<XmlWriter>? Describe(AnimateBehavior animate, AnimatedAttributeRow row)
        {
            KeyframeList frames = animate.Keyframes;
            string?[] values = [.. frames.Select(frame => TextOf(frame.Value, row))];
            if (values.Contains(null) || (values.Length == 0 && animate.ToValue is null && animate.ByValue is null))
            {
                return null;
            }

            if (animate.CalcMode is AnimateCalcMode.Formula or AnimateCalcMode.Unknown || frames.Skip(1).Any(static frame => frame.Formula is not null))
            {
                Report("formula");
            }

            return xml =>
            {
                Smil(xml, "attributeName", row.Name);
                Smil(xml, "calcMode", animate.CalcMode == AnimateCalcMode.Discrete ? "discrete" : null);
                if (values.Length > 0)
                {
                    int steps = Math.Max(values.Length - 1, 1);
                    Smil(xml, "values", string.Join(';', values));
                    Smil(xml, "keyTimes", string.Join(';', frames.Select((frame, i) => OdfNumber.Format(frame.Time.Fraction?.ToFraction() ?? (double)i / steps))));
                    Anim(xml, "formula", frames[0].Formula is { } formula ? SmilAnimationValues.ToOdf(formula, row) : null);
                    return;
                }

                Smil(xml, "from", animate.FromValue is { } from ? SmilAnimationValues.ToOdf(from, row) : null);
                Smil(xml, "to", animate.ToValue is { } to ? SmilAnimationValues.ToOdf(to, row) : null);
                Smil(xml, "by", animate.ByValue is { } by ? SmilAnimationValues.ToOdf(by, row) : null);
            };
        }

        private Action<XmlWriter>? Describe(AnimateColorBehavior color, AnimatedAttributeRow row)
        {
            string? from = Hex(color.FromColor);
            string? to = Hex(color.ToColor);
            string? by = color.ByOffset switch
            {
                HslOffset hsl => string.Create(CultureInfo.InvariantCulture, $"hsl({OdfNumber.Format(hsl.Hue.Degrees)},{OdfNumber.Format(hsl.Saturation.ToFraction() * 100)}%,{OdfNumber.Format(hsl.Luminance.ToFraction() * 100)}%)"),
                RgbOffset rgb when IsShare(rgb.Red) && IsShare(rgb.Green) && IsShare(rgb.Blue) => OdfColor.Format(new Rgb24(Channel(rgb.Red), Channel(rgb.Green), Channel(rgb.Blue))),
                _ => null,
            };
            return to is null && by is null
                ? null
                : xml =>
                {
                    Smil(xml, "attributeName", row.Name);
                    Smil(xml, "from", from);
                    Smil(xml, "to", to);
                    Smil(xml, "by", by);
                    Anim(xml, "color-interpolation", color.ColorSpace == ColorAnimationSpace.Hsl ? "hsl" : "rgb");
                    Anim(xml, "color-interpolation-direction", color.Direction == ColorAnimationDirection.CounterClockwise ? "counter-clockwise" : "clockwise");
                };

            static bool IsShare(Ratio ratio)
            {
                return ratio.ToFraction() is >= 0 and <= 1;
            }

            static byte Channel(Ratio ratio)
            {
                return (byte)Math.Round(ratio.ToFraction() * 255);
            }
        }

        // The schema requires an attribute name on every animation of a value; a motion changes the position.
        private const string MotionAttribute = "x,y";

        private Action<XmlWriter>? Describe(AnimateMotionBehavior motion)
        {
            if (motion.PathRotation is { Units: not 0 } || motion.RotationCenter is not null)
            {
                Report("path-rotation");
            }

            if (motion.Path is { Segments.Count: > 0 } path)
            {
                // SVG has no end of a path.
                string text = MotionPath.Create(path.Segments.Where(static segment => segment.Command != MotionPathCommand.End)).ToCanonicalString();
                return xml =>
                {
                    Smil(xml, "attributeName", MotionAttribute);
                    Put(xml, OdfNamespace.Svg, "path", text);
                };
            }

            return motion.ToPoint is null && motion.ByPoint is null
                ? null
                : xml =>
                {
                    Smil(xml, "attributeName", MotionAttribute);
                    Smil(xml, "from", Point(motion.FromPoint));
                    Smil(xml, "to", Point(motion.ToPoint));
                    Smil(xml, "by", Point(motion.ByPoint));
                };
        }

        private static Action<XmlWriter> Transform(string type, string? from, string? to, string? by)
        {
            return xml =>
            {
                Smil(xml, "attributeName", "transform");
                Put(xml, OdfNamespace.Svg, "type", type);
                Smil(xml, "from", from);
                Smil(xml, "to", to);
                Smil(xml, "by", by);
            };
        }

        private static string? Point(SlidePoint? point)
        {
            return point is { } value ? OdfNumber.Format(value.X) + "," + OdfNumber.Format(value.Y) : null;
        }

        private static string? Point(ScalePoint? point)
        {
            return point is { } value ? OdfNumber.Format(value.X.ToFraction()) + "," + OdfNumber.Format(value.Y.ToFraction()) : null;
        }

        private static string? Degrees(Angle? angle)
        {
            return angle is { } value ? OdfNumber.Format(value.Degrees) : null;
        }

        private Action<XmlWriter> Describe(AnimateEffectBehavior effect)
        {
            TransitionFilterRow row = TransitionFilterTable.Find(effect.Filter, out bool isExact);
            if (!isExact)
            {
                Report("filter");
            }

            return xml =>
            {
                Smil(xml, "type", row.Type);
                Smil(xml, "subtype", row.Subtype);
                Smil(xml, "direction", row.IsReverse ? "reverse" : null);
                Smil(xml, "mode", effect.Transition == FilterTransition.Out ? "out" : null);
            };
        }

        private Action<XmlWriter>? Describe(CommandBehavior command)
        {
            if (command.Kind == CommandKind.Verb)
            {
                string verb = OdfNumber.Format((long)(command.VerbIndex ?? 0));
                return xml =>
                {
                    Anim(xml, "command", "verb");
                    Start(xml, "param");
                    Anim(xml, "name", "verb");
                    Anim(xml, "value", verb);
                    xml.WriteEndElement();
                };
            }

            if (!command.TryGetMediaCommand(out MediaCommand media))
            {
                return null;
            }

            if (media.Kind is MediaCommandKind.Pause or MediaCommandKind.Resume || media is { Kind: MediaCommandKind.PlayFrom, Seconds: not 0 })
            {
                Report("command");
            }

            string name = media.Kind switch
            {
                MediaCommandKind.Stop => "stop",
                MediaCommandKind.Pause or MediaCommandKind.TogglePause => "toggle-pause",
                _ => "play",
            };
            return xml => Anim(xml, "command", name);
        }

        private void WriteAfterEffect(XmlWriter xml, TimeNode effect)
        {
            var after = AfterAnimation.Read(effect);
            if (after.Kind == AfterAnimationKind.None)
            {
                return;
            }

            bool isDim = after.Kind == AfterAnimationKind.Dim;
            foreach (Target target in TargetsOf(BehaviorTargets.Resolve(effect), isReported: false))
            {
                Start(xml, isDim ? "animateColor" : "set");
                Smil(xml, "begin", after.Kind == AfterAnimationKind.HideAfterAnimation ? owner.IdOf(effect.Timing) + ".end" : null);
                Smil(xml, "dur", "0.001s");
                Smil(xml, "fill", "hold");
                Smil(xml, "targetElement", target.Id);
                Anim(xml, "sub-item", target.SubItem);
                Smil(xml, "attributeName", isDim ? "dim" : "visibility");
                Smil(xml, "to", isDim ? Hex(after.Color) : "hidden");
                Anim(xml, "color-interpolation", isDim ? "rgb" : null);
                Anim(xml, "color-interpolation-direction", isDim ? "clockwise" : null);
                xml.WriteEndElement();
            }
        }

        private void WriteSound(XmlWriter xml, TimeNode effect)
        {
            switch (EffectSound.Read(effect))
            {
                case StartEffectSound start:
                    if (owner._addSound?.Invoke(start.Audio, start.Name) is not { } path)
                    {
                        Report("sound");
                        return;
                    }

                    Start(xml, "audio");
                    Smil(xml, "begin", owner.IdOf(effect.Timing) + ".begin");
                    Smil(xml, "end", "stop-audio");
                    Put(xml, OdfNamespace.Xlink, "href", path);
                    xml.WriteEndElement();
                    break;
                case StopPreviousEffectSound:
                    Start(xml, "command");
                    Smil(xml, "begin", owner.IdOf(effect.Timing) + ".begin");
                    Anim(xml, "command", "stop-audio");
                    xml.WriteEndElement();
                    break;
            }
        }
    }
}
