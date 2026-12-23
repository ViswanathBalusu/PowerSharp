// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the detail level Layout adds: only what the chart declares (FR-CHM-422).</summary>
internal sealed partial class ChartViewBuilder
{
    private static void AddLayout(Members members, Chart chart)
    {
        Members legend = [];
        Add(legend, "visible", chart.Legend is not null);
        if (chart.Legend is { } shown)
        {
            legend.Add(new("position", Token(shown.Position)));
            Add(legend, "overlay", shown.Overlay);
            AddManual(legend, "layout", shown.Layout);
        }

        members.Add(new("legend", Object(legend)));
        if (chart.PlotArea.Layout is { } plot)
        {
            Members area = [];
            AddManual(area, "layout", plot);
            members.Add(new("plotArea", Object(area)));
        }

        AddManual(members, "titleLayout", chart.Title?.Layout);
    }

    private static void AddManual(Members members, string name, ManualLayout? layout)
    {
        if (layout is null)
        {
            return;
        }

        Members value = [new("target", Token(layout.Target)), new("xMode", Token(layout.XMode)), new("yMode", Token(layout.YMode))];
        Add(value, "x", layout.X);
        Add(value, "y", layout.Y);
        Add(value, "width", layout.Width);
        Add(value, "height", layout.Height);
        members.Add(new(name, Object(value)));
    }

    private static void AddAxisLayout(Members members, ChartAxis axis)
    {
        AxisScaling scaling = axis.Scaling;
        Add(members, "min", scaling.Minimum);
        Add(members, "max", scaling.Maximum);
        Add(members, "majorUnit", axis.MajorUnit);
        Add(members, "minorUnit", axis.MinorUnit);
        Add(members, "logBase", scaling.LogBase);
        Add(members, "reversed", scaling.Orientation == AxisOrientation.MaxMin);
        if (axis.NumberFormat is { } format)
        {
            members.Add(new("numberFormat", Object([new("code", DeckViewValue.FromText(format.FormatCode)), new("sourceLinked", DeckViewValue.FromBoolean(format.SourceLinked))])));
        }

        members.Add(new("crosses", Token(axis.Crosses)));
        Add(members, "crossesAt", axis.CrossesAt);
        if (axis.DisplayUnits is { } units)
        {
            if (units.BuiltIn is { } builtIn)
            {
                members.Add(new("displayUnits", Token(builtIn)));
            }
            else
            {
                Add(members, "displayUnits", units.Custom);
            }
        }

        Add(members, "tickLabelRotation", axis.TickLabelRotation?.Degrees);
        Add(members, "tickLabelSkip", axis.TickLabelSkip);
        Add(members, "deleted", axis.IsDeleted);
    }
}
