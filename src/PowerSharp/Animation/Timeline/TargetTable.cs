// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Animation;

/// <summary>What a behavior or a part of an iterated text changes, before the slots are known.</summary>
/// <param name="ShapeId">The ID of the shape.</param>
/// <param name="Kind">The kind of slot.</param>
/// <param name="Start">The start of a text range.</param>
/// <param name="Length">The length of a text range.</param>
/// <param name="Element">The part of a chart or diagram.</param>
internal readonly record struct TargetKey(uint ShapeId, SlotKind Kind, int Start = 0, int Length = 0, ShapeSubTarget? Element = null);

/// <summary>
/// Collects the targets of a slide and gives each its slots (FR-ANI-462). Text ranges of effects can overlap, as when one effect runs by paragraph and another by letter; they are cut where any of them starts or ends, so that every
/// character belongs to one slot.
/// </summary>
/// <param name="slide">The slide.</param>
internal sealed class TargetTable(Slide slide)
{
    private readonly SortedDictionary<uint, Entry> _entries = [];
    private Slot[] _slots = [];

    /// <summary>Gets the slots, sorted by shape. The first slot of a shape is that of the whole shape.</summary>
    public Slot[] Slots => _slots;

    /// <summary>Gets the key of a target and remembers it.</summary>
    /// <param name="target">The target.</param>
    /// <param name="problem">Why there is none, or <see langword="null"/>.</param>
    /// <returns>The key, or <see langword="null"/> when nothing of the slide is animated.</returns>
    public TargetKey? Add(AnimationTarget? target, out string? problem)
    {
        problem = null;
        if (target is null or SlideTarget or SoundTarget)
        {
            problem = "The behavior animates no shape.";
            return null;
        }

        if (target is ShapeTarget { Sub: null } known && _entries.ContainsKey(known.ShapeId))
        {
            // The behaviors of an effect all have the same shape, which is looked for on the slide once.
            return new TargetKey(known.ShapeId, SlotKind.Shape);
        }

        TargetResolution resolution = target.Resolve(slide);
        if (resolution is not { IsResolved: true, Shape: { } shape })
        {
            problem = resolution.Problem ?? "The target is not on the slide.";
            return null;
        }

        ShapeSubTarget? sub = (target as ShapeTarget)?.Sub;
        switch (sub)
        {
            case null or SubShapeSubTarget:
                return Add(shape, new TargetKey(shape.Id, SlotKind.Shape));
            case BackgroundSubTarget:
                return Add(shape, new TargetKey(shape.Id, SlotKind.Background));
            case ParagraphRangeSubTarget range:
                TextBody body = ((ITextBodyOwner)shape).TextBody!;
                int start = AgentText.GetParagraphStart(body, (int)range.Start);
                int end = AgentText.GetParagraphStart(body, (int)range.End) + AgentText.GetText(body.Paragraphs[(int)range.End]).Length;
                return Add(shape, new TargetKey(shape.Id, SlotKind.Text, start, end - start));
            case CharacterRangeSubTarget range:
                bool isWhole = range == TextTargets.WholeText;
                int first = isWhole ? 0 : (int)range.Start;
                return Add(shape, new TargetKey(shape.Id, SlotKind.Text, first, isWhole ? AgentText.GetLength(((ITextBodyOwner)shape).TextBody!) : (int)(range.End - range.Start) + 1));
            default:
                return Add(shape, new TargetKey(shape.Id, SlotKind.Element, Element: sub));
        }
    }

    /// <summary>Remembers the parts of an iterated text.</summary>
    /// <param name="key">The target of the effect.</param>
    /// <param name="plan">The parts.</param>
    public void Add(TargetKey key, IterationPlan plan)
    {
        Entry entry = _entries[key.ShapeId];
        entry.HasBackground |= key.Kind == SlotKind.Shape;
        foreach ((int start, int length) in plan.Ranges)
        {
            _ = entry.Ranges.Add((start, start + length));
        }
    }

    /// <summary>Makes the slots of everything that was added.</summary>
    /// <param name="theme">The theme, which gives the declared colors.</param>
    public void Freeze(EffectiveTheme theme)
    {
        var slots = new List<Slot>();
        SlideSize size = slide.Presentation!.SlideSize;
        foreach ((uint id, Entry entry) in _entries)
        {
            var declared = ShapeVariables.Of(entry.Shape, size);
            ColorF? fill = null;
            ColorF? line = null;
            ColorF? text = null;
            if (entry.HasColors)
            {
                EffectiveShapeFormatColors(entry.Shape, theme, out fill, out line, out text);
            }

            entry.First = slots.Count;
            slots.Add(new Slot { ShapeId = id, Kind = SlotKind.Shape, Declared = declared, FillColor = fill, LineColor = line, TextColor = text });
            if (entry.HasBackground)
            {
                entry.Background = slots.Count;
                slots.Add(new Slot { ShapeId = id, Kind = SlotKind.Background, Declared = declared, FillColor = fill, LineColor = line });
            }

            entry.FirstText = slots.Count;
            HashSet<int> breaks = BreaksOf(entry);
            foreach ((int start, int end) in Cut(entry.Ranges))
            {
                if (end - start == 1 && breaks.Contains(start))
                {
                    continue;
                }

                slots.Add(new Slot { ShapeId = id, Kind = SlotKind.Text, Start = start, Length = end - start, Declared = declared, TextColor = text });
                entry.TextStarts.Add(start);
            }

            entry.FirstElement = slots.Count;
            slots.AddRange(entry.Elements.Select(element => new Slot { ShapeId = id, Kind = SlotKind.Element, Element = element, Declared = declared }));
        }

        _slots = [.. slots];
    }

