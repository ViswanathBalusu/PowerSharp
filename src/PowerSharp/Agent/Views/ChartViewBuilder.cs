// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The field <c>chart</c> of the frame of a chart (spec 16 section 12.1, FR-CHM-421 to 426). What a detail level adds goes into the same
/// object: Content the data, Layout the declared layout, Style the effective formatting and Full the settings and the workbook. Text of the
/// document stands in text values, which the representations escape.
/// </summary>
internal sealed partial class ChartViewBuilder : DeckViewContributor<ChartFrame>
{
    private static readonly DeckViewField s_chart = new("chart", DetailLevel.Content, DeckViewFieldKind.DocumentText);

    private ChartViewBuilder()
    {
    }

    internal static IDeckViewContributor[] All { get; } = [new ChartViewBuilder()];

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_chart];

    protected override void ContributeCore(ChartFrame node, DeckViewNodeBuilder builder)
    {
        // A chart part that cannot be read is described by its frame only.
        if (builder.Includes(s_chart) && node.Chart is { IsReadable: true } chart)
        {
            _ = builder.Set(s_chart, WithComputedLayout(Describe(chart, builder.Detail, builder.Options.ChartDataTables), node, builder));
        }
    }

    /// <summary>Gets how many points the description of a node's chart has, which is what a token budget can cut.</summary>
    internal static int PointsOf(DeckViewNode node)
    {
        return node.TryGetField(s_chart.Name, out DeckViewValue? chart) && chart.AsObject().TryGetValue("counts", out DeckViewValue? counts)
            ? (int)counts.AsObject()["points"].AsInteger()
            : 0;
    }

    /// <summary>Keeps the first points of each series and says so (FR-CHM-425).</summary>
    internal static DeckViewNode WithPoints(DeckViewNode node, int count)
    {
        var fields = new List<KeyValuePair<DeckViewField, DeckViewValue>>(node.Fields.Count);
        foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
        {
            fields.Add(new(field, ReferenceEquals(field, s_chart) ? Cut(value.AsObject(), count) : value));
        }

        return new DeckViewNode(node.Ref, [.. fields]);
    }

    private static DeckViewValue Cut(DeckViewObject chart, int count)
    {
        Members members = [];
        foreach ((string name, DeckViewValue value) in chart.Members)
        {
            members.Add(new(name, name switch
            {
                "categories" => First(value, count),
                "categoryLevels" => DeckViewValue.FromArray(value.AsArray().Select(level => First(level, count))),
                "series" => DeckViewValue.FromArray(value.AsArray().Select(series => CutSeries(series.AsObject(), count))),
                _ => value,
            }));
        }

        members.Add(new("truncated", DeckViewValue.FromBoolean(true)));
        return Object(members);
    }

    private static DeckViewValue CutSeries(DeckViewObject series, int count)
    {
        Members members = [];
        foreach ((string name, DeckViewValue value) in series.Members)
        {
            members.Add(new(name, name is "values" or "xValues" or "bubbleSizes" or "sizes" ? First(value, count) : value));
        }

        return Object(members);
    }

    private static DeckViewValue First(DeckViewValue array, int count)
    {
        return DeckViewValue.FromArray(array.AsArray().Take(count));
    }

    private static DeckViewValue Describe(Chart chart, DetailLevel detail, bool withDataTable)
    {
        IReadOnlyList<ChartSeries> series = chart.Series;
        ChartType type = chart.Type;
        ChartData data = chart.Data;
        int points = 0;
        foreach (ChartSeries item in series)
        {
            points = Math.Max(points, item.PointCount);
        }

        Members members =
        [
            new("ref", DeckViewValue.FromRef(chart.Ref)),
            new("type", Token(type)),
            new("kind", Token(chart.Kind)),
            new("title", DeckViewValue.FromText(chart.GetEffectiveTitle())),
        ];
        AddCategories(members, chart, series, points);
        members.Add(new("series", DeckViewValue.FromArray(series.Select(item => Series(chart, item, type == ChartType.Combination, detail)))));
        members.Add(new("axes", DeckViewValue.FromArray(chart.PlotArea.Axes.Where(static axis => !axis.IsDeleted || axis.Title is not null).Select(axis => Axis(chart, axis, detail)))));
        members.Add(new("dataSource", DeckViewValue.FromToken(data.SourceKind switch
        {
            ChartDataSourceKind.EmbeddedWorkbook => "embedded",
            ChartDataSourceKind.ExternalWorkbook => "external",
            _ => series.Count == 0 ? "none" : "literal",
        })));
        members.Add(new("counts", Object([new("series", DeckViewValue.FromInteger(series.Count)), new("points", DeckViewValue.FromInteger(points))])));
        if (chart.UserShapes is { } drawing)
        {
            AddList(members, "shapes", [.. drawing.Shapes.Select(shape => UserShape(drawing, shape))]);
        }

        if (detail >= DetailLevel.Layout)
        {
            AddLayout(members, chart);
        }

        if (detail >= DetailLevel.Style)
        {
            AddStyle(members, chart);
        }

        if (detail >= DetailLevel.Full)
        {
            AddFull(members, chart);
            AddSummary(members, chart, withDataTable);
        }

        return Object(members);
    }

    // A shape that is drawn on the chart (spec 16 section 5.12), with its place in fractions of the chart.
    private static DeckViewValue UserShape(ChartUserShapes drawing, Shape shape)
    {
        Members members =
        [
            new("ref", DeckViewValue.FromRef(ElementRef.TryOf(shape, out ElementRef? own) ? own : null)),
            new("name", DeckViewValue.FromText(shape.Name)),
        ];
        if (shape is AutoShape { TextBody: { } body } && body.GetPlainText() is { Length: > 0 } text)
        {
            members.Add(new("text", DeckViewValue.FromText(text)));
        }

        ChartShapeAnchor anchor = drawing.GetAnchor(shape);
        members.Add(new("from", Object([new("x", DeckViewValue.FromNumber(anchor.FromX)), new("y", DeckViewValue.FromNumber(anchor.FromY))])));
        if (anchor.ToX is { } x && anchor.ToY is { } y)
        {
            members.Add(new("to", Object([new("x", DeckViewValue.FromNumber(x)), new("y", DeckViewValue.FromNumber(y))])));
        }
        else
        {
            members.Add(new("width", DeckViewValue.FromInteger(anchor.Width.GetValueOrDefault().Emu)));
            members.Add(new("height", DeckViewValue.FromInteger(anchor.Height.GetValueOrDefault().Emu)));
        }

        return Object(members);
    }

    private static void AddCategories(Members members, Chart chart, IReadOnlyList<ChartSeries> series, int points)
    {
        ChartValues? categories = series.Select(static item => item.Categories).FirstOrDefault(static values => values.PointCount > 0);
        if (categories is null)
        {
            members.Add(new("categories", DeckViewValue.FromArray()));
            return;
        }

        int levels = Math.Max(categories.LevelCount, 1);
        IEnumerable<DeckViewValue> Level(int level)
        {
            return Enumerable.Range(0, points).Select(index => Label(chart, categories, index, level));
        }

        members.Add(new("categories", DeckViewValue.FromArray(Level(0))));
        if (levels > 1)
        {
            members.Add(new("categoryLevels", DeckViewValue.FromArray(Enumerable.Range(0, levels).Select(level => DeckViewValue.FromArray(Level(level))))));
        }
    }

    private static DeckViewValue Label(Chart chart, ChartValues categories, int index, int level)
    {
        if (index >= categories.PointCount)
        {
            return DeckViewValue.Null;
        }

        ChartValue value = categories.GetValue(index, level);
        return value.Kind switch
        {
            ChartValueKind.Blank => DeckViewValue.Null,
            ChartValueKind.Number => DeckViewValue.FromText(NumberFormatter.Format(value.Number, NumberFormatCode.Parse(value.FormatCode ?? categories.FormatCode ?? "General"), LegendEntryTexts.ContextOf(chart)).Text),
            _ => DeckViewValue.FromText(value.Text),
        };
    }

    private static DeckViewValue Series(Chart chart, ChartSeries series, bool combination, DetailLevel detail)
    {
        Members members =
        [
            new("ref", DeckViewValue.FromRef(series.Ref)),
            new("name", DeckViewValue.FromText(series.GetEffectiveName())),
        ];
        if (combination)
        {
            members.Add(new("type", Token(series.Type)));
        }

        members.Add(new("axisGroup", Token(series.Group.AxisGroup)));
        Members errors = [];
        List<DeckViewValue> failed = [];
        members.Add(new("values", Numbers(series.Values, failed)));
        if (failed.Count > 0)
        {
            members.Add(new("errors", DeckViewValue.FromArray(failed)));
        }

        if (series.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble)
        {
            members.Add(new("xValues", DeckViewValue.FromArray(Enumerable.Range(0, series.Categories.PointCount).Select(index => Value(series.Categories[index])))));
        }

        if (series.BubbleSizes is { } bubbles)
        {
            members.Add(new("bubbleSizes", Numbers(bubbles, null)));
        }

        if (series.Sizes is { } sizes)
        {
            members.Add(new("sizes", Numbers(sizes, null)));
        }

        if (detail >= DetailLevel.Style)
        {
            AddSeriesStyle(members, chart, series);
        }

        return Object(members);
    }

    // A number, or null for a blank; the points that hold an error are listed with it in errors.
    private static DeckViewValue Numbers(ChartValues values, List<DeckViewValue>? errors)
    {
        var numbers = new List<DeckViewValue>(values.PointCount);
        for (int index = 0; index < values.PointCount; index++)
        {
            ChartValue value = values[index];
            if (value.Kind == ChartValueKind.Error)
            {
                errors?.Add(Object([new("point", DeckViewValue.FromInteger(index)), new("error", DeckViewValue.FromText(value.Text))]));
            }

            numbers.Add(value.Kind == ChartValueKind.Number && double.IsFinite(value.Number) ? DeckViewValue.FromNumber(value.Number) : DeckViewValue.Null);
        }

        return DeckViewValue.FromArray(numbers);
    }

    private static DeckViewValue Value(ChartValue value)
    {
        return value.Kind switch
        {
            ChartValueKind.Number when double.IsFinite(value.Number) => DeckViewValue.FromNumber(value.Number),
            ChartValueKind.Text => DeckViewValue.FromText(value.Text),
            _ => DeckViewValue.Null,
        };
    }

    private static DeckViewValue Axis(Chart chart, ChartAxis axis, DetailLevel detail)
    {
        Members members =
        [
            new("ref", DeckViewValue.FromRef(chart.PlotArea.GetAxis(axis.Role) == axis ? axis.Ref : null)),
            new("role", DeckViewValue.FromToken(ChartRefFormatter.NameOf(axis.Role))),
            new("title", DeckViewValue.FromText(axis.Title?.GetEffectiveText())),
        ];
        if (detail >= DetailLevel.Layout)
        {
            AddAxisLayout(members, axis);
        }

        return Object(members);
    }

    private static DeckViewValue Token<T>(T value)
        where T : struct, Enum
    {
        string name = value.ToString();
        return DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..]);
    }

    private static DeckViewValue Object(Members members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static void Add(Members members, string name, double? value)
    {
        if (value is { } number && double.IsFinite(number))
        {
            members.Add(new(name, DeckViewValue.FromNumber(number)));
        }
    }

    private static void Add(Members members, string name, bool value)
    {
        members.Add(new(name, DeckViewValue.FromBoolean(value)));
    }
}
