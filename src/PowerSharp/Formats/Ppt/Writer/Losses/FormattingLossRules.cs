// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Conversion;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>How the path of a path gradient is shaped (the model's <c>PathShadeKind</c>, spec 10 section 3.3).</summary>
internal enum PptPathShade
{
    /// <summary>A circle path. The binary format has no circle path.</summary>
    Circle = 0,

    /// <summary>A rectangle path with a focus rectangle: <c>msofillShadeCenter</c> or <c>msofillShadeTitle</c>.</summary>
    Rectangle = 1,

    /// <summary>A path that follows the outline of the shape: <c>msofillShadeShape</c>.</summary>
    Shape = 2,

    /// <summary>A path kind that the model does not know. The binary format has no equivalent.</summary>
    Unknown = 3,
}

/// <summary>One stop of a gradient as the loss rules see it: where it lies and how opaque it is.</summary>
/// <param name="Position">The position along the gradient, 0 to 1.</param>
/// <param name="Alpha">The opacity in 100,000ths: 100,000 is opaque (<c>Ratio</c> of the model, SR-PPT-007).</param>
internal readonly record struct PptGradientStopFacts(double Position, int Alpha);

/// <summary>A gradient fill or a gradient line fill, reduced to what decides how PPT can hold it.</summary>
/// <param name="Stops">The stops, in order; copied by the holder, not by the rules.</param>
/// <param name="PathShade">The path kind of a path gradient, or <see langword="null"/> for a linear gradient.</param>
internal sealed record PptGradientFacts(IReadOnlyList<PptGradientStopFacts> Stops, PptPathShade? PathShade = null);

/// <summary>One entry of a custom dash pattern: a dash and the gap after it, in multiples of the line width (<c>DashStop</c> of the model).</summary>
/// <param name="Dash">The length of the dash.</param>
/// <param name="Space">The length of the gap.</param>
internal readonly record struct PptDashStopFacts(double Dash, double Space);

/// <summary>A line, reduced to what decides how PPT can hold it.</summary>
/// <param name="Gradient">The gradient of the line fill, or <see langword="null"/> when the line is not filled with a gradient.</param>
/// <param name="CustomDash">The pattern of a custom dash, or <see langword="null"/> when the dash is a preset or the line is solid.</param>
internal sealed record PptLineFacts(PptGradientFacts? Gradient = null, IReadOnlyList<PptDashStopFacts>? CustomDash = null);

/// <summary>
/// Where the formatting rules read fills, lines and geometry from. The shape model does not hold them yet (spec 10, chapter 9 geometry on
/// shapes); the model owners implement this interface when they land, and <see cref="PptNoFormattingSource"/> says that nothing is known.
/// </summary>
internal interface IPptFormattingSource
{
    /// <summary>Gets the gradient fill of a shape or a page background, or <see langword="null"/> for any other fill.</summary>
    /// <param name="element">The element: a shape or a page.</param>
    /// <returns>The gradient, or <see langword="null"/>.</returns>
    PptGradientFacts? GetFillGradient(object element);

    /// <summary>Gets the line of a shape, or <see langword="null"/> when it has no line or the line needs no approximation.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The line, or <see langword="null"/>.</returns>
    PptLineFacts? GetLine(Shape shape);

    /// <summary>Gets the geometry of a shape, or <see langword="null"/> when it has none.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The geometry, or <see langword="null"/>.</returns>
    ShapeGeometry? GetGeometry(Shape shape);
}

/// <summary>A source that knows nothing: the formatting rules plan no loss for it.</summary>
internal sealed class PptNoFormattingSource : IPptFormattingSource
{
    /// <summary>Gets the one instance.</summary>
    internal static PptNoFormattingSource Instance { get; } = new();

    /// <inheritdoc />
    public PptGradientFacts? GetFillGradient(object element)
    {
        return null;
    }

    /// <inheritdoc />
    public PptLineFacts? GetLine(Shape shape)
    {
        return null;
    }

    /// <inheritdoc />
    public ShapeGeometry? GetGeometry(Shape shape)
    {
        return null;
    }
}

