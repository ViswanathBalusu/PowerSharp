// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>The line: each property from the first level that declares it (FR-FMT-202, spec 10 section 6.2).</summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class LineResolution
{
    private static readonly ResolutionChain<FormatQuery, Length> s_width = Value("Line.Width", static line => line.Width, LineDefaults.Width);
    private static readonly ResolutionChain<FormatQuery, LineCap> s_cap = Value("Line.Cap", static line => line.Cap, LineDefaults.Cap);
    private static readonly ResolutionChain<FormatQuery, CompoundLine> s_compound = Value("Line.Compound", static line => line.Compound, LineDefaults.Compound);
    private static readonly ResolutionChain<FormatQuery, PenAlignment> s_alignment = Value("Line.Alignment", static line => line.Alignment, LineDefaults.Alignment);
    private static readonly ResolutionChain<FormatQuery, Fill> s_fill = Reference("Line.Fill", static line => line.Fill, Fill.None);
    private static readonly ResolutionChain<FormatQuery, LineDash> s_dash = Reference("Line.Dash", static line => line.Dash, LineDefaults.Dash);
    private static readonly ResolutionChain<FormatQuery, LineJoin> s_join = Reference("Line.Join", static line => line.Join, LineDefaults.Join);
    private static readonly ResolutionChain<FormatQuery, LineEnd> s_head = Reference("Line.Head", static line => line.Head, LineDefaults.End);
    private static readonly ResolutionChain<FormatQuery, LineEnd> s_tail = Reference("Line.Tail", static line => line.Tail, LineDefaults.End);
    private static readonly ResolutionChain<FormatQuery, LineSketch?> s_sketch = Reference<LineSketch?>("Line.Sketch", static line => line.Sketch, null);

    internal static EffectiveLine Resolve(FormatQuery query)
    {
        EffectiveValue<Fill> fill = s_fill.Resolve(query);
        return new EffectiveLine(
            LineDefaults.IsVisible(fill.Value),
            s_width.Resolve(query),
            s_cap.Resolve(query),
            s_compound.Resolve(query),
            s_alignment.Resolve(query),
            fill,
            s_dash.Resolve(query),
            s_join.Resolve(query),
            Complete(s_head.Resolve(query)),
            Complete(s_tail.Resolve(query)),
            s_sketch.Resolve(query));
    }

    internal static EffectiveExplanation Explain(FormatQuery query, ShapeFormatProperty property)
    {
        return property switch
        {
            ShapeFormatProperty.LineFill => s_fill.Explain(query),
            ShapeFormatProperty.LineWidth => s_width.Explain(query),
            ShapeFormatProperty.LineCap => s_cap.Explain(query),
            ShapeFormatProperty.LineCompound => s_compound.Explain(query),
            ShapeFormatProperty.LineAlignment => s_alignment.Explain(query),
            ShapeFormatProperty.LineDash => s_dash.Explain(query),
            ShapeFormatProperty.LineJoin => s_join.Explain(query),
            ShapeFormatProperty.LineHead => s_head.Explain(query),
            ShapeFormatProperty.LineTail => s_tail.Explain(query),
            ShapeFormatProperty.LineSketch => s_sketch.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    // An end that declares only its type has the default width and length.
    private static EffectiveValue<LineEnd> Complete(EffectiveValue<LineEnd> end)
    {
        LineEnd declared = end.Value;
        return declared.Width is not null && declared.Length is not null
            ? end
            : new EffectiveValue<LineEnd>(
                new LineEnd(declared.Type, declared.Width ?? LineDefaults.EndWidth, declared.Length ?? LineDefaults.EndLength),
                end.Source,
                end.SourceNode);
    }

    private static LineProperties? Declared(ModelNode format)
    {
        return (format as ShapeFormat)?.Line;
    }

    private static ResolutionChain<FormatQuery, T> Value<T>(string property, Func<LineProperties, T?> read, T builtInDefault)
        where T : struct
    {
        return FormatResolver.ValueChain(
            property,
            format => Declared(format) is { } line ? read(line) : null,
            query => query.StyleLine is { } line ? read(line) : null,
            builtInDefault);
    }

    private static ResolutionChain<FormatQuery, T> Reference<T>(string property, Func<LineProperties, T?> read, T builtInDefault)
        where T : class?
    {
        return FormatResolver.ReferenceChain<T>(
            property,
            format => Declared(format) is { } line ? read(line) : null,
            query => query.StyleLine is { } line ? read(line) : null,
            builtInDefault);
    }
}
