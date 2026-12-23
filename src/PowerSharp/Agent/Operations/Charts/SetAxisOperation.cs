// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Rotations are degrees, as the agent writes them (spec 16 section 12.3).

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Spreadsheet;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>A number format of an axis or of data labels.</summary>
public sealed record ChartNumberFormatJson
{
    /// <summary>Gets the format code, such as <c>#,##0</c>.</summary>
    public required string Code { get; init; }

    /// <summary>Gets a value indicating whether the format follows the cells.</summary>
    public bool SourceLinked { get; init; }
}

/// <summary>Changes an axis (spec 16 section 12.3).</summary>
public sealed record SetAxisOperation() : DeckOperation("setAxis")
{
    /// <summary>Gets the ref of the axis.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the axis shows.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the title, or <see langword="null"/> to remove it.</summary>
    [JsonConverter(typeof(ChartElementOrNullConverter))]
    public JsonElement? Title { get; init; }

    /// <summary>Gets the minimum, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Min { get; init; }

    /// <summary>Gets the maximum, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Max { get; init; }

    /// <summary>Gets the major unit, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement MajorUnit { get; init; }

    /// <summary>Gets the minor unit, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement MinorUnit { get; init; }

    /// <summary>Gets the base of a logarithmic scale from 2 to 1000, or <see langword="null"/> for a linear one.</summary>
    [JsonConverter(typeof(ChartElementOrNullConverter))]
    public JsonElement? LogBase { get; init; }

    /// <summary>Gets a value indicating whether the axis runs from the largest value down.</summary>
    public bool? Reversed { get; init; }

    /// <summary>Gets the number format of the labels.</summary>
    public ChartNumberFormatJson? NumberFormat { get; init; }

    /// <summary>Gets where the tick labels are.</summary>
    [JsonConverter(typeof(ChartTickLabelPositionConverter))]
    public TickLabelPosition? TickLabelPosition { get; init; }

    /// <summary>Gets the major tick marks.</summary>
    [JsonConverter(typeof(ChartTickMarkConverter))]
    public TickMark? MajorTickMark { get; init; }

    /// <summary>Gets the minor tick marks.</summary>
    [JsonConverter(typeof(ChartTickMarkConverter))]
    public TickMark? MinorTickMark { get; init; }

    /// <summary>Gets a value indicating whether there are major gridlines.</summary>
    public bool? MajorGridlines { get; init; }

    /// <summary>Gets a value indicating whether there are minor gridlines.</summary>
    public bool? MinorGridlines { get; init; }

    /// <summary>Gets where the other axis crosses: <c>autoZero</c>, <c>max</c>, <c>min</c> or a number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Crosses { get; init; }

    /// <summary>Gets the display units: <c>none</c>, a built-in name such as <c>thousands</c>, or a number above 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement DisplayUnits { get; init; }

    /// <summary>Gets the rotation of the tick labels in degrees from -90 to 90.</summary>
    public double? LabelRotation { get; init; }

    /// <summary>Gets every how many categories a label shows, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement TickLabelSkip { get; init; }

    /// <summary>Gets every how many categories a tick mark shows, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement TickMarkSkip { get; init; }

    /// <summary>Gets the kind of a category axis: <c>text</c>, <c>date</c> or <c>auto</c>.</summary>
    public string? CategoryType { get; init; }

    /// <summary>Gets the base unit of a date axis.</summary>
    [JsonConverter(typeof(ChartTimeUnitConverter))]
    public TimeUnit? BaseTimeUnit { get; init; }

    /// <summary>Gets the side of the plot area the axis is on.</summary>
    [JsonConverter(typeof(ChartAxisPositionConverter))]
    public AxisPosition? Position { get; init; }

    /// <summary>Gets the font size of the labels in points.</summary>
    public double? FontSize { get; init; }
}

internal static class SetAxisOperations
{
    public static void Validate(SetAxisOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is not { } path)
        {
            return;
        }

        if (path.Node is not ChartAxis)
        {
            Report(
                context, ChartErrorCodes.AxisNotFound, "/target", "The target is not an axis.", operation.Target, path.Node.GetType().Name, "an axis",
                "Use a ref such as .../chart/axis:value; a secondary axis is made with setSeriesType and the axis group secondary.");
            return;
        }

