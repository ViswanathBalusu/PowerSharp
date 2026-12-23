// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Themes;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the detail level Style adds: the effective formatting (FR-CHM-423).</summary>
internal sealed partial class ChartViewBuilder
{
    private static EffectiveTheme? ThemeOf(Chart chart)
    {
        return LayoutContributor.PageOf(chart.Frame)?.GetEffectiveTheme();
    }

    private static void AddStyle(Members members, Chart chart)
    {
        members.Add(new("style", DeckViewValue.FromInteger(chart.Style.Number)));
        List<DeckViewValue> points = [];
        if (ThemeOf(chart) is { } theme)
        {
            foreach (ChartSeries series in chart.Series)
            {
                foreach (DataPointFormat point in series.PointFormats)
                {
                    points.Add(Object(
                    [
                        new("ref", DeckViewValue.FromText(series.Ref.ToString() + "/point:" + point.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                        new("fill", Object(StyleContributor.FillMembers(point.Format.GetEffective().Fill.Value, theme))),
                    ]));
                }
            }
        }

        if (points.Count > 0)
        {
            members.Add(new("points", DeckViewValue.FromArray(points)));
        }

        PowerSharp.RichText.EffectiveRunProperties run = chart.TextFormat.GetEffective();
        Members font =
        [
            new("family", DeckViewValue.FromText(run.Latin.Typeface)),
            new("size", DeckViewValue.FromNumber(run.Size.ToPoints())),
        ];
        if (run.Fill is SolidFill solid && ThemeOf(chart) is { } colors)
        {
            font.Add(new("color", StyleContributor.ColorOf(solid.Color, colors)));
        }

        members.Add(new("font", Object(font)));
    }

    private static void AddSeriesStyle(Members members, Chart chart, ChartSeries series)
    {
        if (ThemeOf(chart) is not { } theme)
        {
            return;
        }

        EffectiveShapeFormat format = series.Format.GetEffective();
        members.Add(new("fill", Object(StyleContributor.FillMembers(format.Fill.Value, theme))));
        if (format.Line.IsVisible)
        {
            Members line = StyleContributor.FillMembers(format.Line.Fill.Value, theme);
            line.Add(new("width", DeckViewValue.FromNumber(format.Line.Width.Value.ToPoints())));
            members.Add(new("line", Object(line)));
        }

        if (series.Marker is { } marker)
        {
            Members value = [new("symbol", Token(marker.Symbol))];
            Add(value, "size", marker.Size);
            members.Add(new("marker", Object(value)));
        }
    }
}
