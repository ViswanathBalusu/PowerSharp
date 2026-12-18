// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Writes fills with <see cref="LinearGradientPaint"/> and <see cref="RadialGradientPaint"/> as axial and radial shadings painted with
/// <c>sh</c> (spec 27 FR-PDF-110, FR-PDF-111, SR-PDF-041, SR-PDF-042, section 6.5 step 1; ISO 32000-2 section 8.7.4.5): the fill path is the
/// clip, the paint transform is a <c>cm</c>, and the shading covers the clip because it is extended at both ends.
/// </summary>
/// <remarks>
/// <para>
/// <b>The shading.</b> A linear gradient is <c>&lt;&lt;/ShadingType 2 /ColorSpace /DeviceRGB /Coords [x0 y0 x1 y1] /Domain [0 1] /Function f
/// /Extend [true true]&gt;&gt;</c> with its start and end point, and a radial gradient is <c>/ShadingType 3</c> with
/// <c>/Coords [fx fy fr cx cy r]</c>, the focal circle (t = 0) first and the end circle (t = 1) second. The coordinates are in paint space,
/// because the paint transform is applied by the <c>cm</c> before <c>sh</c>, and are rounded to 1/10,000 like every real of the file after
/// the clamp of the profile (FR-PDF-030, FR-PDF-043; <see cref="TakeClampedValueCount"/> counts the clamped values for <c>PS2706</c>). The
/// function is the color function of the stops from <see cref="StopFunctionBuilder"/>, which pads the end colors to 0 and 1 (FR-PDF-113), so
/// with <c>/Extend [true true]</c> the end colors hold beyond both ends, as <see cref="ExtendMode.Pad"/> asks. The geometry of the radial
/// shading is the evaluator's: the largest parameter whose circle passes through a point, among circles with a radius of 0 or more, so a focal
/// circle outside the end circle paints the cone between them and nothing else, in the reference evaluator and in PDF alike.
/// </para>
/// <para>
/// <b>Linear light.</b> A <see cref="GradientSpace.LinearSrgb"/> gradient gets the inserted stops of <see cref="LinearSrgbStopExpander"/>
/// before its function is built (FR-PDF-116), so the function stays in gamma-encoded sRGB.
/// </para>
/// <para>
/// <b>What is not a shading.</b> Some paints carry no gradient, and the reference evaluator paints them as a solid color or not at all
/// (spec 03 section 6.5): a linear gradient whose start and end coincide is the color of its last stop everywhere, and so is a radial gradient
/// with two identical circles of radius 0, while identical circles with a positive radius paint nothing; a linear gradient with one stop is
/// the color of that stop everywhere. Those are written as a solid fill of the path, or not at all. Points and circles are compared once
/// rounded to 1/10,000, because a shading whose coordinates coincide in the file has no direction for a viewer either; an axis shorter than
/// that in paint space is therefore painted with its last color. A paint transform that cannot be inverted
/// paints nothing (FR-DLS-037), and neither does a gradient whose stops are all fully transparent. A radial gradient with one stop is a
/// shading with a constant function, because it still paints only where its circles pass. One stop makes the extend mode meaningless, so
/// such a shading is written with <c>/Extend [true true]</c> whatever the mode.
/// </para>
/// <para>
/// <b>Later stories.</b> A gradient with a stop alpha below 1 needs the soft mask of T27.06.03 (FR-PDF-114), and the extend modes
/// <see cref="ExtendMode.Repeat"/> and <see cref="ExtendMode.Reflect"/> need the widened domain of T27.06.04 (FR-PDF-115); both throw
/// <see cref="NotSupportedException"/> until then, so the output is never silently different from the display list. A solid fill with an alpha
/// below 1 needs a content writer that applies opacities (T27.04.01) and throws otherwise, as the page emitter does.
/// </para>
/// <para>
/// <b>Interning (FR-PDF-120).</b> A shading is interned by its type, its rounded coordinates, its stops, its color space and the alpha
/// interpolation that its function depends on (premultiplied only matters with a fully transparent stop), so a gradient that is painted again,
/// on any page, names the object that was written first. The shading is numbered before the functions it names (FR-PDF-022) and is written
/// at its first use, after them, so no other object may be open when <see cref="TryFill"/> is called, which holds while content streams are
/// built in memory. Two stop lists that differ but give one function (an explicit stop at offset 0 with the color of the first stop, for
/// example) give two shadings that name that one function: the key cannot see the function before the shading is numbered. An instance is not
/// thread-safe.
/// </para>
/// </remarks>
internal sealed class GradientFillWriter
{
    private const double Units = 10_000;
    private const long AlphaOne = 1_000_000;