        _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    public static void Apply(SetAxisOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    /// <summary>Checks a format code and gives it to the model.</summary>
    public static AxisNumberFormat? Format(ChartNumberFormatJson format, string pointer, ChartFault fault)
    {
        var code = NumberFormatCode.Parse(format.Code);
        if (code.Errors.Count > 0)
        {
            fault(ChartErrorCodes.InvalidNumberFormat, pointer + "/code", "The number format code is not valid.", "a number format code", format.Code, code.Errors[0].ToString());
            return null;
        }

        return new AxisNumberFormat(format.Code, format.SourceLinked);
    }

    // A number, or null for auto; false after a fault.
    private static bool TryAuto(JsonElement value, string pointer, ChartFault fault, out double? number)
    {
        number = null;
        if (value.ValueKind == JsonValueKind.Number)
        {
            number = value.GetDouble();
            if (double.IsFinite(number.Value))
            {
                return true;
            }
        }
        else if (value.ValueKind == JsonValueKind.String && value.GetString() == "auto")
        {
            return true;
        }

        fault(ChartErrorCodes.OutOfRange, pointer, "Give a number or auto.", "a number or auto", value.ToString());
        return false;
    }

    private static void Edit(SetAxisOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartAxis axis = chart.PlotArea.GetAxis(path.Axis!.Value)!;
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault) || !EditScale(operation, axis, fault))
        {
            return;
        }

        if (operation.Visible is { } visible)
        {
            axis.IsDeleted = !visible;
        }

        if (operation.Title is { ValueKind: JsonValueKind.Null })
        {
            axis.RemoveTitle();
        }
        else if (operation.Title is { } title)
        {
            if (title.ValueKind != JsonValueKind.String)
            {
                fault(ChartErrorCodes.DataShapeInvalid, "/title", "The title is a string or null.", "a string", title.ValueKind.ToString());
                return;
            }

            _ = axis.SetTitle(title.GetString()!);
        }

        if (operation.NumberFormat is { } format)
        {
            if (Format(format, "/numberFormat", fault) is not { } code)
            {
                return;
            }

            axis.NumberFormat = code;
        }

        axis.TickLabelPosition = operation.TickLabelPosition ?? axis.TickLabelPosition;
        axis.MajorTickMark = operation.MajorTickMark ?? axis.MajorTickMark;
        axis.MinorTickMark = operation.MinorTickMark ?? axis.MinorTickMark;
        if (operation.MajorGridlines is not null || operation.MinorGridlines is not null)
        {
            axis.SetGridlines(operation.MajorGridlines ?? axis.MajorGridlines is not null, operation.MinorGridlines ?? axis.MinorGridlines is not null);
        }

        if (operation.LabelRotation is { } degrees)
        {
            if (!(degrees >= -90 && degrees <= 90))
            {
                fault(ChartErrorCodes.OutOfRange, "/labelRotation", "The rotation of labels is from -90 to 90 degrees.", "-90 to 90", Say($"{degrees}"));
                return;
            }

            axis.TickLabelRotation = Angle.FromDegrees(degrees);
        }

        if (operation.Position is { } position)
        {
            axis.Position = position;
        }

