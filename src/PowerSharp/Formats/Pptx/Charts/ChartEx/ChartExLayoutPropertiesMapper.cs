// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>Reads and writes <c>cx:layoutPr</c> and the color scale of a map (tables 5.11.2 and 5.11.4, SR-CHM-104). The children that the layout of the series does not use are kept.</summary>
internal static class ChartExLayoutPropertiesMapper
{
    private const string ColorChoice = "a:scrgbClr|a:srgbClr|a:hslClr|a:sysClr|a:schemeClr|a:prstClr";

    private static readonly ChartSchema s_properties = new(
        "parentLabelLayout", "regionLabelLayout", "visibility", "aggregation|binning", GeographyCacheMapper.Geography, "statistics", "subtotals");

    private static readonly ChartSchema s_binning = new("binSize|binCount");
    private static readonly ChartSchema s_subtotals = new("idx");
    private static readonly ChartSchema s_geography = new("geoCache");
    private static readonly ChartSchema s_colors = new("minColor", "midColor", "maxColor");
    private static readonly ChartSchema s_color = new(ColorChoice);
    private static readonly ChartSchema s_positions = new("min", "mid", "max");
    private static readonly ChartSchema s_position = new("extremeValue|number|percent");

    private static readonly ImmutableArray<(string Token, ParentLabelLayout Value)> s_parentLabels =
        [("none", ParentLabelLayout.None), ("banner", ParentLabelLayout.Banner), ("overlapping", ParentLabelLayout.Overlapping)];

    private static readonly ImmutableArray<(string Token, RegionLabelLayout Value)> s_regionLabels =
        [("none", RegionLabelLayout.None), ("bestFitOnly", RegionLabelLayout.BestFitOnly), ("showAll", RegionLabelLayout.ShowAll)];

    private static readonly ImmutableArray<(string Token, BinIntervalClosure Value)> s_closures = [("l", BinIntervalClosure.Left), ("r", BinIntervalClosure.Right)];

    private static readonly ImmutableArray<(string Token, QuartileMethod Value)> s_quartiles = [("inclusive", QuartileMethod.Inclusive), ("exclusive", QuartileMethod.Exclusive)];

    private static readonly ImmutableArray<(string Token, RegionMapProjection Value)> s_projections =
        [("mercator", RegionMapProjection.Mercator), ("miller", RegionMapProjection.Miller), ("robinson", RegionMapProjection.Robinson), ("albers", RegionMapProjection.Albers)];

