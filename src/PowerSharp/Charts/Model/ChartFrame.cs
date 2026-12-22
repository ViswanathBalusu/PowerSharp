// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>A graphic frame that holds a chart (spec 16 section 3.3, FR-CHM-001).</summary>
/// <remarks>The chart part of a file is read when <see cref="Chart"/> is first asked for, which can be done on several threads. That is no change of the presentation.</remarks>
public sealed class ChartFrame : GraphicFrame
{
    private readonly Lock _gate = new();
    private Func<Chart>? _read;
    private Chart? _chart;

    /// <summary>Initializes a frame whose chart is read later.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c>.</param>
    /// <param name="kind">The kind of the chart.</param>
    /// <param name="read">Gives the detached chart.</param>
    internal ChartFrame(string graphicDataUri, ChartKind kind, Func<Chart> read)
        : base(graphicDataUri)
    {
        ChartKind = kind;
        _read = read;
    }

    /// <summary>Initializes a frame with a chart.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c>.</param>
    /// <param name="chart">The detached chart.</param>
    internal ChartFrame(string graphicDataUri, Chart chart)
        : base(graphicDataUri)
    {
        ChartKind = chart.Kind;
        _chart = Adopt(chart);
    }

    /// <summary>Gets <see cref="ShapeKind.Chart"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Chart;

    /// <summary>Gets the kind of the chart without reading its part.</summary>
    public ChartKind ChartKind { get; }

    /// <summary>Gets the chart, which the frame owns for its whole life.</summary>
    public Chart Chart
    {
        get
        {
            if (Volatile.Read(ref _chart) is { } chart)
            {
                return chart;
            }

            lock (_gate)
            {
                if (_chart is null)
                {
                    Volatile.Write(ref _chart, Adopt(_read!()));
                    _read = null;
                }

                return _chart;
            }
        }
    }

    /// <summary>Gets the chart when it was read, without reading it.</summary>
    internal Chart? ChartIfRead => Volatile.Read(ref _chart);
}
