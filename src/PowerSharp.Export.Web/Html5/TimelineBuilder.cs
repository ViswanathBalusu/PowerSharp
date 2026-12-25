// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Web.Html5;

/// <summary>The animation of a slide for its page.</summary>
/// <param name="Data">What the player plays.</param>
/// <param name="Final">What looks different from the drawing after the last step, which a page without its script shows.</param>
internal sealed record SlidePlay(TimelineSlide Data, IReadOnlyList<TimelineInitial> Final);

/// <summary>
/// Turns the compiled timeline of a slide into the data of the player (T30.15.02, FR-WEB-162 to FR-WEB-167). The states of the engine are sampled, so that every effect has the values that a viewer sees, whatever else runs at the time.
/// </summary>
internal sealed class TimelineBuilder
{
    // A long step has fewer samples per second.
    private const int MaxSamples = 3600;
    private const int MaxTriggerClicks = 32;
    private const double MaxPass = 60_000;

    // Just before a moment, in milliseconds.
    private const double Before = 0.01;

    private readonly SlideEntry _entry;
    private readonly SlideTimeline _timeline;
    private readonly IReadOnlyList<SlideLayer> _layers;
    private readonly TrackSampler _sampler;
    private readonly DiagnosticsReporter _reporter;
    private readonly CancellationToken _ct;

    // What each layer looks like where the player is, and the properties that go on without an end with the step in which that is over.
    private readonly TrackValue[][] _held;
    private readonly Dictionary<(int Layer, int Property), int> _endless = [];

    private TimelineBuilder(SlideEntry entry, SlideTimeline timeline, IReadOnlyList<SlideLayer> layers, SizeF page, DiagnosticsReporter reporter, CancellationToken ct)
    {
        _entry = entry;
        _timeline = timeline;
        _layers = layers;
        _sampler = new TrackSampler(page);
        _reporter = reporter;
        _ct = ct;
        _held = [.. layers.Select(static _ => TrackSampler.Declared.ToArray())];
    }

    /// <summary>Builds the data of a slide.</summary>
    /// <param name="entry">The slide.</param>
    /// <param name="timeline">Its timeline.</param>
    /// <param name="layers">Its layers.</param>
    /// <param name="page">Its size in points.</param>
    /// <param name="hasTransition">Whether the transition is written.</param>
    /// <param name="hasSteps">Whether the effects are written; without them the slide shows its last state.</param>
    /// <param name="reporter">Gets the effects and transitions that something simpler takes the place of.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The data.</returns>
    public static SlidePlay Build(
        SlideEntry entry, SlideTimeline timeline, IReadOnlyList<SlideLayer> layers, SizeF page, bool hasTransition, bool hasSteps, DiagnosticsReporter reporter, CancellationToken ct)
    {
        return new TimelineBuilder(entry, timeline, layers, page, reporter, ct).Build(hasTransition, hasSteps);
    }

    private SlidePlay Build(bool hasTransition, bool hasSteps)
    {
        foreach (EffectPart part in _timeline.InitiallyHidden)
        {
            foreach (int layer in FindLayers(part).Where(layer => _layers[layer].Part.Part == part.Part))
            {
                _held[layer][(int)TrackProperty.Visibility] = TrackSampler.Hidden;
            }
        }

        IReadOnlyList<TimelineInitial> initial = GetLook();
        ILookup<int, EffectRun> runs = _timeline.GetEffectRuns().ToLookup(static run => run.Step);
        var steps = new List<TimelineStepData>();
        for (int step = 0; step <= _timeline.ClickCount; step++)
        {
            steps.Add(new TimelineStepData([.. BuildEffects(step, 0, _timeline.GetSettled(step), [.. runs[step]], null), .. GetMedia(step)]));
        }

        IReadOnlyList<TimelineInitial> final = GetLook();
        List<TimelineTrigger> triggers = hasSteps ? BuildTriggers() : [];
        var advance = new TimelineAdvance(_timeline.Transition.AdvanceOnClick, _timeline.Transition.AdvanceAfter is { } after ? TimelineDocument.Round(after.TotalMilliseconds) : null);
        TimelineTransition? transition = hasTransition ? TransitionMapper.Map(_timeline.Transition, _entry.Reference, _reporter) : null;
        return new SlidePlay(new TimelineSlide(_entry.Slide.Id, _entry.Position, advance, transition, hasSteps ? initial : final, hasSteps ? steps : [new TimelineStepData([])], triggers), final);
    }

