// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>A graphic frame that holds a chart (spec 16 section 3.3, FR-CHM-001).</summary>
/// <remarks>The chart part of a file is read when <see cref="Chart"/> is first asked for, which can be done on several threads. That is no change of the presentation.</remarks>
public sealed class ChartFrame : GraphicFrame, IPreviewImageOwner
{
    private readonly Lock _gate = new();
    private Func<ChartFrame, Chart>? _read;
    private Chart? _chart;
    private PictureFill? _preview;

    /// <summary>Initializes a frame whose chart is read later.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c>.</param>
    /// <param name="kind">The kind of the chart.</param>
    /// <param name="read">Gives the detached chart. It can run once for each clone of the frame.</param>
    internal ChartFrame(string graphicDataUri, ChartKind kind, Func<ChartFrame, Chart> read)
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
                    Volatile.Write(ref _chart, Adopt(_read!(this)));
                    _read = null;
                }

                return _chart;
            }
        }
    }

    /// <summary>Gets the chart when it was read, without reading it.</summary>
    internal Chart? ChartIfRead => Volatile.Read(ref _chart);

    /// <summary>Gets or sets the ODF document that the chart was read from, or <see langword="null"/>. It says what the model has no place for, and counts while nobody has changed the chart.</summary>
    internal OleEmbeddedData? OdfDocument { get; set; }

    /// <summary>Gets or sets the picture that the file has for programs that cannot draw the chart. A changed chart has none.</summary>
    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => ChartIfRead?.IsChanged == true ? null : _preview;
        set => ModelProperty.Set(this, ref _preview, value);
    }

    /// <summary>Copies the frame with its chart. A chart that was not read yet is read by each copy on its own.</summary>
    /// <param name="cloner">What the copy of the chart translates, or <see langword="null"/> for a copy in the same presentation.</param>
    /// <param name="onTextCloned">Gets each text of the chart with its copy.</param>
    /// <returns>The detached copy.</returns>
    internal ChartFrame CopyFrame(ChartCloner? cloner, Action<TextBody, TextBody> onTextCloned)
    {
        if (cloner is null)
        {
            lock (_gate)
            {
                if (_chart is null)
                {
                    return new ChartFrame(GraphicDataUri, ChartKind, _read!);
                }
            }
        }

        var copy = new ChartFrame(GraphicDataUri, (cloner ?? new ChartCloner(onTextCloned: onTextCloned)).Clone(Chart));
        if (cloner is null && OdfDocument is not null && !Chart.IsChanged)
        {
            // Within the presentation the document and the picture are the same files.
            copy.OdfDocument = OdfDocument;
            copy._preview = _preview;
            copy.Chart.MarkLoaded();
        }

        return copy;
    }
}