    private readonly PdfObjectWriter _objects;
    private readonly StopFunctionBuilder _functions;
    private readonly double _maxRealMagnitude;
    private readonly Dictionary<ShadingKey, int> _shadings = [];
    private int _clampedValues;

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers and frames the shadings.</param>
    /// <param name="functions">The builder of the stop functions, shared with every other writer of the document that names functions.</param>
    /// <param name="maxRealMagnitude">The largest magnitude of a real of the profile (FR-PDF-043); coordinates beyond it are clamped and counted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="functions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxRealMagnitude"/> is not positive or not below <see cref="PdfValueWriter.MaxRealMagnitude"/>.</exception>
    public GradientFillWriter(PdfObjectWriter objects, StopFunctionBuilder functions, double maxRealMagnitude = PdfContentWriterSettings.DefaultMaxRealMagnitude)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(functions);
        if (!(maxRealMagnitude > 0) || maxRealMagnitude >= PdfValueWriter.MaxRealMagnitude)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRealMagnitude), maxRealMagnitude, "The real limit must be positive and below 1e12.");
        }

        _objects = objects;
        _functions = functions;
        _maxRealMagnitude = maxRealMagnitude;
    }

    /// <summary>Gets the builder of the stop functions.</summary>
    public StopFunctionBuilder Functions => _functions;

    /// <summary>Gets the number of shading objects written so far.</summary>
    public int ShadingCount => _shadings.Count;

    /// <summary>Tells whether this writer fills with a paint: a linear or a radial gradient.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="true"/> for <see cref="LinearGradientPaint"/> and <see cref="RadialGradientPaint"/>.</returns>
    public static bool Handles(Paint? paint)
    {
        return paint is LinearGradientPaint or RadialGradientPaint;
    }

    /// <summary>Returns the number of coordinates that were clamped to the real limit since the last call, for <c>PS2706</c>.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        int count = _clampedValues;
        _clampedValues = 0;
        return count;
    }

    /// <summary>
    /// Fills a path with a linear or radial gradient: writes the shading when it is new, names it in the resources and writes
    /// <c>q path W n cm /Shn sh Q</c> (see the remarks for paints that are filled with a solid color or not at all).
    /// </summary>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="path">The path in the current user space.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="paint">A <see cref="LinearGradientPaint"/> or a <see cref="RadialGradientPaint"/>.</param>
    /// <returns><see langword="false"/>, with nothing written to the content stream, when the <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is another kind of paint, or its stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">The gradient needs a later story: a stop alpha below 1 (T27.06.03), repeat or reflect (T27.06.04), or a solid alpha that the content writer cannot apply.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryFill(PdfContentWriter content, PdfResourceScope resources, Path path, FillRule fillRule, Paint paint)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        Plan plan = paint switch
        {
            LinearGradientPaint linear => PlanLinear(linear),
            RadialGradientPaint radial => PlanRadial(radial),
            _ => throw new ArgumentException("A paint of kind " + paint.Kind.ToString() + " is not a linear or radial gradient.", nameof(paint)),
        };

        if (path.IsEmpty || plan.Kind == PlanKind.Nothing)
        {
            return true;
        }

        if (plan.Kind == PlanKind.Solid)
        {
            return FillSolid(content, path, fillRule, plan.Color);
        }

        int number = GetShading(plan.Key);
        string name = resources.Use(PdfResourceKind.Shading, number);
        return content.TryFillPathWithShading(path, fillRule, plan.Transform, name);
    }

    /// <summary>Gets the shading of a linear gradient, writing it and its function when they are new (FR-PDF-110, SR-PDF-041).</summary>
    /// <param name="paint">The paint; its transform is not part of the shading.</param>
    /// <returns>The object number of the axial shading; equal gradients get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The start and end coincide, or the stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">The gradient has a stop alpha below 1 or an extend mode other than pad.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetShading(LinearGradientPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ShadingKey key = LinearKey(paint);
        if (HasNoAxis(key))
        {
            throw new ArgumentException("A linear gradient whose start and end coincide once rounded has no axis; it is painted as a solid color.", nameof(paint));
        }

        RequireShadable(paint.Stops, paint.Extend);
        return GetShading(key);
    }

    /// <summary>Gets the shading of a radial gradient, writing it and its function when they are new (FR-PDF-111, SR-PDF-042).</summary>
    /// <param name="paint">The paint; its transform is not part of the shading.</param>
    /// <returns>The object number of the radial shading; equal gradients get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The two circles are identical, or the stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">The gradient has a stop alpha below 1, or an extend mode other than pad and more than one stop.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetShading(RadialGradientPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ShadingKey key = RadialKey(paint);
        if (HasIdenticalCircles(key))
        {
            throw new ArgumentException("A radial gradient whose circles are identical once rounded has no direction; it is painted as a solid color or not at all.", nameof(paint));
        }

        RequireShadable(paint.Stops, paint.Extend);
        return GetShading(key);
    }

    // Opaque colors draw, fully transparent ones draw nothing, and anything between needs the ExtGStates of the content writer.
    private static bool FillSolid(PdfContentWriter content, Path path, FillRule fillRule, ColorF color)
    {
        if (color.A <= 0f)
        {
            return true;
        }

        if (color.A < 1f && !content.AppliesColorAlpha)
        {
            throw new NotSupportedException("The alpha of a gradient painted as a solid color cannot be written to PDF yet; it needs the ExtGState of T27.04.01 and T27.05.01.");
        }

        content.FillPath(path, fillRule, color);
        return true;
    }

    private static void RequireShadable(GradientStops stops, ExtendMode extend)
    {
        if (StopFunctionBuilder.HasAlpha(stops))
        {
            throw new NotSupportedException("A gradient with a stop alpha below 1 cannot be written to PDF yet; it needs the soft-mask shadings of T27.06.03.");
        }

        if (extend != ExtendMode.Pad && !stops.IsSolid)
        {
            throw new NotSupportedException("A gradient with the extend mode " + extend.ToString() + " cannot be written to PDF yet; it needs the widened domains of T27.06.04.");
        }
    }

    // A gradient whose every stop rounds to alpha 0, as the stop functions round it, shows nothing.
    private static bool IsInvisible(GradientStops stops)
    {
        foreach (GradientStop stop in stops.AsSpan())
        {
            if (AlphaUnits(stop.Color.A) != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static long AlphaUnits(float alpha)
    {
        return (long)Math.Round(Math.Clamp((double)alpha, 0.0, 1.0) * AlphaOne, MidpointRounding.AwayFromZero);
    }

    // Premultiplied alpha changes the function only where a stop is fully transparent (see StopFunctionBuilder), so the key keeps it there only.
    private static AlphaInterpolation EffectiveAlphaInterpolation(GradientStops stops, AlphaInterpolation alphaInterpolation)
    {
        if (alphaInterpolation == AlphaInterpolation.Straight)
        {
            return alphaInterpolation;
        }

        foreach (GradientStop stop in stops.AsSpan())
        {
            if (AlphaUnits(stop.Color.A) == 0)
            {
                return alphaInterpolation;
            }
        }

        return AlphaInterpolation.Straight;
    }

    private static ColorF LastColor(GradientStops stops)
    {
        return stops[stops.Count - 1].Color;
    }

    // An axis whose ends round to one point has no direction that PDF can express.
    private static bool HasNoAxis(in ShadingKey key)
    {
        return key.C0 == key.C2 && key.C1 == key.C3;
    }

    // Two circles that round to one circle have no direction that PDF can express.
    private static bool HasIdenticalCircles(in ShadingKey key)
    {
        return key.C0 == key.C3 && key.C1 == key.C4 && key.C2 == key.C5;
    }

    private Plan PlanLinear(LinearGradientPaint paint)
    {
        if (IsInvisible(paint.Stops) || !Affine.TryInvert(paint.Transform, out _))
        {
            return Plan.Nothing;
        }

        // No axis, or one color: the evaluator paints the last stop everywhere, in every extend mode.
        ShadingKey key = LinearKey(paint);
        if (HasNoAxis(key) || paint.Stops.IsSolid)
        {
            return Plan.Solid(LastColor(paint.Stops));
        }

        RequireShadable(paint.Stops, paint.Extend);
        return Plan.Shading(key, paint.Transform);
    }

    private Plan PlanRadial(RadialGradientPaint paint)
    {
        if (IsInvisible(paint.Stops) || !Affine.TryInvert(paint.Transform, out _))
        {
            return Plan.Nothing;
        }

        ShadingKey key = RadialKey(paint);
        if (HasIdenticalCircles(key))
        {
            // Identical circles: the last stop everywhere for radius 0, nothing otherwise.
            return key.C5 == 0 ? Plan.Solid(LastColor(paint.Stops)) : Plan.Nothing;
        }

        RequireShadable(paint.Stops, paint.Extend);
        return Plan.Shading(key, paint.Transform);
    }

    private ShadingKey LinearKey(LinearGradientPaint paint)
    {
        return new ShadingKey(
            2,
            ToUnits(paint.Start.X),
            ToUnits(paint.Start.Y),
            ToUnits(paint.End.X),
            ToUnits(paint.End.Y),
            0,
            0,
            paint.Stops,
            paint.Space,
            EffectiveAlphaInterpolation(paint.Stops, paint.AlphaInterpolation));
    }

    private ShadingKey RadialKey(RadialGradientPaint paint)
    {
        return new ShadingKey(
            3,
            ToUnits(paint.FocalCenter.X),
            ToUnits(paint.FocalCenter.Y),
            ToUnits(paint.FocalRadius),
            ToUnits(paint.Center.X),
            ToUnits(paint.Center.Y),
            ToUnits(paint.Radius),
            paint.Stops,
            paint.Space,
            EffectiveAlphaInterpolation(paint.Stops, paint.AlphaInterpolation));
    }

    // Rounded to 1/10,000 like every real of the file, after the clamp of the profile, as the coordinates are written.
    private long ToUnits(float value)
    {
        double clamped = value;
        if (Math.Abs(clamped) > _maxRealMagnitude)
        {
            _clampedValues++;
            clamped = Math.CopySign(_maxRealMagnitude, clamped);
        }

        return (long)Math.Round(clamped * Units, MidpointRounding.AwayFromZero);
    }

    private int GetShading(in ShadingKey key)
    {
        if (_shadings.TryGetValue(key, out int existing))
        {
            return existing;
        }

        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Object {_objects.OpenObjectNumber} is open; shadings are written between objects."));
        }

        GradientStops stops = LinearSrgbStopExpander.Expand(key.Stops, key.Space, key.AlphaInterpolation);

        // Refused before the shading is numbered, so that a number is never left without its object: the stops and the two end stops that
        // the stop functions may add must fit one stitching function.
        if (stops.Count + 1 > StopFunctionBuilder.MaxSegments)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A gradient of {stops.Count} stops has more segments than the {StopFunctionBuilder.MaxSegments} that one PDF function can hold."),
                nameof(key));
        }

        // FR-PDF-022: the shading is numbered at its first reference, before the function that it names.
        int number = _objects.AllocateObjectNumber();
        _shadings.Add(key, number);
        int function = _functions.GetColorFunction(stops, key.AlphaInterpolation);
        _objects.WriteObject(number, (key, function), static (values, state) => WriteShading(values, state.key, state.function));
        return number;
    }

    // ISO 32000-2 Tables 77, 78 and 79: << /ShadingType 2|3 /ColorSpace /DeviceRGB /Coords [...] /Domain [0 1] /Function f /Extend [true true] >>
    private static void WriteShading(PdfValueWriter values, in ShadingKey key, int function)
    {
        values.BeginDictionary();
        values.WriteName("ShadingType"u8);
        values.WriteInteger(key.Type);
        values.WriteName("ColorSpace"u8);
        values.WriteName("DeviceRGB"u8);
        values.WriteName("Coords"u8);
        values.BeginArray();
        WriteCoordinate(values, key.C0);
        WriteCoordinate(values, key.C1);
        WriteCoordinate(values, key.C2);
        WriteCoordinate(values, key.C3);
        if (key.Type == 3)
        {
            WriteCoordinate(values, key.C4);
            WriteCoordinate(values, key.C5);
        }

        values.EndArray();
        values.WriteName("Domain"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(1);
        values.EndArray();
        values.WriteName("Function"u8);
        values.WriteReference(function);
        values.WriteName("Extend"u8);
        values.BeginArray();
        values.WriteBoolean(true);
        values.WriteBoolean(true);
        values.EndArray();
        values.EndDictionary();
    }

    private static void WriteCoordinate(PdfValueWriter values, long units)
    {
        values.WriteReal(units / Units);
    }

    private enum PlanKind
    {
        Nothing,
        Solid,
        Shading,
    }

    // A shading by its content: the type (2 axial, 3 radial), the coordinates in units of 1/10,000 (four for axial, six for radial, the rest
    // 0), and what its function is built from.
    private readonly record struct ShadingKey(
        int Type,
        long C0,
        long C1,
        long C2,
        long C3,
        long C4,
        long C5,
        GradientStops Stops,
        GradientSpace Space,
        AlphaInterpolation AlphaInterpolation);

    // What a fill with a gradient paint becomes.
    private readonly record struct Plan(PlanKind Kind, ColorF Color, ShadingKey Key, Matrix3x2 Transform)
    {
        public static Plan Nothing => default;

        public static Plan Solid(ColorF color)
        {
            return new Plan(PlanKind.Solid, color, default, Matrix3x2.Identity);
        }

        public static Plan Shading(ShadingKey key, Matrix3x2 transform)
        {
            return new Plan(PlanKind.Shading, default, key, transform);
        }
    }
}
