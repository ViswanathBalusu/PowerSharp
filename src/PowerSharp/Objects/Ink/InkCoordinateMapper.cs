// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.InkML;
using PowerSharp.Primitives;

namespace PowerSharp.Objects;

/// <summary>
/// What the coordinate mapping had to assume or give up while it converted the numbers of a trace (spec 15 FR-MED-183). The flags only tell; the
/// conversion always yields a defined result.
/// </summary>
[Flags]
internal enum InkMappingIssues
{
    /// <summary>Nothing was assumed.</summary>
    None = 0,

    /// <summary>A position channel states no physical length unit and has no usable resolution, so millimetres, the default unit of X and Y in the Recommendation, were assumed.</summary>
    DefaultUnitsAssumed = 1,

    /// <summary>A <c>resolution</c> property of a position channel was degenerate (not a positive finite number) or not a length, and was ignored.</summary>
    ResolutionIgnored = 2,

    /// <summary>The canvas transform is of a kind the mapper does not evaluate, or is malformed; the values were mapped as if there were none.</summary>
    TransformIgnored = 4,

    /// <summary>The conversion can not be reversed: the canvas transform has no inverse (its matrix is singular or it depends on other channels).</summary>
    TransformNotInvertible = 8,

    /// <summary>The trace format has no channel X or no channel Y, so the trace has no positions and no points.</summary>
    PositionChannelMissing = 16,

    /// <summary>Points were dropped because X or Y was unspecified, or the converted position was not a finite number.</summary>
    PointsDropped = 32,

    /// <summary>A position outside the range of <see cref="Length.MinCoordinate"/> to <see cref="Length.MaxCoordinate"/> was moved to the nearest end of it.</summary>
    PositionsClamped = 64,

    /// <summary>The trace has a pressure channel that states no usable range (<c>max</c>), so its pressure can only be taken as already normalized.</summary>
    PressureRangeUnknown = 128,

    /// <summary>The time channel states a unit that is neither seconds nor milliseconds (and no usable resolution), so milliseconds were assumed.</summary>
    TimeUnitsAssumed = 256,
}

/// <summary>Where the scale of a position axis came from.</summary>
internal enum InkScaleSource
{
    /// <summary>A <c>resolution</c> channel property of the ink source in a length unit.</summary>
    Resolution = 0,

    /// <summary>The <c>units</c> of the channel of the trace format.</summary>
    ChannelUnits = 1,

    /// <summary>The <c>units</c> of the channel of the canvas, after a canvas transform.</summary>
    CanvasUnits = 2,

    /// <summary>Nothing usable was stated; millimetres.</summary>
    DefaultUnits = 3,
}

/// <summary>The scale of one position axis: EMU per number of the channel, negative when the channel's values grow against the direction of the axis.</summary>
/// <param name="EmuPerValue">EMU per unit of the number; the sign carries the <c>orientation</c>.</param>
/// <param name="Source">Where the scale came from.</param>
internal readonly record struct InkAxisScale(double EmuPerValue, InkScaleSource Source);

/// <summary>
/// How the pressure channel F normalizes: the raw value is kept as the device reported it (<see cref="InkPoint.Pressure"/>), and the renderer's
/// width rule of spec 15 section 6.11 step 4 needs it as a ratio of 0 to 1.
/// </summary>
/// <param name="Minimum">The lowest raw value (<c>min</c> of the channel, 0 when it states none).</param>
/// <param name="Maximum">The highest raw value (<c>max</c> of the channel); not greater than <paramref name="Minimum"/> when the channel states none.</param>
/// <param name="IsInverted"><see langword="true"/> when the channel's <c>orientation</c> is <c>-ve</c>, so that lower values are harder pressure.</param>
internal readonly record struct InkPressureScale(double Minimum, double Maximum, bool IsInverted)
{
    /// <summary>Gets a value telling whether the range is known: a finite <see cref="Maximum"/> above <see cref="Minimum"/>.</summary>
    public bool IsKnown => double.IsFinite(Minimum) && double.IsFinite(Maximum) && Maximum > Minimum;

    /// <summary>Normalizes a raw pressure to the range 0 to 1.</summary>
    /// <param name="raw">The raw pressure.</param>
    /// <returns>(raw - minimum) / (maximum - minimum), clamped to 0 to 1; when the range is not known, the raw value clamped to 0 to 1 (it is then taken as already normalized). A raw value that is not a number gives 0.5, half pressure, which leaves the width of the brush unchanged.</returns>
    public double Normalize(double raw)
    {
        if (double.IsNaN(raw))
        {
            return 0.5;
        }

        double value = IsKnown ? (raw - Minimum) / (Maximum - Minimum) : raw;
        value = Math.Clamp(value, 0.0, 1.0);
        return IsInverted ? 1.0 - value : value;
    }
}

/// <summary>The points of one trace after the coordinate mapping (<see cref="InkCoordinateMapper.Map"/>).</summary>
internal sealed class InkMappedTrace
{
    internal InkMappedTrace(InkTraceData data, InkPoint[] points, int droppedPoints, InkMappingIssues issues)
    {
        Data = data;
        Points = points;
        DroppedPoints = droppedPoints;
        Issues = issues;
    }

    /// <summary>Gets the decoded numbers the points were made from.</summary>
    public InkTraceData Data { get; }

    /// <summary>Gets the points in document order, in content-part local coordinates (EMU).</summary>
    public IReadOnlyList<InkPoint> Points { get; }

    /// <summary>Gets the number of points of the data that were dropped (<see cref="InkMappingIssues.PointsDropped"/>).</summary>
    public int DroppedPoints { get; }

    /// <summary>Gets what was assumed or given up for this trace, the issues of its mapper included.</summary>
    public InkMappingIssues Issues { get; }
}

