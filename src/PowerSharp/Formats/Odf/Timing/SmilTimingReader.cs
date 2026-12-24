// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Timing;

/// <summary>The transition of a page that its timing tree has (FR-ODP-300). The page style has the same transition without the exact duration.</summary>
/// <param name="Type">The <c>smil:type</c>.</param>
/// <param name="Subtype">The <c>smil:subtype</c>, or <see langword="null"/>.</param>
/// <param name="IsReverse">Whether the direction is reversed.</param>
/// <param name="FadeColor">The <c>smil:fadeColor</c>, or <see langword="null"/>.</param>
/// <param name="Duration">The duration, or <see langword="null"/>.</param>
/// <param name="StopsSound">Whether it stops the sound that plays.</param>
internal sealed record SmilPageTransition(string? Type, string? Subtype, bool IsReverse, string? FadeColor, TimeSpan? Duration, bool StopsSound);

/// <summary>
/// Reads the SMIL timing tree of a page into the timing of its slide (FR-ODP-290 to FR-ODP-298). What it cannot use is dropped and reported as PS2321, and a container that is left empty goes with it.
/// </summary>
internal sealed class SmilTimingReader
{
    private readonly OdfPartContext _part;

    /// <summary>Initializes the reader.</summary>
    /// <param name="part">The part that has the pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public SmilTimingReader(OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
    }

    /// <summary>Reads the timing of a page. The shapes of the slide are attached.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="pageIds">The IDs of the page.</param>
    /// <param name="elements">The animation elements of the page.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    /// <returns>The transition that the tree has, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/>, <paramref name="pageIds"/> or <paramref name="elements"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The tree has too many nodes or is too deep (PS0511).</exception>
    public SmilPageTransition? Read(Slide slide, IReadOnlyCollection<string> pageIds, IReadOnlyList<OdfStyleElement> elements, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(pageIds);
        ArgumentNullException.ThrowIfNull(elements);
        if (elements.Count == 0)
        {
            return null;
        }

        var run = new Run(_part, slide, new SmilTargetResolver(_part, slide, pageIds), location);
        return run.Read(elements);
    }

    /// <summary>Finds the sound of a reference in the package.</summary>
    /// <param name="part">The part.</param>
    /// <param name="href">The <c>xlink:href</c>, or <see langword="null"/>.</param>
    /// <returns>The audio among the media of the presentation, and its name; or <see langword="null"/>.</returns>
    internal static (BlobId Audio, string Name)? FindSound(OdfPartContext part, string? href)
    {
        if (string.IsNullOrWhiteSpace(href) || OdfMediaReader.FindAudio(part.Document, href.Trim()) is not { } sound)
        {
            return null;
        }

        return (sound.Data, Uri.UnescapeDataString(href.Trim().Split('/')[^1]));
    }

    // What a node passes on to what it holds.
    private readonly record struct Inherited(TimeNodeFill? Fill, TimeNodeRestart? Restart, AnimationTarget? Target);

    // What an effect has besides its behaviors.
    private sealed class Effect(ParallelTimeNode node, string? id)
    {
        public ParallelTimeNode Node { get; } = node;

        public string? Id { get; } = id;

        public AfterAnimation? After { get; set; }

        public EffectSound? Sound { get; set; }
    }

    private sealed class Run
    {
        private readonly OdfPartContext _part;
        private readonly Slide _slide;
        private readonly SmilTargetResolver _targets;
        private readonly SmilBehaviorReader _behaviors;
        private readonly DiagnosticLocation? _location;
        private readonly SlideTiming _timing;
        private readonly Dictionary<string, TimeNode> _nodes = new(StringComparer.Ordinal);
        private readonly List<(ConditionList List, TimeNode Node, string Text)> _conditions = [];
        private readonly List<Effect> _effects = [];
        private readonly List<(string Id, AfterAnimation After, TimeNode Place)> _afterEffects = [];
        private SmilPageTransition? _transition;
        private long _count;

        public Run(OdfPartContext part, Slide slide, SmilTargetResolver targets, DiagnosticLocation? location)
        {
            _part = part;
            _slide = slide;
            _targets = targets;
            _location = location;
            _behaviors = new SmilBehaviorReader(Report, part.Document.Options.UseRoundTripMarkers);
            _timing = slide.GetOrCreateTiming();
        }

        public SmilPageTransition? Read(IReadOnlyList<OdfStyleElement> elements)
        {
            foreach (OdfStyleElement element in elements)
            {
                if (element.LocalName == "par" && NodeTypeOf(element) is "timing-root" or null)
                {
                    Count(1);
                    ReadRoot(element);
                }
                else
                {
                    ReadUnderRoot(element, 1, default);
                }
            }

            foreach ((ConditionList list, TimeNode node, string text) in _conditions)
            {
                if (node.FindTiming() is not null)
                {
                    ReadConditions(list, text);
                }
            }

            Complete();
            if (_timing.Root.Children.Count == 0)
            {
                _slide.SetTiming(null);
            }

            return _transition;
        }

        private static string? NodeTypeOf(OdfStyleElement element)
        {
            return element.GetAttribute(OdfNamespace.Presentation, "node-type")?.Trim();
        }

        private static string? IdOf(OdfStyleElement element)
        {
            string? id = element.GetAttribute(OdfNamespace.Xml, "id") ?? element.GetAttribute(OdfNamespace.Anim, "id");
            return string.IsNullOrWhiteSpace(id) ? null : id.Trim();
        }

        private static string? Smil(OdfStyleElement element, string localName)
        {
            return SmilBehaviorReader.Smil(element, localName);
        }

        private static TimeValue ToTime(TimeSpan time)
        {
            return TimeValue.FromMilliseconds((uint)Math.Clamp(Math.Round(time.TotalMilliseconds, MidpointRounding.AwayFromZero), 0, TimeValue.MaxMilliseconds));
        }

        private void Report(string what)
        {
            _part.Document.Losses.Report(DiagnosticDescriptors.TimingNodeOrKeySplineDropped, _location, deduplicationKey: "odf.timing:" + OdfNumber.Format((long)_slide.Id) + ":" + what);
        }

        private void Count(int depth)
        {
            _part.Scope.Cancellation.ThrowIfCancellationRequested();
            _part.Document.Limits.RequireTimingNodes(_part.Scope.Diagnostics, ++_count, _location);
            _part.Document.Limits.RequireTimingDepth(_part.Scope.Diagnostics, depth, _location);
        }

        private void ReadRoot(OdfStyleElement root)
        {
            Inherited inherited = Defaults(root, default);
            foreach (OdfStyleElement child in root.Children)
            {
                ReadUnderRoot(child, 2, inherited);
            }
        }

        private void ReadUnderRoot(OdfStyleElement element, int depth, Inherited inherited)
        {
            if (element.Namespace == OdfNamespace.Anim && element.LocalName == "seq")
            {
                switch (NodeTypeOf(element))
                {
                    case "main-sequence":
                        Count(depth);
                        ReadSequence(element, CanonicalNodes.MainSequence(_timing), null, depth, Defaults(element, inherited));
                        return;
                    case "interactive-sequence":
                        Count(depth);
                        if (TriggerOf(element) is not { } trigger)
                        {
                            Report("interactive-sequence");
                            return;
                        }

                        ReadSequence(element, CanonicalNodes.InteractiveSequence(_timing, trigger), trigger, depth, Defaults(element, inherited));
                        return;
                }
            }

            if (!TryReadTransition(element))
            {
                ReadNode(element, _timing.Root, depth, inherited, null);
            }
        }

        // A filter without a target is the transition of the page; it is alone in a container that starts with the page.
        private bool TryReadTransition(OdfStyleElement element)
        {
            if (element.Namespace != OdfNamespace.Anim)
            {
                return false;
            }

            OdfStyleElement? filter = element.LocalName == "transitionFilter" ? element
                : element.LocalName == "par" ? element.Children.FirstOrDefault(static child => child.Is(OdfNamespace.Anim, "transitionFilter")) : null;
            if (filter is null || Smil(filter, "targetElement") is { } id && !_targets.IsPage(id))
            {
                return false;
            }

            TimeSpan? duration = OdfClockValue.TryParseDuration(Smil(filter, "dur") ?? string.Empty, out OdfSmilTime time) && time.Kind == OdfSmilTimeKind.Offset ? time.Offset : null;
            _transition ??= new SmilPageTransition(
                Smil(filter, "type"),
                Smil(filter, "subtype"),
                Smil(filter, "direction") == "reverse",
                Smil(filter, "fadeColor"),
                duration,
                element.Children.Any(static child => child.Is(OdfNamespace.Anim, "command") && child.GetAttribute(OdfNamespace.Anim, "command")?.Trim() == "stop-audio"));
            return true;
        }

        // LibreOffice puts the click on each group, OpenOffice.org and ODF allow it on the sequence.
        private TimeCondition? TriggerOf(OdfStyleElement sequence)
        {
            foreach (string? begin in sequence.Children.Select(static child => Smil(child, "begin")).Prepend(Smil(sequence, "begin")))
            {
                foreach (string part in begin?.Split(';') ?? [])
                {
                    if (ParseCondition(part) is { Event: TriggerEvent.OnClick, Target: ElementReference { Kind: ElementTargetKind.Shape, ShapeId: { } shape } })
                    {
                        return CanonicalNodes.ClickOn(shape);
                    }
                }
            }

            return null;
        }

        private void ReadSequence(OdfStyleElement element, SequenceTimeNode sequence, TimeCondition? trigger, int depth, Inherited inherited)
        {
            foreach (OdfStyleElement child in element.Children)
            {
                ReadNode(child, sequence, depth + 1, inherited, null, node => SetClickGroupStart(node, sequence, trigger, Smil(child, "begin")));
            }

            if (sequence.Children.Count == 0)
            {
                EffectNodes.Detach(sequence);
            }
        }

        // The groups of a sequence wait for a click. PowerPoint writes that as an indefinite delay, except for a first group that does not wait.
        private void SetClickGroupStart(TimeNode group, SequenceTimeNode sequence, TimeCondition? trigger, string? begin)
        {
            bool isFirst = ReferenceEquals(sequence.Children[0], group);
            bool isWaiting = begin is null or "next" or "indefinite" || (trigger is not null && ParseCondition(begin.Split(';')[0]) is { Event: TriggerEvent.OnClick });
            ConditionList conditions = group.Timing.StartConditions;
            if (isWaiting)
            {
                conditions.Add(new TimeCondition(delay: trigger is not null && isFirst ? TimeValue.Zero : TimeValue.Indefinite));
            }
            else if (isFirst && trigger is null && OdfClockValue.TryParse(begin, allowSign: true, out TimeSpan offset) && offset <= TimeSpan.Zero)
            {
                conditions.Add(new TimeCondition(delay: TimeValue.Indefinite));
                conditions.Add(new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(sequence.Timing.Id)));
            }
            else
            {
                _conditions.Add((conditions, group, begin!));
            }
        }

        private void ReadNode(OdfStyleElement element, TimeNode parent, int depth, Inherited inherited, Effect? effect, Action<TimeNode>? setStart = null)
        {
            Count(depth);
            if (element.Namespace != OdfNamespace.Anim)
            {
                Report(element.LocalName);
                return;
            }

            if (element.LocalName is not ("par" or "seq" or "iterate"))
            {
                ReadLeaf(element, parent, inherited, effect, setStart);
                return;
            }

            TimeNode node = element.LocalName == "seq" ? new SequenceTimeNode { Concurrent = true, NextAction = NextAction.Seek } : new ParallelTimeNode();
            parent.Children.Add(node);
            Register(element, node);
            inherited = Defaults(element, inherited);
            ReadTimes(element, node, inherited, setStart);
            if (element.LocalName == "iterate")
            {
                inherited = ReadIteration(element, node, inherited);
            }

            if (ReadPreset(element, node))
            {
                effect = new Effect((ParallelTimeNode)node, IdOf(element));
                _effects.Add(effect);
            }

            foreach (OdfStyleElement child in element.Children)
            {
                ReadNode(child, node, depth + 1, inherited, effect);
            }

            if (node.ChildrenOrNull is null or { Count: 0 })
            {
                EffectNodes.Detach(node);
            }
        }

        private void Register(OdfStyleElement element, TimeNode node)
        {
            if (IdOf(element) is { } id)
            {
                _ = _nodes.TryAdd(id, node);
            }
        }

        private void ReadLeaf(OdfStyleElement element, TimeNode parent, Inherited inherited, Effect? effect, Action<TimeNode>? setStart)
        {
            if (element.LocalName == "param" || TryReadAfterEffect(element, parent, effect) || TryReadSound(element, effect))
            {
                return;
            }

            AnimationTarget? target = Smil(element, "targetElement") is { Length: > 0 } id
                ? _targets.Resolve(id, element.GetAttribute(OdfNamespace.Anim, "sub-item"))
                : inherited.Target;
            if (target is null)
            {
                Report("targetElement");
                return;
            }

            if (_behaviors.Read(element, target) is { } behavior)
            {
                parent.Children.Add(behavior);
                Register(element, behavior);
                ReadTimes(element, behavior, inherited, setStart);
            }
        }

        // What happens to the object after the effect is a behavior of the effect that starts with the next click or at the end, or one of another group that names the effect as its master.
        private bool TryReadAfterEffect(OdfStyleElement element, TimeNode parent, Effect? effect)
        {
            string? master = element.GetAttribute(OdfNamespace.Presentation, "master-element")?.Trim();
            string? name = Smil(element, "attributeName");
            string? begin = Smil(element, "begin");
            AfterAnimation? after = null;
            if (element.LocalName == "animateColor" && name == "dim" && Smil(element, "to") is { } to && OdfColor.TryParse(to, out Rgb24 color))
            {
                after = AfterAnimation.Dim(ColorSpec.FromSrgb(color));
            }
            else if (element.LocalName == "set" && name == "visibility" && Smil(element, "to") == "hidden")
            {
                bool isAtEnd = effect?.Id is { } id && begin?.StartsWith(id + ".end", StringComparison.Ordinal) == true;
                after = isAtEnd ? AfterAnimation.HideAfterAnimation
                    : master is not null || (begin is null && effect is { Node.Timing.PresetClass: not EffectClass.Exit }) ? AfterAnimation.HideOnNextClick
                    : null;
            }

            if (after is null)
            {
                return false;
            }

            if (master is { Length: > 0 } && master != effect?.Id)
            {
                _afterEffects.Add((master, after, parent));
                return true;
            }

            if (effect is null)
            {
                return false;
            }

            effect.After = after;
            return true;
        }

        private bool TryReadSound(OdfStyleElement element, Effect? effect)
        {
            if (element.LocalName == "command" && element.GetAttribute(OdfNamespace.Anim, "command")?.Trim() == "stop-audio" && effect is not null)
            {
                effect.Sound = new StopPreviousEffectSound();
                return true;
            }

            if (element.LocalName != "audio")
            {
                return false;
            }

            if (effect is null)
            {
                Report("audio");
            }
            else if (FindSound(_part, element.GetAttribute(OdfNamespace.Xlink, "href")) is { } sound)
            {
                effect.Sound = new StartEffectSound(sound.Audio, sound.Name);
            }
            else
            {
                Report("audio");
            }

            return true;
        }

        // The values that hold for everything in a container that has none of its own.
        private static Inherited Defaults(OdfStyleElement element, Inherited inherited)
        {
            string? fill = Smil(element, "fillDefault");
            string? restart = Smil(element, "restartDefault");
            return inherited with
            {
                Fill = fill is null or "inherit" ? inherited.Fill : FillOf(fill),
                Restart = restart is null or "inherit" ? inherited.Restart : RestartOf(restart),
            };
        }

        private static TimeNodeFill? FillOf(string? text)
        {
            return text switch
            {
                "remove" => TimeNodeFill.Remove,
                "freeze" => TimeNodeFill.Freeze,
                "hold" => TimeNodeFill.Hold,
                "transition" => TimeNodeFill.Transition,
                _ => null,
            };
        }

        private static TimeNodeRestart? RestartOf(string? text)
        {
            return text switch
            {
                "always" => TimeNodeRestart.Always,
                "whenNotActive" => TimeNodeRestart.WhenNotActive,
                "never" => TimeNodeRestart.Never,
                _ => null,
            };
        }

        private void ReadTimes(OdfStyleElement element, TimeNode node, Inherited inherited, Action<TimeNode>? setStart)
        {
            CommonTimeNode timing = node.Timing;
            timing.Fill = Smil(element, "fill") is { } fill && fill != "default" ? FillOf(fill) : inherited.Fill;
            timing.Restart = Smil(element, "restart") is { } restart && restart != "default" ? RestartOf(restart) : inherited.Restart;
            timing.Duration = ReadDuration(element, "dur");
            if (node is CommandBehavior)
            {
                // ODF gives a command no length. PowerPoint writes one, and that the command stays in effect.
                string? marked = _part.Document.Options.UseRoundTripMarkers ? element.GetAttribute(OdfNamespace.PowerSharp, "duration") : null;
                timing.Duration ??= marked is not null && OdfClockValue.TryParseDuration(marked, out OdfSmilTime length) && length.Kind == OdfSmilTimeKind.Offset ? ToTime(length.Offset) : TimeValue.FromMilliseconds(1);
                timing.Fill ??= TimeNodeFill.Hold;
            }

            timing.RepeatDuration = ReadDuration(element, "repeatDur");
            timing.RepeatCount = Smil(element, "repeatCount") switch
            {
                null => null,
                "indefinite" => RepeatCount.Indefinite,
                { } text when OdfNumber.TryParseDouble(text, out double count) && count is > 0 and <= RepeatCount.MaxCount => RepeatCount.FromCount(count),
                _ => Invalid<RepeatCount>("repeatCount"),
            };
            timing.EndSync = Smil(element, "endsync") switch
            {
                "first" => EndWith(RuntimeNode.First),
                "last" => EndWith(RuntimeNode.Last),
                "all" => EndWith(RuntimeNode.All),
                _ => null,
            };
            timing.Accelerate = ReadShare(element, "accelerate");
            timing.Decelerate = ReadShare(element, "decelerate");
            if (Smil(element, "autoReverse") is { } reverse)
            {
                timing.AutoReverse = OdfBoolean.TryParse(reverse, out bool isReversed) ? isReversed ? true : null : Invalid<bool>("autoReverse");
            }

            if (setStart is not null)
            {
                setStart(node);
            }
            else if (Smil(element, "begin") is { } begin)
            {
                _conditions.Add((timing.StartConditions, node, begin));
            }

            if (Smil(element, "end") is { } end)
            {
                _conditions.Add((timing.EndConditions, node, end));
            }
        }

        private static TimeCondition EndWith(RuntimeNode node)
        {
            return new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(node));
        }

        private T? Invalid<T>(string what)
            where T : struct
        {
            Report(what);
            return null;
        }

        private TimeValue? ReadDuration(OdfStyleElement element, string name)
        {
            return Smil(element, name) is not { } text ? null
                : OdfClockValue.TryParseDuration(text, out OdfSmilTime time) ? time.Kind switch
                {
                    OdfSmilTimeKind.Offset => ToTime(time.Offset),
                    OdfSmilTimeKind.Indefinite => TimeValue.Indefinite,
                    _ => null,
                }
                : Invalid<TimeValue>(name);
        }

        private Ratio? ReadShare(OdfStyleElement element, string name)
        {
            return Smil(element, name) is not { } text ? null
                : !OdfNumber.TryParseDouble(text, out double share) || share is < 0 or > 1 ? Invalid<Ratio>(name)
                : share == 0 ? null : Ratio.FromFraction(share);
        }

        private Inherited ReadIteration(OdfStyleElement element, TimeNode node, Inherited inherited)
        {
            IterationUnit unit = element.GetAttribute(OdfNamespace.Anim, "iterate-type")?.Trim() switch
            {
                "by-word" => IterationUnit.Word,
                "by-letter" => IterationUnit.Letter,
                _ => IterationUnit.Element,
            };
            string interval = element.GetAttribute(OdfNamespace.Anim, "iterate-interval") ?? string.Empty;
            node.Timing.Iterate = (OdfDuration.TryParse(interval, out TimeSpan time) || OdfClockValue.TryParse(interval, allowSign: false, out time)) && time >= TimeSpan.Zero
                ? new TextIteration(unit, false, ToTime(time))
                : new TextIteration(unit, false, TimeValue.Zero);
            return Smil(element, "targetElement") is { Length: > 0 } id ? inherited with { Target = _targets.Resolve(id, element.GetAttribute(OdfNamespace.Anim, "sub-item")) } : inherited;
        }

        // Returns whether the node is an effect.
        private bool ReadPreset(OdfStyleElement element, TimeNode node)
        {
            CommonTimeNode timing = node.Timing;
            timing.NodeType = NodeTypeOf(element) switch
            {
                "on-click" => TimeNodeType.ClickEffect,
                "with-previous" => TimeNodeType.WithEffect,
                "after-previous" => TimeNodeType.AfterEffect,
                _ => null,
            };
            string? classText = element.GetAttribute(OdfNamespace.Presentation, "preset-class")?.Trim();
            string? id = element.GetAttribute(OdfNamespace.Presentation, "preset-id")?.Trim();
            if (node is not ParallelTimeNode || (classText is null && timing.NodeType is null))
            {
                return false;
            }

            EffectClass effectClass = classText switch
            {
                "entrance" => EffectClass.Entrance,
                "exit" => EffectClass.Exit,
                "emphasis" => EffectClass.Emphasis,
                "motion-path" => EffectClass.MotionPath,
                "ole-action" => EffectClass.OleVerb,
                "media-call" => EffectClass.MediaCall,
                _ => ClassOf(element),
            };
            int preset = 0;
            if (AnimationPresetTable.TryFind(id, out AnimationPresetRow row))
            {
                (effectClass, preset) = (row.Class, row.PresetId);
            }
            else if (effectClass == EffectClass.MediaCall)
            {
                preset = CommandOf(element) switch { "toggle-pause" => 2, "stop" => 3, _ => 1 };
            }
            else if (effectClass == EffectClass.OleVerb)
            {
                preset = 1;
            }
            else if (!string.IsNullOrEmpty(id))
            {
                ReportPreset(id);
            }

            timing.PresetClass = effectClass;
            timing.PresetId = preset;
            string? subtype = element.GetAttribute(OdfNamespace.Presentation, "preset-sub-type");
            if (AnimationPresetTable.ParseSubtype(subtype) is { } known)
            {
                timing.PresetSubtype = known;
            }
            else
            {
                timing.PresetSubtype = 0;
                ReportPreset(id + "/" + subtype);
            }

            if (element.GetAttribute(OdfNamespace.Presentation, "group-id") is { } group && OdfNumber.TryParseInt32(group, out int number) && number >= 0)
            {
                timing.GroupId = (uint)number;
            }

            return true;
        }

        private void ReportPreset(string name)
        {
            _part.Document.Losses.Report(DiagnosticDescriptors.UnknownAnimationPreset, _location, deduplicationKey: "odf.preset:" + name);
        }

        private static string? CommandOf(OdfStyleElement effect)
        {
            return effect.Children.Select(static child => child.GetAttribute(OdfNamespace.Anim, "command")?.Trim()).FirstOrDefault(static command => command is not null);
        }

        // The class of a custom effect: what it does to the visibility tells.
        private static EffectClass ClassOf(OdfStyleElement effect)
        {
            foreach (OdfStyleElement child in effect.Children)
            {
                if (child.LocalName == "set" && Smil(child, "attributeName") == "visibility")
                {
                    return Smil(child, "to") == "hidden" ? EffectClass.Exit : EffectClass.Entrance;
                }
            }

            return effect.Children.Any(static child => child.LocalName == "animateMotion") ? EffectClass.MotionPath : EffectClass.Emphasis;
        }

        private void ReadConditions(ConditionList list, string text)
        {
            foreach (string part in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (ParseCondition(part) is { } condition)
                {
                    list.Add(condition);
                }
                else
                {
                    Report("begin");
                }
            }
        }

        // An offset, a word, or "<id>.<event>" or "<event>" with an offset. An ID can have a minus and a period.
        private TimeCondition? ParseCondition(string text)
        {
            text = text.Trim();
            if (text == "indefinite")
            {
                return new TimeCondition(delay: TimeValue.Indefinite);
            }

            if (OdfClockValue.TryParse(text, allowSign: true, out TimeSpan offset))
            {
                return new TimeCondition(delay: Delay(offset));
            }

            int sign = text.LastIndexOfAny(['+', '-']);
            if (sign > 0 && OdfClockValue.TryParse(text.AsSpan(sign), allowSign: true, out offset))
            {
                text = text[..sign].TrimEnd();
            }

            TimeValue delay = Delay(offset);
            int period = text.LastIndexOf('.');
            string word = text[(period + 1)..];
            string? id = period > 0 ? text[..period] : null;
            if (id is null)
            {
                return EventOf(word) is { } alone ? new TimeCondition(alone, delay, ElementReference.ForSlide()) : null;
            }

            if (_nodes.TryGetValue(id, out TimeNode? node))
            {
                return word is "begin" or "end" ? new TimeCondition(word == "begin" ? TriggerEvent.Begin : TriggerEvent.End, delay, new TimeNodeReference(node.Timing.Id)) : null;
            }

            ElementReference? element = _targets.FindShape(id) is { } shape ? ElementReference.ForShape(shape.Id) : _targets.IsPage(id) ? ElementReference.ForSlide() : null;
            return element is not null && EventOf(word) is { } trigger ? new TimeCondition(trigger, delay, element) : null;
        }

        private TimeValue Delay(TimeSpan offset)
        {
            if (offset < TimeSpan.Zero)
            {
                Report("offset");
            }

            return ToTime(offset);
        }

        private static TriggerEvent? EventOf(string word)
        {
            return word switch
            {
                "begin" => TriggerEvent.OnBegin,
                "end" => TriggerEvent.OnEnd,
                "click" => TriggerEvent.OnClick,
                "dblclick" or "double-click" => TriggerEvent.OnDoubleClick,
                "mouseover" or "mouse-enter" => TriggerEvent.OnMouseOver,
                "mouseout" or "mouse-leave" => TriggerEvent.OnMouseOut,
                "next" => TriggerEvent.OnNext,
                "prev" or "previous" => TriggerEvent.OnPrevious,
                "stop-audio" => TriggerEvent.OnStopAudio,
                _ => null,
            };
        }

        private void Complete()
        {
            foreach ((string id, AfterAnimation after, TimeNode place) in _afterEffects)
            {
                if (_nodes.GetValueOrDefault(id) is { } master && _effects.Find(effect => ReferenceEquals(effect.Node, master)) is { } effect)
                {
                    bool isSameClick = after.Kind != AfterAnimationKind.Dim && ClickOf(place) is { } click && ReferenceEquals(click, ClickOf(master));
                    effect.After = isSameClick ? AfterAnimation.HideAfterAnimation : after;
                }
                else
                {
                    Report("master-element");
                }
            }

            foreach (Effect effect in _effects)
            {
                if (effect.Node.FindTiming() is null)
                {
                    continue;
                }

                EffectSound.Write(effect.Node, effect.Sound);
                effect.After?.Write(effect.Node);
            }

            _targets.DeriveBuilds(_timing);
        }

        // The click group that a node is in: the child of a sequence.
        private static TimeNode? ClickOf(TimeNode node)
        {
            TimeNode? click = node;
            while (click is not null && click.Parent is not SequenceTimeNode)
            {
                click = click.Parent as TimeNode;
            }

            return click;
        }
    }
}
