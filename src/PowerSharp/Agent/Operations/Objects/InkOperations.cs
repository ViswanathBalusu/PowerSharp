// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>The unit of ink points.</summary>
[JsonConverter(typeof(InkUnitConverter))]
public enum InkUnit
{
    /// <summary>English Metric Units.</summary>
    Emu,

    /// <summary>Points.</summary>
    Pt,

    /// <summary>Inches.</summary>
    In,

    /// <summary>Centimeters.</summary>
    Cm,

    /// <summary>Millimeters.</summary>
    Mm,

    /// <summary>Pixels of 96 per inch.</summary>
    Px,
}

internal sealed class InkUnitConverter() : JsonStringEnumConverter<InkUnit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class InkTipJsonConverter() : JsonStringEnumConverter<InkTip>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class InkEffectJsonConverter() : JsonStringEnumConverter<InkEffect>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>A pen: what is left out keeps the value of the trace, or for new ink is a black round pen of 0.5 mm.</summary>
public sealed record InkBrushJson
{
    /// <summary>Gets the color.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the width of the tip.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the height of the tip; the width by default for new ink.</summary>
    public LengthJson? Height { get; init; }

    /// <summary>Gets the shape of the tip.</summary>
    [JsonConverter(typeof(InkTipJsonConverter))]
    public InkTip? Tip { get; init; }

    /// <summary>Gets the transparency in percent, 0 to 100.</summary>
    public double? Transparency { get; init; }

    /// <summary>Gets whether the pen is a highlighter.</summary>
    public bool? Highlighter { get; init; }

    /// <summary>Gets the ink effect.</summary>
    [JsonConverter(typeof(InkEffectJsonConverter))]
    public InkEffect? Effect { get; init; }
}

/// <summary>A stroke of new ink.</summary>
public sealed record InkTraceJson
{
    /// <summary>Gets the points, each <c>[x, y]</c> or <c>[x, y, pressure]</c> with a pressure from 0 to 1.</summary>
    public required IReadOnlyList<IReadOnlyList<double>> Points { get; init; }

    /// <summary>Gets the pen.</summary>
    public InkBrushJson? Brush { get; init; }
}

/// <summary><c>addInk</c>: adds ink strokes (spec 15 section 12.3).</summary>
public sealed record AddInkOperation() : DeckOperation("addInk")
{
    /// <summary>Gets the slide or group the ink goes on.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the strokes in drawing order.</summary>
    public required IReadOnlyList<InkTraceJson> Traces { get; init; }

    /// <summary>Gets the unit of the points; <c>emu</c> by default.</summary>
    public InkUnit? Units { get; init; }

    /// <summary>Gets the box the points are fitted to; without it the points are positions on the slide.</summary>
    public BoundsJson? Bounds { get; init; }
}

/// <summary><c>setInkBrush</c>: changes the pen of one stroke or of every stroke (spec 15 section 12.3).</summary>
public sealed record SetInkBrushOperation() : DeckOperation("setInkBrush")
{
    /// <summary>Gets the ink.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the position of the stroke from 0, or <c>"all"</c>; all by default.</summary>
    public JsonElement? Trace { get; init; }

    /// <summary>Gets the changes of the pen.</summary>
    public required InkBrushJson Brush { get; init; }
}

internal static class InkOperationSupport
{
    private const int MaxTraces = 10_000;
    private const int MaxPoints = 200_000;
    private const double MaxEmu = 1e11;

    internal static double Emu(InkUnit? unit)
    {
        return unit switch
        {
            InkUnit.Pt => 12700,
            InkUnit.In => 914400,
            InkUnit.Cm => 360000,
            InkUnit.Mm => 36000,
            InkUnit.Px => 9525,
            _ => 1,
        };
    }

    internal static InkBrush Brush(InkBrushJson? change, InkBrush? from)
    {
        InkBrush pen = from ?? new InkBrush(null, ColorSpec.FromSrgb(0, 0, 0), new Length(18000), new Length(18000), InkTip.Ellipse, default, false, false, true, true, InkEffect.None, null);
        if (change is null)
        {
            return pen;
        }

        Length width = change.Width is { } w ? w.Resolve(pen.Width) : pen.Width;
        return pen with
        {
            Id = null,
            Color = change.Color?.Color ?? pen.Color,
            Width = width,
            Height = change.Height is { } h ? h.Resolve(pen.Height) : from is null ? width : pen.Height,
            Tip = change.Tip ?? pen.Tip,
            Transparency = change.Transparency is { } clear ? Ratio.FromPercent(clear) : pen.Transparency,
            IsHighlighter = change.Highlighter ?? pen.IsHighlighter,
            Effect = change.Effect ?? pen.Effect,
            RawEffect = change.Effect is null ? pen.RawEffect : null,
        };
    }