/// <summary>The box of the points of ink in content-part local coordinates. The width of the pen is not in it: strokes reach half a pen beyond it (spec 15 section 6.11 step 2).</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The distance between the leftmost and the rightmost point, not negative.</param>
/// <param name="Height">The distance between the highest and the lowest point, not negative.</param>
internal readonly record struct InkBounds(Length Left, Length Top, Length Width, Length Height)
{
    /// <summary>Computes the box of points.</summary>
    /// <param name="traces">The points of each trace.</param>
    /// <returns>The box, or <see langword="null"/> when there is no point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> is <see langword="null"/>.</exception>
    public static InkBounds? Compute(IEnumerable<IReadOnlyList<InkPoint>> traces)
    {
        ArgumentNullException.ThrowIfNull(traces);
        long minX = long.MaxValue;
        long minY = long.MaxValue;
        long maxX = long.MinValue;
        long maxY = long.MinValue;
        bool any = false;
        foreach (IReadOnlyList<InkPoint> trace in traces)
        {
            if (trace is null)
            {
                continue;
            }

            for (int i = 0; i < trace.Count; i++)
            {
                InkPoint point = trace[i];
                any = true;
                minX = Math.Min(minX, point.X.Emu);
                maxX = Math.Max(maxX, point.X.Emu);
                minY = Math.Min(minY, point.Y.Emu);
                maxY = Math.Max(maxY, point.Y.Emu);
            }
        }

        return any ? new InkBounds(new Length(minX), new Length(minY), new Length(maxX - minX), new Length(maxY - minY)) : null;
    }

    /// <summary>Computes the box of the points of the traces of an ink shape.</summary>
    /// <param name="traces">The traces.</param>
    /// <returns>The box, or <see langword="null"/> when there is no point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> is <see langword="null"/>.</exception>
    public static InkBounds? Compute(IEnumerable<InkTrace> traces)
    {
        ArgumentNullException.ThrowIfNull(traces);
        var lists = new List<IReadOnlyList<InkPoint>>();
        foreach (InkTrace trace in traces)
        {
            lists.Add(trace.Points);
        }

        return Compute(lists);
    }
}

/// <summary>What <see cref="InkFrameMapping"/> needs to know of ink besides the box of its points.</summary>
/// <param name="StepX">What one whole number of channel X is worth in EMU; 0 when the numbers have no smallest step.</param>
/// <param name="StepY">What one whole number of channel Y is worth in EMU.</param>
/// <param name="SmallestBrushWidth">The smallest width (not height) among the brushes that draw a trace.</param>
internal readonly record struct InkFrameRule(double StepX, double StepY, Length SmallestBrushWidth)
{
    /// <summary>The step of the layout that PowerPoint writes: 1,000 whole numbers per centimetre.</summary>
    public const double PowerPointStep = 360.0;

    /// <summary>Gets a value telling whether both channels have the step of PowerPoint's layout.</summary>
    public bool HasPowerPointSteps => Math.Abs(StepX - PowerPointStep) < 1e-6 && Math.Abs(StepY - PowerPointStep) < 1e-6;

    /// <summary>Gets the rule of traces.</summary>
    /// <param name="traces">The traces.</param>
    /// <param name="stepX">The step of channel X.</param>
    /// <param name="stepY">The step of channel Y.</param>
    /// <returns>The rule; the width is 0 when there is no trace.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> is <see langword="null"/>.</exception>
    public static InkFrameRule For(IEnumerable<InkTrace> traces, double stepX = PowerPointStep, double stepY = PowerPointStep)
    {
        ArgumentNullException.ThrowIfNull(traces);
        long smallest = long.MaxValue;
        foreach (InkTrace trace in traces)
        {
            smallest = Math.Min(smallest, trace.Brush.Width.Emu);
        }

        return new InkFrameRule(stepX, stepY, new Length(smallest == long.MaxValue ? 0 : smallest));
    }
}