    private static readonly ImmutableArray<(string Token, RegionMapArea Value)> s_areas =
    [
        ("dataOnly", RegionMapArea.DataOnly), ("postalCode", RegionMapArea.PostalCode), ("county", RegionMapArea.County), ("state", RegionMapArea.State),
        ("countryRegion", RegionMapArea.CountryRegion), ("countryRegionList", RegionMapArea.CountryRegionList), ("world", RegionMapArea.World),
    ];

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="settings">The settings of the series.</param>
    /// <param name="series">The series.</param>
    public static void Read(ChartReadContext content, ExtendedSeriesSettings settings, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(settings);
        content.ReadElement(settings, name =>
        {
            switch (settings, name)
            {
                case (TreemapSettings treemap, "parentLabelLayout"):
                    treemap.ParentLabelLayout = content.ReadToken(settings, s_parentLabels, ParentLabelLayout.Overlapping);
                    return true;
                case (RegionMapSettings map, "regionLabelLayout"):
                    map.RegionLabels = content.ReadToken(settings, s_regionLabels, RegionLabelLayout.BestFitOnly);
                    return true;
                case (RegionMapSettings map, GeographyCacheMapper.Geography):
                    ReadGeography(content, map);
                    return true;
                case (WaterfallSettings waterfall, "visibility"):
                    waterfall.ShowConnectorLines = ChartExAttributes.ReadBoolean(content, "connectorLines") ?? true;
                    content.ReadInto(settings, isKnownAttribute: static (namespaceUri, attribute) => namespaceUri.Length == 0 && attribute == "connectorLines");
                    return true;
                case (WaterfallSettings, "subtotals"):
                    ReadSubtotals(content, settings, series);
                    return true;
                case (BoxWhiskerSettings box, "visibility"):
                    box.ShowMeanLine = ChartExAttributes.ReadBoolean(content, "meanLine") ?? false;
                    box.ShowMeanMarkers = ChartExAttributes.ReadBoolean(content, "meanMarker") ?? true;
                    box.ShowInnerPoints = ChartExAttributes.ReadBoolean(content, "nonoutliers") ?? true;
                    box.ShowOutliers = ChartExAttributes.ReadBoolean(content, "outliers") ?? true;
                    content.ReadInto(settings, isKnownAttribute: static (namespaceUri, attribute) => namespaceUri.Length == 0 && attribute is "meanLine" or "meanMarker" or "nonoutliers" or "outliers");
                    return true;
                case (BoxWhiskerSettings box, "statistics"):
                    box.QuartileMethod = ChartExAttributes.ReadToken(content, "quartileMethod", s_quartiles) ?? QuartileMethod.Exclusive;
                    content.ReadInto(settings, isKnownAttribute: static (namespaceUri, attribute) => namespaceUri.Length == 0 && attribute == "quartileMethod");
                    return true;
                case (HistogramBinning binning, "aggregation") when !settings.KeptChildren.ContainsKey("binning"):
                    binning.Mode = HistogramBinMode.ByCategory;
                    binning.LoadIsUnbinned(false);
                    return content.ReadEmpty(settings);
                case (HistogramBinning { Mode: HistogramBinMode.Automatic } binning, "binning"):
                    ReadBinning(content, binning);
                    binning.LoadIsUnbinned(false);
                    return true;
                default:
                    return false;
            }
        });
    }

    /// <summary>Adds the element, when the settings have something to write or the file had it.</summary>
    /// <param name="children">The children of <c>cx:series</c>.</param>
    /// <param name="series">The series.</param>
    public static void Add(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        ExtendedSeriesSettings? settings = series.Extended is ParetoSettings pareto ? pareto.Binning : series.Extended;
        if (settings is null)
        {
            return;
        }

        var content = new ChartChildren(children.Writer, settings, settings, s_properties);
        AddChildren(content, settings, series);
        if (!content.IsEmpty || children.WasRead("layoutPr"))
        {
            children.Element("layoutPr", settings, s_properties, own => AddChildren(own, settings, series));
        }
    }

    /// <summary>Reads <c>cx:valueColors</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="settings">The settings of the map.</param>
    /// <param name="owner">The series.</param>
    public static void ReadColors(ChartReadContext content, RegionMapSettings settings, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(settings);
        settings.ColorParts = settings.ColorParts with { HasColors = true };
        content.ReadInto(owner, name =>
        {
            if (name is not ("minColor" or "midColor" or "maxColor"))
            {
                return false;
            }

            ColorSpec? color = DrawingColorReader.ReadChoice(content.Reader, new PptxValueReader(content.Context, content.Reader));
            if (color is null)
            {
                content.SkipValue();
            }

            settings.ColorParts = name switch
            {
                "minColor" => settings.ColorParts with { Min = color },
                "midColor" => settings.ColorParts with { Mid = color },
                _ => settings.ColorParts with { Max = color },
            };
            return true;
        });
    }

