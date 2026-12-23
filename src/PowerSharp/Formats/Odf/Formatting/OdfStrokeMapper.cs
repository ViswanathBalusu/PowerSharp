// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps the stroke properties of a style to the line of the model: kind, width, color, joins, caps, dashes and markers (FR-ODP-168 to FR-ODP-170).</summary>
internal static class OdfStrokeMapper
{
    private const double DashTolerance = 0.05;

    // LibreOffice scales the heads of thinner lines as if they were 0.7 mm wide; the model does the same with 2 pt.
    private static readonly Length s_leastHeadLine = Length.FromHundredthsOfMillimeter(70);

    /// <summary>Maps the stroke.</summary>
    /// <param name="properties">The properties of the element.</param>
    /// <param name="preserve">Gets a marker that the line only approximates, or <see langword="null"/>.</param>
    /// <returns>The line, or <see langword="null"/> when nothing says how to draw it.</returns>
    public static LineProperties? Map(OdfPropertyReader properties, Action<OdfStyleElement>? preserve = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        string? kind = properties.Get(OdfNamespace.Draw, "stroke");
        if (kind == "none")
        {
            return new LineProperties(fill: Fill.None);
        }

        if (kind is not (null or "solid" or "dash"))
        {
            properties.ReportInvalid("draw:stroke");
        }

        Rgb24? color = properties.GetColor(OdfNamespace.Svg, "stroke-color");
        Length? given = properties.GetDistance(OdfNamespace.Svg, "stroke-width");
        if (kind is null && color is null && given is null)
        {
            return null;
        }

        // A width of zero is the thinnest line in both models. The width of a line that says nothing is zero too.
        Length width = given ?? LineProperties.MinWidth;
        if (width > LineProperties.MaxWidth)
        {
            properties.ReportInvalid("svg:stroke-width");
            width = LineProperties.MaxWidth;
        }

        LineCap? cap = ReadCap(properties);
        LineDash? dash = null;
        if (kind == "dash" && properties.FindResource("stroke-dash", "stroke-dash") is { } resource)
        {
            dash = MapDash(resource, width, ref cap, properties.Document);
        }

        return new LineProperties(
            width: width,
            cap: cap,
            fill: new SolidFill(OdfPropertyReader.Color(color ?? default, properties.GetPercent(OdfNamespace.Svg, "stroke-opacity"))),
            dash: dash,
            join: ReadJoin(properties),
            head: ReadMarker(properties, "marker-start", width, preserve),
            tail: ReadMarker(properties, "marker-end", width, preserve));
    }

    private static LineCap? ReadCap(OdfPropertyReader properties)
    {
        switch (properties.Get(OdfNamespace.Svg, "stroke-linecap"))
        {
            case null:
                return null;
            case "butt":
                return LineCap.Flat;
            case "square":
                return LineCap.Square;
            case "round":
                return LineCap.Round;
            default:
                properties.ReportInvalid("svg:stroke-linecap");
                return null;
        }
    }

    private static LineJoin? ReadJoin(OdfPropertyReader properties)
    {
        switch (properties.Get(OdfNamespace.Draw, "stroke-linejoin"))
        {
            case null:
                return null;
            case "miter" or "middle":
                return LineJoin.Miter();
            case "round":
                return LineJoin.Round;
            case "bevel" or "none":
                return LineJoin.Bevel;
            default:
                properties.ReportInvalid("draw:stroke-linejoin");
                return null;
        }
    }

    private static LineDash MapDash(OdfStyleResource resource, Length width, ref LineCap? cap, OdfReadContext document)
    {
        OdfStyleElement element = resource.Element;
        bool isRound = element.GetAttribute(OdfNamespace.Draw, "style")?.Trim() == "round";

        // With svg:stroke-linecap the lengths are without the caps and draw:style says nothing (ODF 1.4 part 3, svg:stroke-linecap); the dashes of the
        // model have their caps in them.
        double capLength = cap is LineCap.Round or LineCap.Square ? 1 : 0;
        if (cap is null && isRound)
        {
            cap = LineCap.Round;
        }

        // The thinnest line is drawn with the default width, which its lengths are then relative to.
        Length unit = width > Length.Zero ? width : LineDefaults.Width;
        double gap = ReadPart(element, "distance", unit, resource, document) ?? 1;
        double firstLength = ReadDot(element, "dots1-length", unit, resource, document) + capLength;
        double secondLength = ReadDot(element, "dots2-length", unit, resource, document) + capLength;
        gap -= capLength;
        if (gap <= 0)
        {
            return LineDash.Solid;
        }

        int most = document.Scope.Limits.MaxCustomDashStops;
        int first = ReadCount(element, "dots1", most, resource, document);
        int second = ReadCount(element, "dots2", most - Math.Max(first, 1), resource, document);
        if (first == 0 && second == 0)
        {
            first = 1;
        }

        // Dots of one length are one dash, however many there are.
        if (first == 0 || second == 0 || firstLength == secondLength)
        {
            firstLength = first == 0 ? secondLength : firstLength;
            first = 1;
            second = 0;
        }

        double[] lengths = new double[(first + second) * 2];
        for (int i = 0; i < first + second; i++)
        {
            lengths[i * 2] = i < first ? firstLength : secondLength;
            lengths[(i * 2) + 1] = gap;
        }

        if (FindPreset(lengths) is { } preset)
        {
            return LineDash.Preset(preset);
        }

        var stops = new DashStop[first + second];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new DashStop(ToRatio(lengths[i * 2]), ToRatio(gap));
        }