    internal static void CheckBrush(InkBrushJson? brush, string pointer, ValidationContext context)
    {
        if (brush is null)
        {
            return;
        }

        foreach ((LengthJson? size, string name) in new[] { (brush.Width, "width"), (brush.Height, "height") })
        {
            if (size is not null && (size.IsPercent || size.Resolve(default).Emu is < 0 or > 100_000_000))
            {
                Report(context, pointer + "/" + name, "A pen size is a length from 0.", size.ToString());
            }
        }

        if (brush.Transparency is { } clear && clear is not (>= 0 and <= 100))
        {
            Report(context, pointer + "/transparency", "Transparency is 0 to 100 percent.", clear.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (brush.Effect == InkEffect.Unknown)
        {
            Report(context, pointer + "/effect", "The effect is not one that can be written.", "unknown");
        }
    }

    internal static void CheckTraces(IReadOnlyList<InkTraceJson> traces, InkUnit? unit, ValidationContext context)
    {
        if (traces.Count is 0 or > MaxTraces)
        {
            Report(context, "/traces", "Ink has 1 to 10000 traces.", ObjectOperationSupport.Number(traces.Count));
            return;
        }

        long total = 0;
        double scale = Emu(unit);
        for (int i = 0; i < traces.Count; i++)
        {
            string at = "/traces/" + ObjectOperationSupport.Number(i);
            IReadOnlyList<IReadOnlyList<double>> points = traces[i].Points;
            total += points.Count;
            if (points.Count == 0 || total > MaxPoints)
            {
                Report(context, at + "/points", "A trace has at least one point, and ink at most 200000.", ObjectOperationSupport.Number(points.Count));
                return;
            }

            CheckBrush(traces[i].Brush, at + "/brush", context);
            for (int p = 0; p < points.Count; p++)
            {
                IReadOnlyList<double> point = points[p];
                if (point is not { Count: 2 or 3 } || !(Math.Abs(point[0] * scale) <= MaxEmu) || !(Math.Abs(point[1] * scale) <= MaxEmu) || (point.Count == 3 && point[2] is not (>= 0 and <= 1)))
                {
                    Report(context, at + "/points/" + ObjectOperationSupport.Number(p), "A point is [x, y] or [x, y, pressure] with a pressure from 0 to 1.", null);
                    return;
                }
            }
        }
    }

    internal static void Report(ValidationContext context, string pointer, string problem, string? found)
    {
        ObjectOperationSupport.Report(context, ObjectOperationSupport.InvalidInk, pointer, problem, null, null, found);
    }
}

internal static class AddInkOperations
{
    internal static void Validate(AddInkOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        if (operation.Bounds is { } bounds)
        {
            _ = ObjectOperationSupport.ResolveBounds(bounds, context, out _);
        }

        InkOperationSupport.CheckTraces(operation.Traces, operation.Units, context);
    }

    internal static void Apply(AddInkOperation operation, ApplyContext context)
    {
        object parent = context.ResolveReference<object>(operation.Parent);
        ShapeCollection shapes = AddShapeOperations.ParentOf(parent)!;
        double scale = InkOperationSupport.Emu(operation.Units);
        var traces = new InkTrace[operation.Traces.Count];
        for (int i = 0; i < traces.Length; i++)
        {
            IReadOnlyList<IReadOnlyList<double>> source = operation.Traces[i].Points;
            var points = new InkPoint[source.Count];
            for (int p = 0; p < points.Length; p++)
            {
                points[p] = new InkPoint(
                    new Length((long)Math.Round(source[p][0] * scale)),
                    new Length((long)Math.Round(source[p][1] * scale)),
                    source[p].Count == 3 ? (float)source[p][2] : null,
                    null);
            }

            traces[i] = new InkTrace(null, InkOperationSupport.Brush(operation.Traces[i].Brush, null), points, null, null);
        }

        // The pressure of an operation is 0 to 1; ink files count to 32767.
        for (int i = 0; i < traces.Length; i++)
        {
            traces[i] = traces[i] with { Points = [.. System.Linq.Enumerable.Select(traces[i].Points, point => point with { Pressure = point.Pressure * 32767 })] };
        }

        InkShape ink = shapes.AddInk(traces, operation.Bounds is { } box ? ObjectOperationSupport.Bounds(context, box) : null);
        context.ReportCreated(ElementRef.Of(ink));
    }
}

internal static class SetInkBrushOperations
{
    internal static void Validate(SetInkBrushOperation operation, ValidationContext context)
    {
        InkShape? ink = ObjectOperationSupport.Target<InkShape>(operation.Target, context, "ink");
        InkOperationSupport.CheckBrush(operation.Brush, "/brush", context);
        if (ink is not null && ink.Traces.Count == 0)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/target", "The ink has no readable strokes.", operation.Target);
        }
        else if (ink is not null && operation.Trace is { } trace && !IsAll(trace)
            && !(trace.ValueKind == JsonValueKind.Number && trace.TryGetInt32(out int index) && index >= 0 && index < ink.Traces.Count))
        {
            InkOperationSupport.Report(context, "/trace", "trace is a position from 0 to " + ObjectOperationSupport.Number(ink.Traces.Count - 1) + " or \"all\".", trace.GetRawText());
        }
    }

    internal static void Apply(SetInkBrushOperation operation, ApplyContext context)
    {
        InkShape ink = context.ResolveTarget<InkShape>(operation.Target);
        int[] positions = operation.Trace is { } trace && !IsAll(trace)
            ? [trace.GetInt32()]
            : [.. System.Linq.Enumerable.Range(0, ink.Traces.Count)];
        foreach (int i in positions)
        {
            ink.SetBrush(ink.Traces[i], InkOperationSupport.Brush(operation.Brush, ink.Traces[i].Brush));
        }

        context.ReportChanged(ElementRef.Of(ink));
    }

    private static bool IsAll(JsonElement trace)
    {
        return trace.ValueKind == JsonValueKind.Null || (trace.ValueKind == JsonValueKind.String && trace.ValueEquals("all"));
    }
}