    private IEnumerable<int> FindLayers(EffectPart part)
    {
        AnimatedPart kind = part.Part == AnimatedPart.Element ? AnimatedPart.Shape : part.Part;
        for (int i = 0; i < _layers.Count; i++)
        {
            EffectPart own = _layers[i].Part;
            if (own.ShapeId == part.ShapeId && own.Part == kind && (kind != AnimatedPart.Text || (own.Start == part.Start && own.Length == part.Length)))
            {
                yield return i;
            }
        }
    }

    private List<TimelineInitial> GetLook()
    {
        var look = new List<TimelineInitial>();
        for (int i = 0; i < _layers.Count; i++)
        {
            for (int k = 0; k < TrackSampler.PropertyCount; k++)
            {
                if (!_held[i][k].Equals(TrackSampler.Declared[k]))
                {
                    var property = (TrackProperty)k;
                    look.Add(new TimelineInitial(_layers[i].Name, TrackSampler.GetName(property), TrackSampler.Format(property, _held[i][k], _layers[i]), TrackSampler.GetColorPart(property)));
                }
            }
        }

        return look;
    }

    private Frame Sample(int step, double time, TimelineInput? input)
    {
        SlideAnimationState state = _timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(time)), input);
        var values = new TrackValue[_layers.Count][];
        bool[] fellBack = new bool[_layers.Count];
        TargetAnimationState? shape = null;
        uint shapeId = 0;
        int range = 0;
        for (int i = 0; i < values.Length; i++)
        {
            SlideLayer layer = _layers[i];
            if (shape is null || shapeId != layer.Part.ShapeId)
            {
                (shapeId, shape, range) = (layer.Part.ShapeId, state.Shapes[layer.Part.ShapeId], 0);
            }

            // The ranges of a shape are in the order in which its layers were made.
            AnimatedState own = layer.Part.Part switch
            {
                AnimatedPart.Background => shape.Background!,
                AnimatedPart.Text => shape.TextRanges[range++],
                _ => shape,
            };
            (values[i], fellBack[i]) = _sampler.GetValues(own, layer);
        }

        return new Frame(time, values, fellBack);
    }

    // The effects that start in a step from a time on, until the time at which everything with an end is over.
    private List<TimelineEffect> BuildEffects(int step, double from, double until, IReadOnlyList<EffectRun> runs, TimelineInput? input)
    {
        if (_layers.Count == 0)
        {
            return [];
        }

        double end = Math.Max(until, runs.Select(static run => run.Begin + GetLength(run)).DefaultIfEmpty(from).Max());
        List<Frame> frames = GetFrames(step, from, end, runs, input);
        var effects = new List<TimelineEffect>();
        var covered = new List<(int Layer, int Property, double From, double To)>();
        foreach (EffectRun run in runs)
        {
            AddRun(effects, covered, frames, run);
        }

        AddOthers(effects, covered, frames, step);
        Frame last = frames[^1];
        for (int i = 0; i < _held.Length; i++)
        {
            for (int k = 0; k < TrackSampler.PropertyCount; k++)
            {
                _held[i][k] = last.Values[i][k];
            }
        }

        // The same moment keeps the order of the timeline.
        return [.. effects.Select(effect => effect with { DelayMs = TimelineDocument.Round(effect.DelayMs - from) }).OrderBy(static effect => effect.DelayMs)];
    }

    private List<Frame> GetFrames(int step, double from, double end, IReadOnlyList<EffectRun> runs, TimelineInput? input)
    {
        var times = new SortedSet<double> { from, end };
        foreach (EffectRun run in runs)
        {
            double begin = run.Begin;
            double stop = begin + GetLength(run);
            _ = times.Add(begin);
            _ = times.Add(stop);
            if (begin - Before > from)
            {
                _ = times.Add(begin - Before);
            }

            if (stop - Before > begin)
            {
                _ = times.Add(stop - Before);
            }

            double interval = Math.Max(TrackSampler.Interval, (stop - begin) / MaxSamples);
            for (int i = 1; begin + (i * interval) < stop - Before; i++)
            {
                _ = times.Add(begin + (i * interval));
            }
        }

        var frames = new List<Frame>(times.Count);
        foreach (double time in times)
        {
            _ct.ThrowIfCancellationRequested();
            frames.Add(Sample(step, time, input));
        }

        return frames;
    }

    // One pass of an effect that has no end.
    private static double GetLength(EffectRun run)
    {
        return !double.IsInfinity(run.Duration) ? run.Duration : run.Pass is > 0 and <= MaxPass ? run.Pass : 0;
    }

    private static bool Changes(EffectRun run, int property)
    {
        VisualChange kinds = (TrackProperty)property switch
        {
            TrackProperty.Visibility => VisualChange.Visibility,
            TrackProperty.Opacity => VisualChange.Fade | VisualChange.Wipe,
            TrackProperty.Transform => VisualChange.Motion,
            TrackProperty.ClipPath => VisualChange.Wipe | VisualChange.Fade,
            _ => VisualChange.Look,
        };
        return (run.Changes & kinds) != 0;
    }

    private void AddRun(List<TimelineEffect> effects, List<(int Layer, int Property, double From, double To)> covered, List<Frame> frames, EffectRun run)
    {
        double begin = run.Begin;
        double stop = begin + GetLength(run);
        bool isEndless = double.IsInfinity(run.Duration) && stop > begin;
        int first = frames.FindIndex(frame => frame.Time == begin);
        int last = isEndless ? frames.FindLastIndex(frame => frame.Time < stop) : frames.FindIndex(frame => frame.Time == stop);
        int[] layers = [.. run.Parts.SelectMany(FindLayers).Distinct()];
        bool fellBack = layers.Any(layer => Enumerable.Range(first, last - first + 1).Any(i => frames[i].FellBack[layer])) || (layers.Length == 0 && run.Changes != VisualChange.None);
        bool wasAdded = false;
        foreach (int layer in layers)
        {
            TrackValue[] before = first == 0 ? _held[layer] : frames[first - 1].Values[layer];
            int[] changed = [.. Enumerable.Range(0, TrackSampler.PropertyCount)
                .Where(property => Changes(run, property) && Enumerable.Range(first, last - first + 1).Any(i => !frames[i].Values[layer][property].Equals(before[property])))];
            if (changed.Length == 0)
            {
                continue;
            }

            // One part of a text has only its own share of the effect on the whole text.
            (int from, int to) = (first, last);
            if (layers.Length > 1 && !isEndless)
            {
                while (from < last && changed.All(property => frames[from].Values[layer][property].Equals(before[property])))
                {
                    from++;
                }

                while (to > from && changed.All(property => frames[to - 1].Values[layer][property].Equals(frames[last].Values[layer][property])))
                {
                    to--;
                }
            }

            // A target that hides when its effect is over has that in the track of the effect.
            const int Visibility = (int)TrackProperty.Visibility;
            bool hides = run.Class != EffectClass.Exit && to > from && !isEndless && changed.Contains(Visibility)
                && frames[to].Values[layer][Visibility].Equals(TrackSampler.Hidden) && !frames[to - 1].Values[layer][Visibility].Equals(TrackSampler.Hidden);
            effects.Add(CreateEffect(frames, layer, changed, from, to, isEndless ? stop : null, run) with { After = hides ? "hide" : null });
            wasAdded = true;
            foreach (int property in changed)
            {
                covered.Add((layer, property, frames[from].Time, frames[to].Time));
                _ = _endless.Remove((layer, property));
                if (isEndless)
                {
                    _endless[(layer, property)] = run.EndStep;
                }
            }
        }

        // An effect that a page cannot show still takes its time.
        if (!wasAdded && run.Class != EffectClass.MediaCall && layers.Length > 0 && !isEndless && stop > begin)
        {
            effects.Add(CreateEffect(frames, layers[0], [], first, last, null, run));
        }

        if (fellBack)
        {
            string reference = run.Reference?.ToString() ?? _entry.Reference;
            _reporter.Report(DiagnosticDescriptors.AnimationEffectsFellBack, deduplicationKey: "PS3011 " + reference, elementRef: reference);
        }
    }

    // What changes although no effect runs: a target that hides or dims at the next click, or an effect that ends without its result.
    private void AddOthers(List<TimelineEffect> effects, List<(int Layer, int Property, double From, double To)> covered, List<Frame> frames, int step)
    {
        for (int layer = 0; layer < _layers.Count; layer++)
        {
            for (int property = 0; property < TrackSampler.PropertyCount; property++)
            {
                bool isEndless = _endless.TryGetValue((layer, property), out int endStep);
                if (isEndless && endStep != step)
                {
                    continue;
                }

                TrackValue before = _held[layer][property];
                for (int i = 0; i < frames.Count; i++)
                {
                    TrackValue value = frames[i].Values[layer][property];
                    double time = frames[i].Time;
                    bool isEnd = isEndless && i == 0;
                    if ((!value.Equals(before) || isEnd) && !covered.Any(own => own.Layer == layer && own.Property == property && own.From <= time && time <= own.To))
                    {
                        TimelineEffect effect = CreateEffect(frames, layer, [property], i, i, null, null);
                        effects.Add(effect);
                        NoteAfter(effects, effect, (TrackProperty)property);
                    }

                    before = value;
                }

                if (isEndless)
                {
                    _ = _endless.Remove((layer, property));
                }
            }
        }
    }

    // FR-WEB-167: the effect before says what becomes of its target when that happens in the same step. A later step only has the change.
    private static void NoteAfter(List<TimelineEffect> effects, TimelineEffect change, TrackProperty property)
    {
        string value = change.Tracks[0].Keyframes[^1].V;
        string? after = property == TrackProperty.Visibility ? value == "hidden" ? "hide" : null : property is TrackProperty.ShapeFill or TrackProperty.TextFill && value.Length > 0 ? value : null;
        int source = after is null ? -1 : effects.FindLastIndex(effect => effect.Target == change.Target && effect.Preset is not null && effect.DelayMs + effect.DurationMs <= change.DelayMs);
        if (source >= 0)
        {
            effects[source] = effects[source] with { After = after };
        }
    }

    private TimelineEffect CreateEffect(List<Frame> frames, int layer, IReadOnlyList<int> properties, int from, int to, double? pass, EffectRun? run)
    {
        double begin = frames[from].Time;
        double length = (pass ?? frames[to].Time) - begin;
        var tracks = new List<TimelineTrack>();
        foreach (int property in properties)
        {
            var times = new List<double>();
            var values = new List<TrackValue>();
            for (int i = from; i <= to; i++)
            {
                TrackValue value = frames[i].Values[layer][property];

                // The sample just before the end is only there for a value that does not stay.
                if (i == to && i > from && values.Count > 1 && frames[i].Time - frames[i - 1].Time < 2 * Before && IsNear(values[^1], value))
                {
                    times.RemoveAt(times.Count - 1);
                    values.RemoveAt(values.Count - 1);
                }

                double time = length <= 0 ? 0 : (frames[i].Time - begin) / length;
                times.Add(i == to && length > 0 ? 1 : i + 1 == to && frames[to].Time - frames[i].Time < 2 * Before ? 1 : time);
                values.Add(value);
            }

            tracks.Add(TrackSampler.ToTrack((TrackProperty)property, _layers[layer], times, values));
        }

        return new TimelineEffect(
            _layers[layer].Name,
            GetClass(run?.Class),
            run is { Class: { } own, PresetId: { } id } ? EffectPresets.Find(own, id)?.Name : null,
            begin,
            TimelineDocument.Round(length),
            pass is not null ? null : run is null || double.IsInfinity(run.RepeatCount) ? 1 : TimelineDocument.Round(run.RepeatCount),
            run?.AutoReverse == true,
            run?.Restart switch
            {
                TimeNodeRestart.Never => "never",
                TimeNodeRestart.WhenNotActive => "whenNotActive",
                _ => "always",
            },
            run?.Fill == TimeNodeFill.Remove ? "remove" : "hold",
            null,
            tracks);
    }

    private static bool IsNear(TrackValue a, TrackValue b)
    {
        if (a.Form != b.Form)
        {
            return false;
        }

        for (int i = 0; i < a.Numbers.Length; i++)
        {
            if (Math.Abs(a.Numbers[i] - b.Numbers[i]) > 0.05)
            {
                return false;
            }
        }

        return true;
    }

    private static string GetClass(EffectClass? value)
    {
        return value switch
        {
            EffectClass.Entrance => "entrance",
            EffectClass.Exit => "exit",
            EffectClass.MotionPath => "path",
            EffectClass.MediaCall => "media",
            _ => "emphasis",
        };
    }

    // FR-WEB-177: the commands to sounds and videos. The player keeps them until the viewer did something.
    private IEnumerable<TimelineEffect> GetMedia(int step)
    {
        foreach (TimelineEvent found in _timeline.GetEvents(step))
        {
            if (found.ShapeId is not { } id || found.Kind is not (TimelineEventKind.MediaCommand or TimelineEventKind.MediaStart))
            {
                continue;
            }

            MediaCommand command = found.MediaCommand ?? MediaCommand.Play;
            string name = command.Kind switch
            {
                MediaCommandKind.Pause => "pause",
                MediaCommandKind.Stop => "stop",
                MediaCommandKind.TogglePause => "toggle",
                MediaCommandKind.Resume => "resume",
                _ => "play",
            };
            double? at = command.Kind == MediaCommandKind.PlayFrom ? TimelineDocument.Round(command.Seconds * 1000) : null;
            yield return new TimelineEffect(
                LayerSplitter.GetName(_entry.Position, new EffectPart(id, AnimatedPart.Shape)), "media", null, TimelineDocument.Round(found.Offset.TotalMilliseconds), 0, 1, false, "always", "hold", null, [], name, at);
        }
    }

    // FR-WEB-166: clicks on a shape are tried after the last step, one after the other, until they start nothing or the same again.
    private List<TimelineTrigger> BuildTriggers()
    {
        var triggers = new List<TimelineTrigger>();
        TrackValue[][] settled = [.. _held.Select(static layer => layer.ToArray())];
        int step = _timeline.ClickCount;
        double start = Math.Ceiling(_timeline.GetSettled(step)) + 1;
        foreach (uint shape in _timeline.TriggerShapes)
        {
            var clicks = new List<SimulatedTrigger>();
            var found = new List<(uint[] Nodes, List<TimelineEffect> Effects)>();
            double at = start;
            bool repeats = false;
            for (int i = 0; i < settled.Length; i++)
            {
                settled[i].CopyTo(_held[i], 0);
            }

            while (clicks.Count < MaxTriggerClicks)
            {
                clicks.Add(new SimulatedTrigger(step, TimeSpan.FromMilliseconds(at), shape));
                var input = new TimelineInput { Triggers = [.. clicks] };
                EffectRun[] runs = [.. _timeline.GetEffectRuns(input).Where(run => run.Step == step && run.Begin >= at - Before)];
                uint[] nodes = [.. runs.Select(static run => run.NodeId).Order()];
                if (nodes.Length == 0)
                {
                    break;
                }

                if (found.Count > 0 && found[0].Nodes.AsSpan().SequenceEqual(nodes))
                {
                    repeats = true;
                    break;
                }

                double end = runs.Max(static run => run.Begin + GetLength(run));
                found.Add((nodes, BuildEffects(step, at, end, runs, input)));
                at = Math.Ceiling(end) + 1;
            }

            string target = GetTriggerId(_entry.Position, shape);
            triggers.AddRange(found.Select(click => new TimelineTrigger(target, repeats, click.Effects)));
        }

        return triggers;
    }

    /// <summary>Gets the ID of the element that is clicked for a trigger shape.</summary>
    public static string GetTriggerId(int position, uint shape)
    {
        return string.Create(CultureInfo.InvariantCulture, $"a{position}-t{shape}");
    }

    private sealed record Frame(double Time, TrackValue[][] Values, bool[] FellBack);
}
