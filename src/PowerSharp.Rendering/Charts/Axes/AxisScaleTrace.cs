// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The rule that gives the bounds of an automatic axis. The numbers 1 to 5 are the rows of the table in spec 17 section 6.3.2.</summary>
internal enum AxisScaleRule
{
    /// <summary>A date or logarithmic axis, which has rules of its own.</summary>
    Other = 0,

    FromZeroUp = 1,

    AboveZero = 2,

    FromZeroDown = 3,

    BelowZero = 4,

    AroundZero = 5,

    /// <summary>All values are equal, or there are none (section 6.3.4).</summary>
    Constant = 6,

    /// <summary>All values are beyond a fixed bound (section 6.3.4).</summary>
    BeyondFixedBound = 7,
}

/// <summary>What a scaler decided about one axis (spec 17 section 6.17). A scaler fills it only when somebody asks for a trace.</summary>
internal sealed class AxisScaleTrace
{
    internal AxisScaleRule Rule { get; set; }

    internal DataRange? Data { get; set; }

    /// <summary>Gets or sets the range that the axis has to be longer than to start at zero.</summary>
    internal double Threshold { get; set; } = double.NaN;

    /// <summary>Gets or sets the room that a label needs along the axis.</summary>
    internal double LabelExtent { get; set; } = double.NaN;

    /// <summary>Gets or sets the most intervals that the axis has room for.</summary>
    internal double Budget { get; set; } = double.NaN;

    /// <summary>Gets or sets the unit before it was rounded up to a nice number.</summary>
    internal double RawStep { get; set; } = double.NaN;

    /// <summary>Hands the decisions about bounds and unit over; what the file fixes is no decision.</summary>
    internal void AddTo(ChartLayoutTrace trace, AxisRole role, AxisExtent extent, AxisScale scale, AxisScaleOptions options)
    {
        if (options.HasInconsistentBounds)
        {
            trace.Set(
                ChartDecisionKind.LayoutFallback,
                role,
                "The fixed minimum is not below the fixed maximum, and both are automatic.",
                ("minimum", options.Minimum!.Value),
                ("maximum", options.Maximum!.Value),
                ("usedMinimum", scale.Minimum),
                ("usedMaximum", scale.Maximum));
        }

        if (scale.MinimumIsAuto || scale.MaximumIsAuto)
        {
            trace.Set(
                ChartDecisionKind.ScaleRule,
                role,
                Explain(scale),
                ("row", (int)Rule),
                ("dataMinimum", Data?.Minimum ?? double.NaN),
                ("dataMaximum", Data?.Maximum ?? double.NaN),
                ("range", Data is { } data ? data.Maximum - data.Minimum : double.NaN),
                ("threshold", Threshold),
                ("minimum", scale.Minimum),
                ("maximum", scale.Maximum));
        }

        if (scale.MajorUnitIsAuto)
        {
            trace.Set(
                ChartDecisionKind.IntervalBudget,
                role,
                "The major unit is the smallest one whose labels have room.",
                ("axisLength", extent.Length),
                ("labelExtent", LabelExtent),
                ("budget", Budget),
                ("rawStep", RawStep),
                ("unit", scale.MajorUnit));
        }
    }

    private string Explain(AxisScale scale)
    {
        return Rule switch
        {
            AxisScaleRule.FromZeroUp => "The values differ much compared to their size, and the axis starts at zero.",
            AxisScaleRule.AboveZero => "The values differ little compared to their size, and the axis does not start at zero.",
            AxisScaleRule.FromZeroDown => "The values differ much compared to their size, and the axis ends at zero.",
            AxisScaleRule.BelowZero => "The values differ little compared to their size, and the axis does not end at zero.",
            AxisScaleRule.AroundZero => "The values are on both sides of zero.",
            AxisScaleRule.Constant => Data is null ? "There are no values, and the axis is that of the value 1." : "All values are equal, and the axis contains zero.",
            AxisScaleRule.BeyondFixedBound => "All values are beyond the fixed bound.",
            _ => scale.LogBase is not null ? "The bounds are whole powers of the base, and the axis contains 1." : "The bounds are the first and the last date in the base unit.",
        };
    }
}
