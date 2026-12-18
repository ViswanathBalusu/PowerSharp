// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>What <see cref="GradientExtension"/> found about a gradient fill (spec 27 FR-PDF-115).</summary>
internal enum GradientExtentVerdict
{
    /// <summary>The fill needs at most <see cref="GradientExtension.MaxRepetitions"/> copies of the stops: the gradient stays a shading.</summary>
    Within = 0,

    /// <summary>The fill needs more copies, or a number that has no bound: the fill is a raster island with <c>PS2711</c>.</summary>
    TooManyRepetitions = 1,
}

/// <summary>
/// The domain and coordinates of the shading of a gradient fill (spec 27 section 6.5 steps 3 and 4): the parameter runs from
/// <see cref="Start"/> to <see cref="End"/> instead of 0 to 1, and the coordinates are the axis or the circles at those parameters.
/// </summary>
/// <param name="Verdict">Whether the shading can be written.</param>
/// <param name="Mode">The extend mode that the stitching function encodes; <see cref="ExtendMode.Pad"/> when the domain is [0 1] and nothing is widened.</param>
/// <param name="StartUnits">The start of the domain in units of 1/1,000,000.</param>
/// <param name="EndUnits">The end of the domain in units of 1/1,000,000, above the start.</param>
/// <param name="Repetitions">The number of copies of the stops that the domain touches (integer cells), saturating at <see cref="long.MaxValue"/>.</param>
/// <param name="C0">The first coordinate in paint space: x0.</param>
/// <param name="C1">The second coordinate: y0.</param>
/// <param name="C2">The third coordinate: x1 (axial) or r0 (radial).</param>
/// <param name="C3">The fourth coordinate: y1 (axial) or x1 (radial).</param>
/// <param name="C4">The fifth coordinate: 0 (axial) or y1 (radial).</param>
/// <param name="C5">The sixth coordinate: 0 (axial) or r1 (radial).</param>
internal readonly record struct GradientExtent(
    GradientExtentVerdict Verdict,
    ExtendMode Mode,
    long StartUnits,
    long EndUnits,
    long Repetitions,
    double C0,
    double C1,
    double C2,
    double C3,
    double C4,
    double C5)
{
    /// <summary>Gets a value that tells whether the shading can be written.</summary>
    public bool IsWithin => Verdict == GradientExtentVerdict.Within;

    /// <summary>Gets a value that tells whether the domain differs from [0 1] and needs a stitching function of copies.</summary>
    public bool IsWidened => Mode != ExtendMode.Pad;

    /// <summary>Gets the start of the domain.</summary>
    public double Start => StartUnits / (double)GradientExtension.DomainOne;

    /// <summary>Gets the end of the domain.</summary>
    public double End => EndUnits / (double)GradientExtension.DomainOne;
}

