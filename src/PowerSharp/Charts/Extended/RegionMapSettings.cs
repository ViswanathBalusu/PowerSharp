// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Charts.ChartEx;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>The projection of a map (<c>cx:geography@projectionType</c>).</summary>
public enum RegionMapProjection
{
    /// <summary>The application chooses the projection.</summary>
    Automatic = 0,

    /// <summary>The projection of Mercator.</summary>
    Mercator = 1,

    /// <summary>The projection of Miller.</summary>
    Miller = 2,

    /// <summary>The projection of Robinson.</summary>
    Robinson = 3,

    /// <summary>The projection of Albers.</summary>
    Albers = 4,
}

/// <summary>The regions that a map has names for (<c>cx:regionLabelLayout</c>).</summary>
public enum RegionLabelLayout
{
    /// <summary>No regions.</summary>
    None = 0,

    /// <summary>The regions whose names fit.</summary>
    BestFitOnly = 1,

    /// <summary>Every region.</summary>
    ShowAll = 2,
}

/// <summary>The part of the world that a map shows (<c>cx:geography@viewedRegionType</c>).</summary>
public enum RegionMapArea
{
    /// <summary>The application chooses the part.</summary>
    Automatic = 0,

    /// <summary>Only the regions with data.</summary>
    DataOnly = 1,

    /// <summary>Postal codes.</summary>
    PostalCode = 2,

    /// <summary>Counties.</summary>
    County = 3,

    /// <summary>States or provinces.</summary>
    State = 4,

    /// <summary>One country or region.</summary>
    CountryRegion = 5,

    /// <summary>Several countries or regions.</summary>
    CountryRegionList = 6,

    /// <summary>The world.</summary>
    World = 7,
}

/// <summary>What a stop of a color scale stands for.</summary>
public enum ColorScalePositionKind
{
    /// <summary>The lowest or the highest value.</summary>
    ExtremeValue = 0,

    /// <summary>A number.</summary>
    Number = 1,

    /// <summary>A percentage of the range of the values.</summary>
    Percent = 2,
}

/// <summary>The place of a stop of a color scale.</summary>
/// <param name="Kind">What the stop stands for.</param>
/// <param name="Value">The number or the percentage; otherwise 0.</param>
public readonly record struct ColorScalePosition(ColorScalePositionKind Kind, double Value);

/// <summary>The colors of the values of a map (<c>cx:valueColors</c> and <c>cx:valueColorPositions</c>).</summary>
/// <param name="Min">The color of the lowest stop.</param>
/// <param name="Mid">The color of the middle stop, or <see langword="null"/> for a scale of two colors.</param>
/// <param name="Max">The color of the highest stop.</param>
/// <param name="MinPosition">The place of the lowest stop.</param>
/// <param name="MidPosition">The place of the middle stop, or <see langword="null"/>.</param>
/// <param name="MaxPosition">The place of the highest stop.</param>
public sealed record ValueColorScale(ColorSpec Min, ColorSpec? Mid, ColorSpec Max, ColorScalePosition MinPosition, ColorScalePosition? MidPosition, ColorScalePosition MaxPosition);

/// <summary>The outlines of the regions that the application that saved the chart had received from its map service (<c>cx:geoCache</c>). They are kept as they are and never fetched or refreshed.</summary>
/// <param name="Provider">The identifier of the map service.</param>
/// <param name="Content">The content of the element as the file has it, in UTF-8: the text of <c>cx:binary</c>, or the markup of any other form.</param>
/// <param name="IsBinary">Whether the content is that of <c>cx:binary</c>.</param>
public sealed record GeoCacheBlob(string Provider, BlobId Content, bool IsBinary);

/// <summary>The settings of a map series.</summary>
public sealed class RegionMapSettings : ExtendedSeriesSettings
{
    private RegionMapProjection _projection;
    private RegionLabelLayout _regionLabels = RegionLabelLayout.BestFitOnly;
    private RegionMapArea _area;
    private string? _cultureLanguage;
    private string? _cultureRegion;
    private ValueColorParts _valueColors;

    internal RegionMapSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.RegionMap;