    /// <summary>Lets the declared colors of a shape be found.</summary>
    /// <param name="key">The target.</param>
    public void NeedColors(TargetKey key)
    {
        _entries[key.ShapeId].HasColors = true;
    }

    /// <summary>Gets the slots of a target.</summary>
    /// <param name="key">The target.</param>
    /// <returns>The slots.</returns>
    public TargetSlots SlotsOf(TargetKey key)
    {
        Entry entry = _entries[key.ShapeId];
        switch (key.Kind)
        {
            case SlotKind.Background:
                return new TargetSlots(entry.Background, 1);
            case SlotKind.Text:
                int first = entry.TextStarts.BinarySearch(key.Start);
                first = first < 0 ? ~first : first;
                int end = entry.TextStarts.BinarySearch(key.Start + key.Length);
                return new TargetSlots(entry.FirstText + first, key.Length == 0 ? 0 : (end < 0 ? ~end : end) - first);
            case SlotKind.Element:
                return new TargetSlots(entry.FirstElement + entry.Elements.IndexOf(key.Element!), 1);
            default:
                return new TargetSlots(entry.First, 1);
        }
    }

    /// <summary>Gets the slots of the parts of an iterated text. The shape without its text goes with the first part when the effect animates the whole shape.</summary>
    /// <param name="key">The target of the effect.</param>
    /// <param name="plan">The parts.</param>
    /// <returns>The slots of each part.</returns>
    public TargetSlots[] SlotsOf(TargetKey key, IterationPlan plan)
    {
        var slots = new TargetSlots[plan.Ranges.Count];
        for (int i = 0; i < slots.Length; i++)
        {
            (int start, int length) = plan.Ranges[i];
            slots[i] = SlotsOf(new TargetKey(key.ShapeId, SlotKind.Text, start, length)) with { Background = i == 0 && key.Kind == SlotKind.Shape ? _entries[key.ShapeId].Background : -1 };
        }

        return slots;
    }

    private TargetKey Add(Shape shape, TargetKey key)
    {
        if (!_entries.TryGetValue(shape.Id, out Entry? entry))
        {
            entry = new Entry(shape);
            _entries.Add(shape.Id, entry);
        }

        entry.HasBackground |= key.Kind == SlotKind.Background;
        if (key.Kind == SlotKind.Text && key.Length > 0)
        {
            _ = entry.Ranges.Add((key.Start, key.Start + key.Length));
        }

        if (key.Kind == SlotKind.Element && !entry.Elements.Contains(key.Element!))
        {
            entry.Elements.Add(key.Element!);
        }

        return key;
    }

    // Where paragraphs end. Between two animated paragraphs the break is a piece of its own that nobody sees.
    private static HashSet<int> BreaksOf(Entry entry)
    {
        HashSet<int> breaks = [];
        if (entry.Ranges.Count > 0 && entry.Shape is ITextBodyOwner { TextBody: { } body })
        {
            int end = -1;
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                end += AgentText.GetText(paragraph).Length + 1;
                _ = breaks.Add(end);
            }
        }

        return breaks;
    }

    // The pieces of all ranges together, cut where one starts or ends.
    private static IEnumerable<(int Start, int End)> Cut(HashSet<(int Start, int End)> ranges)
    {
        var changes = new SortedDictionary<int, int>();
        foreach ((int start, int end) in ranges)
        {
            if (start < end)
            {
                changes[start] = changes.GetValueOrDefault(start) + 1;
                changes[end] = changes.GetValueOrDefault(end) - 1;
            }
        }

        int open = 0;
        int last = 0;
        foreach ((int at, int change) in changes)
        {
            if (open > 0)
            {
                yield return (last, at);
            }

            open += change;
            last = at;
        }
    }

    private static void EffectiveShapeFormatColors(Shape shape, EffectiveTheme theme, out ColorF? fill, out ColorF? line, out ColorF? text)
    {
        Formatting.EffectiveShapeFormat format = shape.GetEffectiveFormat();

        // PowerPoint starts a color animation from white where there is no fill and from black where there is no line, whatever color the file remembers for them.
        fill = format.Fill.Value is NoFill ? new ColorF(1, 1, 1, 1) : ColorOf(format.Fill.Value, theme);
        line = format.Line.Fill.Value is NoFill ? new ColorF(0, 0, 0, 1) : ColorOf(format.Line.Fill.Value, theme);
        Run? run = shape is ITextBodyOwner { TextBody: { } body } ? body.Paragraphs.SelectMany(static paragraph => paragraph.Items.OfType<Run>()).FirstOrDefault() : null;
        text = run is null ? null : ColorOf(run.GetEffective().Fill, theme);
    }

    private static ColorF? ColorOf(Fill fill, EffectiveTheme theme)
    {
        return fill switch
        {
            SolidFill solid => ColorResolver.Resolve(solid.Color, theme),
            GradientFill { Stops: { Count: > 0 } stops } => ColorResolver.Resolve(stops[0].Color, theme),
            PatternFill { Foreground: { } foreground } => ColorResolver.Resolve(foreground, theme),
            _ => null,
        };
    }

    private sealed class Entry(Shape shape)
    {
        public Shape Shape { get; } = shape;

        public bool HasBackground { get; set; }

        public bool HasColors { get; set; }

        public HashSet<(int Start, int End)> Ranges { get; } = [];

        public List<ShapeSubTarget> Elements { get; } = [];

        public List<int> TextStarts { get; } = [];

        public int First { get; set; }

        public int Background { get; set; } = -1;

        public int FirstText { get; set; }

        public int FirstElement { get; set; }
    }
}