    /// <summary>Reads <c>cx:valueColorPositions</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="settings">The settings of the map.</param>
    /// <param name="owner">The series.</param>
    public static void ReadPositions(ChartReadContext content, RegionMapSettings settings, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(settings);
        settings.ColorParts = settings.ColorParts with { HasPositions = true };
        content.ReadInto(
            owner,
            name =>
            {
                if (name is not ("min" or "mid" or "max"))
                {
                    return false;
                }

                ColorScalePosition? position = ReadPosition(content, owner);
                if (position is null)
                {
                    content.SkipValue();
                }

                settings.ColorParts = name switch
                {
                    "min" => settings.ColorParts with { MinPosition = position },
                    "mid" => settings.ColorParts with { MidPosition = position },
                    _ => settings.ColorParts with { MaxPosition = position },
                };
                return true;
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name == "count");
    }

    /// <summary>Adds the color scale of a map.</summary>
    /// <param name="children">The children of <c>cx:series</c>.</param>
    /// <param name="parts">The parts of the scale.</param>
    public static void AddColors(ChartChildren children, ValueColorParts parts)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (parts.HasColors || parts.Min is not null || parts.Mid is not null || parts.Max is not null)
        {
            children.Inline("valueColors", s_colors, own =>
            {
                AddColor(own, "minColor", parts.Min);
                AddColor(own, "midColor", parts.Mid);
                AddColor(own, "maxColor", parts.Max);
            });
        }

        bool isPlain = parts is { Min: not null, Max: not null, MidPosition: null, MinPosition: { Kind: ColorScalePositionKind.ExtremeValue }, MaxPosition: { Kind: ColorScalePositionKind.ExtremeValue } };
        if ((parts.HasPositions || parts.MinPosition is not null || parts.MidPosition is not null || parts.MaxPosition is not null) && (!isPlain || children.WasRead("valueColorPositions")))
        {
            KeptChartContent? kept = children.FindKept("valueColorPositions");
            bool hasMiddle = parts.MidPosition is not null;
            children.Inline(
                "valueColorPositions",
                s_positions,
                own =>
                {
                    AddPosition(own, "min", parts.MinPosition);
                    AddPosition(own, "mid", parts.MidPosition);
                    AddPosition(own, "max", parts.MaxPosition);
                },
                xml => ChartExAttributes.Write(xml, kept, "count", hasMiddle ? "3" : "2", !hasMiddle));
        }
    }

    private static void AddChildren(ChartChildren children, ExtendedSeriesSettings settings, ChartSeries series)
    {
        switch (settings)
        {
            case TreemapSettings treemap when treemap.ParentLabelLayout != ParentLabelLayout.Overlapping || children.WasRead("parentLabelLayout"):
                children.Token("parentLabelLayout", treemap.ParentLabelLayout, s_parentLabels);
                break;
            case RegionMapSettings map:
                if (map.RegionLabels != RegionLabelLayout.BestFitOnly || children.WasRead("regionLabelLayout"))
                {
                    children.Token("regionLabelLayout", map.RegionLabels, s_regionLabels);
                }

                AddGeography(children, map);
                break;
            case WaterfallSettings waterfall:
                if (!waterfall.ShowConnectorLines || children.WasRead("visibility"))
                {
                    KeptChartContent? kept = children.FindKept("visibility");
                    children.Inline("visibility", ChartSchema.Empty, null, xml => WriteFlag(xml, kept, "connectorLines", waterfall.ShowConnectorLines, true));
                }

                if (!series.Subtotals.IsEmpty || children.WasRead("subtotals"))
                {
                    children.Inline("subtotals", s_subtotals, own =>
                    {
                        foreach (int index in series.Subtotals)
                        {
                            own.Integer("idx", index);
                        }
                    });
                }

                break;
            case BoxWhiskerSettings box:
                // Measured: PowerPoint 16.0 build 20625 shows the inner points, too, when the file does not say it.
                if (box is not { ShowMeanLine: false, ShowMeanMarkers: true, ShowInnerPoints: true, ShowOutliers: true } || children.WasRead("visibility"))
                {
                    KeptChartContent? kept = children.FindKept("visibility");
                    children.Inline("visibility", ChartSchema.Empty, null, xml =>
                    {
                        WriteFlag(xml, kept, "meanLine", box.ShowMeanLine, false);
                        WriteFlag(xml, kept, "meanMarker", box.ShowMeanMarkers, true);
                        WriteFlag(xml, kept, "nonoutliers", box.ShowInnerPoints, true);
                        WriteFlag(xml, kept, "outliers", box.ShowOutliers, true);
                    });
                }

                if (box.QuartileMethod != QuartileMethod.Exclusive || children.WasRead("statistics"))
                {
                    KeptChartContent? kept = children.FindKept("statistics");
                    children.Inline("statistics", ChartSchema.Empty, null, xml =>
                        ChartExAttributes.Write(xml, kept, "quartileMethod", ChartValueFormatter.Format(box.QuartileMethod, s_quartiles), box.QuartileMethod == QuartileMethod.Exclusive));
                }

                break;
            case HistogramBinning binning:
                AddBinning(children, binning);
                break;
            default:
                break;
        }
    }