/// <summary>
/// Writes <see cref="ExtendMode.Repeat"/> and <see cref="ExtendMode.Reflect"/> as PDF shadings (spec 27 FR-PDF-115, section 6.5 steps 3 and 4;
/// ISO 32000-2 sections 7.10.4 and 8.7.4.5): the domain of the shading is widened until it covers every parameter that the fill bounds
/// take, the coordinates are moved to the ends of the widened domain, and the function is a stitching function of one copy of the stop
/// function for each integer cell of the domain, encoded <c>[0 1]</c> for repeat and alternately <c>[0 1]</c> and <c>[1 0]</c> for reflect.
/// When more than <see cref="MaxRepetitions"/> copies would be needed, the fill is a raster island instead and <c>PS2711</c> (info) is reported.
/// </summary>
/// <remarks>
/// <para>
/// <b>The fill bounds.</b> The bounds of the fill in the space of the command are mapped to paint space by the inverse of the paint transform;
/// the four corners make a parallelogram, and only the parameters of its points matter, because the fill is clipped to the path.
/// </para>
/// <para>
/// <b>Axial (step 3).</b> The corners are projected on the axis: t = (q - P0)·(P1 - P0) / |P1 - P0|². With n0 = floor(t_min) and
/// n1 = ceil(t_max) (n1 at least n0 + 1) the domain is <c>[n0 n1]</c> and <c>/Coords</c> are P0 + n0 (P1 - P0) and P0 + n1 (P1 - P0).
/// </para>
/// <para>
/// <b>Radial (step 4).</b> The circle at s has center f + s (c - f) and radius fr + s (r - fr); a point takes the largest s with a radius of 0
/// or more whose circle passes through it, as the reference evaluator and ISO 32000-2 both define it. With d = c - f, dr = r - fr and
/// a = d·d - dr², three families are told apart:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <b>Growing nested circles</b> (dr &gt; 0, a &lt;= 0; the focal circle inside the end circle, the usual case). Spec step 4: n1 is the smallest
/// integer whose circle holds all four corners (the ceiling of the largest corner parameter) and the domain starts at 0. When the focal
/// radius is above 0 and the focal circle meets the fill bounds, points inside it have parameters below 0, which repeat and reflect too (the
/// reference evaluator repeats them); the domain then starts lower, at the floor of the smallest parameter in the bounds but never below
/// -fr / dr, where the circle has radius 0. Step 4 is silent on these points; padding them with the color at 0 would differ from the
/// display list.
/// </description></item>
/// <item><description>
/// <b>Shrinking nested circles</b> (dr &lt; 0, a &lt;= 0): the mirror case; the domain starts at the floor of the smallest corner parameter and
/// ends at the ceiling of the largest parameter in the bounds, but never above fr / -dr, where the circle has radius 0.
/// </description></item>
/// <item><description>
/// <b>Cones</b> (a &gt; 0; a focal circle outside the end circle, or circles of one radius): only a bounded range of circles meets the bounds.
/// The range is found on the convex function dist(c(s), bounds) - r(s), whose non-positive set it is, by a golden-section search for a
/// point inside and bisections for its ends; the domain is the floor and ceiling of the range, within the parameters whose radius is 0 or more.
/// </description></item>
/// </list>
/// <para>
/// A parameter that has no bound (a corner that no circle reaches in a nested family, which happens when the focal circle touches the end
/// circle from inside) needs infinitely many copies, so the fill is a raster island. So is a domain end beyond <see cref="MaxDomainMagnitude"/>,
/// which the reals of the file cannot hold with the precision of function data. Bounds that no circle meets need nothing; the gradient is
/// written with the domain [0 1], which paints nothing there either.
/// </para>
/// <para>
/// <b>The function.</b> <see cref="GetFunction"/> wraps the stop function (the color function, or the alpha function of FR-PDF-114) in
/// <c>&lt;&lt; /FunctionType 3 /Domain [d0 d1] /Functions [f f …] /Bounds [k …] /Encode [u0 u1 …] &gt;&gt;</c>: one copy for each integer cell k
/// to k + 1 that the domain touches, bounded at the integers. A cell that the domain covers in part (the cells at an end that is not an
/// integer) is encoded with the part it covers, so the color at every parameter is the color of the evaluator's <c>t - floor(t)</c> (repeat)
/// or of its fold with period 2 (reflect). At an integer, the later cell applies (ISO 32000-2 section 7.10.4), which is the seam of the
/// repeat mode. The domain ends and encodings are rounded to 1/1,000,000, the precision of function data; integers are exact. Equal wraps
/// of equal stop functions are one object (FR-PDF-120), numbered before the stop function they name (FR-PDF-022).
/// </para>
/// <para>
/// <b>The raster island.</b> <see cref="Evaluate"/> decides without reporting; <see cref="Check"/> decides, counts and reports <c>PS2711</c>
/// with the arguments <c>page</c>, <c>repetitions</c> and <c>limit</c>, once per page (FR-DIA-042), for the caller that draws the island.
/// The search and bisections run a fixed number of steps, so the result depends on the input only. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class GradientExtension
{
    /// <summary>The most copies of the stops that one fill may need to stay a shading (FR-PDF-115, spec 27 section 8.2).</summary>
    public const int MaxRepetitions = 1_024;

    /// <summary>The largest magnitude of a domain end; beyond it the fill is a raster island.</summary>
    public const double MaxDomainMagnitude = 1e9;

    /// <summary>The units of the domain and the encodings: 1/1,000,000, the precision of function data.</summary>
    public const long DomainOne = 1_000_000;

    private const int SearchSteps = 200;
    private const int BisectionSteps = 100;

    private readonly PdfObjectWriter _objects;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly Dictionary<FunctionKey, int> _functions = [];

    /// <summary>Creates the extension writer of a document.</summary>
    /// <param name="objects">The object layer that numbers and frames the stitching functions.</param>
    /// <param name="diagnostics">The reporter of <c>PS2711</c>, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    public GradientExtension(PdfObjectWriter objects, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
        _diagnostics = diagnostics;
    }

    /// <summary>Gets or sets the index of the page being written, for the location and the <c>page</c> argument of <c>PS2711</c>.</summary>
    public int PageIndex { get; set; }

    /// <summary>Gets the number of fills that <see cref="Check"/> found over the limit so far.</summary>
    public int RasterizedCount { get; private set; }

    /// <summary>Gets the number of stitching functions of copies written so far.</summary>
    public int FunctionCount => _functions.Count;

    /// <summary>Finds the domain and coordinates that a gradient fill needs, without reporting anything.</summary>
    /// <param name="paint">A <see cref="LinearGradientPaint"/> or a <see cref="RadialGradientPaint"/>.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints.</param>
    /// <returns>
    /// The extent: the domain [0 1] and the coordinates of the paint for <see cref="ExtendMode.Pad"/>, a single stop, a paint transform that
    /// cannot be inverted, a paint without direction and bounds that need no other domain; otherwise the widened domain.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is not a linear or radial gradient.</exception>
    public static GradientExtent Evaluate(Paint paint, RectangleF cover)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return paint switch
        {
            LinearGradientPaint linear => EvaluateLinear(linear, cover),
            RadialGradientPaint radial => EvaluateRadial(radial, cover),
            _ => throw new ArgumentException("A paint of kind " + paint.Kind.ToString() + " is not a linear or radial gradient.", nameof(paint)),
        };
    }

    /// <summary>
    /// Finds the domain and coordinates that a gradient fill needs and, when more than <see cref="MaxRepetitions"/> copies would be needed,
    /// counts the fill and reports <c>PS2711</c>: the caller then draws the fill as a raster island (FR-PDF-115).
    /// </summary>
    /// <param name="paint">A <see cref="LinearGradientPaint"/> or a <see cref="RadialGradientPaint"/>.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints.</param>
    /// <returns>The extent; <see cref="GradientExtent.IsWithin"/> when the gradient stays a shading.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is not a linear or radial gradient.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS2711</c> diagnostic aborted the export.</exception>
    public GradientExtent Check(Paint paint, RectangleF cover)
    {
        GradientExtent extent = Evaluate(paint, cover);
        if (!extent.IsWithin)
        {
            RasterizedCount++;
            Report(extent);
        }

        return extent;
    }

    /// <summary>Gets the bounds of the fill in paint space: the box of the four corners of <paramref name="cover"/> under the inverse paint transform.</summary>
    /// <param name="cover">The bounds in the space of the command.</param>
    /// <param name="transform">The paint transform, from paint space to the space of the command.</param>
    /// <returns>The box; <see cref="SubListBox.Empty"/> when the transform cannot be inverted.</returns>
    public static SubListBox PaintSpaceBounds(RectangleF cover, Matrix3x2 transform)
    {
        Span<double> corners = stackalloc double[8];
        if (!TryCorners(cover, transform, corners))
        {
            return SubListBox.Empty;
        }

        double minX = corners[0], minY = corners[1], maxX = corners[0], maxY = corners[1];
        for (int i = 2; i < 8; i += 2)
        {
            minX = Math.Min(minX, corners[i]);
            maxX = Math.Max(maxX, corners[i]);
            minY = Math.Min(minY, corners[i + 1]);
            maxY = Math.Max(maxY, corners[i + 1]);
        }

        return new SubListBox(minX, minY, maxX, maxY);
    }

    /// <summary>
    /// Gets the function of a widened shading: a stitching function of copies of a stop function over the domain of the extent, writing it
    /// when it is new; for an extent that is not widened, the stop function itself.
    /// </summary>
    /// <param name="innerKey">What the stop function is built from, compared by value; equal keys must give equal stop functions.</param>
    /// <param name="extent">The extent from <see cref="Evaluate"/>.</param>
    /// <param name="inner">Gets the object number of the stop function, with the domain [0 1]; called at most once, after the stitching function is numbered.</param>
    /// <returns>The object number of the function with the domain of the extent.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="innerKey"/> or <paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="extent"/> needs more than <see cref="MaxRepetitions"/> copies.</exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public int GetFunction(object innerKey, in GradientExtent extent, Func<int> inner)
    {
        ArgumentNullException.ThrowIfNull(innerKey);
        ArgumentNullException.ThrowIfNull(inner);
        if (!extent.IsWithin)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A gradient that needs more than {MaxRepetitions} copies of its stops is a raster island, not a shading."),
                nameof(extent));
        }

        if (!extent.IsWidened)
        {
            return inner();
        }

        FunctionKey key = new(innerKey, extent.Mode, extent.StartUnits, extent.EndUnits);
        if (_functions.TryGetValue(key, out int existing))
        {
            return existing;
        }

        if (_objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Object {_objects.OpenObjectNumber} is open; functions are written between objects."));
        }

        // FR-PDF-022: the stitching function that the shading names is numbered before the stop function that it names.
        int number = _objects.AllocateObjectNumber();
        _functions.Add(key, number);
        int function = inner();
        _objects.WriteObject(number, (key, function), static (values, state) => WriteStitching(values, state.key, state.function));
        return number;
    }

    // ISO 32000-2 Table 40: << /FunctionType 3 /Domain [d0 d1] /Functions [f …] /Bounds [k …] /Encode [u0 u1 …] >>, one copy per integer cell.
    private static void WriteStitching(PdfValueWriter values, in FunctionKey key, int function)
    {
        long first = FloorDiv(key.Start);
        long last = CeilDiv(key.End);
        values.BeginDictionary();
        values.WriteName("FunctionType"u8);
        values.WriteInteger(3);
        values.WriteName("Domain"u8);
        values.BeginArray();
        WriteUnits(values, key.Start);
        WriteUnits(values, key.End);
        values.EndArray();
        values.WriteName("Functions"u8);
        values.BeginArray();
        for (long cell = first; cell < last; cell++)
        {
            values.WriteReference(function);
        }

        values.EndArray();
        values.WriteName("Bounds"u8);
        values.BeginArray();
        for (long cell = first + 1; cell < last; cell++)
        {
            values.WriteInteger(cell);
        }

        values.EndArray();
        values.WriteName("Encode"u8);
        values.BeginArray();
        for (long cell = first; cell < last; cell++)
        {
            long origin = cell * DomainOne;
            long from = Math.Max(origin, key.Start) - origin;
            long to = Math.Min(origin + DomainOne, key.End) - origin;
            if (key.Mode == ExtendMode.Reflect && (cell & 1) != 0)
            {
                // An odd cell runs backward: the fold t - 2 floor(t / 2) is above 1 there and gives 2 - m.
                from = DomainOne - from;
                to = DomainOne - to;
            }

            WriteUnits(values, from);
            WriteUnits(values, to);
        }

        values.EndArray();
        values.EndDictionary();
    }

    private static void WriteUnits(PdfValueWriter values, long units)
    {
        if (units % DomainOne == 0)
        {
            values.WriteInteger(units / DomainOne);
        }
        else
        {
            values.WriteReal(units / (double)DomainOne, PdfRealPrecision.Fine);
        }
    }

    private static long FloorDiv(long units)
    {
        long quotient = units / DomainOne;
        return units % DomainOne < 0 ? quotient - 1 : quotient;
    }

    private static long CeilDiv(long units)
    {
        long quotient = units / DomainOne;
        return units % DomainOne > 0 ? quotient + 1 : quotient;
    }

    private static GradientExtent Unwidened(double c0, double c1, double c2, double c3, double c4, double c5)
    {
        return new GradientExtent(GradientExtentVerdict.Within, ExtendMode.Pad, 0, DomainOne, 1, c0, c1, c2, c3, c4, c5);
    }

    private static GradientExtent TooMany(double repetitions, double c0, double c1, double c2, double c3, double c4, double c5)
    {
        long count = repetitions >= long.MaxValue || double.IsNaN(repetitions) ? long.MaxValue : (long)repetitions;
        return new GradientExtent(GradientExtentVerdict.TooManyRepetitions, ExtendMode.Pad, 0, DomainOne, count, c0, c1, c2, c3, c4, c5);
    }

    private static GradientExtent EvaluateLinear(LinearGradientPaint paint, RectangleF cover)
    {
        double x0 = paint.Start.X, y0 = paint.Start.Y, x1 = paint.End.X, y1 = paint.End.Y;
        double dx = x1 - x0, dy = y1 - y0;
        double length = (dx * dx) + (dy * dy);
        Span<double> corners = stackalloc double[8];
        if (paint.Extend == ExtendMode.Pad || paint.Stops.IsSolid || !(length > 0) || !double.IsFinite(length) || !TryCorners(cover, paint.Transform, corners))
        {
            return Unwidened(x0, y0, x1, y1, 0, 0);
        }

        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        for (int i = 0; i < 8; i += 2)
        {
            double t = (((corners[i] - x0) * dx) + ((corners[i + 1] - y0) * dy)) / length;
            low = Math.Min(low, t);
            high = Math.Max(high, t);
        }

        if (!double.IsFinite(low) || !double.IsFinite(high))
        {
            return TooMany(double.PositiveInfinity, x0, y0, x1, y1, 0, 0);
        }

        double n0 = Math.Floor(low);
        double n1 = Math.Max(Math.Ceiling(high), n0 + 1);
        double count = n1 - n0;
        if (count > MaxRepetitions || Math.Abs(n0) > MaxDomainMagnitude || Math.Abs(n1) > MaxDomainMagnitude)
        {
            return TooMany(count, x0, y0, x1, y1, 0, 0);
        }

        if (n0 == 0 && n1 == 1)
        {
            return Unwidened(x0, y0, x1, y1, 0, 0);
        }

        return new GradientExtent(
            GradientExtentVerdict.Within,
            paint.Extend,
            (long)n0 * DomainOne,
            (long)n1 * DomainOne,
            (long)count,
            x0 + (n0 * dx),
            y0 + (n0 * dy),
            x0 + (n1 * dx),
            y0 + (n1 * dy),
            0,
            0);
    }

    private static GradientExtent EvaluateRadial(RadialGradientPaint paint, RectangleF cover)
    {
        Circles circles = new(paint.FocalCenter.X, paint.FocalCenter.Y, paint.FocalRadius, paint.Center.X, paint.Center.Y, paint.Radius);
        GradientExtent unwidened = Unwidened(circles.Fx, circles.Fy, circles.R0, circles.Cx, circles.Cy, circles.R1);
        Span<double> corners = stackalloc double[8];
        if (paint.Extend == ExtendMode.Pad
            || paint.Stops.IsSolid
            || (circles.Dx == 0 && circles.Dy == 0 && circles.Dr == 0)
            || !TryCorners(cover, paint.Transform, corners))
        {
            return unwidened;
        }

        Box box = new(corners);
        ParameterRange range = circles.Dr > 0 && circles.A <= 0
            ? GrowingRange(circles, box)
            : circles.Dr < 0 && circles.A <= 0
                ? ShrinkingRange(circles, box)
                : ConeRange(circles, box);

        if (range.Empty)
        {
            return unwidened;
        }

        if (!range.Bounded)
        {
            return TooMany(double.PositiveInfinity, circles.Fx, circles.Fy, circles.R0, circles.Cx, circles.Cy, circles.R1);
        }

        double count = Math.Ceiling(range.End) - Math.Floor(range.Start);
        if (count > MaxRepetitions || Math.Abs(range.Start) > MaxDomainMagnitude || Math.Abs(range.End) > MaxDomainMagnitude)
        {
            return TooMany(count, circles.Fx, circles.Fy, circles.R0, circles.Cx, circles.Cy, circles.R1);
        }

        long start = (long)Math.Round(range.Start * DomainOne, MidpointRounding.AwayFromZero);
        long end = (long)Math.Round(range.End * DomainOne, MidpointRounding.AwayFromZero);
        if (end <= start)
        {
            end = start + DomainOne;
        }

        if (start == 0 && end == DomainOne)
        {
            return unwidened;
        }

        double s0 = start / (double)DomainOne;
        double s1 = end / (double)DomainOne;
        return new GradientExtent(
            GradientExtentVerdict.Within,
            paint.Extend,
            start,
            end,
            CeilDiv(end) - FloorDiv(start),
            circles.Fx + (s0 * circles.Dx),
            circles.Fy + (s0 * circles.Dy),
            Math.Max(0, circles.R0 + (s0 * circles.Dr)),
            circles.Fx + (s1 * circles.Dx),
            circles.Fy + (s1 * circles.Dy),
            Math.Max(0, circles.R0 + (s1 * circles.Dr)));
    }

    // Growing nested circles: every corner is inside the circle at its own parameter and every later one (spec 27 section 6.5 step 4).
    private static ParameterRange GrowingRange(in Circles circles, in Box box)
    {
        double high = double.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            if (!circles.TryParameter(box.X(i), box.Y(i), out double s))
            {
                return ParameterRange.Unbounded;
            }

            high = Math.Max(high, s);
        }

        // Points inside the focal circle have parameters below 0, down to the circle of radius 0.
        double start = 0;
        double zero = -circles.R0 / circles.Dr;
        if (circles.R0 > 0 && circles.Meets(0, box))
        {
            double low = LowestMeeting(circles, box, zero, 0);
            start = low < 0 ? Math.Max(zero, Math.Floor(low)) : 0;
        }

        double end = Math.Ceiling(high);
        if (end <= start)
        {
            end = Math.Floor(start) + 1;
        }

        return new ParameterRange(start, end);
    }

    // Shrinking nested circles: the mirror of the growing family, bounded above by the circle of radius 0.
    private static ParameterRange ShrinkingRange(in Circles circles, in Box box)
    {
        double low = double.PositiveInfinity;
        for (int i = 0; i < 4; i++)
        {
            if (!circles.TryParameter(box.X(i), box.Y(i), out double s))
            {
                return ParameterRange.Unbounded;
            }

            low = Math.Min(low, s);
        }

        double zero = -circles.R0 / circles.Dr;
        double high = HighestMeeting(circles, box, low, zero);
        double start = Math.Floor(low);
        double end = Math.Min(Math.Ceiling(high), zero);
        if (end <= start)
        {
            start = Math.Ceiling(end) - 1;
        }

        return new ParameterRange(start, end);
    }

    // Cones and cylinders: the circles that meet the bounds form a bounded range of the convex function dist(c(s), box) - r(s).
    private static ParameterRange ConeRange(in Circles circles, in Box box)
    {
        double lowValid = circles.Dr > 0 ? -circles.R0 / circles.Dr : double.NegativeInfinity;
        double highValid = circles.Dr < 0 ? -circles.R0 / circles.Dr : double.PositiveInfinity;

        // Beyond |s| = (D + r0) / (|d| - |dr|) the circle is farther from every corner than its radius.
        double far = 0;
        for (int i = 0; i < 4; i++)
        {
            far = Math.Max(far, Math.Sqrt(Square(box.X(i) - circles.Fx) + Square(box.Y(i) - circles.Fy)));
        }

        double speed = Math.Sqrt((circles.Dx * circles.Dx) + (circles.Dy * circles.Dy)) - Math.Abs(circles.Dr);
        double reach = ((far + circles.R0) / speed) + 1;
        if (!double.IsFinite(reach))
        {
            return ParameterRange.Unbounded;
        }

        double left = Math.Max(-reach, lowValid);
        double right = Math.Min(reach, highValid);
        if (!(left <= right))
        {
            return ParameterRange.None;
        }

        // A parameter whose circle meets the bounds: an end of the search interval, or the minimum of the convex excess, which a
        // golden-section search approaches; when even the minimum stays above 0, no circle meets the bounds.
        double inside = circles.Excess(left, box) <= 0 ? left : circles.Excess(right, box) <= 0 ? right : double.NaN;
        double a = left, b = right;
        double ratio = (Math.Sqrt(5) - 1) / 2;
        for (int step = 0; step < SearchSteps && double.IsNaN(inside); step++)
        {
            double m1 = b - (ratio * (b - a));
            double m2 = a + (ratio * (b - a));
            double f1 = circles.Excess(m1, box);
            double f2 = circles.Excess(m2, box);
            if (f1 <= 0)
            {
                inside = m1;
            }
            else if (f2 <= 0)
            {
                inside = m2;
            }
            else if (f1 < f2)
            {
                b = m2;
            }
            else
            {
                a = m1;
            }
        }

        if (double.IsNaN(inside))
        {
            return ParameterRange.None;
        }

        double low = circles.Excess(left, box) <= 0 ? left : Bisect(circles, box, left, inside);
        double high = circles.Excess(right, box) <= 0 ? right : Bisect(circles, box, right, inside);
        double start = double.IsFinite(lowValid) ? Math.Max(lowValid, Math.Floor(low)) : Math.Floor(low);
        double end = double.IsFinite(highValid) ? Math.Min(highValid, Math.Ceiling(high)) : Math.Ceiling(high);
        if (end <= start)
        {
            if (double.IsFinite(highValid) && start + 1 > highValid)
            {
                start = Math.Max(lowValid, end - 1);
            }
            else
            {
                end = start + 1;
            }
        }

        return new ParameterRange(start, end);
    }

    // The smallest s in [from, to] whose circle meets the bounds, for circles that grow and nest; the circle at `to` meets them. The value
    // returned lies at or below the true one, so that its floor never cuts a parameter off.
    private static double LowestMeeting(in Circles circles, in Box box, double from, double to)
    {
        if (circles.Meets(from, box))
        {
            return from;
        }

        double outside = from, meeting = to;
        for (int step = 0; step < BisectionSteps; step++)
        {
            double middle = (outside + meeting) / 2;
            if (circles.Meets(middle, box))
            {
                meeting = middle;
            }
            else
            {
                outside = middle;
            }
        }

        return outside;
    }

    // The largest s in [from, to] whose circle meets the bounds, for circles that shrink and nest; the circle at `from` meets them. The value
    // returned lies at or above the true one.
    private static double HighestMeeting(in Circles circles, in Box box, double from, double to)
    {
        if (circles.Meets(to, box))
        {
            return to;
        }

        double meeting = from, outside = to;
        for (int step = 0; step < BisectionSteps; step++)
        {
            double middle = (meeting + outside) / 2;
            if (circles.Meets(middle, box))
            {
                meeting = middle;
            }
            else
            {
                outside = middle;
            }
        }

        return outside;
    }

    // The end of the non-positive range of the convex excess between `outside` (excess above 0) and `inside` (excess 0 or below); the value
    // returned is on the outside, so the range it closes holds every parameter.
    private static double Bisect(in Circles circles, in Box box, double outside, double inside)
    {
        for (int step = 0; step < BisectionSteps; step++)
        {
            double middle = (outside + inside) / 2;
            if (circles.Excess(middle, box) <= 0)
            {
                inside = middle;
            }
            else
            {
                outside = middle;
            }
        }

        return outside;
    }

    private static double Square(double value)
    {
        return value * value;
    }

    // The corners of the bounds in paint space: (left, top), (right, top), (right, bottom), (left, bottom), mapped by the inverse of the
    // paint transform in double precision.
    private static bool TryCorners(RectangleF cover, Matrix3x2 transform, Span<double> corners)
    {
        double a = transform.M11, b = transform.M12, c = transform.M21, d = transform.M22;
        double determinant = (a * d) - (b * c);
        if (determinant == 0 || !double.IsFinite(determinant) || !Affine.TryInvert(transform, out _))
        {
            return false;
        }

        double left = cover.Left, top = cover.Top, right = cover.Right, bottom = cover.Bottom;
        Map(left, top, corners[..2]);
        Map(right, top, corners[2..4]);
        Map(right, bottom, corners[4..6]);
        Map(left, bottom, corners[6..8]);
        foreach (double value in corners)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;

        void Map(double x, double y, Span<double> point)
        {
            double px = x - transform.M31;
            double py = y - transform.M32;
            point[0] = ((px * d) - (py * c)) / determinant;
            point[1] = ((py * a) - (px * b)) / determinant;
        }
    }

    private void Report(in GradientExtent extent)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.GradientRepetitionLimitReached;
        if (reporter.IsEnabled(descriptor))
        {
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("page", PageIndex.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("repetitions", extent.Repetitions.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("limit", MaxRepetitions.ToString(CultureInfo.InvariantCulture)),
            ];

            // One report for each page keeps its arguments; further fills of the same page are folded into it (FR-DIA-042).
            string key = PageIndex.ToString(CultureInfo.InvariantCulture);
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: PageIndex), arguments, key);
        }

        reporter.ThrowIfAborted();
    }

    // A wrap of a stop function by what the stop function is built from and the domain it is stretched over.
    private readonly record struct FunctionKey(object Inner, ExtendMode Mode, long Start, long End);

    // A range of circle parameters: the domain to write, or a family without a bound, or nothing that meets the bounds.
    private readonly record struct ParameterRange(double Start, double End, bool Bounded = true, bool Empty = false)
    {
        public static ParameterRange Unbounded => new(0, 0, Bounded: false);

        public static ParameterRange None => new(0, 0, Empty: true);
    }

    // The parallelogram of the fill bounds in paint space, as four corners in order.
    private readonly ref struct Box
    {
        private readonly ReadOnlySpan<double> _corners;

        public Box(ReadOnlySpan<double> corners)
        {
            _corners = corners;
        }

        public double X(int index)
        {
            return _corners[index * 2];
        }

        public double Y(int index)
        {
            return _corners[(index * 2) + 1];
        }

        // The distance from a point to the parallelogram: 0 inside or on it.
        public double DistanceTo(double x, double y)
        {
            bool positive = false, negative = false;
            double nearest = double.PositiveInfinity;
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) & 3;
                double ex = X(j) - X(i), ey = Y(j) - Y(i);
                double px = x - X(i), py = y - Y(i);
                double cross = (ex * py) - (ey * px);
                positive |= cross > 0;
                negative |= cross < 0;
                double length = (ex * ex) + (ey * ey);
                double t = length > 0 ? Math.Clamp(((px * ex) + (py * ey)) / length, 0, 1) : 0;
                double qx = px - (t * ex), qy = py - (t * ey);
                nearest = Math.Min(nearest, Math.Sqrt((qx * qx) + (qy * qy)));
            }

            return positive && negative ? nearest : 0;
        }
    }

    // The family of circles of a radial gradient: the focal circle (f, r0) at s = 0 and the end circle (c, r1) at s = 1, in double precision.
    private readonly struct Circles
    {
        public Circles(double fx, double fy, double r0, double cx, double cy, double r1)
        {
            Fx = fx;
            Fy = fy;
            R0 = r0;
            Cx = cx;
            Cy = cy;
            R1 = r1;
            Dx = cx - fx;
            Dy = cy - fy;
            Dr = r1 - r0;
            A = (Dx * Dx) + (Dy * Dy) - (Dr * Dr);
        }

        public double Fx { get; }

        public double Fy { get; }

        public double R0 { get; }

        public double Cx { get; }

        public double Cy { get; }

        public double R1 { get; }

        public double Dx { get; }

        public double Dy { get; }

        public double Dr { get; }

        public double A { get; }

        // How far the circle at s stays from the bounds: the distance from its center minus its radius; at or below 0 the disk meets them.
        public double Excess(double s, in Box box)
        {
            return box.DistanceTo(Fx + (s * Dx), Fy + (s * Dy)) - (R0 + (s * Dr));
        }

        public bool Meets(double s, in Box box)
        {
            return R0 + (s * Dr) >= 0 && Excess(s, box) <= 0;
        }

        // The largest s with r(s) >= 0 whose circle passes through a point (the quadratic a s² - 2 b s + c = 0 solved without cancellation).
        public bool TryParameter(double x, double y, out double s)
        {
            double qx = x - Fx, qy = y - Fy;
            double b = (qx * Dx) + (qy * Dy) + (R0 * Dr);
            double c = (qx * qx) + (qy * qy) - (R0 * R0);
            if (A == 0)
            {
                s = b == 0 ? 0 : c / (2 * b);
                return b != 0 && IsValid(s);
            }

            double discriminant = (b * b) - (A * c);
            if (!(discriminant >= 0))
            {
                s = 0;
                return false;
            }

            double root = Math.Sqrt(discriminant);
            double k = b >= 0 ? b + root : b - root;
            if (k == 0)
            {
                s = 0;
                return IsValid(s);
            }

            double first = k / A, second = c / k;
            s = Math.Max(first, second);
            if (IsValid(s))
            {
                return true;
            }

            s = Math.Min(first, second);
            return IsValid(s);
        }

        private bool IsValid(double s)
        {
            return double.IsFinite(s) && R0 + (s * Dr) >= 0;
        }
    }
}
