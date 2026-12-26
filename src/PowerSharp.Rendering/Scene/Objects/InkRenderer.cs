// Copyright (c) PowerSharp contributors. Licensed under the MIT license.


using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

// Ink (spec 15 RR-MED-010 to 013): the traces in document order; a session contributor replaces it; ink without traces draws the fallback picture of
// its file (FR-MED-188).
internal sealed class InkRenderer : IElementPart
{
    private const double EmuPerPoint = 12700.0;
    private const double PressureBase = 0.244;
    private const double PressureGain = 1.511;

    public void Emit(ElementContext element)
    {
        if (element.Shape is InkShape ink && element.Page.Options.Contributors.Ink is { } contributor
            && ContributorIsolation.TryRender(element, "ink", () => contributor.CanRender(ink), (context, builder) => contributor.Render(ink, context, builder), effects: null))
        {
            return;
        }

        if (element.Shape is not InkShape { Traces.Count: > 0 } shape)
        {
            if (!FrameFallbackChain.TryDraw(element))
            {
                // Ink actions are valid InkML that nothing draws.
                element.Page.ReportOnce(element.Shape is InkActionsShape ? DiagnosticDescriptors.InkNotRendered : PowerSharp.Diagnostics.DiagnosticDescriptors.InkMLInvalidOrOverLimits, element.Ref, element.Ref);
            }

            return;
        }

        Size2D extent = new(Length.FromPoints(element.Size.Width), Length.FromPoints(element.Size.Height));
        if (shape.GetFrameMapping(extent) is not { } mapping)
        {
            return;
        }

        using BuilderScope transform = element.Builder.Transform(element.Transform);
        IReadOnlyList<InkTrace> traces = shape.Traces;
        for (int i = 0; i < traces.Count; i++)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            Draw(element, traces[i], mapping, GetPressure(shape, i));
        }
    }

    // The box of the strokes in the space of the frame, or null when no trace draws anything.
    internal static RectangleF? GetStrokeBounds(InkShape shape, SizeF size, CancellationToken cancellation)
    {
        Size2D extent = new(Length.FromPoints(size.Width), Length.FromPoints(size.Height));
        if (shape.GetFrameMapping(extent) is not { } mapping)
        {
            return null;
        }

        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        for (int i = 0; i < shape.Traces.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            InkTrace trace = shape.Traces[i];
            InkPressureScale pressure = GetPressure(shape, i);
            float width = (float)(trace.Brush.Width.Emu / EmuPerPoint);
            float height = (float)(trace.Brush.Height.Emu / EmuPerPoint);
            if (!(width > 0) || !(height > 0))
            {
                continue;
            }

            foreach (InkPoint point in trace.Points)
            {
                (double x, double y) = mapping.ToFrame(point.X, point.Y);
                float factor = !trace.Brush.IgnorePressure && point.Pressure is { } raw ? (float)(PressureBase + (PressureGain * pressure.Normalize(raw))) : 1;
                float halfWidth = width * factor / 2;
                float halfHeight = height * factor / 2;
                left = Math.Min(left, (float)(x / EmuPerPoint) - halfWidth);
                top = Math.Min(top, (float)(y / EmuPerPoint) - halfHeight);
                right = Math.Max(right, (float)(x / EmuPerPoint) + halfWidth);
                bottom = Math.Max(bottom, (float)(y / EmuPerPoint) + halfHeight);
            }
        }

        return left <= right && top <= bottom && float.IsFinite(right - left) && float.IsFinite(bottom - top) ? RectangleF.FromEdges(left, top, right, bottom) : null;
    }

    // New traces hold pressure from 0 to 1; a trace of a file holds what its device reported.
    private static InkPressureScale GetPressure(InkShape shape, int index)
    {
        return shape.Source is { } source && shape.GetOrigin(index) is { } origin
            ? InkCoordinateMapper.Create(origin.Context, source.Document).Pressure
            : default;
    }

    private static void Draw(ElementContext element, InkTrace trace, InkFrameMapping mapping, InkPressureScale pressure)
    {
        InkBrush brush = trace.Brush;
        float width = (float)(brush.Width.Emu / EmuPerPoint);
        float height = (float)(brush.Height.Emu / EmuPerPoint);
        if (trace.Points.Count == 0 || !(width > 0) || !(height > 0))
        {
            return;
        }

        var points = new Vector2[trace.Points.Count];
        float[] widths = new float[trace.Points.Count];
        bool varies = false;
        for (int i = 0; i < points.Length; i++)
        {
            InkPoint point = trace.Points[i];
            (double x, double y) = mapping.ToFrame(point.X, point.Y);
            points[i] = new Vector2((float)(x / EmuPerPoint), (float)(y / EmuPerPoint));
            widths[i] = width;
            if (!brush.IgnorePressure && point.Pressure is { } raw)
            {
                widths[i] = width * (float)(PressureBase + (PressureGain * pressure.Normalize(raw)));
                varies = true;
            }
        }

        DisplayListBuilder builder = element.Builder;
        float alpha = 1f - (brush.Transparency.Units / (float)Ratio.UnitsPerWhole);
        using var layer = EmissionScope.Open(builder);
        float paintAlpha = alpha;
        if (brush.IsHighlighter && !element.Page.Options.Ink.InterpretMaskAsOpacity)
        {
            builder.PushLayer(new LayerParams(alpha, BlendMode.Multiply, isolated: true));
            paintAlpha = 1f;
        }

        bool isRectangle = brush.Tip == InkTip.Rectangle;
        float aspect = height / width;
        PaintId paint;
        if (brush.Effect is not (InkEffect.None or InkEffect.Unknown))
        {
            if (paintAlpha < 1)
            {
                // The colors of a texture lie above each other, which a translucent paint would show.
                builder.PushLayer(new LayerParams(paintAlpha));
            }

            // The line of an elliptical tip is drawn in a stretched space.
            paint = builder.AddPaint(InkEffectTextures.Get(element.Page, brush.Effect, isRectangle ? Matrix3x2.Identity : Matrix3x2.CreateScale(1, 1 / aspect)));
        }
        else
        {
            ColorF color = ColorResolver.Resolve(brush.Color, element.Page.Colors.Theme);
            paint = builder.AddPaint(new SolidPaint(color with { A = color.A * paintAlpha }));
        }

        if (isRectangle || varies)
        {
            (Vector2[] line, float[] values) = brush.FitToCurve && points.Length > 1 ? InkStrokeBuilder.Smooth(points, widths) : (points, widths);
            if (isRectangle)
            {
                builder.FillPath(builder.AddPath(InkStrokeBuilder.RectangleOutline(line, values, aspect)), paint);
                return;
            }

            // An elliptical tip is a round one in a stretched space.
            using BuilderScope stretched = builder.Transform(Matrix3x2.CreateScale(1, aspect));
            for (int i = 0; i < line.Length; i++)
            {
                line[i].Y /= aspect;
            }

            builder.FillPath(builder.AddPath(InkStrokeBuilder.RoundOutline(line, values)), paint);
            return;
        }

        using BuilderScope tip = builder.Transform(Matrix3x2.CreateScale(1, aspect));
        for (int i = 0; i < points.Length; i++)
        {
            points[i].Y /= aspect;
        }

        Path path = brush.FitToCurve ? InkStrokeBuilder.Curve(points) : InkStrokeBuilder.Polyline(points);
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(new StrokeStyle(width, StrokeCap.Round, StrokeJoin.Round)), paint);
    }
}
