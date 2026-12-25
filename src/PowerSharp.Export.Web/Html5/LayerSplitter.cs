// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Export.Svg;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Html5;

/// <summary>A part of a slide that moves by itself.</summary>
/// <param name="Name">Its name in the page, for example <c>a1-4</c>. All elements of the name move together.</param>
/// <param name="Part">What it is.</param>
/// <param name="Box">The box on the slide, in points, that filters run over.</param>
/// <param name="CenterX">Where it turns and grows.</param>
/// <param name="CenterY">Where it turns and grows.</param>
internal sealed record SlideLayer(string Name, EffectPart Part, RectangleF Box, double CenterX, double CenterY);

/// <summary>
/// Finds the commands of a slide that belong to each animated part (T30.17.02, FR-WEB-161). The parts stay where they are drawn, so that the drawing order does not change; what is not animated stays between them.
/// </summary>
internal sealed class LayerSplitter
{
    private readonly DisplayList _list;
    private readonly RenderedSlide _slide;
    private readonly int[] _ends;
    private readonly Dictionary<string, ShapeParts> _shapes = new(StringComparer.Ordinal);
    private readonly List<SvgLayerSegment> _segments = [];
    private readonly Dictionary<string, RectangleF> _drawn = new(StringComparer.Ordinal);

    private LayerSplitter(RenderedSlide slide)
    {
        _slide = slide;
        _list = slide.Scene.DisplayList;
        _ends = GetEnds(_list.Commands);
    }

    /// <summary>Splits a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="parts">The animated parts.</param>
    /// <returns>The groups of the page and the layers, in the order of the parts. A part that draws nothing has a layer with an empty box.</returns>
    public static (SvgLayerPlan Plan, IReadOnlyList<SlideLayer> Layers) Split(RenderedSlide slide, IReadOnlyList<EffectPart> parts)
    {
        var splitter = new LayerSplitter(slide);
        foreach (IGrouping<uint, EffectPart> shape in parts.GroupBy(static part => part.ShapeId))
        {
            string reference = string.Create(CultureInfo.InvariantCulture, $"{slide.Entry.Reference}/shape:{shape.Key}");
            splitter._shapes.Add(reference, new ShapeParts(reference, slide.Entry.Position, shape.Key, [.. shape], (slide.Entry.Slide.Shapes.FindById(shape.Key) as AutoShape)?.TextBody));
        }

        splitter.Walk(0, splitter._list.CommandCount);
        return (new SvgLayerPlan(splitter._segments), [.. parts.Select(splitter.CreateLayer)]);
    }

    /// <summary>Gets the name of the layer of a part.</summary>
    public static string GetName(int position, in EffectPart part)
    {
        string shape = string.Create(CultureInfo.InvariantCulture, $"a{position}-{part.ShapeId}");
        return part.Part switch
        {
            AnimatedPart.Text => string.Create(CultureInfo.InvariantCulture, $"{shape}-t{part.Start}-{part.Length}"),
            AnimatedPart.Background => shape + "-bg",
            _ => shape,
        };
    }

    /// <summary>Gets the animated parts of a slide, those of a shape one after the other. A chart or diagram moves as a whole.</summary>
    public static IReadOnlyList<EffectPart> GetParts(SlideAnimationState state)
    {
        var parts = new List<EffectPart>();
        foreach ((uint id, TargetAnimationState shape) in state.Shapes.OrderBy(static pair => pair.Key))
        {
            parts.Add(new EffectPart(id, AnimatedPart.Shape));
            if (shape.Background is not null)
            {
                parts.Add(new EffectPart(id, AnimatedPart.Background));
            }

            parts.AddRange(shape.TextRanges.Select(range => new EffectPart(id, AnimatedPart.Text, range.Start, range.Length)));
        }

        return parts;
    }

    /// <summary>Tells whether a range begins or ends inside a paragraph, so that the page needs a group for each character.</summary>
    public static bool IsInsideParagraph(Slide slide, in EffectPart part)
    {
        if (part.Part != AnimatedPart.Text || (slide.Shapes.FindById(part.ShapeId) as AutoShape)?.TextBody is not { } body)
        {
            return false;
        }

        bool startsAtParagraph = false;
        bool endsAtParagraph = false;
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            int start = AgentText.GetParagraphStart(body, i);
            int end = start + AgentText.GetLength(body.Paragraphs[i]);
            startsAtParagraph |= part.Start == start;
            endsAtParagraph |= part.Start + part.Length == end || part.Start + part.Length == end + 1;
        }