    private static void ReadBinning(ChartReadContext content, HistogramBinning binning)
    {
        binning.Closure = ChartExAttributes.ReadToken(content, "intervalClosed", s_closures) ?? BinIntervalClosure.Right;
        binning.Underflow = ReadLimit(content, "underflow");
        binning.Overflow = ReadLimit(content, "overflow");
        bool isRead = false;
        content.ReadInto(
            binning,
            name =>
            {
                if (isRead)
                {
                    return false;
                }

                switch (name)
                {
                    case "binSize":
                        isRead = true;
                        if (ChartSimpleTypes.ParseDouble(ChartExAttributes.ReadValue(content, binning)) is > 0 and { } size)
                        {
                            binning.BinWidth = size;
                            return true;
                        }

                        break;
                    case "binCount":
                        isRead = true;
                        if (ChartSimpleTypes.ParseInteger(ChartExAttributes.ReadValue(content, binning)) is { } count)
                        {
                            binning.BinCount = (int)Math.Clamp(count, 1, 1000);
                            if (binning.BinCount == count)
                            {
                                return true;
                            }
                        }

                        break;
                    default:
                        return false;
                }

                content.Report(ChartDiagnostics.InvalidChartValue);
                return true;
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name is "intervalClosed" or "underflow" or "overflow",
            isAlwaysKept: true);
    }

    private static BinLimit ReadLimit(ChartReadContext content, string name)
    {
        return ChartExAttributes.IsAutomatic(content, name) ? new BinLimit(BinLimitKind.Automatic, 0)
            : ChartExAttributes.ReadNumber(content, name) is { } value ? new BinLimit(BinLimitKind.Value, value)
            : default;
    }

    private static void AddBinning(ChartChildren children, HistogramBinning binning)
    {
        if (binning.Mode == HistogramBinMode.ByCategory)
        {
            children.Inline("aggregation", ChartSchema.Empty, null);
            return;
        }

        // Without the element PowerPoint draws one column for each value, so that automatic bins need it as well.
        if (binning.IsUnbinned)
        {
            return;
        }

        KeptChartContent? kept = children.FindKept("binning");
        children.Inline(
            "binning",
            s_binning,
            own =>
            {
                if (binning is { Mode: HistogramBinMode.BinWidth, BinWidth: { } width })
                {
                    own.Text("binSize", ChartValueFormatter.Format(width));
                }
                else if (binning is { Mode: HistogramBinMode.BinCount, BinCount: { } count })
                {
                    own.Text("binCount", ChartValueFormatter.Format(count));
                }
            },
            xml =>
            {
                ChartExAttributes.Write(xml, kept, "intervalClosed", ChartValueFormatter.Format(binning.Closure, s_closures), binning.Closure == BinIntervalClosure.Right);
                WriteLimit(xml, "underflow", binning.Underflow);
                WriteLimit(xml, "overflow", binning.Overflow);
            });
    }

    private static void WriteLimit(PptxXmlWriter xml, string name, BinLimit limit)
    {
        if (limit.Kind != BinLimitKind.None)
        {
            xml.WriteAttribute(name, limit.Kind == BinLimitKind.Automatic ? "auto" : ChartValueFormatter.Format(limit.Value));
        }
    }

    private static void ReadSubtotals(ChartReadContext content, ExtendedSeriesSettings settings, ChartSeries series)
    {
        ImmutableSortedSet<int>.Builder indices = ImmutableSortedSet.CreateBuilder<int>();
        content.ReadInto(settings, name =>
        {
            if (name != "idx")
            {
                return false;
            }

            if (content.ReadIndex(settings) is { } index)
            {
                _ = indices.Add(index);
            }

            return true;
        });
        series.Subtotals = indices.ToImmutable();
    }

    private static void ReadGeography(ChartReadContext content, RegionMapSettings map)
    {
        map.Projection = ChartExAttributes.ReadToken(content, "projectionType", s_projections) ?? RegionMapProjection.Automatic;
        map.Area = ChartExAttributes.ReadToken(content, "viewedRegionType", s_areas) ?? RegionMapArea.Automatic;
        map.CultureLanguage = content.Reader.GetAttribute("cultureLanguage");
        map.CultureRegion = content.Reader.GetAttribute("cultureRegion");
        map.LoadAttribution(content.Reader.GetAttribute("attribution"));
        content.ReadInto(
            map,
            isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name is "projectionType" or "viewedRegionType" or "cultureLanguage" or "cultureRegion" or "attribution",
            isAlwaysKept: true);
    }

    // The schema requires the culture and the attribution.
    private static void AddGeography(ChartChildren children, RegionMapSettings map)
    {
        if (map is { Projection: RegionMapProjection.Automatic, Area: RegionMapArea.Automatic, CultureLanguage: null, CultureRegion: null } && !children.WasRead(GeographyCacheMapper.Geography))
        {
            return;
        }

        children.Inline(GeographyCacheMapper.Geography, s_geography, null, xml =>
        {
            if (map.Projection != RegionMapProjection.Automatic)
            {
                xml.WriteAttribute("projectionType", ChartValueFormatter.Format(map.Projection, s_projections));
            }

            if (map.Area != RegionMapArea.Automatic)
            {
                xml.WriteAttribute("viewedRegionType", ChartValueFormatter.Format(map.Area, s_areas));
            }

            xml.WriteAttribute("cultureLanguage", map.CultureLanguage ?? string.Empty);
            xml.WriteAttribute("cultureRegion", map.CultureRegion ?? string.Empty);
            xml.WriteAttribute("attribution", map.Attribution ?? string.Empty);
        });
    }

    private static ColorScalePosition? ReadPosition(ChartReadContext content, ChartElement owner)
    {
        ColorScalePosition? position = null;
        content.ReadInto(owner, name =>
        {
            if (position is not null)
            {
                return false;
            }

            switch (name)
            {
                case "extremeValue":
                    position = default(ColorScalePosition);
                    return content.ReadEmpty(owner);
                case "number":
                    position = new ColorScalePosition(ColorScalePositionKind.Number, content.ReadDouble(owner) ?? 0);
                    return true;
                case "percent":
                    position = new ColorScalePosition(ColorScalePositionKind.Percent, content.ReadDouble(owner) ?? 0);
                    return true;
                default:
                    return false;
            }
        });
        return position;
    }

    private static void AddPosition(ChartChildren children, string name, ColorScalePosition? position)
    {
        if (position is not { } place)
        {
            return;
        }

        children.Inline(name, s_position, own =>
        {
            switch (place.Kind)
            {
                case ColorScalePositionKind.Number:
                    own.Double("number", place.Value);
                    break;
                case ColorScalePositionKind.Percent:
                    own.Double("percent", place.Value);
                    break;
                default:
                    own.Inline("extremeValue", ChartSchema.Empty, null);
                    break;
            }
        });
    }

    private static void AddColor(ChartChildren children, string name, ColorSpec? color)
    {
        if (color is null)
        {
            return;
        }

        children.Inline(name, s_color, own => own.Add("a:srgbClr", () =>
        {
            own.Writer.Use("a");
            if (!own.Writer.IsPlanning)
            {
                DrawingColorWriter.WriteChoice(own.Writer.Xml, color);
            }
        }));
    }

    private static void WriteFlag(PptxXmlWriter xml, ChartElement? kept, string name, bool value, bool absent)
    {
        ChartExAttributes.Write(xml, kept, name, ChartValueFormatter.Format(value), value == absent);
    }
}
