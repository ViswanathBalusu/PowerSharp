// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>The style of an element of a chart: its chart, graphic and text properties.</summary>
internal sealed class OdfChartStyle
{
    private readonly OdfStyleLayers _layers;
    private readonly OdfPropertyReader _chart;
    private readonly OdfPropertyReader _graphic;

    /// <summary>Initializes the style.</summary>
    /// <param name="part">The part.</param>
    /// <param name="style">The style, or <see langword="null"/>.</param>
    /// <param name="layers">The places that its properties are looked for.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    public OdfChartStyle(OdfPartContext part, OdfStyle? style, OdfStyleLayers layers, DiagnosticLocation? location)
    {
        Part = part;
        Style = style;
        _layers = layers;
        Location = location;
        _chart = new OdfPropertyReader(part.Document, layers, OdfPropertyGroup.Chart, part.Source, location);
        _graphic = new OdfPropertyReader(part.Document, layers, OdfPropertyGroup.Graphic, part.Source, location);
    }

    public OdfPartContext Part { get; }

    /// <summary>Gets the style, or <see langword="null"/> when the element has none.</summary>
    public OdfStyle? Style { get; }

    public DiagnosticLocation? Location { get; }

    /// <summary>Gets a chart property. What the format got late is in the extension namespace of LibreOffice in older files.</summary>
    /// <param name="localName">The local name in the chart namespace.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Get(string localName)
    {
        return _chart.Get(OdfNamespace.Chart, localName) ?? _chart.Get(OdfNamespace.Loext, localName);
    }

    public string? Get(OdfNamespace ns, string localName)
    {
        return _chart.Get(ns, localName);
    }

    public string? GetGraphic(OdfNamespace ns, string localName)
    {
        return _graphic.Get(ns, localName);
    }

    public bool? GetFlag(string localName)
    {
        return OdfBoolean.TryRead(Get(localName), Part.Scope, "chart:" + localName, Location, out bool value) ? value : null;
    }

    public double? GetNumber(string localName)
    {
        return OdfNumber.TryReadDouble(Get(localName), Part.Scope, "chart:" + localName, Location, out double value) && double.IsFinite(value) ? value : null;
    }

    public int? GetInteger(string localName)
    {
        return GetNumber(localName) is { } value && Math.Abs(value) < int.MaxValue ? (int)Math.Round(value) : null;
    }

    /// <summary>Gets a percentage as a number of percents.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns>The percents, or <see langword="null"/>.</returns>
    public double? GetPercent(string localName)
    {
        string? text = Get(localName);
        return text is not null && text.EndsWith('%') && OdfNumber.TryParseDouble(text.AsSpan(0, text.Length - 1), out double value) && double.IsFinite(value) ? value : null;
    }

    public Length? GetLength(string localName)
    {
        return _chart.GetDistance(OdfNamespace.Chart, localName);
    }

    /// <summary>Gets an angle in degrees.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The angle from 0 to less than 360, or <see langword="null"/>.</returns>
    public double? GetDegrees(OdfNamespace ns, string localName)
    {
        if (!OdfAngle.TryParse(_chart.Get(ns, localName) ?? string.Empty, unitlessIsTenthsOfDegree: false, out Angle angle, out _))
        {
            return null;
        }

        double degrees = angle.Degrees % 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>Tells whether the style itself, not one that it comes from, has a chart property that starts with a text.</summary>
    /// <param name="prefix">The start of the local name.</param>
    /// <returns>The answer.</returns>
    public bool Declares(string prefix)
    {
        return Style?.PropertySets.Any(set => set.Group == OdfPropertyGroup.Chart
            && set.Element.Attributes.Any(attribute => attribute.Namespace is OdfNamespace.Chart or OdfNamespace.Loext && attribute.LocalName.StartsWith(prefix, StringComparison.Ordinal))) == true;
    }

    public OdfStyleElement? FindChild(string localName)
    {
        return Style?.FindPropertyChild(OdfPropertyGroup.Chart, OdfNamespace.Chart, localName);
    }

    /// <summary>Gets the number format that the style names.</summary>
    /// <param name="isPercentage">Whether it is the one of the percentages.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    public string? GetNumberFormat(bool isPercentage = false)
    {
        string? name = isPercentage ? Style?.PercentageDataStyleName : Style?.DataStyleName;
        if (NumberStyleConverter.Find(Part.Document.Index, name, Part.Source, Part.Scope, Location) is not { } format)
        {
            return null;
        }

        if (format.IsApproximated)
        {
            Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, Location, deduplicationKey: "odf.chart.numberFormat:" + name);
        }

        return format.Code;
    }

    public LineProperties? MapLine()
    {
        // A width alone says neither that there is a line nor how it looks.
        return GetGraphic(OdfNamespace.Draw, "stroke") is null && GetGraphic(OdfNamespace.Svg, "stroke-color") is null ? null : OdfStrokeMapper.Map(_graphic);
    }