/// <summary>
/// The scale and translation that map the points of ink (<see cref="InkBounds"/>) onto the frame of its content part (spec 15 section 6.11 step 2, invariant 6
/// of section 3.3): the traces keep their local coordinates and only this mapping changes when the frame is moved or resized. The pen is never scaled.
/// </summary>
/// <remarks>
/// <para>The rule is the one of PowerPoint 16.0 (build 20625), measured on exported slides to within one pixel of 2,000 EMU:</para>
/// <list type="bullet">
/// <item>The leftmost and the highest point lie on the left and the top edge of the frame.</item>
/// <item>The box counts whole numbers of the channels with both ends, so it is one step larger than the distance between its points, and the scale of an axis is the
/// extent of the frame divided by that size. A line without extent on an axis lies on the left or top edge, however large the frame is there.</item>
/// <item>Nothing is scaled when the frame differs from that size by at most the smallest brush width on both axes, so a frame around the points and one around the strokes
/// show the same. This holds only for numbers of 1/1000 cm. Nothing is scaled either when an extent of the frame is 0.</item>
/// <item>Where nothing is scaled the ink, not the frame, is what a rotation turns: <see cref="Width"/> and <see cref="Height"/> give the size whose center it turns around.</item>
/// </list>
/// </remarks>
/// <param name="OriginX">The local X, in EMU, that maps to the left edge of the frame.</param>
/// <param name="OriginY">The local Y, in EMU, that maps to the top edge of the frame.</param>
/// <param name="ScaleX">The horizontal scale; 1 when the points have no extent on the axis.</param>
/// <param name="ScaleY">The vertical scale; 1 when the points have no extent on the axis.</param>
/// <param name="Width">The width, in EMU, of the frame that the ink fills: that of the content part, or that of the ink when it is not scaled.</param>
/// <param name="Height">The height, in EMU, of the frame that the ink fills.</param>
internal readonly record struct InkFrameMapping(double OriginX, double OriginY, double ScaleX, double ScaleY, double Width, double Height)
{
    /// <summary>Creates the mapping of a box onto a frame.</summary>
    /// <param name="bounds">The box of the points.</param>
    /// <param name="frameWidth">The width of the frame (the extent of the content part); the ink is not scaled when it is not positive.</param>
    /// <param name="frameHeight">The height of the frame, with the same rule.</param>
    /// <param name="rule">The steps and the brush width of the ink.</param>
    /// <returns>The mapping.</returns>
    public static InkFrameMapping Create(InkBounds bounds, Length frameWidth, Length frameHeight, InkFrameRule rule)
    {
        double width = bounds.Width.Emu + rule.StepX;
        double height = bounds.Height.Emu + rule.StepY;
        double tolerance = rule.SmallestBrushWidth.Emu;
        if (frameWidth.Emu <= 0
            || frameHeight.Emu <= 0
            || (rule.HasPowerPointSteps && Math.Abs(frameWidth.Emu - width) <= tolerance && Math.Abs(frameHeight.Emu - height) <= tolerance))
        {
            return new InkFrameMapping(bounds.Left.Emu, bounds.Top.Emu, 1.0, 1.0, width, height);
        }

        return new InkFrameMapping(
            bounds.Left.Emu,
            bounds.Top.Emu,
            bounds.Width.Emu > 0 ? frameWidth.Emu / width : 1.0,
            bounds.Height.Emu > 0 ? frameHeight.Emu / height : 1.0,
            frameWidth.Emu,
            frameHeight.Emu);
    }
    /// <summary>Maps a local position onto the frame.</summary>
    /// <param name="x">The local X.</param>
    /// <param name="y">The local Y.</param>
    /// <returns>The position in EMU from the top left corner of the frame.</returns>
    public (double X, double Y) ToFrame(Length x, Length y)
    {
        return ((x.Emu - OriginX) * ScaleX, (y.Emu - OriginY) * ScaleY);
    }

    /// <summary>Maps a position of the frame back to local coordinates.</summary>
    /// <param name="frameX">The position in EMU from the left edge of the frame.</param>
    /// <param name="frameY">The position in EMU from the top edge of the frame.</param>
    /// <param name="x">The local X, rounded to the nearest EMU.</param>
    /// <param name="y">The local Y.</param>
    /// <returns><see langword="false"/> when a scale is 0 (the frame has no extent on that axis) or the result is not a coordinate; the outputs are then zero.</returns>
    public bool TryToLocal(double frameX, double frameY, out Length x, out Length y)
    {
        x = Length.Zero;
        y = Length.Zero;
        if (ScaleX <= 0.0 || ScaleY <= 0.0)
        {
            return false;
        }

        double lx = (frameX / ScaleX) + OriginX;
        double ly = (frameY / ScaleY) + OriginY;
        if (!IsCoordinate(lx) || !IsCoordinate(ly))
        {
            return false;
        }

        x = new Length((long)Math.Round(lx, MidpointRounding.AwayFromZero));
        y = new Length((long)Math.Round(ly, MidpointRounding.AwayFromZero));
        return true;
    }

    private static bool IsCoordinate(double value)
    {
        return double.IsFinite(value) && value >= Length.MinCoordinate.Emu && value <= Length.MaxCoordinate.Emu;
    }
}

/// <summary>
/// Converts the decoded numbers of InkML traces to ink points, and back (spec 15 FR-MED-183, section 6.11 steps 1 and 2; W3C InkML sections 3.1.2, 3.2.2,
/// 4.2.7, 5.2 and 6.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> Each regular X and Y number becomes a length in EMU (<see cref="InkPoint.X"/> and <see cref="InkPoint.Y"/>, the content-part local
/// coordinates; the points are not shifted or scaled again, see <see cref="InkBounds"/> and <see cref="InkFrameMapping"/> for the box and the frame).
/// How many EMU a number is worth comes, in order of precedence, from: the <c>resolution</c> property of the channel in the ink source, when it is a
/// positive finite number in <c>1/U</c> (a number of device steps per <c>U</c>; one step is 1/value <c>U</c>) or in <c>U</c> (the length of one step),
/// <c>U</c> being one of <c>m</c>, <c>cm</c>, <c>mm</c>, <c>in</c>, <c>pt</c>, <c>pc</c> or Microsoft's <c>himetric</c> (0.01 mm); else the <c>units</c> of the channel when it is such a length unit
/// (the numbers are then in that unit); else millimetres, the default unit of X and Y in the Recommendation, which is reported as
/// <see cref="InkMappingIssues.DefaultUnitsAssumed"/>. A resolution that is zero, negative, not a number or not a length (<c>1/dev</c>) is reported as
/// <see cref="InkMappingIssues.ResolutionIgnored"/> and skipped, so a document that states <c>resolution 0</c> for pressure, as Office does, is not harmed. A
/// channel of <c>orientation</c> <c>-ve</c> grows against the axis, so its numbers are negated. A pica is 12 points (the Recommendation's table says 22,
/// which is a misprint; the brush mapper agrees).
/// </para>
/// <para>
/// <b>Canvas transform.</b> The transform of the context acts first, on the numbers as written (the Recommendation defines it on the coordinates of the
/// trace format): the forward <c>mapping</c> of identity, affine and product kinds, with their <c>bind</c> elements, and <c>mappingRef</c>. The result is in
/// canvas coordinates, whose scale is the <c>units</c> and <c>orientation</c> of the canvas channel when that is a length unit; a canvas without one (the
/// default canvas is in <c>em</c>) says nothing about size, and the scale of the trace format is then applied to the result, so an identity transform changes
/// nothing. Without a transform the canvas is not consulted (its channels describe the transform's output only). A transform of any other kind (table,
/// MathML, unknown, unresolved or malformed), or one that makes X or Y depend on a channel other than X and Y, is not evaluated and is reported as
/// <see cref="InkMappingIssues.TransformIgnored"/>. Tables and MathML are open; chapter 15 does not require them.
/// </para>
/// <para>
/// <b>Inverse</b> (for the InkML writer, T15.12.06). <see cref="TryUnmap"/> turns a position back into the numbers of the trace format, using the explicit
/// second <c>mapping</c> of the transform when there is one and otherwise inverting the forward affine matrix (the <c>invertible</c> attribute is not required,
/// since a full-rank matrix inverts exactly). When the forward mapping is absent but the inverse is given, the forward mapping is its inverse. A singular
/// matrix has no inverse: <see cref="CanUnmap"/> is <see langword="false"/> and <see cref="InkMappingIssues.TransformNotInvertible"/> is set; the forward
/// direction is unaffected. <see cref="Quantize"/> rounds and clamps a number for its channel (integer channels hold whole numbers within <c>min</c> and
/// <c>max</c>). The unit of the numbers, once written, is that of the trace format, so a writer that keeps the context writes the same scale it read.
/// </para>
/// <para>
/// <b>Pressure and time.</b> Pressure (channel F) is kept as the device reported it: a negative value is 0, a missing one (no channel, or <c>?</c>) is
/// <see langword="null"/>; <see cref="Pressure"/> normalizes it. Time (channel T) is the offset from the first specified T of the trace, in the channel's
/// seconds or milliseconds (a resolution of <c>1/s</c>, <c>1/ms</c>, <c>s</c> or <c>ms</c> scales it; <c>dev</c> and anything else is milliseconds).
/// </para>
/// <para>
/// <b>Defined results.</b> A point whose X or Y is unspecified, or whose converted position is not finite, is dropped; a position beyond the coordinate range
/// is clamped. A trace format without X or Y yields no points. The Microsoft 365 layout of the existing fixtures (X, Y, F in the ink source, integer cm
/// channels with a resolution of 1000 per cm, F without a length) converts exactly as above; no Microsoft 365 file is in the repository, so the confirmation
/// of open question 6 of chapter 15 against such files is still open.
/// </para>
/// </remarks>
internal sealed class InkCoordinateMapper
{
    private const double EmuPerMillimetre = 36_000.0;
    private const int MaxMappingDepth = 16;
    private const double SingularRelativeTolerance = 1e-12;
    private const string ChannelX = "X";
    private const string ChannelY = "Y";
    private const string ChannelF = "F";
    private const string ChannelT = "T";