        return LineDash.Custom(stops);
    }

    // The preset with the same dashes and gaps, each within 5 %, wherever in the pattern the line starts.
    private static PresetLineDash? FindPreset(double[] lengths)
    {
        for (int value = (int)PresetLineDash.Solid + 1; value < PresetDashTable.Count; value++)
        {
            ReadOnlySpan<int> preset = PresetDashTable.GetDashArray((PresetLineDash)value);
            if (preset.Length != lengths.Length)
            {
                continue;
            }

            for (int shift = 0; shift < lengths.Length; shift += 2)
            {
                bool matches = true;
                for (int i = 0; i < lengths.Length && matches; i++)
                {
                    matches = Math.Abs(lengths[(i + shift) % lengths.Length] - preset[i]) <= DashTolerance * preset[i];
                }

                if (matches)
                {
                    return (PresetLineDash)value;
                }
            }
        }

        return null;
    }

    private static int ReadCount(OdfStyleElement element, string localName, int most, OdfStyleResource resource, OdfReadContext document)
    {
        if (!OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Draw, localName), document.Scope, "draw:" + localName, resource.Location, out int count))
        {
            return 0;
        }

        if (count < 0 || count > most)
        {
            OdfValueSupport.ReportInvalid(document.Scope, "draw:" + localName, resource.Location);
        }

        return Math.Clamp(count, 0, Math.Max(most, 0));
    }

    // A dot without a length is as long as the line is wide.
    private static double ReadDot(OdfStyleElement element, string localName, Length unit, OdfStyleResource resource, OdfReadContext document)
    {
        return ReadPart(element, localName, unit, resource, document) is { } length && length > 0 ? length : 1;
    }

    // A length or a percentage, in line widths.
    private static double? ReadPart(OdfStyleElement element, string localName, Length unit, OdfStyleResource resource, OdfReadContext document)
    {
        string? text = element.GetAttribute(OdfNamespace.Draw, localName);
        if (text is not null && OdfPercent.TryParse(text, out Ratio percent))
        {
            return percent.ToFraction();
        }

        return OdfLength.TryRead(text, document.Scope, "draw:" + localName, resource.Location, out Length length) ? (double)length.Emu / unit.Emu : null;
    }

    private static Ratio ToRatio(double value)
    {
        return new Ratio((int)Math.Clamp(Math.Round(value * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero), 1, int.MaxValue));
    }

    private static LineEnd? ReadMarker(OdfPropertyReader properties, string property, Length lineWidth, Action<OdfStyleElement>? preserve)
    {
        if (properties.Get(OdfNamespace.Draw, property) is not { } name)
        {
            return null;
        }

        Length? given = properties.GetDistance(OdfNamespace.Draw, property + "-width");
        if (name.Length == 0 || given == Length.Zero || properties.FindResource(property, "marker") is not { } marker)
        {
            return new LineEnd(LineEndType.None);
        }

        OdfReadContext document = properties.Document;
        if (!document.Markers.TryGetValue(marker, out OdfMarkerShape shape))
        {
            shape = MarkerRecognizer.Recognize(marker, document);
            document.Markers.Add(marker, shape);
        }

        if (!shape.IsExact)
        {
            document.Scope.Diagnostics.Report(DiagnosticDescriptors.LineMarkerApproximated, properties.Location, deduplicationKey: "odf.marker:" + marker.Name);
            preserve?.Invoke(marker.Element);
        }

        if (given is not { } width)
        {
            return new LineEnd(shape.Type);
        }

        // The limbs of an open arrow are half a line wider than the head that the model counts.
        double line = Length.Max(lineWidth, s_leastHeadLine).Emu;
        double limb = shape.Type == LineEndType.Arrow ? 0.5 : 0;
        return new LineEnd(shape.Type, SizeOf((width.Emu / line) - limb), SizeOf((width.Emu * shape.Aspect / line) - limb));
    }

    // The heads of the model are 2, 3 and 5 lines wide or long.
    private static LineEndSize SizeOf(double lines)
    {
        return lines < 2.5 ? LineEndSize.Small : lines < 4 ? LineEndSize.Medium : LineEndSize.Large;
    }
}