    /// <summary>Gets or sets the projection.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="RegionMapProjection"/>.</exception>
    public RegionMapProjection Projection
    {
        get => _projection;
        set => SetEnum(ref _projection, value);
    }

    /// <summary>Gets or sets the regions that have names.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="RegionLabelLayout"/>.</exception>
    public RegionLabelLayout RegionLabels
    {
        get => _regionLabels;
        set => SetEnum(ref _regionLabels, value);
    }

    /// <summary>Gets or sets the part of the world that is shown.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="RegionMapArea"/>.</exception>
    public RegionMapArea Area
    {
        get => _area;
        set => SetEnum(ref _area, value);
    }

    /// <summary>Gets or sets the language of the names of the regions in the data, for example <c>en-US</c>, or <see langword="null"/>.</summary>
    public string? CultureLanguage
    {
        get => _cultureLanguage;
        set => ModelProperty.Set(this, ref _cultureLanguage, value);
    }

    /// <summary>Gets or sets the country or region that names without one are looked for in, for example <c>US</c>, or <see langword="null"/>.</summary>
    public string? CultureRegion
    {
        get => _cultureRegion;
        set => ModelProperty.Set(this, ref _cultureRegion, value);
    }

    /// <summary>Gets the note on the source of the map data, which has to stay with the map, or <see langword="null"/>.</summary>
    public string? Attribution { get; private set; }

    /// <summary>Gets the outlines of the regions that the file has, or <see langword="null"/>.</summary>
    public GeoCacheBlob? Cache => GeographyCacheMapper.GetCache(this);

    /// <summary>Gets or sets the colors of the values, or <see langword="null"/> for the automatic ones.</summary>
    /// <exception cref="ArgumentException">A color is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A kind of a position is not a member of <see cref="ColorScalePositionKind"/>, or its value is not finite.</exception>
    public ValueColorScale? ValueColors
    {
        get => _valueColors is { Min: { } min, Max: { } max } parts
            ? new ValueColorScale(min, parts.Mid, max, parts.MinPosition ?? default, parts.MidPosition, parts.MaxPosition ?? default)
            : null;
        set
        {
            if (value is null)
            {
                _ = ModelProperty.Set(this, ref _valueColors, default);
                return;
            }

            if (value is { Min: null } or { Max: null })
            {
                throw new ArgumentException("The scale needs a color for its lowest and its highest stop.", nameof(value));
            }

            Check(value.MinPosition);
            Check(value.MidPosition ?? default);
            Check(value.MaxPosition);
            _ = ModelProperty.Set(this, ref _valueColors, new ValueColorParts(value.Min, value.Mid, value.Max, value.MinPosition, value.MidPosition, value.MaxPosition));
        }
    }

    /// <summary>Gets or sets the colors as the file has them, which can be fewer than a scale needs.</summary>
    internal ValueColorParts ColorParts
    {
        get => _valueColors;
        set => _valueColors = value;
    }

    internal void LoadAttribution(string? attribution)
    {
        Attribution = attribution;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new RegionMapSettings
        {
            _projection = _projection,
            _regionLabels = _regionLabels,
            _area = _area,
            _cultureLanguage = _cultureLanguage,
            _cultureRegion = _cultureRegion,
            _valueColors = _valueColors,
            Attribution = Attribution,
        };
    }

    private static void Check(ColorScalePosition position)
    {
        ModelProperty.ThrowIfUndefined(position.Kind, nameof(position));
        ThrowIfNotFinite(position.Value);
    }
}

/// <summary>The parts of a color scale that a file has.</summary>
internal readonly record struct ValueColorParts(ColorSpec? Min, ColorSpec? Mid, ColorSpec? Max, ColorScalePosition? MinPosition, ColorScalePosition? MidPosition, ColorScalePosition? MaxPosition)
{
    /// <summary>Gets a value indicating whether the file has the element of the colors, which can be empty.</summary>
    public bool HasColors { get; init; }

    /// <summary>Gets a value indicating whether the file has the element of the positions, which can be empty.</summary>
    public bool HasPositions { get; init; }
}
