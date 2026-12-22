// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The formatting that one point declares (<c>c:dPt</c>). A member that is <see langword="null"/> is that of the series.</summary>
public sealed class DataPointFormat : ChartElement, ISparseChartElement
{
    private ChartElementFormat? _format;
    private Marker? _marker;
    private int? _explosion;
    private bool? _invertIfNegative;
    private bool? _bubble3D;
    private PictureOptions? _pictureOptions;

    internal DataPointFormat(int index)
    {
        Index = index;
    }

    /// <summary>Gets the index of the point.</summary>
    public int Index { get; private set; }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the marker, or <see langword="null"/>.</summary>
    public Marker? Marker => _marker;

    /// <summary>Gets or sets how far the slice is from the center in percent of the radius. For the pie family.</summary>
    /// <exception cref="System.InvalidOperationException">The kind of the group has no slices.</exception>
    public int? Explosion
    {
        get => _explosion;
        set
        {
            Require(ChartSeriesFeatures.Explosion, nameof(Explosion));
            SetInRange(ref _explosion, value, 0, int.MaxValue);
        }
    }

    /// <summary>Gets or sets a value indicating whether the point has the inverted fill when it is negative. For bar and bubble series.</summary>
    /// <exception cref="System.InvalidOperationException">The kind of the group does not support it.</exception>
    public bool? InvertIfNegative
    {
        get => _invertIfNegative;
        set
        {
            Require(ChartSeriesFeatures.InvertIfNegative, nameof(InvertIfNegative));
            _ = ModelProperty.Set(this, ref _invertIfNegative, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the bubble is drawn as a sphere. For bubble series.</summary>
    /// <exception cref="System.InvalidOperationException">The kind of the group has no bubbles.</exception>
    public bool? Bubble3D
    {
        get => _bubble3D;
        set
        {
            Require(ChartSeriesFeatures.Bubble3D, nameof(Bubble3D));
            _ = ModelProperty.Set(this, ref _bubble3D, value);
        }
    }

    /// <summary>Gets or sets how a picture fills the shape. For bar, area and bubble series.</summary>
    /// <exception cref="System.InvalidOperationException">The kind of the group does not support it.</exception>
    public PictureOptions? PictureOptions
    {
        get => _pictureOptions;
        set
        {
            Require(ChartSeriesFeatures.PictureOptions, nameof(PictureOptions));
            _ = ModelProperty.Set(this, ref _pictureOptions, value);
        }
    }

    long ISparseChartElement.Key => Index;

    bool ISparseChartElement.IsDeclared => HasPreserved || _marker is not null || _explosion is not null || _invertIfNegative is not null || _bubble3D is not null || _pictureOptions is not null || _format is { IsDeclared: true };

    /// <summary>Gets the marker of the point, adding one when it declares none.</summary>
    /// <returns>The marker.</returns>
    /// <exception cref="System.InvalidOperationException">The kind of the group has no markers.</exception>
    public Marker GetOrCreateMarker()
    {
        if (_marker is null)
        {
            Require(ChartSeriesFeatures.Marker, "markers");
            SetPart(ref _marker, new Marker());
        }

        return _marker!;
    }

    /// <summary>Removes the marker, so that the point has that of the series.</summary>
    public void ClearMarker()
    {
        SetPart(ref _marker, null);
    }

    /// <summary>Takes the index of the file.</summary>
    /// <param name="index">The index.</param>
    internal void LoadIndex(int index)
    {
        Index = index;
    }

    internal void Load(Marker? marker, int? explosion, bool? invertIfNegative, bool? bubble3D, PictureOptions? pictureOptions)
    {
        SetPart(ref _marker, marker);
        _explosion = explosion;
        _invertIfNegative = invertIfNegative;
        _bubble3D = bubble3D;
        _pictureOptions = pictureOptions;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new DataPointFormat(Index) { _explosion = _explosion, _invertIfNegative = _invertIfNegative, _bubble3D = _bubble3D, _pictureOptions = _pictureOptions };
        copy._format = cloner.Child(copy, _format);
        copy._marker = cloner.Child(copy, _marker);
        return copy;
    }

    private void Require(ChartSeriesFeatures feature, string member)
    {
        ChartKindCapabilities.Require((Parent as ChartSeries)?.GroupOrNull, feature, member);
    }
}
