// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The kind of shape that <see cref="AddChartShapeOperation"/> creates.</summary>
public enum AddChartShapeKind
{
    /// <summary>A preset shape.</summary>
    AutoShape,

    /// <summary>A text box.</summary>
    TextBox,

    /// <summary>A straight line.</summary>
    Line,
}

/// <summary>A point of a chart as fractions of its width and height, from the top-left corner.</summary>
public sealed record ChartPointJson
{
    /// <summary>Gets the fraction of the width, from 0 to 1.</summary>
    public required double X { get; init; }

    /// <summary>Gets the fraction of the height, from 0 to 1.</summary>
    public required double Y { get; init; }
}

/// <summary>Draws a shape on a chart, above all of its elements (spec 16 sections 5.12 and 12.3). It moves and scales with the chart.</summary>
public sealed record AddChartShapeOperation() : DeckOperation("addChartShape")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the kind of shape.</summary>
    [JsonConverter(typeof(AddChartShapeKindConverter))]
    public required AddChartShapeKind Kind { get; init; }

    /// <summary>Gets the first corner of the shape, or the start of a line.</summary>
    public required ChartPointJson From { get; init; }

    /// <summary>Gets the opposite corner of the shape, or the end of a line.</summary>
    public required ChartPointJson To { get; init; }

    /// <summary>Gets the <c>ST_ShapeType</c> token of an auto shape (default <c>rect</c>).</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the name, 1 to 255 characters.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the alternative text, up to 4,000 characters.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets the text of an auto shape or text box.</summary>
    public TextContentJson? Text { get; init; }
}

internal sealed class AddChartShapeKindConverter() : JsonStringEnumConverter<AddChartShapeKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class AddChartShapeOperations
{
    public static void Validate(AddChartShapeOperation operation, ValidationContext context)
    {
        int errors = context.Errors.Count;
        AddShapeOperations.CheckNames(context, operation.Name, operation.AltText, null);
        if (operation.Text is { } text)
        {
            TextContent.Validate(text, context, "/text");
        }

        if (operation.Preset is { } token && !PresetShapeTokens.TryParse(token, out _))
        {
            _ = ShapeOperationErrors.Report(context, "/preset", ShapeOperationErrors.UnknownPreset(token, [.. PresetCatalog.Suggest(token).Select(static entry => (entry.Token, entry.Name))]));
        }

        if (context.Errors.Count == errors && TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(AddChartShapeOperation operation, ApplyContext context)
    {
        ChartPath path = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        Shape shape = path.Chart.UserShapes!.Shapes[^1];
        if (operation.Text is { } text && shape is AutoShape { TextBody: { } body })
        {
            TextContent.Apply(text, body, context);
        }

        context.ReportCreated(ElementRef.Of(shape));
    }

    private static void Edit(AddChartShapeOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        if (chart.Kind == ChartKind.Extended)
        {
            fault(ChartErrorCodes.ExtendedNotSupported, "/target", "An extended chart cannot have shapes of its own.", "a classic chart", hint: "Put the shape on the slide with addShape.");
            return;
        }

        if (operation.Kind != AddChartShapeKind.AutoShape && operation.Preset is not null)
        {
            fault(ChartErrorCodes.DataShapeInvalid, "/preset", "Only an auto shape takes a preset.", "no preset", operation.Preset, "Leave preset out, or use the kind autoShape.");
            return;
        }

        if (operation.Kind == AddChartShapeKind.Line && operation.Text is not null)
        {
            fault(ChartErrorCodes.DataShapeInvalid, "/text", "A line has no text.", "no text", hint: "Add a text box for the text.");
            return;
        }

        if (!Check(operation.From.X, "/from/x", fault) || !Check(operation.From.Y, "/from/y", fault) || !Check(operation.To.X, "/to/x", fault) || !Check(operation.To.Y, "/to/y", fault))
        {
            return;
        }

        int limit = ChartLimits.Of(path.Chart).MaxChartUserShapes;
        if ((chart.UserShapes?.Tree.Descendants().Count() ?? 0) >= limit)
        {
            fault(ChartErrorCodes.LimitExceeded, "/target", Say($"The chart has {limit} shapes, the most that MaxChartUserShapes allows."), Say($"fewer than {limit} shapes"));
            return;
        }

        // The copy that the validation edits is in no frame.
        Size2D size = path.Chart.Frame.GetEffectiveFrame().Value.Extent;
        var anchor = new ChartShapeAnchor(
            ChartShapeAnchorKind.RelativeSize,
            Math.Min(operation.From.X, operation.To.X),
            Math.Min(operation.From.Y, operation.To.Y),
            Math.Max(operation.From.X, operation.To.X),
            Math.Max(operation.From.Y, operation.To.Y),
            null,
            null);
        Rect2D bounds = anchor.GetBounds(size);
        ChartUserShapes drawing = chart.GetOrCreateUserShapes();
        Shape shape = operation.Kind switch
        {
            AddChartShapeKind.TextBox => drawing.Shapes.AddTextBox(bounds),
            AddChartShapeKind.Line => AddLine(drawing, bounds, operation.From, operation.To),
            _ => drawing.Shapes.AddAutoShape(operation.Preset is { } token && PresetShapeTokens.TryParse(token, out PresetShape preset) ? preset : PresetShape.Rectangle, bounds),
        };
        drawing.SetAnchor(shape, anchor);
        if (operation.Name is { } name)
        {
            shape.Name = name;
        }

        if (operation.AltText is { } altText)
        {
            shape.AltText = altText;
        }
    }

    // The direction does not come from the box, which has no size when the chart has none.
    private static Connector AddLine(ChartUserShapes drawing, Rect2D bounds, ChartPointJson from, ChartPointJson to)
    {
        Connector line = drawing.Shapes.AddLine(new Point2D(bounds.X, bounds.Y), new Point2D(bounds.X + bounds.Width, bounds.Y + bounds.Height));
        if (to.X < from.X || to.Y < from.Y)
        {
            line.Transform = new DeclaredTransform(null, null, null, to.X < from.X ? true : null, to.Y < from.Y ? true : null);
        }

        return line;
    }

    private static bool Check(double fraction, string pointer, ChartFault fault)
    {
        if (fraction is >= 0 and <= 1)
        {
            return true;
        }

        fault(ChartErrorCodes.OutOfRange, pointer, "A point of a chart is given as fractions from 0 to 1.", "0 to 1", fraction.ToString(CultureInfo.InvariantCulture), "Divide the distance from the left or top edge of the chart by its width or height.");
        return false;
    }
}