    private readonly InkTraceFormat _format;
    private readonly InkAxisScale _scaleX;
    private readonly InkAxisScale _scaleY;
    private readonly Affine2? _forward;
    private readonly Affine2? _inverse;
    private readonly InkPressureScale _pressure;
    private readonly double _millisecondsPerValue;
    private readonly InkMappingIssues _issues;

    private InkCoordinateMapper(
        InkTraceFormat format,
        InkAxisScale scaleX,
        InkAxisScale scaleY,
        Affine2? forward,
        Affine2? inverse,
        InkPressureScale pressure,
        double millisecondsPerValue,
        InkMappingIssues issues)
    {
        _format = format;
        _scaleX = scaleX;
        _scaleY = scaleY;
        _forward = forward;
        _inverse = inverse;
        _pressure = pressure;
        _millisecondsPerValue = millisecondsPerValue;
        _issues = issues;
    }

    /// <summary>Gets what was assumed or given up in setting up the conversion (the units, resolutions and canvas transform).</summary>
    public InkMappingIssues Issues => _issues;

    /// <summary>Gets the scale of the X axis.</summary>
    public InkAxisScale ScaleX => _scaleX;

    /// <summary>Gets the scale of the Y axis.</summary>
    public InkAxisScale ScaleY => _scaleY;

    /// <summary>
    /// Gets what one whole number of the channels X and Y is worth in EMU, for <see cref="InkFrameRule"/>; 0 for an axis of decimal numbers without a resolution, which has no
    /// smallest step. With a canvas transform, whose effect on the frame was not measured, the step of PowerPoint's layout is assumed.
    /// </summary>
    public (double X, double Y) Steps => HasCanvasTransform
        ? (InkFrameRule.PowerPointStep, InkFrameRule.PowerPointStep)
        : (StepOf(ChannelX, _scaleX), StepOf(ChannelY, _scaleY));

    /// <summary>Gets a value telling whether a canvas transform of the context is evaluated; <see langword="false"/> when there is none or it is ignored.</summary>
    public bool HasCanvasTransform => _forward is not null;

    /// <summary>Gets a value telling whether <see cref="TryUnmap"/> can work: the trace format has X and Y and the transform, if any, has an inverse.</summary>
    public bool CanUnmap => (_issues & InkMappingIssues.PositionChannelMissing) == 0 && (_forward is null || _inverse is not null);

    /// <summary>Gets how the pressure channel normalizes.</summary>
    public InkPressureScale Pressure => _pressure;

    /// <summary>Gets the number of milliseconds that one number of the time channel is worth.</summary>
    public double MillisecondsPerValue => _millisecondsPerValue;

