// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>What <see cref="SvgGradientWriter.Plan"/> decides for a gradient paint.</summary>
internal enum SvgGradientOutcome
{
    /// <summary>The paint is an SVG gradient: <see cref="SvgGradientWriter.Define"/> writes its definition.</summary>
    Gradient,

    /// <summary>The paint is one color everywhere (<see cref="SvgGradientPlan.Color"/>): write a solid fill.</summary>
    Solid,

    /// <summary>The paint draws nothing: every stop is transparent, or the circles of a radial gradient are the same and not degenerate.</summary>
    Nothing,

    /// <summary>The profile cannot draw the gradient (FR-SVG-028): the fill is a raster island (S29.05).</summary>
    Island,
}

/// <summary>The decision about a gradient paint.</summary>
/// <param name="Outcome">What to write.</param>
/// <param name="Color">The color of a <see cref="SvgGradientOutcome.Solid"/> outcome; transparent black otherwise.</param>
internal readonly record struct SvgGradientPlan(SvgGradientOutcome Outcome, ColorF Color = default);

/// <summary>
/// Writes linear and radial gradients as SVG definitions (spec 29 FR-SVG-027, FR-SVG-028, SR-SVG-011): <c>&lt;linearGradient&gt;</c> and
/// <c>&lt;radialGradient&gt;</c> in user space, with the paint transform, the spread method and the stops.
/// </summary>
/// <remarks>
/// <para>
/// <b>Space.</b> <c>gradientUnits="userSpaceOnUse"</c> is the user space of the element that refers to the gradient, which is the space of the
/// command, because the transforms of the display list are written as groups first (<see cref="SvgGroupWriter"/>). The paint transform of the display list maps paint space
/// to that space, so it is <c>gradientTransform</c> as it is (<c>matrix(m11 m12 m21 m22 m31 m32)</c>, six fractional digits; not written when it is the identity).
/// </para>
/// <para>
/// <b>Linear.</b> <c>x1 y1 x2 y2</c> are the start and the end of the axis, then <c>gradientTransform</c> and <c>spreadMethod</c>. A start that
/// equals the end has no direction; the reference evaluator paints the last stop everywhere, and so does SVG, so the plan is that solid color
/// (<see cref="SvgGradientOutcome.Solid"/>). A single stop is a solid color too.
/// </para>
/// <para>
/// <b>Radial.</b> <c>cx cy r</c> are the end circle (t = 1), <c>fx fy</c> the center of the focal circle (t = 0) and, under <see cref="SvgProfile.Svg2"/> and when it is not zero, <c>fr</c> its radius.
/// The cases that SVG does not express are islands (FR-SVG-028): a focal radius that is not zero under <see cref="SvgProfile.Svg11"/>, which has no <c>fr</c>; a focal
/// center outside the end circle, where SVG 1.1 moves the focus and SVG 2 draws a cone only in some renderers; and a radius of zero with a focal circle somewhere else,
/// which SVG paints as the last stop. Two equal circles carry no direction: the last stop when the radius is zero, nothing otherwise, as the reference evaluator has it.
/// Under <see cref="SvgProfile.Svg2"/> a focal circle that sticks out of the end circle with its center inside is written, since the cone of SVG 2 is the two-circle shading of the display list.
/// </para>
/// <para>
/// <b>Stops.</b> <c>&lt;stop offset stop-color stop-opacity&gt;</c>: the offset with five fractional digits (equal offsets stay equal, so hard stops survive), the color as <c>#rrggbb</c>, and <c>stop-opacity</c>
/// with three, left out at full opacity as the solid paints leave out their opacity. <c>spreadMethod</c> is written for <c>reflect</c> and <c>repeat</c> and left out for <c>pad</c>, the default. Colors
/// are straight; SVG interpolates them without premultiplying, so a gradient between stops that differ in both color and alpha differs slightly from <see cref="AlphaInterpolation.Premultiplied"/>
/// (the spec is silent; stops are not inserted for it).
/// </para>
/// <para>
/// <b>Linear light.</b> SVG gradients interpolate gamma-encoded colors (the <c>color-interpolation</c> property is not honored consistently), so a <see cref="GradientSpace.LinearSrgb"/>
/// gradient is written with stops inserted between each pair of stops until the piecewise-linear gradient is within <see cref="StopTolerance"/> of the linear-light blend in every channel (FR-SVG-027,
/// FR-PDF-116): with the 8-bit quantization of <c>#rrggbb</c> the error is below 1/255. Hard stops get none, and the number of stops is limited to <see cref="MaxStops"/>; beyond that the
/// remaining pairs are written as they are.
/// </para>
/// <para>The definitions are interned by <see cref="SvgDefinitions"/>, so equal gradients are written once (FR-SVG-032).</para>
/// </remarks>
internal static class SvgGradientWriter
{
    /// <summary>The largest per-channel error of inserted stops against linear-light interpolation, in encoded units: 0.4/255, which leaves the 8-bit quantization under 1/255 in all.</summary>
    public const double StopTolerance = 0.4 / 255.0;