        _ = ChartTextSupport.Format(axis, new RunFormatJson { Size = operation.FontSize });
    }

    private static bool EditScale(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        bool isValue = axis.Kind is AxisKind.Value or AxisKind.Date;
        foreach ((JsonElement given, string pointer, bool wantsValue) in new[]
        {
            (operation.Min, "/min", true), (operation.Max, "/max", true), (operation.MajorUnit, "/majorUnit", true), (operation.MinorUnit, "/minorUnit", true),
            (operation.LogBase ?? default, "/logBase", true), (operation.DisplayUnits, "/displayUnits", true),
            (operation.TickLabelSkip, "/tickLabelSkip", false), (operation.TickMarkSkip, "/tickMarkSkip", false),
        })
        {
            if (given.ValueKind != JsonValueKind.Undefined && wantsValue != (wantsValue ? isValue : axis.Kind == AxisKind.Value))
            {
                fault(
                    ChartErrorCodes.NotSupportedByKind, pointer, "The property does not apply to this kind of axis.",
                    wantsValue ? "a value or date axis" : "a category or series axis", axis.Kind.ToString());
                return false;
            }
        }

        AxisScaling scaling = axis.Scaling;
        if (operation.Min.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.Min, "/min", fault, out double? minimum))
            {
                return false;
            }

            scaling = scaling with { Minimum = minimum };
        }

        if (operation.Max.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.Max, "/max", fault, out double? maximum))
            {
                return false;
            }

            scaling = scaling with { Maximum = maximum };
        }

        if (operation.LogBase is { } logText)
        {
            double? logBase = logText.ValueKind == JsonValueKind.Number ? logText.GetDouble() : null;
            if (logText.ValueKind != JsonValueKind.Null && !(logBase >= 2 && logBase <= 1000))
            {
                fault(ChartErrorCodes.OutOfRange, "/logBase", "The base of a logarithmic scale is from 2 to 1000, or null.", "2 to 1000 or null", logText.ToString());
                return false;
            }

            scaling = scaling with { LogBase = logBase };
        }

        if (operation.Reversed is { } reversed)
        {
            scaling = scaling with { Orientation = reversed ? AxisOrientation.MaxMin : AxisOrientation.MinMax };
        }

        if (scaling.Minimum >= scaling.Maximum)
        {
            fault(ChartErrorCodes.OutOfRange, operation.Min.ValueKind == JsonValueKind.Undefined ? "/max" : "/min", "The minimum of an axis is less than its maximum.", "min less than max");
            return false;
        }

        if (scaling != axis.Scaling)
        {
            axis.Scaling = scaling;
        }

        if (operation.MajorUnit.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.MajorUnit, "/majorUnit", fault, out double? major))
            {
                return false;
            }

            axis.MajorUnit = major;
        }

        if (operation.MinorUnit.ValueKind != JsonValueKind.Undefined)
        {
            if (!TryAuto(operation.MinorUnit, "/minorUnit", fault, out double? minor))
            {
                return false;
            }

            axis.MinorUnit = minor;
        }

        return EditSkips(operation, axis, fault) && EditCrossing(operation, axis, fault) && EditUnits(operation, axis, fault);
    }

    private static bool EditSkips(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        foreach ((JsonElement given, string pointer, bool labels) in new[] { (operation.TickLabelSkip, "/tickLabelSkip", true), (operation.TickMarkSkip, "/tickMarkSkip", false) })
        {
            if (given.ValueKind == JsonValueKind.Undefined)
            {
                continue;
            }

            if (!TryAuto(given, pointer, fault, out double? number))
            {
                return false;
            }

            if (number is { } skip && !(skip >= 1 && skip <= int.MaxValue && skip == Math.Floor(skip)))
            {
                fault(ChartErrorCodes.OutOfRange, pointer, "A skip is a whole number of 1 or more, or auto.", "1 or more", given.ToString());
                return false;
            }

            if (labels)
            {
                axis.TickLabelSkip = (int?)number;
            }
            else
            {
                axis.TickMarkSkip = (int?)number;
            }
        }

        if (operation.BaseTimeUnit is { } unit)
        {
            axis.BaseTimeUnit = unit;
        }

        switch (operation.CategoryType)
        {
            case null:
                return true;
            case "text":
                axis.SetCategoryKind(AxisKind.Category);
                return true;
            case "date":
                axis.SetCategoryKind(AxisKind.Date);
                return true;
            case "auto":
                axis.SetCategoryKindAutomatically();
                return true;
            default:
                fault(ChartErrorCodes.OutOfRange, "/categoryType", "The category type is text, date or auto.", "text, date or auto", operation.CategoryType);
                return false;
        }
    }

    private static bool EditCrossing(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        JsonElement given = operation.Crosses;
        if (given.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        if (given.ValueKind == JsonValueKind.Number)
        {
            axis.Crosses = AxisCrosses.Value;
            axis.CrossesAt = given.GetDouble();
            return true;
        }

        AxisCrosses? crosses = given.ValueKind == JsonValueKind.String
            ? given.GetString() switch { "autoZero" => AxisCrosses.AutoZero, "max" => AxisCrosses.Maximum, "min" => AxisCrosses.Minimum, _ => null }
            : null;
        if (crosses is not { } value)
        {
            fault(ChartErrorCodes.OutOfRange, "/crosses", "The crossing is autoZero, max, min or a number.", "autoZero, max, min or a number", given.ToString());
            return false;
        }

        axis.CrossesAt = null;
        axis.Crosses = value;
        return true;
    }

    private static bool EditUnits(SetAxisOperation operation, ChartAxis axis, ChartFault fault)
    {
        JsonElement given = operation.DisplayUnits;
        if (given.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        if (given.ValueKind == JsonValueKind.Number && given.GetDouble() > 0 && double.IsFinite(given.GetDouble()))
        {
            axis.DisplayUnits = new DisplayUnits(given.GetDouble(), showLabel: true);
            return true;
        }

        if (given.ValueKind == JsonValueKind.String)
        {
            string name = given.GetString()!;
            if (name == "none")
            {
                axis.DisplayUnits = null;
                return true;
            }

            if (name.Length > 0 && char.IsAsciiLetter(name[0]) && !name.Contains(',', StringComparison.Ordinal) && Enum.TryParse(name, ignoreCase: true, out BuiltInDisplayUnit unit))
            {
                axis.DisplayUnits = new DisplayUnits(unit, showLabel: true);
                return true;
            }
        }

        fault(ChartErrorCodes.OutOfRange, "/displayUnits", "The display units are none, a built-in name or a number above 0.", "none, thousands, millions, ... or a number", given.ToString());
        return false;
    }
}