/// <summary>
/// The loss rules of fills, lines and geometry (spec 22 section 4.16, FR-PPT-355 to FR-PPT-357): they find the values that PPT cannot hold
/// exactly and report them as <c>PS2242</c> (fill), <c>PS2243</c> (line) and <c>PS2251</c> (preset written as custom geometry).
/// </summary>
/// <remarks>
/// <para>
/// <b>Fills</b> follow the order of section 6.3: a gradient whose stops differ in opacity is written with one opacity (the first stop's,
/// <see cref="FillAlphaFeature"/>); a gradient with more stops than <see cref="MaxShadeStops"/> is resampled (<see cref="FillStopsFeature"/>);
/// a circle or unknown path is replaced by <c>msofillShadeCenter</c> (<see cref="FillPathFeature"/>). Each step that applies is one loss, so the
/// writer can ask the plan for the mapping of each, and <see cref="ConversionLossPolicy.DropAndReport"/> omits just that step.
/// </para>
/// <para>
/// <b>Lines</b> (FR-PPT-356): a gradient line fill becomes a solid line in the color of the first stop (<see cref="LineGradientFeature"/>), and
/// a custom dash that no preset reproduces becomes the nearest preset dash (<see cref="LineDashFeature"/>, chosen by
/// <see cref="NearestPresetDash"/>).
/// </para>
/// <para>
/// <b>Geometry</b> (FR-PPT-357): a preset without an <c>MSOSPT</c> equivalent is written as custom geometry from the preset engine at the current
/// adjust values, which looks the same: an information-level loss (<see cref="GeometryPresetFeature"/>), so no policy omits it. Only the exact rows of
/// the table of spec 22 section 5.4 count as equivalents; the approximate rows are never used in reverse (SR-PPT-041).
/// </para>
/// </remarks>
internal sealed class FormattingLossRules : IPptLossRule
{
    /// <summary>The feature of a gradient whose stops differ in opacity.</summary>
    internal const string FillAlphaFeature = "fill.gradient.alpha";

    /// <summary>The feature of a gradient with more stops than the shade array holds.</summary>
    internal const string FillStopsFeature = "fill.gradient.stops";

    /// <summary>The feature of a path gradient whose path has no binary type.</summary>
    internal const string FillPathFeature = "fill.gradient.path";

    /// <summary>The feature of a gradient line fill.</summary>
    internal const string LineGradientFeature = "line.gradient";

    /// <summary>The feature of a custom dash pattern.</summary>
    internal const string LineDashFeature = "line.dash";

    /// <summary>The feature of a preset geometry without a binary shape type.</summary>
    internal const string GeometryPresetFeature = "geometry.preset";

    /// <summary>The feature key of the handles that adjust a custom geometry, which the format does not get.</summary>
    internal const string GeometryHandlesFeature = "geometry.handles";

    /// <summary>
    /// The default for <see cref="MaxShadeStops"/>. Spec 22 says "more stops than the binary shade arrays allow" without a number; this is the
    /// default until the decision is made (reported as a spec gap).
    /// </summary>
    internal const int DefaultMaxShadeStops = 16;

    private const double DashTolerance = 1e-6;

    // The ten preset dashes that have a binary dashing value, as dash and gap pairs in multiples of the line width (spec 10 section 6.10; the
    // binary names of section 5.5 map one to one). The order breaks ties: the first of equal distance wins.
    private static readonly (string Token, PptDashStopFacts[] Pairs)[] s_presetDashes =
    [
        ("dot", [new(1, 3)]),
        ("dash", [new(4, 3)]),
        ("lgDash", [new(8, 3)]),
        ("dashDot", [new(4, 3), new(1, 3)]),
        ("lgDashDot", [new(8, 3), new(1, 3)]),
        ("lgDashDotDot", [new(8, 3), new(1, 3), new(1, 3)]),
        ("sysDash", [new(3, 1)]),
        ("sysDot", [new(1, 1)]),
        ("sysDashDot", [new(3, 1), new(1, 1)]),
        ("sysDashDotDot", [new(3, 1), new(1, 1), new(1, 1)]),
    ];