    /// <summary>Creates the mapper of a context of a document.</summary>
    /// <param name="context">The context, as <see cref="InkMLReader"/> resolved it.</param>
    /// <param name="document">The document, which resolves <c>mappingRef</c> of the canvas transform, or <see langword="null"/> (a reference is then not resolved).</param>
    /// <returns>The mapper.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public static InkCoordinateMapper Create(InkContext context, InkDocument? document = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Create(context.EffectiveTraceFormat, context.EffectiveInkSource, context.EffectiveCanvas, context.EffectiveCanvasTransform, document);
    }

    /// <summary>Creates the mapper of a trace format and the definitions around it.</summary>
    /// <param name="format">The trace format of the traces.</param>
    /// <param name="inkSource">The ink source whose channel properties give the resolutions, or <see langword="null"/>.</param>
    /// <param name="canvas">The canvas the transform maps to, or <see langword="null"/> for the default canvas.</param>
    /// <param name="canvasTransform">The canvas transform, or <see langword="null"/> for none (the identity).</param>
    /// <param name="document">The document, which resolves <c>mappingRef</c>, or <see langword="null"/>.</param>
    /// <returns>The mapper.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    public static InkCoordinateMapper Create(
        InkTraceFormat format,
        InkSource? inkSource,
        InkCanvas? canvas,
        InkCanvasTransform? canvasTransform,
        InkDocument? document = null)
    {
        ArgumentNullException.ThrowIfNull(format);
        InkMappingIssues issues = InkMappingIssues.None;
        InkChannel? channelX = format.FindChannel(ChannelX);
        InkChannel? channelY = format.FindChannel(ChannelY);
        if (channelX is null || channelY is null)
        {
            issues |= InkMappingIssues.PositionChannelMissing;
        }

        // The scale of the numbers as the trace format has them; it is what is used without a transform and when the canvas states no length unit.
        InkMappingIssues sourceIssuesX = InkMappingIssues.None;
        InkMappingIssues sourceIssuesY = InkMappingIssues.None;
        InkAxisScale sourceX = ScaleOfChannel(channelX, ChannelX, inkSource, ref sourceIssuesX);
        InkAxisScale sourceY = ScaleOfChannel(channelY, ChannelY, inkSource, ref sourceIssuesY);

        Affine2? forward = null;
        Affine2? inverse = null;
        if (canvasTransform is not null && canvasTransform.Mappings.Count > 0)
        {
            string[] traceNames = ChannelNames(format);
            string[] canvasNames = ChannelNames((canvas ?? InkCanvas.Default).EffectiveTraceFormat);
            Affine2? compiledForward = CompileMapping(canvasTransform.Mappings[0], traceNames, canvasNames, document);
            Affine2? compiledInverse = canvasTransform.Mappings.Count > 1 ? CompileMapping(canvasTransform.Mappings[1], canvasNames, traceNames, document) : null;
            forward = compiledForward ?? compiledInverse?.Inverted();
            inverse = compiledInverse ?? compiledForward?.Inverted();
            if (forward is null)
            {
                issues |= InkMappingIssues.TransformIgnored;
            }
            else if (inverse is null)
            {
                issues |= InkMappingIssues.TransformNotInvertible;
            }
        }

        InkAxisScale scaleX = sourceX;
        InkAxisScale scaleY = sourceY;
        InkMappingIssues usedX = sourceIssuesX;
        InkMappingIssues usedY = sourceIssuesY;
        if (forward is not null)
        {
            InkCanvas effectiveCanvas = canvas ?? InkCanvas.Default;
            InkChannel? canvasX = effectiveCanvas.EffectiveTraceFormat.FindChannel(ChannelX);
            InkChannel? canvasY = effectiveCanvas.EffectiveTraceFormat.FindChannel(ChannelY);
            if (TryEmuPerUnit(canvasX?.Units, out double emuX))
            {
                scaleX = new InkAxisScale(Signed(emuX, canvasX!.Orientation), InkScaleSource.CanvasUnits);
                usedX = InkMappingIssues.None;
            }

            if (TryEmuPerUnit(canvasY?.Units, out double emuY))
            {
                scaleY = new InkAxisScale(Signed(emuY, canvasY!.Orientation), InkScaleSource.CanvasUnits);
                usedY = InkMappingIssues.None;
            }
        }

        issues |= usedX | usedY;

        InkPressureScale pressure = default;
        InkChannel? channelF = format.FindChannel(ChannelF);
        if (channelF is not null)
        {
            pressure = new InkPressureScale(channelF.Min ?? 0.0, channelF.Max ?? double.NaN, channelF.Orientation == InkChannelOrientation.Negative);
            if (!pressure.IsKnown)
            {
                issues |= InkMappingIssues.PressureRangeUnknown;
            }
        }

        double millisecondsPerValue = 1.0;
        InkChannel? channelT = format.FindChannel(ChannelT);
        if (channelT is not null)
        {
            millisecondsPerValue = MillisecondsOfChannel(channelT, inkSource, ref issues);
        }

        return new InkCoordinateMapper(format, scaleX, scaleY, forward, inverse, pressure, millisecondsPerValue, issues);
    }

    /// <summary>Maps the traces of a document, building one mapper for each context.</summary>
    /// <param name="traces">The decoded traces, as <see cref="TraceDataDecoder.DecodeAll"/> returns them.</param>
    /// <param name="document">The document, which resolves <c>mappingRef</c>, or <see langword="null"/>.</param>
    /// <returns>One mapped trace for each trace, in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="traces"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<InkMappedTrace> MapAll(IReadOnlyList<InkTraceData> traces, InkDocument? document = null)
    {
        ArgumentNullException.ThrowIfNull(traces);
        var mappers = new Dictionary<InkContext, InkCoordinateMapper>();
        var result = new List<InkMappedTrace>(traces.Count);
        foreach (InkTraceData data in traces)
        {
            InkContext context = data.Trace?.Context ?? InkContext.Default;
            if (!mappers.TryGetValue(context, out InkCoordinateMapper? mapper))
            {
                mapper = Create(context, document);
                mappers.Add(context, mapper);
            }

            result.Add(mapper.Map(data));
        }

        return result;
    }

    /// <summary>Converts the numbers of a trace to ink points.</summary>
    /// <param name="data">The decoded numbers; their trace format must be the one of this mapper (channels are found by name).</param>
    /// <returns>The points that could be made, in document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public InkMappedTrace Map(InkTraceData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        int x = data.IndexOf(ChannelX);
        int y = data.IndexOf(ChannelY);
        if (x < 0 || y < 0)
        {
            return new InkMappedTrace(data, [], data.PointCount, _issues | InkMappingIssues.PositionChannelMissing);
        }

        int pressureChannel = data.IndexOf(ChannelF);
        int timeChannel = data.IndexOf(ChannelT);
        double timeOrigin = double.NaN;
        if (timeChannel >= 0)
        {
            for (int i = 0; i < data.PointCount; i++)
            {
                double t = data[i, timeChannel];
                if (!double.IsNaN(t))
                {
                    timeOrigin = t;
                    break;
                }
            }
        }

        InkMappingIssues issues = _issues;
        var points = new InkPoint[data.PointCount];
        int count = 0;
        int dropped = 0;
        for (int i = 0; i < data.PointCount; i++)
        {
            ReadOnlySpan<double> row = data.GetPoint(i);
            double rawX = row[x];
            double rawY = row[y];
            if (double.IsNaN(rawX) || double.IsNaN(rawY))
            {
                dropped++;
                continue;
            }

            double canvasX = rawX;
            double canvasY = rawY;
            if (_forward is Affine2 forward)
            {
                (canvasX, canvasY) = forward.Apply(rawX, rawY);
            }

            double emuX = canvasX * _scaleX.EmuPerValue;
            double emuY = canvasY * _scaleY.EmuPerValue;
            if (!double.IsFinite(emuX) || !double.IsFinite(emuY))
            {
                dropped++;
                continue;
            }

            bool clamped = false;
            long lx = ToCoordinate(emuX, ref clamped);
            long ly = ToCoordinate(emuY, ref clamped);
            if (clamped)
            {
                issues |= InkMappingIssues.PositionsClamped;
            }

            float? pressure = pressureChannel >= 0 ? ToPressure(row[pressureChannel]) : null;
            TimeSpan? time = timeChannel >= 0 ? ToTime(row[timeChannel], timeOrigin) : null;
            points[count++] = new InkPoint(new Length(lx), new Length(ly), pressure, time);
        }

        if (dropped > 0)
        {
            issues |= InkMappingIssues.PointsDropped;
        }

        if (count < points.Length)
        {
            Array.Resize(ref points, count);
        }

        return new InkMappedTrace(data, points, dropped, issues);
    }

    private double StepOf(string channel, InkAxisScale scale)
    {
        return scale.Source == InkScaleSource.Resolution || _format.FindChannel(channel) is { Type: InkChannelType.Integer } ? Math.Abs(scale.EmuPerValue) : 0.0;
    }

    /// <summary>Converts a position back to the numbers of the trace format (the inverse of <see cref="Map"/>, for the InkML writer).</summary>
    /// <param name="x">The local X.</param>
    /// <param name="y">The local Y.</param>
    /// <param name="valueX">The number of channel X, not rounded (see <see cref="Quantize"/>).</param>
    /// <param name="valueY">The number of channel Y.</param>
    /// <returns><see langword="false"/> when <see cref="CanUnmap"/> is <see langword="false"/> or the result is not finite; the outputs are then NaN.</returns>
    public bool TryUnmap(Length x, Length y, out double valueX, out double valueY)
    {
        valueX = double.NaN;
        valueY = double.NaN;
        if (!CanUnmap)
        {
            return false;
        }

        double canvasX = x.Emu / _scaleX.EmuPerValue;
        double canvasY = y.Emu / _scaleY.EmuPerValue;
        double rawX = canvasX;
        double rawY = canvasY;
        if (_inverse is Affine2 inverse)
        {
            (rawX, rawY) = inverse.Apply(canvasX, canvasY);
        }

        if (!double.IsFinite(rawX) || !double.IsFinite(rawY))
        {
            return false;
        }

        valueX = rawX;
        valueY = rawY;
        return true;
    }

    /// <summary>Converts the time of a point back to a number of the time channel (relative to the start of the trace, which the writer places at the time origin it chooses).</summary>
    /// <param name="time">The time of the point.</param>
    /// <returns>The number of the time channel, not rounded; NaN when it is not finite.</returns>
    public double UnmapTime(TimeSpan time)
    {
        double value = time.TotalMilliseconds / _millisecondsPerValue;
        return double.IsFinite(value) ? value : double.NaN;
    }

    /// <summary>Makes a number fit its channel: an integer channel holds a whole number (rounded to the nearest, ties away from zero), and a channel with <c>min</c> or <c>max</c> holds a number in that range.</summary>
    /// <param name="channelName">The channel name.</param>
    /// <param name="value">The number.</param>
    /// <returns>The number that can be written to the channel; NaN when <paramref name="value"/> is not finite or the trace format has no such channel.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="channelName"/> is <see langword="null"/>.</exception>
    public double Quantize(string channelName, double value)
    {
        ArgumentNullException.ThrowIfNull(channelName);
        InkChannel? channel = _format.FindChannel(channelName);
        if (channel is null || !double.IsFinite(value))
        {
            return double.NaN;
        }

        if (channel.Type == InkChannelType.Integer)
        {
            value = Math.Round(value, MidpointRounding.AwayFromZero);
        }

        if (channel.Min is double min && value < min)
        {
            value = channel.Type == InkChannelType.Integer ? Math.Ceiling(min) : min;
        }

        if (channel.Max is double max && value > max)
        {
            value = channel.Type == InkChannelType.Integer ? Math.Floor(max) : max;
        }

        return value;
    }

    // ---- units

    // EMU in one unit of a length in the sense of InkML section 6.4; em, ex, dev, % and anything else are no physical length.
    private static bool TryEmuPerUnit(string? units, out double emuPerUnit)
    {
        emuPerUnit = 0.0;
        return units is not null && BrushPropertyMapper.TryEmuPerUnit(units.Trim(), out emuPerUnit);
    }

    private static double Signed(double emuPerValue, InkChannelOrientation orientation)
    {
        return orientation == InkChannelOrientation.Negative ? -emuPerValue : emuPerValue;
    }

    // The EMU of one number of a position channel, from its resolution, else its units, else millimetres.
    private static InkAxisScale ScaleOfChannel(InkChannel? channel, string name, InkSource? inkSource, ref InkMappingIssues issues)
    {
        InkChannelOrientation orientation = channel?.Orientation ?? InkChannelOrientation.Positive;
        InkChannelProperty? resolution = inkSource?.FindChannelProperty(name, "resolution");
        if (resolution is not null)
        {
            if (TryEmuPerResolution(resolution, out double emuPerStep))
            {
                return new InkAxisScale(Signed(emuPerStep, orientation), InkScaleSource.Resolution);
            }

            issues |= InkMappingIssues.ResolutionIgnored;
        }

        if (TryEmuPerUnit(channel?.Units, out double emuPerUnit))
        {
            return new InkAxisScale(Signed(emuPerUnit, orientation), InkScaleSource.ChannelUnits);
        }

        issues |= InkMappingIssues.DefaultUnitsAssumed;
        return new InkAxisScale(Signed(EmuPerMillimetre, orientation), InkScaleSource.DefaultUnits);
    }

    // A resolution of N steps per unit U ("1/U") makes one step 1/N U; a resolution in a length unit U is the length of one step.
    private static bool TryEmuPerResolution(InkChannelProperty resolution, out double emuPerStep)
    {
        emuPerStep = 0.0;
        if (resolution.NumericValue is not double value || !double.IsFinite(value) || value <= 0.0 || resolution.Units is null)
        {
            return false;
        }

        string units = resolution.Units.Replace(" ", string.Empty, StringComparison.Ordinal);
        double emu;
        if (units.StartsWith("1/", StringComparison.Ordinal))
        {
            if (!TryEmuPerUnit(units[2..], out double emuPerUnit))
            {
                return false;
            }

            emu = emuPerUnit / value;
        }
        else
        {
            if (!TryEmuPerUnit(units, out double emuPerUnit))
            {
                return false;
            }

            emu = emuPerUnit * value;
        }

        if (!double.IsFinite(emu) || emu <= 0.0)
        {
            return false;
        }

        emuPerStep = emu;
        return true;
    }

    // Milliseconds per number of the time channel: the resolution in time units, else the channel's units (s or ms), else milliseconds.
    private static double MillisecondsOfChannel(InkChannel channel, InkSource? inkSource, ref InkMappingIssues issues)
    {
        InkChannelProperty? resolution = inkSource?.FindChannelProperty(ChannelT, "resolution");
        if (resolution is { NumericValue: double value, Units: string units } && double.IsFinite(value) && value > 0.0)
        {
            string compact = units.Replace(" ", string.Empty, StringComparison.Ordinal);
            double ms;
            switch (compact)
            {
                case "1/s":
                    ms = 1000.0 / value;
                    break;
                case "1/ms":
                    ms = 1.0 / value;
                    break;
                case "s":
                    ms = 1000.0 * value;
                    break;
                case "ms":
                    ms = value;
                    break;
                default:
                    ms = 0.0;
                    break;
            }

            if (double.IsFinite(ms) && ms > 0.0)
            {
                return ms;
            }
        }

        switch (channel.Units?.Trim())
        {
            case "s":
                return 1000.0;
            case "ms":
            case null:
                return 1.0;
            default:
                issues |= InkMappingIssues.TimeUnitsAssumed;
                return 1.0;
        }
    }

    // ---- values of a point

    private static long ToCoordinate(double emu, ref bool clamped)
    {
        double rounded = Math.Round(emu, MidpointRounding.AwayFromZero);
        if (rounded < Length.MinCoordinate.Emu)
        {
            clamped = true;
            return Length.MinCoordinate.Emu;
        }

        if (rounded > Length.MaxCoordinate.Emu)
        {
            clamped = true;
            return Length.MaxCoordinate.Emu;
        }

        return (long)rounded;
    }

    private static float? ToPressure(double raw)
    {
        if (double.IsNaN(raw))
        {
            return null;
        }

        if (raw <= 0.0)
        {
            return 0f;
        }

        return raw > float.MaxValue ? null : (float)raw;
    }

    private TimeSpan? ToTime(double raw, double origin)
    {
        if (double.IsNaN(raw) || double.IsNaN(origin))
        {
            return null;
        }

        double ticks = Math.Round((raw - origin) * _millisecondsPerValue * TimeSpan.TicksPerMillisecond, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(ticks) || Math.Abs(ticks) >= 9.0e18)
        {
            return null;
        }

        return TimeSpan.FromTicks((long)ticks);
    }

    // ---- canvas transform

    private static string[] ChannelNames(InkTraceFormat format)
    {
        IReadOnlyList<InkChannel> channels = InkTraceDataLayout.Create(format).Channels;
        string[] names = new string[channels.Count];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = channels[i].Name;
        }

        return names;
    }

    // Compiles a mapping from the channels named sourceNames to those named targetNames into the 2D affine map of X and Y; null when it is not one.
    private static Affine2? CompileMapping(InkMapping mapping, string[] sourceNames, string[] targetNames, InkDocument? document)
    {
        var rows = new RowSet();
        if (!Compile(mapping, sourceNames, targetNames, document, 0, rows))
        {
            return null;
        }

        return rows.ToAffine();
    }

    private static bool Compile(InkMapping mapping, string[] sourceNames, string[] targetNames, InkDocument? document, int depth, RowSet rows)
    {
        if (depth > MaxMappingDepth)
        {
            return false;
        }

        if (mapping.Type == InkMappingType.Unknown && mapping.MappingRef is not null)
        {
            string id = mapping.MappingRef.StartsWith('#') ? mapping.MappingRef[1..] : mapping.MappingRef;
            InkMapping? referenced = document?.Find<InkMapping>(id);
            return referenced is not null && !ReferenceEquals(referenced, mapping) && Compile(referenced, sourceNames, targetNames, document, depth + 1, rows);
        }

        switch (mapping.Type)
        {
            case InkMappingType.Identity:
                return CompileIdentity(mapping, rows);
            case InkMappingType.Affine:
                return CompileAffine(mapping, sourceNames, targetNames, rows);
            case InkMappingType.Product:
                foreach (InkMapping child in mapping.Children)
                {
                    if (!Compile(child, sourceNames, targetNames, document, depth + 1, rows))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static bool CompileIdentity(InkMapping mapping, RowSet rows)
    {
        if (mapping.Binds.Count == 0)
        {
            return rows.Set(ChannelX, [(ChannelX, 1.0)], 0.0) && rows.Set(ChannelY, [(ChannelY, 1.0)], 0.0);
        }

        foreach (InkBind bind in mapping.Binds)
        {
            string? source = bind.Source ?? bind.Target;
            string? target = bind.Target ?? bind.Source;
            if (source is null || target is null || !rows.Set(target, [(source, 1.0)], 0.0))
            {
                return false;
            }
        }

        return true;
    }

    // v = M u + b; the rows of the matrix are the targets, its columns but the last the sources. Columns of the binds count from 1.
    private static bool CompileAffine(InkMapping mapping, string[] sourceNames, string[] targetNames, RowSet rows)
    {
        InkMatrix? matrix = mapping.Affine;
        if (matrix is null || matrix.Rows.Count == 0)
        {
            return false;
        }

        int m = matrix.Rows.Count;
        int n = matrix.Rows[0].Count - 1;
        if (n < 1)
        {
            return false;
        }

        bool zeroBased = false;
        foreach (InkBind bind in mapping.Binds)
        {
            if (bind.Column == 0)
            {
                zeroBased = true;
            }
        }

        string?[] source = new string?[n];
        for (int j = 0; j < n; j++)
        {
            source[j] = j < sourceNames.Length ? sourceNames[j] : null;
        }

        string?[] target = new string?[m];
        bool anySourceBind = false;
        bool anyTargetBind = false;
        foreach (InkBind bind in mapping.Binds)
        {
            if (bind.Column is not int column)
            {
                continue;
            }

            int index = zeroBased ? column : column - 1;
            if (bind.Source is not null)
            {
                if (index < 0 || index >= n)
                {
                    return false;
                }

                if (!anySourceBind)
                {
                    anySourceBind = true;
                    Array.Clear(source);
                }

                source[index] = bind.Source;
            }

            if (bind.Target is not null)
            {
                if (index < 0 || index >= m)
                {
                    return false;
                }

                anyTargetBind = true;
                target[index] = bind.Target;
            }
        }

        if (!anyTargetBind)
        {
            for (int i = 0; i < m; i++)
            {
                // Targets that are bound like the sources need not be repeated (section 6.1.2); otherwise the targets are the channels of the target format in order.
                target[i] = anySourceBind && m == n ? source[i] : (i < targetNames.Length ? targetNames[i] : null);
            }
        }

        for (int i = 0; i < m; i++)
        {
            string? name = target[i];
            if (name is null)
            {
                continue;
            }

            IReadOnlyList<double> row = matrix.Rows[i];
            var terms = new List<(string Source, double Coefficient)>(n);
            for (int j = 0; j < n; j++)
            {
                if (row[j] == 0.0)
                {
                    continue;
                }

                if (source[j] is null)
                {
                    return false;
                }

                terms.Add((source[j]!, row[j]));
            }

            if (!rows.Set(name, terms, row[n]))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class RowSet
    {
        private Row? _x;
        private Row? _y;

        // Sets the row of an output channel: its terms are over the channels X and Y, and a term over another channel can not be evaluated. Outputs other than X and Y are of no interest.
        public bool Set(string target, IReadOnlyList<(string Source, double Coefficient)> terms, double offset)
        {
            bool isX = string.Equals(target, ChannelX, StringComparison.Ordinal);
            bool isY = string.Equals(target, ChannelY, StringComparison.Ordinal);
            if (!isX && !isY)
            {
                return true;
            }

            double cx = 0.0;
            double cy = 0.0;
            foreach ((string source, double coefficient) in terms)
            {
                if (string.Equals(source, ChannelX, StringComparison.Ordinal))
                {
                    cx += coefficient;
                }
                else if (string.Equals(source, ChannelY, StringComparison.Ordinal))
                {
                    cy += coefficient;
                }
                else
                {
                    return false;
                }
            }

            if (!double.IsFinite(cx) || !double.IsFinite(cy) || !double.IsFinite(offset))
            {
                return false;
            }

            var row = new Row(cx, cy, offset);
            if (isX)
            {
                _x = row;
            }
            else
            {
                _y = row;
            }

            return true;
        }

        // An output that no row sets passes its input through.
        public Affine2 ToAffine()
        {
            Row x = _x ?? new Row(1.0, 0.0, 0.0);
            Row y = _y ?? new Row(0.0, 1.0, 0.0);
            return new Affine2(x.Cx, x.Cy, x.Offset, y.Cx, y.Cy, y.Offset);
        }

        private readonly record struct Row(double Cx, double Cy, double Offset);
    }

    // x' = a x + b y + e, y' = c x + d y + f.
    private readonly record struct Affine2(double A, double B, double E, double C, double D, double F)
    {
        public (double X, double Y) Apply(double x, double y)
        {
            return ((A * x) + (B * y) + E, (C * x) + (D * y) + F);
        }

        // The inverse of a full-rank matrix; null when the determinant is zero or too small against the size of the products to be told from rounding error, or a number is not finite.
        public Affine2? Inverted()
        {
            double determinant = (A * D) - (B * C);
            double scale = Math.Abs(A * D) + Math.Abs(B * C);
            if (!double.IsFinite(determinant) || determinant == 0.0 || Math.Abs(determinant) <= SingularRelativeTolerance * scale)
            {
                return null;
            }

            double ia = D / determinant;
            double ib = -B / determinant;
            double ic = -C / determinant;
            double id = A / determinant;
            double ie = -((ia * E) + (ib * F));
            double iff = -((ic * E) + (id * F));
            if (!double.IsFinite(ia) || !double.IsFinite(ib) || !double.IsFinite(ic) || !double.IsFinite(id) || !double.IsFinite(ie) || !double.IsFinite(iff))
            {
                return null;
            }

            return new Affine2(ia, ib, ie, ic, id, iff);
        }
    }
}
