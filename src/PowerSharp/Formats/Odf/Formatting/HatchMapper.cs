// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps <c>draw:hatch</c> to the nearest preset pattern (FR-ODP-165), which is an approximation and is reported (PS2315).</summary>
internal static class HatchMapper
{
    /// <summary>Maps a hatch.</summary>
    /// <param name="properties">The properties of the element.</param>
    /// <param name="hatch">The hatch.</param>
    /// <param name="opacity">The opacity of the fill, or <see langword="null"/>.</param>
    /// <returns>The pattern fill.</returns>
    public static PatternFill Map(OdfPropertyReader properties, OdfStyleResource hatch, Ratio? opacity)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(hatch);
        OdfReadContext document = properties.Document;
        DiagnosticLocation? location = hatch.Location;
        OdfHatchStyle style = OdfHatchStyle.Single;
        switch (hatch.Element.GetAttribute(OdfNamespace.Draw, "style")?.Trim())
        {
            case null or "single":
                break;
            case "double":
                style = OdfHatchStyle.Double;
                break;
            case "triple":
                style = OdfHatchStyle.Triple;
                break;
            default:
                OdfValueSupport.ReportInvalid(document.Scope, "draw:style", location);
                break;
        }

        Angle angle = ProducerAngleRules.Read(hatch.Element.GetAttribute(OdfNamespace.Draw, "rotation"), document, "draw:rotation", location);
        _ = OdfLength.TryRead(hatch.Element.GetAttribute(OdfNamespace.Draw, "distance"), document.Scope, "draw:distance", location, out Length distance);
        _ = OdfColor.TryRead(hatch.Element.GetAttribute(OdfNamespace.Draw, "color"), document.Scope, "draw:color", location, out Rgb24 color);

        // The color behind the lines is drawn only when draw:fill-hatch-solid says so.
        ColorSpec? background = properties.GetBoolean(OdfNamespace.Draw, "fill-hatch-solid") == true && properties.GetColor(OdfNamespace.Draw, "fill-color") is { } fill
            ? OdfPropertyReader.Color(fill, opacity)
            : null;

        document.Scope.Diagnostics.Report(DiagnosticDescriptors.HatchFillApproximatedByPattern, properties.Location, deduplicationKey: "odf.hatch:" + hatch.Name);
        return new PatternFill(HatchPatternTable.Find(style, angle, HatchPatternTable.DensityOf(distance)), OdfPropertyReader.Color(color, opacity), background);
    }
}