    // The presets whose row in spec 22 section 5.4 is exact (no "≈"): they have an MSOSPT value and are written as that shape type. The
    // flow-chart and action-button presets match by prefix: every one of them has its own value (109 to 135, 176, 177 and 189 to 200).
    private static readonly FrozenSet<string> s_binaryPresets = new[]
    {
        "rect", "roundRect", "ellipse", "diamond", "triangle", "rtTriangle", "parallelogram", "trapezoid", "hexagon", "octagon", "plus", "star5",
        "rightArrow", "homePlate", "cube", "arc", "line", "plaque", "can", "donut",
        "straightConnector1", "bentConnector2", "bentConnector3", "bentConnector4", "bentConnector5",
        "curvedConnector2", "curvedConnector3", "curvedConnector4", "curvedConnector5",
        "callout1", "callout2", "callout3", "accentCallout1", "accentCallout2", "accentCallout3",
        "borderCallout1", "borderCallout2", "borderCallout3", "accentBorderCallout1", "accentBorderCallout2", "accentBorderCallout3",
        "ribbon", "ribbon2", "chevron", "pentagon", "noSmoking", "star8", "star16", "star32", "wedgeRectCallout", "wedgeRoundRectCallout",
        "wedgeEllipseCallout", "wave", "foldedCorner",
        "leftArrow", "downArrow", "upArrow", "leftRightArrow", "upDownArrow", "irregularSeal1", "irregularSeal2", "lightningBolt", "heart",
        "quadArrow",
        "leftArrowCallout", "rightArrowCallout", "upArrowCallout", "downArrowCallout", "leftRightArrowCallout", "upDownArrowCallout",
        "quadArrowCallout",
        "bevel", "leftBracket", "rightBracket", "leftBrace", "rightBrace", "leftUpArrow", "bentUpArrow", "bentArrow", "star24",
        "stripedRightArrow", "notchedRightArrow", "blockArc", "smileyFace", "verticalScroll", "horizontalScroll", "circularArrow",
        "uturnArrow", "curvedRightArrow", "curvedLeftArrow", "curvedUpArrow", "curvedDownArrow", "cloudCallout", "ellipseRibbon",
        "ellipseRibbon2",
        "leftRightUpArrow", "sun", "moon", "bracketPair", "bracePair", "star4", "doubleWave",
    }.ToFrozenSet(StringComparer.Ordinal);

    private readonly IPptFormattingSource _source;