    public Fill? MapFill()
    {
        return new OdfFillMapper(Part.Document).Map(_layers, OdfPropertyGroup.Graphic, Part.Source, Location);
    }

    public Rgb24? GetFillColor()
    {
        return _graphic.GetColor(OdfNamespace.Draw, "fill-color");
    }

    /// <summary>Gives a text format the text properties of the style.</summary>
    /// <param name="target">The format.</param>
    public void ApplyText(ChartTextFormat target)
    {
        if (Style is null || !Part.Document.Resolver.GetChain(Style).Styles.Any(static style => style.HasPropertySet(OdfPropertyGroup.Text)))
        {
            return;
        }

        OdfReadContext document = Part.Document;
        new OdfTextPropertiesMapper(document.Scope, document.TextStyles, document.Resolver, document.Index.FontFaces, container: _layers, inherited: null, document.Losses)
            .FormatRun(target.DefaultRun, new OdfParagraphStyleRefs(null, null, null, Part.Source), []);
    }
}

/// <summary>Maps fills, lines, markers and texts of chart elements (FR-ODP-277).</summary>
/// <remarks>What a style does not say stays automatic in the model.</remarks>
internal static class ChartFormattingMapper
{
    private static readonly (string Name, MarkerSymbol Symbol, bool IsExact)[] s_symbols =
    [
        ("square", MarkerSymbol.Square, true),
        ("diamond", MarkerSymbol.Diamond, true),
        ("circle", MarkerSymbol.Circle, true),
        ("arrow-up", MarkerSymbol.Triangle, true),
        ("x", MarkerSymbol.X, true),
        ("plus", MarkerSymbol.Plus, true),
        ("asterisk", MarkerSymbol.Star, true),
        ("horizontal-bar", MarkerSymbol.Dash, true),
        ("star", MarkerSymbol.Star, false),
        ("arrow-down", MarkerSymbol.Triangle, false),
        ("arrow-left", MarkerSymbol.Triangle, false),
        ("arrow-right", MarkerSymbol.Triangle, false),
        ("bow-tie", MarkerSymbol.X, false),
        ("hourglass", MarkerSymbol.X, false),
        ("vertical-bar", MarkerSymbol.Plus, false),
    ];

    /// <summary>Gives an area its fill and line.</summary>
    /// <param name="style">The style.</param>
    /// <param name="target">The format.</param>
    public static void ApplyArea(OdfChartStyle style, ChartElementFormat target)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(target);
        if (style.MapFill() is { } fill)
        {
            target.Fill = fill;
        }

        ApplyLine(style, target);
    }

    /// <summary>Gives an element its line.</summary>
    /// <param name="style">The style.</param>
    /// <param name="target">The format.</param>
    public static void ApplyLine(OdfChartStyle style, ChartElementFormat target)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(target);
        if (style.MapLine() is { } line)
        {
            target.Line = line;
        }
    }

    /// <summary>Gives a series or a point its marker.</summary>
    /// <param name="style">The style.</param>
    /// <param name="create">Gets the marker.</param>
    public static void ApplyMarker(OdfChartStyle style, Func<Marker> create)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(create);
        MarkerSymbol symbol;
        bool isExact = true;
        switch (style.Get("symbol-type"))
        {
            case null:
                return;
            case "none":
                create().Symbol = MarkerSymbol.None;
                return;
            case "named-symbol":
                string? name = style.Get("symbol-name");
                int known = Array.FindIndex(s_symbols, item => item.Name == name);
                symbol = known < 0 ? MarkerSymbol.Auto : s_symbols[known].Symbol;
                isExact = known >= 0 && s_symbols[known].IsExact;
                break;
            case "automatic":
                symbol = MarkerSymbol.Auto;
                break;
            default:
                symbol = MarkerSymbol.Auto;
                isExact = false;
                break;
        }

        if (!isExact)
        {
            style.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, style.Location, deduplicationKey: "odf.chart.symbol");
        }

        Marker marker = create();
        marker.Symbol = symbol;
        if ((style.GetLength("symbol-height") ?? style.GetLength("symbol-width")) is { } size)
        {
            marker.Size = Math.Clamp((int)Math.Round(size.Emu / 12_700.0), 2, 72);
        }

        // The symbols have the color of the series and no outline of their own.
        if (style.GetFillColor() is { } color)
        {
            marker.Format.Fill = new SolidFill(ColorSpec.FromSrgb(color));
            marker.Format.Line = new LineProperties(fill: Fill.None);
        }
    }

    /// <summary>Gets the name of a symbol.</summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The name in ODF, or <see langword="null"/> for one that ODF does not have.</returns>
    public static string? NameOf(MarkerSymbol symbol)
    {
        foreach ((string name, MarkerSymbol known, bool isExact) in s_symbols)
        {
            if (known == symbol && isExact)
            {
                return name;
            }
        }

        return null;
    }
}
