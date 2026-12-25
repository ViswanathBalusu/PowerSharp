// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Writes fills with <see cref="LinearGradientPaint"/> and <see cref="RadialGradientPaint"/> as axial and radial shadings painted with
/// <c>sh</c> (spec 27 FR-PDF-110, FR-PDF-111, FR-PDF-114, FR-PDF-115, SR-PDF-041, SR-PDF-042, section 6.5 steps 1 to 4; ISO 32000-2 section
/// 8.7.4.5): the fill path is the clip, the paint transform is a <c>cm</c>, and the shading covers the clip because it is extended at both ends
/// or because its domain was widened.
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
/// <b>Repeat and reflect (T27.06.04, FR-PDF-115).</b> For <see cref="ExtendMode.Repeat"/> and <see cref="ExtendMode.Reflect"/>,
/// <see cref="GradientExtension.Evaluate"/> widens the domain to cover the bounds of the path in paint space and moves the coordinates to the
/// ends of the domain; the function is the stitching function of copies of the stop function that <see cref="GradientExtension.GetFunction"/>
/// writes. Bounds that need no other domain than [0 1] give the shading of the pad mode, which is the same object. A fill that would need more
/// than <see cref="GradientExtension.MaxRepetitions"/> copies must be a raster island with <c>PS2711</c> (<see cref="GradientExtension.Check"/>);
/// the island is the planner's to make before the page reaches this writer, and the shared fallback planner of PowerSharp.Graphics has no
/// hook yet for one fill whose paint is otherwise supported, so such a fill throws <see cref="NotSupportedException"/> here rather than
/// being written differently from the display list.
/// </para>
/// <para>
/// <b>Transparent stops (T27.06.03, FR-PDF-114).</b> A gradient with a stop alpha below 1 is the opaque color shading under a luminosity soft
/// mask that <see cref="AlphaGradientWriter"/> writes: <c>q path W n cm /GSn gs /Shn sh Q</c>, where the ExtGState sets the mask whose group
/// paints a DeviceGray shading of the same type, coordinates and domain with the function of the stop alphas (the widened one for repeat and
/// reflect), over the bounds of the fill in paint space. Premultiplied colors between two visible stops of
/// different alpha get the inserted stops of <see cref="LinearSrgbStopExpander"/>. Without an <see cref="AlphaGradientWriter"/>, or under PDF/A-1, such a gradient throws
/// <see cref="NotSupportedException"/> before anything is written.
/// </para>
/// <para>
/// <b>Linear light.</b> A <see cref="GradientSpace.LinearSrgb"/> gradient gets the inserted stops of <see cref="LinearSrgbStopExpander"/>
/// before its functions are built (FR-PDF-116), so the functions stay in gamma-encoded sRGB.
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
/// such a shading is written with <c>/Extend [true true]</c> and the domain [0 1] whatever the mode. A solid fill with an alpha below 1 needs a
/// content writer that applies opacities (T27.04.01) and throws otherwise, as the page emitter does.
/// </para>
/// <para>
/// <b>Interning (FR-PDF-120).</b> A shading is interned by its type, its rounded coordinates, its domain and extend mode, its color space
/// (DeviceRGB for colors, DeviceGray for the alphas of a soft mask), its stops, its interpolation space and the alpha interpolation that its
/// function depends on (premultiplied only matters between stops of different alpha), so a gradient that is painted again, on any page, names the
/// object that was written first. The shading is numbered before the functions it names (FR-PDF-022) and is written at its first use, after
/// them, so no other object may be open when <see cref="TryFill"/> is called, which holds while content streams are built in memory. Two stop
/// lists that differ but give one function (an explicit stop at offset 0 with the color of the first stop, for example) give two shadings
/// that name that one function: the key cannot see the function before the shading is numbered. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class GradientFillWriter
{
    private const double Units = 10_000;
    private const long AlphaOne = 1_000_000;

    private readonly PdfObjectWriter _objects;
    private readonly StopFunctionBuilder _functions;
    private readonly GradientExtension _extension;
    private readonly AlphaGradientWriter? _alphaMasks;
    private readonly double _maxRealMagnitude;
    private readonly Dictionary<ShadingKey, int> _shadings = [];
    private int _clampedValues;

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers and frames the shadings.</param>
    /// <param name="functions">The builder of the stop functions, shared with every other writer of the document that names functions.</param>
    /// <param name="maxRealMagnitude">The largest magnitude of a real of the profile (FR-PDF-043); coordinates beyond it are clamped and counted.</param>
    /// <param name="alphaMasks">The writer of the soft masks of gradients with transparent stops (T27.06.03), or <see langword="null"/> to refuse such gradients.</param>
    /// <param name="extension">The writer of the widened functions of repeat and reflect (T27.06.04), or <see langword="null"/> for one of its own that reports nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="functions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxRealMagnitude"/> is not positive or not below <see cref="PdfValueWriter.MaxRealMagnitude"/>.</exception>
    public GradientFillWriter(
        PdfObjectWriter objects,
        StopFunctionBuilder functions,
        double maxRealMagnitude = PdfContentWriterSettings.DefaultMaxRealMagnitude,
        AlphaGradientWriter? alphaMasks = null,
        GradientExtension? extension = null)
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
        _alphaMasks = alphaMasks;
        _extension = extension ?? new GradientExtension(objects);
    }

    /// <summary>Gets the builder of the stop functions.</summary>
    public StopFunctionBuilder Functions => _functions;

    /// <summary>Gets the writer of the widened functions of repeat and reflect.</summary>
    public GradientExtension Extension => _extension;

    /// <summary>Gets the writer of the soft masks of gradients with transparent stops, or <see langword="null"/> when such gradients are refused.</summary>
    public AlphaGradientWriter? AlphaMasks => _alphaMasks;

    /// <summary>Gets the number of shading objects written so far, color and alpha shadings alike.</summary>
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
    /// Fills a path with a linear or radial gradient: writes the shadings and the soft mask when they are new, names them in the resources and
    /// writes <c>q path W n cm [/GSn gs] /Shn sh Q</c> (see the remarks for paints that are filled with a solid color or not at all).
    /// </summary>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="path">The path in the current user space.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="paint">A <see cref="LinearGradientPaint"/> or a <see cref="RadialGradientPaint"/>.</param>
    /// <param name="channel">
    /// What to paint: the colors under the soft mask of the alphas (the default), or, for a caller that paints several gradients under one
    /// soft mask of its own (<see cref="AlphaGradientWriter.TryGetPaintedMaskState{TState}"/>), the opaque colors alone or the alphas alone as
    /// opaque gray; neither of those needs an <see cref="AlphaGradientWriter"/>.
    /// </param>
    /// <returns><see langword="false"/>, with nothing written to the content stream, when the <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is another kind of paint, or its stops are more than one stop function can hold.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a defined value.</exception>
    /// <exception cref="NotSupportedException">
    /// The gradient needs what this writer cannot give: a stop alpha below 1 without an <see cref="AlphaGradientWriter"/> or under PDF/A-1, more
    /// than <see cref="GradientExtension.MaxRepetitions"/> copies of a repeat or reflect gradient (a raster island), or a solid alpha that the
    /// content writer cannot apply.
    /// </exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryFill(PdfContentWriter content, PdfResourceScope resources, Path path, FillRule fillRule, Paint paint, GradientChannel channel = GradientChannel.ColorAndAlpha)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        if (channel is not (GradientChannel.ColorAndAlpha or GradientChannel.Color or GradientChannel.Alpha))
        {
            throw new ArgumentOutOfRangeException(nameof(channel), channel, "The channel is not a defined value.");
        }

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
            ColorF color = plan.Color;
            return channel switch
            {
                GradientChannel.Color => FillSolid(content, path, fillRule, new ColorF(color.R, color.G, color.B, 1f)),
                GradientChannel.Alpha => FillSolid(content, path, fillRule, Gray(color.A)),
                _ => FillSolid(content, path, fillRule, color),
            };
        }

        // Everything that is refused is refused before an object is written.
        RectangleF cover = path.Bounds;
        ShadingKey key = Widen(plan.Key, paint, cover);
        if (channel == GradientChannel.Alpha)
        {
            key = AlphaKey(key);
        }

        bool masked = channel == GradientChannel.ColorAndAlpha && StopFunctionBuilder.HasAlpha(key.Stops);
        if (masked)
        {
            RequireAlphaMasks();
        }

        int number = GetShading(key);
        string name = resources.Use(PdfResourceKind.Shading, number);
        if (!masked)
        {
            return content.TryFillPathWithShading(path, fillRule, plan.Transform, name);
        }

        // FR-PDF-114, section 6.5 step 2: the alphas are a DeviceGray shading of the same geometry in a luminosity mask over the fill bounds in paint space.
        ShadingKey alphaKey = AlphaKey(key);
        SubListBox box = GradientExtension.PaintSpaceBounds(cover, plan.Transform);
        int state = _alphaMasks!.GetMaskState(alphaKey, box, () => GetShading(alphaKey));
        string stateName = resources.Use(PdfResourceKind.ExtGState, state);
        return content.TryFillPathWithShading(path, fillRule, plan.Transform, name, stateName);
    }

    /// <summary>Gets the color shading of a linear gradient, writing it and its function when they are new (FR-PDF-110, SR-PDF-041).</summary>
    /// <param name="paint">The paint; its transform maps paint space to the space of <paramref name="cover"/> and is not part of the shading.</param>
    /// <param name="cover">The bounds of the fill, which a repeat or reflect gradient needs to widen its domain; ignored for pad.</param>
    /// <returns>The object number of the axial shading of the colors (opaque, whatever the stop alphas); equal gradients get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The start and end coincide, the stops are more than one stop function can hold, or a repeat or reflect gradient has no <paramref name="cover"/>.</exception>
    /// <exception cref="NotSupportedException">A repeat or reflect gradient needs more than <see cref="GradientExtension.MaxRepetitions"/> copies over <paramref name="cover"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetShading(LinearGradientPaint paint, RectangleF? cover = null)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ShadingKey key = LinearKey(paint);
        if (HasNoAxis(key))
        {
            throw new ArgumentException("A linear gradient whose start and end coincide once rounded has no axis; it is painted as a solid color.", nameof(paint));
        }

        return GetShading(WidenFor(key, paint, cover));
    }

    /// <summary>Gets the color shading of a radial gradient, writing it and its function when they are new (FR-PDF-111, SR-PDF-042).</summary>
    /// <param name="paint">The paint; its transform maps paint space to the space of <paramref name="cover"/> and is not part of the shading.</param>
    /// <param name="cover">The bounds of the fill, which a repeat or reflect gradient needs to widen its domain; ignored for pad.</param>
    /// <returns>The object number of the radial shading of the colors (opaque, whatever the stop alphas); equal gradients get equal numbers.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The two circles are identical, the stops are more than one stop function can hold, or a repeat or reflect gradient has no <paramref name="cover"/>.</exception>
    /// <exception cref="NotSupportedException">A repeat or reflect gradient needs more than <see cref="GradientExtension.MaxRepetitions"/> copies over <paramref name="cover"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetShading(RadialGradientPaint paint, RectangleF? cover = null)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ShadingKey key = RadialKey(paint);
        if (HasIdenticalCircles(key))
        {
            throw new ArgumentException("A radial gradient whose circles are identical once rounded has no direction; it is painted as a solid color or not at all.", nameof(paint));
        }

        return GetShading(WidenFor(key, paint, cover));
    }

    // The opaque gray whose luminosity is an alpha, as the alpha functions round it.
    private static ColorF Gray(float alpha)
    {
        float gray = (float)(AlphaUnits(alpha) / (double)AlphaOne);
        return new ColorF(gray, gray, gray, 1f);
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

    // Premultiplied alpha changes the function only between stops of different alpha, so the key keeps it there only.
    private static AlphaInterpolation EffectiveAlphaInterpolation(GradientStops stops, AlphaInterpolation alphaInterpolation)
    {
        if (alphaInterpolation == AlphaInterpolation.Straight)
        {
            return alphaInterpolation;
        }

        foreach (GradientStop stop in stops.AsSpan())
        {
            if (AlphaUnits(stop.Color.A) != AlphaUnits(stops[0].Color.A))
            {
                return alphaInterpolation;
            }
        }

        return AlphaInterpolation.Straight;
    }

    // The alpha function does not depend on the alpha interpolation, so the alpha shading keeps the straight one and is shared by both.
    private static ShadingKey AlphaKey(in ShadingKey key)
    {
        return key with { Gray = true, AlphaInterpolation = AlphaInterpolation.Straight };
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

    private void RequireAlphaMasks()
    {
        if (_alphaMasks is null)
        {
            throw new NotSupportedException("A gradient with a stop alpha below 1 needs the soft masks of an AlphaGradientWriter (T27.06.03), which this writer was not given.");
        }

        if (!_alphaMasks.AllowsMasks)
        {
            throw new NotSupportedException("A gradient with a stop alpha below 1 needs a soft mask, which PDF/A-1 does not allow (FR-PDF-303); it must be flattened first (FR-PDF-102).");
        }
    }

    // GetShading: pad as it is; repeat and reflect widened over the cover, which they need.
    private ShadingKey WidenFor(in ShadingKey key, Paint paint, RectangleF? cover)
    {
        ExtendMode extend = paint is LinearGradientPaint linear ? linear.Extend : ((RadialGradientPaint)paint).Extend;
        if (extend == ExtendMode.Pad || key.Stops.IsSolid)
        {
            return key;
        }

        if (cover is not { } bounds)
        {
            throw new ArgumentException("The shading of a gradient with the extend mode " + extend.ToString() + " depends on the bounds of the fill; give them.", nameof(cover));
        }

        return Widen(key, paint, bounds);
    }

    // FR-PDF-115: the domain and coordinates of a repeat or reflect gradient over the bounds of its fill; a pad gradient or one stop is left alone.
    private ShadingKey Widen(in ShadingKey key, Paint paint, RectangleF cover)
    {
        GradientExtent extent = GradientExtension.Evaluate(paint, cover);
        if (!extent.IsWithin)
        {
            ExtendMode extend = paint is LinearGradientPaint linear ? linear.Extend : ((RadialGradientPaint)paint).Extend;
            throw new NotSupportedException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"A {extend} gradient over these bounds needs {(extent.Repetitions == long.MaxValue ? "an unbounded number of" : extent.Repetitions.ToString(CultureInfo.InvariantCulture))} copies of its stops, more than the {GradientExtension.MaxRepetitions} of FR-PDF-115; the fill must be a raster island with PS2711 (T27.06.04), which needs a per-fill island hook in the fallback planner of PowerSharp.Graphics."));
        }

        if (!extent.IsWidened)
        {
            return key;
        }

        return key with
        {
            C0 = ToUnits(extent.C0),
            C1 = ToUnits(extent.C1),
            C2 = ToUnits(extent.C2),
            C3 = ToUnits(extent.C3),
            C4 = key.Type == 3 ? ToUnits(extent.C4) : 0,
            C5 = key.Type == 3 ? ToUnits(extent.C5) : 0,
            Extend = extent.Mode,
            DomainStart = extent.StartUnits,
            DomainEnd = extent.EndUnits,
        };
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
    private long ToUnits(double value)
    {
        double clamped = value;
        if (Math.Abs(clamped) > _maxRealMagnitude)
        {
            _clampedValues++;
            clamped = Math.CopySign(_maxRealMagnitude, clamped);
        }

        return (long)Math.Round(clamped * Units, MidpointRounding.AwayFromZero);
    }

    private int GetShading(ShadingKey key)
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

        // FR-PDF-022: the shading is numbered at its first reference, before the functions that it names.
        int number = _objects.AllocateObjectNumber();
        _shadings.Add(key, number);
        FunctionSource source = new(stops, key.Space, key.Gray ? AlphaInterpolation.Straight : key.AlphaInterpolation, key.Gray);
        int function = _extension.GetFunction(
            source,
            key.Extent,
            () => source.Gray ? _functions.GetAlphaFunction(source.Stops) : _functions.GetColorFunction(source.Stops, source.AlphaInterpolation));
        _objects.WriteObject(number, (key, function), static (values, state) => WriteShading(values, state.key, state.function));
        return number;
    }

    // ISO 32000-2 Tables 77, 78 and 79: << /ShadingType 2|3 /ColorSpace /DeviceRGB|/DeviceGray /Coords [...] /Domain [d0 d1] /Function f /Extend [true true] >>
    private static void WriteShading(PdfValueWriter values, in ShadingKey key, int function)
    {
        values.BeginDictionary();
        values.WriteName("ShadingType"u8);
        values.WriteInteger(key.Type);
        values.WriteName("ColorSpace"u8);
        values.WriteName(key.Gray ? "DeviceGray"u8 : "DeviceRGB"u8);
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
        WriteDomainEnd(values, key.DomainStart);
        WriteDomainEnd(values, key.DomainEnd);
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

    private static void WriteDomainEnd(PdfValueWriter values, long units)
    {
        if (units % GradientExtension.DomainOne == 0)
        {
            values.WriteInteger(units / GradientExtension.DomainOne);
        }
        else
        {
            values.WriteReal(units / (double)GradientExtension.DomainOne, PdfRealPrecision.Fine);
        }
    }

    private enum PlanKind
    {
        Nothing,
        Solid,
        Shading,
    }

    // What a stop function of a shading is built from, which is also the key under which its widened copies are interned.
    private sealed record FunctionSource(GradientStops Stops, GradientSpace Space, AlphaInterpolation AlphaInterpolation, bool Gray);

    // A shading by its content: the type (2 axial, 3 radial), the coordinates in units of 1/10,000 (four for axial, six for radial, the rest
    // 0), what its function is built from, whether it is the DeviceGray shading of the alphas, and its domain and extend mode (the domain
    // [0 1] and pad unless repeat or reflect widened it).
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
        AlphaInterpolation AlphaInterpolation,
        bool Gray = false,
        ExtendMode Extend = ExtendMode.Pad,
        long DomainStart = 0,
        long DomainEnd = GradientExtension.DomainOne)
    {
        // The domain and mode as GradientExtension takes them; the coordinates are the key's own.
        public GradientExtent Extent => new(GradientExtentVerdict.Within, Extend, DomainStart, DomainEnd, 0, 0, 0, 0, 0, 0, 0);
    }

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