    /// <summary>Initializes the rules with the source of the formatting and the limit of the shade array.</summary>
    /// <param name="source">Where fills, lines and geometry are read from.</param>
    /// <param name="maxShadeStops">The most gradient stops the binary shade array holds; at least 2.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxShadeStops"/> is below 2.</exception>
    internal FormattingLossRules(IPptFormattingSource source, int maxShadeStops = DefaultMaxShadeStops)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxShadeStops, 2);
        _source = source;
        MaxShadeStops = maxShadeStops;
    }

    /// <summary>Gets the most gradient stops that the binary shade array holds; more are resampled.</summary>
    internal int MaxShadeStops { get; }

    /// <summary>
    /// Returns whether a preset shape has a binary shape type (an exact row of spec 22 section 5.4), so that the writer can write it as that
    /// type; every other preset is written as custom geometry (FR-PPT-357).
    /// </summary>
    /// <param name="preset">The preset.</param>
    /// <returns><see langword="true"/> when the preset has an <c>MSOSPT</c> equivalent; <see langword="false"/> for <see cref="PresetShape.Unknown"/>.</returns>
    internal static bool HasBinaryShapeType(PresetShape preset)
    {
        if (preset == PresetShape.Unknown)
        {
            return false;
        }

        string token = PresetShapeTokens.ToToken(preset);
        return s_binaryPresets.Contains(token)
            || token.StartsWith("flowChart", StringComparison.Ordinal)
            || token.StartsWith("actionButton", StringComparison.Ordinal);
    }

    /// <summary>
    /// Chooses the preset dash that is nearest to a custom dash pattern, so that the writer and the plan agree on it (FR-PPT-356). The
    /// distance is the sum of the differences of the dash and gap lengths of the entries in order, and an entry that only one of the two patterns has
    /// counts with its whole length; the first preset of equal distance wins. An empty pattern is a solid line.
    /// </summary>
    /// <param name="pattern">The custom dash pattern, in multiples of the line width.</param>
    /// <returns>The <c>ST_PresetLineDashVal</c> token of the preset, for example <c>sysDash</c>, or <c>solid</c> for an empty pattern.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    internal static string NearestPresetDash(IReadOnlyList<PptDashStopFacts> pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.Count == 0)
        {
            return "solid";
        }

        string best = "solid";
        double bestDistance = double.PositiveInfinity;
        foreach ((string token, PptDashStopFacts[] pairs) in s_presetDashes)
        {
            double distance = 0;
            int count = Math.Max(pairs.Length, pattern.Count);
            for (int i = 0; i < count; i++)
            {
                PptDashStopFacts a = i < pairs.Length ? pairs[i] : default;
                PptDashStopFacts b = i < pattern.Count ? pattern[i] : default;
                distance += Math.Abs(a.Dash - b.Dash) + Math.Abs(a.Space - b.Space);
            }

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = token;
            }
        }

        return best;
    }

    /// <summary>Returns whether a custom dash pattern is one of the preset dashes (or empty, which is solid), so that it is written exactly.</summary>
    /// <param name="pattern">The custom dash pattern.</param>
    /// <returns><see langword="true"/> when a preset has the same entries or the pattern is empty.</returns>
    internal static bool IsPresetDash(IReadOnlyList<PptDashStopFacts> pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.Count == 0)
        {
            return true;
        }

        foreach ((string _, PptDashStopFacts[] pairs) in s_presetDashes)
        {
            if (pairs.Length != pattern.Count)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; i < pairs.Length && same; i++)
            {
                same = Math.Abs(pairs[i].Dash - pattern[i].Dash) <= DashTolerance && Math.Abs(pairs[i].Space - pattern[i].Space) <= DashTolerance;
            }

            if (same)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (_source.GetFillGradient(element) is { } gradient)
        {
            PlanFill(gradient, recorder);
        }

        if (element is not Shape shape)
        {
            return;
        }

        if (_source.GetLine(shape) is { } line)
        {
            PlanLine(line, recorder);
        }

        if (_source.GetGeometry(shape) is CustomGeometry { Handles.Count: > 0 } custom)
        {
            recorder.Report("PS2251", ConversionLossKind.Dropped, LossSeverity.Info, GeometryHandlesFeature, "omitted; the outline stays as it is", custom.Handles.Count);
        }

        if (_source.GetGeometry(shape) is PresetGeometry geometry && geometry.Preset != PresetShape.Unknown && !HasBinaryShapeType(geometry.Preset))
        {
            recorder.Report(
                "PS2251",
                ConversionLossKind.Approximated,
                LossSeverity.Info,
                GeometryPresetFeature,
                "written as custom geometry (" + PresetShapeTokens.ToToken(geometry.Preset) + ")");
        }
    }

    // The order of spec 22 section 6.3: alpha, then the shade array, then the path type.
    internal void PlanFill(PptGradientFacts gradient, PptLossRecorder recorder)
    {
        IReadOnlyList<PptGradientStopFacts> stops = gradient.Stops;
        if (stops.Count > 0)
        {
            int first = stops[0].Alpha;
            for (int i = 1; i < stops.Count; i++)
            {
                if (stops[i].Alpha != first)
                {
                    recorder.Report(
                        "PS2242",
                        ConversionLossKind.Approximated,
                        LossSeverity.Minor,
                        FillAlphaFeature,
                        "one opacity for every stop, that of the first");
                    break;
                }
            }
        }

        if (stops.Count > MaxShadeStops)
        {
            recorder.Report(
                "PS2242",
                ConversionLossKind.Approximated,
                LossSeverity.Minor,
                FillStopsFeature,
                "resampled to " + MaxShadeStops.ToString(CultureInfo.InvariantCulture) + " stops");
        }

        if (gradient.PathShade is PptPathShade.Circle or PptPathShade.Unknown)
        {
            recorder.Report(
                "PS2242",
                ConversionLossKind.Approximated,
                LossSeverity.Major,
                FillPathFeature,
                "rectangle path centered on the focus");
        }
    }

    private static void PlanLine(PptLineFacts line, PptLossRecorder recorder)
    {
        if (line.Gradient is not null)
        {
            recorder.Report(
                "PS2243",
                ConversionLossKind.Approximated,
                LossSeverity.Major,
                LineGradientFeature,
                "solid line in the color of the first stop");
        }

        if (line.CustomDash is { } pattern && !IsPresetDash(pattern))
        {
            recorder.Report(
                "PS2243",
                ConversionLossKind.Approximated,
                LossSeverity.Minor,
                LineDashFeature,
                "nearest preset dash (" + NearestPresetDash(pattern) + ")");
        }
    }
}