    /// <summary>The most stops of a gradient that the linear-light expansion produces.</summary>
    public const int MaxStops = 1024;

    private const int OffsetDecimals = 5;
    private const int MaxSplitDepth = 9;
    private const int SamplesPerSegment = 7;
    private const string IdentityMatrix = "matrix(1 0 0 1 0 0)";

    /// <summary>Decides how a gradient paint is written.</summary>
    /// <param name="paint">A <see cref="LinearGradientPaint"/> or a <see cref="RadialGradientPaint"/>.</param>
    /// <param name="profile">The profile of the document.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is another kind of paint.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not a defined profile.</exception>
    public static SvgGradientPlan Plan(Paint paint, SvgProfile profile)
    {
        ArgumentNullException.ThrowIfNull(paint);
        RequireProfile(profile);
        switch (paint)
        {
            case LinearGradientPaint linear:
                return PlanLinear(linear);
            case RadialGradientPaint radial:
                return PlanRadial(radial, profile);
            default:
                throw new ArgumentException("Only linear and radial gradients are written here.", nameof(paint));
        }
    }

    /// <summary>Defines the gradient of a paint whose plan is <see cref="SvgGradientOutcome.Gradient"/> and returns its ID.</summary>
    /// <param name="definitions">The definitions of the document, which intern it.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates (FR-SVG-018).</param>
    /// <param name="paint">The paint.</param>
    /// <param name="profile">The profile of the document.</param>
    /// <returns>The ID, <c>{prefix}lg{n}</c> or <c>{prefix}rg{n}</c>, to refer to as <c>url(#id)</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not a gradient.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not defined or <paramref name="coordinateDecimals"/> is outside 0 to 6.</exception>
    public static string Define(SvgDefinitions definitions, int coordinateDecimals, Paint paint, SvgProfile profile)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        SvgPageBuffer content = Build(paint, profile, coordinateDecimals);
        return definitions.GetOrAdd(paint is LinearGradientPaint ? SvgDefinitionKind.LinearGradient : SvgDefinitionKind.RadialGradient, content);
    }

    /// <summary>Builds the markup of the gradient element of a paint, without an ID.</summary>
    /// <param name="paint">A paint whose plan is <see cref="SvgGradientOutcome.Gradient"/>.</param>
    /// <param name="profile">The profile of the document.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6.</param>
    /// <returns>The recorded element, to be handed to <see cref="SvgDefinitions.GetOrAdd"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not a gradient.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not defined or <paramref name="coordinateDecimals"/> is outside 0 to 6.</exception>
    public static SvgPageBuffer Build(Paint paint, SvgProfile profile, int coordinateDecimals)
    {
        if (Plan(paint, profile).Outcome != SvgGradientOutcome.Gradient)
        {
            throw new ArgumentException("The paint is not written as a gradient; see Plan.", nameof(paint));
        }

        var buffer = new SvgPageBuffer(coordinateDecimals);
        if (paint is LinearGradientPaint linear)
        {
            _ = buffer.StartElement("linearGradient")
                .Attribute("gradientUnits", "userSpaceOnUse")
                .Attribute("x1", linear.Start.X)
                .Attribute("y1", linear.Start.Y)
                .Attribute("x2", linear.End.X)
                .Attribute("y2", linear.End.Y);
            WriteTail(buffer, linear.Transform, linear.Extend);
            WriteStops(buffer, linear.Stops, linear.Space);
        }
        else
        {
            var radial = (RadialGradientPaint)paint;
            _ = buffer.StartElement("radialGradient")
                .Attribute("gradientUnits", "userSpaceOnUse")
                .Attribute("cx", radial.Center.X)
                .Attribute("cy", radial.Center.Y)
                .Attribute("r", radial.Radius)
                .Attribute("fx", radial.FocalCenter.X)
                .Attribute("fy", radial.FocalCenter.Y);
            if (profile == SvgProfile.Svg2 && radial.FocalRadius != 0f)
            {
                _ = buffer.Attribute("fr", radial.FocalRadius);
            }

            WriteTail(buffer, radial.Transform, radial.Extend);
            WriteStops(buffer, radial.Stops, radial.Space);
        }

        return buffer.EndElement();
    }

    /// <summary>Writes <c>fill="url(#id)"</c> on the open start tag.</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="id">The ID of the gradient.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteFill(SvgPageBuffer buffer, string id)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(id);
        _ = buffer.Attribute(SvgPaintWriter.FillAttribute, Reference(id));
    }

    /// <summary>Writes <c>stroke="url(#id)"</c> on the open start tag.</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="id">The ID of the gradient.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteStroke(SvgPageBuffer buffer, string id)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(id);
        _ = buffer.Attribute(SvgPaintWriter.StrokeAttribute, Reference(id));
    }

    /// <summary>Gets the value of a paint attribute that refers to a gradient.</summary>
    /// <param name="id">The ID of the gradient.</param>
    /// <returns><c>url(#id)</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public static string Reference(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return string.Concat("url(#", id, ")");
    }

    /// <summary>
    /// Gives the stops that are written for a gradient: the stops themselves for <see cref="GradientSpace.Srgb"/>, and for <see cref="GradientSpace.LinearSrgb"/> the stops with the
    /// stops inserted that make the piecewise-linear blend of encoded colors follow the blend in linear light (FR-SVG-027).
    /// </summary>
    /// <param name="stops">The normalized stops.</param>
    /// <param name="space">The space of the interpolation.</param>
    /// <returns>The stops in order, offsets within [0, 1].</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not defined.</exception>
    public static IReadOnlyList<GradientStop> ExpandStops(GradientStops stops, GradientSpace space)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (space is not (GradientSpace.Srgb or GradientSpace.LinearSrgb))
        {
            throw new ArgumentOutOfRangeException(nameof(space), "The color space is not defined.");
        }

        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        var result = new List<GradientStop>(all.Length);
        if (space == GradientSpace.Srgb || all.Length < 2)
        {
            foreach (GradientStop stop in all)
            {
                result.Add(stop);
            }

            return result;
        }

        int budget = Math.Max(0, MaxStops - all.Length);
        result.Add(all[0]);
        for (int i = 1; i < all.Length; i++)
        {
            GradientStop from = all[i - 1];
            GradientStop to = all[i];
            if (to.Offset > from.Offset && budget > 0)
            {
                Subdivide(from, to, 0.0, 1.0, 0, result, ref budget);
            }

            result.Add(to);
        }

        return result;
    }

    /// <summary>Decides the stops that need no gradient: one color everywhere, or nothing visible (shared with the rectangle gradients, spec 29 FR-SVG-029).</summary>
    /// <param name="stops">The normalized stops.</param>
    /// <returns>A <see cref="SvgGradientOutcome.Solid"/> or <see cref="SvgGradientOutcome.Nothing"/> plan, or <see langword="null"/> when the stops vary and at least one is visible.</returns>
    internal static SvgGradientPlan? PlanStops(GradientStops stops)
    {
        if (stops.IsSolid)
        {
            return SolidOrNothing(stops[0].Color);
        }

        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        foreach (GradientStop stop in all)
        {
            if (SvgPaintWriter.IsVisible(stop.Color))
            {
                return null;
            }
        }

        return new SvgGradientPlan(SvgGradientOutcome.Nothing);
    }

    private static SvgGradientPlan SolidOrNothing(ColorF color)
    {
        return SvgPaintWriter.IsVisible(color) ? new SvgGradientPlan(SvgGradientOutcome.Solid, color) : new SvgGradientPlan(SvgGradientOutcome.Nothing);
    }

    private static ColorF LastStop(GradientStops stops)
    {
        return stops[stops.Count - 1].Color;
    }

    private static SvgGradientPlan PlanLinear(LinearGradientPaint linear)
    {
        if (PlanStops(linear.Stops) is { } early)
        {
            return early;
        }

        // A start that equals the end has no direction: the last stop everywhere, as the reference evaluator paints it.
        return linear.Start.Equals(linear.End) ? SolidOrNothing(LastStop(linear.Stops)) : new SvgGradientPlan(SvgGradientOutcome.Gradient);
    }

    private static SvgGradientPlan PlanRadial(RadialGradientPaint radial, SvgProfile profile)
    {
        if (PlanStops(radial.Stops) is { } early)
        {
            return early;
        }

        double dx = (double)radial.Center.X - radial.FocalCenter.X;
        double dy = (double)radial.Center.Y - radial.FocalCenter.Y;
        if (dx == 0.0 && dy == 0.0 && radial.FocalRadius == radial.Radius)
        {
            // Equal circles carry no direction: the last stop when the radius is zero (as SVG paints it), nothing otherwise.
            return radial.Radius == 0f ? SolidOrNothing(LastStop(radial.Stops)) : new SvgGradientPlan(SvgGradientOutcome.Nothing);
        }

        double distance = Math.Sqrt((dx * dx) + (dy * dy));
        bool unsupported = radial.Radius == 0f
            || distance > radial.Radius
            || (profile == SvgProfile.Svg11 && radial.FocalRadius != 0f);
        return new SvgGradientPlan(unsupported ? SvgGradientOutcome.Island : SvgGradientOutcome.Gradient);
    }

    private static void RequireProfile(SvgProfile profile)
    {
        if (profile is not (SvgProfile.Svg11 or SvgProfile.Svg2))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "The profile is Svg11 or Svg2.");
        }
    }

    // gradientTransform and spreadMethod, in that order (SR-SVG-011).
    private static void WriteTail(SvgPageBuffer buffer, Matrix3x2 transform, ExtendMode extend)
    {
        string matrix = SvgNumberFormat.FormatMatrix(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32);
        if (matrix != IdentityMatrix)
        {
            _ = buffer.Attribute("gradientTransform", matrix);
        }

        switch (extend)
        {
            case ExtendMode.Repeat:
                _ = buffer.Attribute("spreadMethod", "repeat");
                break;
            case ExtendMode.Reflect:
                _ = buffer.Attribute("spreadMethod", "reflect");
                break;
            default:
                break;
        }
    }

    private static void WriteStops(SvgPageBuffer buffer, GradientStops stops, GradientSpace space)
    {
        foreach (GradientStop stop in ExpandStops(stops, space))
        {
            _ = buffer.StartElement("stop").Attribute("offset", SvgNumberFormat.Format(stop.Offset, OffsetDecimals)).Attribute("stop-color", SvgPaintWriter.FormatColor(stop.Color));
            string opacity = SvgPaintWriter.FormatOpacity(stop.Color);
            if (opacity != "1")
            {
                _ = buffer.Attribute("stop-opacity", opacity);
            }

            _ = buffer.EndElement();
        }
    }

    // Inserts stops between from (at f = f0) and to (at f = f1) of the blend of from and to, until the straight lines between the inserted stops are within the tolerance of the blend in linear light.
    private static void Subdivide(GradientStop from, GradientStop to, double f0, double f1, int depth, List<GradientStop> result, ref int budget)
    {
        if (depth >= MaxSplitDepth || budget <= 0)
        {
            return;
        }

        var start = Blend.At(from, to, f0);
        var end = Blend.At(from, to, f1);
        double worst = 0.0;
        for (int k = 1; k <= SamplesPerSegment; k++)
        {
            double t = (double)k / (SamplesPerSegment + 1);
            var exact = Blend.At(from, to, f0 + ((f1 - f0) * t));
            worst = Math.Max(worst, exact.Distance(Blend.Lerp(start, end, t)));
        }

        if (worst <= StopTolerance)
        {
            return;
        }

        double middle = (f0 + f1) / 2.0;
        Subdivide(from, to, f0, middle, depth + 1, result, ref budget);
        if (budget <= 0)
        {
            return;
        }

        budget--;
        result.Add(new GradientStop((float)(from.Offset + ((to.Offset - from.Offset) * middle)), Blend.At(from, to, middle).ToColor()));
        Subdivide(from, to, middle, f1, depth + 1, result, ref budget);
    }

    // A color in encoded sRGB, in doubles.
    private readonly record struct Blend(double R, double G, double B, double A)
    {
        // The blend of two stops at f in linear light: red, green and blue decoded, mixed and encoded again; the alpha is mixed as it is.
        public static Blend At(GradientStop from, GradientStop to, double f)
        {
            return new Blend(
                Channel(from.Color.R, to.Color.R, f),
                Channel(from.Color.G, to.Color.G, f),
                Channel(from.Color.B, to.Color.B, f),
                ((1.0 - f) * from.Color.A) + (f * to.Color.A));
        }

        // The straight line between two blends: what SVG draws between two stops.
        public static Blend Lerp(Blend a, Blend b, double t)
        {
            return new Blend(
                ((1.0 - t) * a.R) + (t * b.R),
                ((1.0 - t) * a.G) + (t * b.G),
                ((1.0 - t) * a.B) + (t * b.B),
                ((1.0 - t) * a.A) + (t * b.A));
        }

        public double Distance(Blend other)
        {
            return Math.Max(Math.Max(Math.Abs(R - other.R), Math.Abs(G - other.G)), Math.Max(Math.Abs(B - other.B), Math.Abs(A - other.A)));
        }

        public ColorF ToColor()
        {
            return new ColorF((float)R, (float)G, (float)B, (float)Math.Clamp(A, 0.0, 1.0));
        }

        private static double Channel(double a, double b, double f)
        {
            return SrgbTransfer.Encode(((1.0 - f) * SrgbTransfer.Decode(a)) + (f * SrgbTransfer.Decode(b)));
        }
    }
}
