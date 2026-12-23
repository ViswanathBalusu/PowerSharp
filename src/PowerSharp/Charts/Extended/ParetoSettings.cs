// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;

namespace PowerSharp.Charts;

/// <summary>The settings of the columns of a Pareto chart and of the line that belongs to them. The line is a series of its own in a file (<c>cx:series</c> with <c>ownerIdx</c>), and part of its columns here.</summary>
public sealed class ParetoSettings : ExtendedSeriesSettings
{
    private HistogramBinning? _binning;
    private ParetoLine? _line;

    internal ParetoSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.ClusteredColumn;

    /// <summary>Gets the format of the line.</summary>
    public ChartElementFormat LineFormat => Line.Format;

    /// <summary>Gets the bins of the columns.</summary>
    public HistogramBinning? Binning => Part(ref _binning, static () => new HistogramBinning());

    /// <summary>Gets the line.</summary>
    internal ParetoLine Line => Part(ref _line, static () => new ParetoLine());

    /// <summary>Gets or sets a value indicating whether the file has the columns without a line. A format of the line brings one.</summary>
    internal bool WasReadWithoutLine { get; set; }

    /// <summary>Gets a value indicating whether the columns have a line.</summary>
    internal bool HasLine => !WasReadWithoutLine || _line is { Format.IsDeclared: true };

    /// <summary>Takes what was read.</summary>
    /// <param name="binning">The bins, or <see langword="null"/>.</param>
    /// <param name="line">The line, or <see langword="null"/>.</param>
    internal void Load(HistogramBinning? binning, ParetoLine? line)
    {
        SetPart(ref _binning, binning);
        SetPart(ref _line, line);
        WasReadWithoutLine = line is null;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ParetoSettings { WasReadWithoutLine = WasReadWithoutLine };
        copy._binning = cloner.Child(copy, _binning);
        copy._line = cloner.Child(copy, _line);
        return copy;
    }
}

/// <summary>The line of a Pareto chart (<c>cx:series@layoutId="paretoLine"</c>).</summary>
internal sealed class ParetoLine : ChartElement
{
    private ChartElementFormat? _format;

    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets or sets the unique ID, or <see langword="null"/>.</summary>
    public string? UniqueId { get; set; }

    /// <summary>Gets or sets <c>formatIdx</c>, or <see langword="null"/>.</summary>
    public int? FormatIndex { get; set; }

    /// <summary>Gets or sets <c>ownerIdx</c>, or <see langword="null"/>.</summary>
    public int? OwnerIndex { get; set; }

    /// <summary>Gets or sets a value indicating whether the file names the columns by their format index instead of their position.</summary>
    public bool IsOwnerByFormatIndex { get; set; }

    /// <summary>Gets or sets <c>hidden</c>.</summary>
    public bool IsHidden { get; set; }

    /// <summary>Gets or sets the place among the series of the file, or <see langword="null"/> for a new line, which follows its columns.</summary>
    public int? Order { get; set; }

    /// <summary>Gets or sets the axes, or <see langword="null"/> for those of the group.</summary>
    public ImmutableArray<uint>? AxisIds { get; set; }

    internal override string DiagnosticName => "Pareto line";

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ParetoLine { UniqueId = UniqueId, FormatIndex = FormatIndex, OwnerIndex = OwnerIndex, IsOwnerByFormatIndex = IsOwnerByFormatIndex, IsHidden = IsHidden, Order = Order, AxisIds = AxisIds };
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