        return !(startsAtParagraph && endsAtParagraph);
    }

    private static int[] GetEnds(ReadOnlySpan<Command> commands)
    {
        int[] ends = new int[commands.Length];
        var open = new Stack<int>();
        for (int i = 0; i < commands.Length; i++)
        {
            ends[i] = i + 1;
            switch (commands[i].Opcode)
            {
                case Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement:
                    open.Push(i);
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement:
                    ends[open.Pop()] = i + 1;
                    break;
                default:
                    break;
            }
        }

        return ends;
    }

    private string? GetMarker(int index)
    {
        Command command = _list.Commands[index];
        return command.Opcode == Opcode.BeginElement ? command.AsBeginElement(_list.Payloads).ElementRef : null;
    }

    private void Walk(int from, int to)
    {
        for (int i = from; i < to; i = _ends[i])
        {
            WalkUnit(i);
        }
    }

    // A command, or a scope with everything in it.
    private void WalkUnit(int index)
    {
        int end = _ends[index];
        if (end == index + 1)
        {
            return;
        }

        if (GetMarker(index) is { } marker && _shapes.TryGetValue(marker, out ShapeParts? shape))
        {
            Add(shape.Name, index, end, isText: false);
            WalkShape(shape, index + 1, end - 1, null);
            return;
        }

        Walk(index + 1, end - 1);
    }

    private void WalkShape(ShapeParts shape, int from, int to, int? paragraph)
    {
        // Neighbors with the same name are one group.
        (string? Name, int Start, bool IsText) open = default;
        for (int i = from; i < to; i = _ends[i])
        {
            string? name = null;
            bool isText = paragraph is not null;
            bool isEntered = false;
            int? inner = paragraph;
            if (GetMarker(i) is { } marker)
            {
                if (shape.TryGetText(marker, out int start, out int end, out bool isWhole))
                {
                    name = shape.FindRange(start, end);
                    isText = true;
                    // A word has a group for each of its letters.
                    isEntered = name is null && (isWhole || HasMarker(i));
                    inner = isWhole ? start : paragraph;
                }
                else if (_shapes.ContainsKey(marker) || !marker.StartsWith(shape.Reference, StringComparison.Ordinal))
                {
                    Close(i);
                    WalkUnit(i);
                    continue;
                }
                else
                {
                    isEntered = HasMarker(i);
                }
            }
            else
            {
                isEntered = HasMarker(i);
            }

            if (!isEntered && name is null)
            {
                // What a paragraph draws outside of its characters goes with its start.
                name = !isText ? shape.Background : paragraph is { } start && _list.Commands[i].Opcode != Opcode.Link ? shape.FindRange(start, start) : null;
            }

            if (open.Name != name || open.IsText != isText)
            {
                Close(i);
                open = (name, i, isText);
            }

            if (isEntered)
            {
                bool isParagraph = inner != paragraph;
                if (isParagraph)
                {
                    Close(i);
                    _segments.Add(new SvgLayerSegment(i, _ends[i], null, IsText: true));
                }

                WalkShape(shape, i + 1, _ends[i] - 1, inner);
            }
        }

        Close(to);

        void Close(int end)
        {
            if (open.Name is { } name)
            {
                Add(name, open.Start, end, open.IsText);
            }

            open = default;
        }
    }

    private bool HasMarker(int index)
    {
        for (int i = index + 1; i < _ends[index]; i++)
        {
            if (_list.Commands[i].Opcode == Opcode.BeginElement)
            {
                return true;
            }
        }

        return false;
    }

    // An outer group is added before those in it, except that a group of neighbors is only known at its end.
    private void Add(string name, int start, int end, bool isText)
    {
        int at = _segments.Count;
        while (at > 0 && (_segments[at - 1].Open > start || (_segments[at - 1].Open == start && _segments[at - 1].Close < end)))
        {
            at--;
        }

        _segments.Insert(at, new SvgLayerSegment(start, end, name, isText));
        if (_list.HasCommandBounds)
        {
            for (int i = start; i < end; i++)
            {
                RectangleF bounds = _list.GetCommandBounds(i);
                if (bounds.IsFinite && bounds is { Width: > 0, Height: > 0 })
                {
                    _drawn[name] = _drawn.TryGetValue(name, out RectangleF before) ? Unite(before, bounds) : bounds;
                }
            }
        }
    }

    private SlideLayer CreateLayer(EffectPart part)
    {
        string name = GetName(_slide.Entry.Position, part);
        RectangleF box = _drawn.GetValueOrDefault(name);
        string reference = string.Create(CultureInfo.InvariantCulture, $"{_slide.Entry.Reference}/shape:{part.ShapeId}");
        if (part.Part == AnimatedPart.Text)
        {
            box = ExportPageSource.GetTextBounds(_slide.Scene, reference, (part.Start, part.Length)) ?? box;
            return new SlideLayer(name, part, box, box.X + (box.Width / 2d), box.Y + (box.Height / 2d));
        }

        // The box of a shape is that of what it draws with its line and effects, and of its text.
        if (ElementRef.TryParse(reference, out ElementRef? own) && _slide.Scene.Metrics.Find(own) is { } metrics && metrics.VisualBounds is { IsFinite: true, Width: > 0, Height: > 0 } visual)
        {
            box = part.Part == AnimatedPart.Shape && ExportPageSource.GetTextBounds(_slide.Scene, reference, null) is { } text ? Unite(visual, text) : visual;
        }

        if (_slide.Entry.Slide.Shapes.FindById(part.ShapeId) is { } shape)
        {
            Rect2D frame = shape.GetSlideBounds(BoundsKind.RotatedFrame);
            return new SlideLayer(name, part, box, frame.Center.X.ToPoints(), frame.Center.Y.ToPoints());
        }

        return new SlideLayer(name, part, box, box.X + (box.Width / 2d), box.Y + (box.Height / 2d));
    }

    private static RectangleF Unite(RectangleF a, RectangleF b)
    {
        return RectangleF.FromEdges(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }

    /// <summary>The animated parts of one shape.</summary>
    private sealed class ShapeParts
    {
        private readonly (int Start, int End, string Name)[] _ranges;
        private readonly TextBody? _body;
        private readonly string _paragraphs;

        public ShapeParts(string reference, int position, uint id, EffectPart[] parts, TextBody? body)
        {
            Reference = reference;
            Name = GetName(position, new EffectPart(id, AnimatedPart.Shape));
            Background = parts.Any(static part => part.Part == AnimatedPart.Background) ? Name + "-bg" : null;
            _ranges = [.. parts.Where(static part => part.Part == AnimatedPart.Text).Select(part => (part.Start, part.Start + part.Length, GetName(position, part)))];
            _body = body;
            _paragraphs = reference + "/text/para:";
        }

        public string Reference { get; }

        public string Name { get; }

        public string? Background { get; }

        /// <summary>Gets the characters that a marker is about, counted from the start of the text.</summary>
        public bool TryGetText(string marker, out int start, out int end, out bool isWhole)
        {
            (start, end, isWhole) = (0, 0, false);
            if (_body is null || !marker.StartsWith(_paragraphs, StringComparison.Ordinal) || !ElementRef.TryParse(marker, out ElementRef? reference) || reference.Steps.Count != 3)
            {
                return false;
            }

            int paragraph = reference.Steps[2].Index;
            if (paragraph >= _body.Paragraphs.Count)
            {
                return false;
            }

            start = AgentText.GetParagraphStart(_body, paragraph);
            isWhole = reference.Range is null;
            end = start + (reference.Range?.End ?? AgentText.GetLength(_body.Paragraphs[paragraph]));
            start += reference.Range?.Start ?? 0;
            return true;
        }

        public string? FindRange(int start, int end)
        {
            foreach ((int from, int to, string name) in _ranges)
            {
                if (start >= from && end <= to && (start < to || start == end))
                {
                    return name;
                }
            }

            return null;
        }
    }
}
