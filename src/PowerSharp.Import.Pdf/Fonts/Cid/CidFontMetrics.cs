// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>
/// The metrics of a CIDFont (ISO 32000-2 section 9.7.4.3, T31.12.02, FR-IMP-195): <c>/W</c> and <c>/DW</c>, and for vertical writing <c>/W2</c> and
/// <c>/DW2</c>. All results are in text space.
/// </summary>
internal sealed class CidFontMetrics
{
    private const double DefaultWidth = 1000;
    private const double DefaultOriginY = 880;
    private const double DefaultVerticalAdvance = -1000;
    private const double MaxMetric = 1e6;
    private const int MaxCid = 65535;

    private readonly RangeTable<double> _widths;
    private readonly RangeTable<(double Advance, double X, double Y)> _verticals;
    private readonly double _width;
    private readonly double _originY;
    private readonly double _advance;

    private CidFontMetrics(
        RangeTable<double> widths,
        double width,
        RangeTable<(double Advance, double X, double Y)> verticals,
        double originY,
        double advance)
    {
        _widths = widths;
        _width = width;
        _verticals = verticals;
        _originY = originY;
        _advance = advance;
    }

    /// <summary>Reads the metrics of a CIDFont dictionary.</summary>
    /// <param name="store">Resolves references.</param>
    /// <param name="font">The dictionary.</param>
    /// <returns>The metrics.</returns>
    public static CidFontMetrics Read(PdfObjectStore store, PdfDictionary font)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(font);
        var widths = new RangeTable<double>.Builder();
        ReadRanges(store, font.Get("W"u8), 1, (low, high, values) => widths.Add(low, high, values[0]));
        var verticals = new RangeTable<(double, double, double)>.Builder();
        ReadRanges(store, font.Get("W2"u8), 3, (low, high, values) => verticals.Add(low, high, (values[0], values[1], values[2])));
        PdfArray? defaults = store.Resolve(font.Get("DW2"u8)).AsArray();
        return new CidFontMetrics(
            widths.Build(),
            Number(store, font.Get("DW"u8)) ?? DefaultWidth,
            verticals.Build(),
            Number(store, defaults?[0]) ?? DefaultOriginY,
            Number(store, defaults?[1]) ?? DefaultVerticalAdvance);
    }

    /// <summary>Gets the width of a CID.</summary>
    /// <param name="cid">The CID.</param>
    /// <returns>The horizontal displacement.</returns>
    public double GetWidth(int cid)
    {
        return (_widths.TryGet((ulong)cid, out double width, out _) ? width : _width) / 1000;
    }

    /// <summary>Gets the metrics of a CID for vertical writing.</summary>
    /// <param name="cid">The CID.</param>
    /// <returns>The vertical displacement and the position vector; by default the origin is above the middle of the glyph.</returns>
    public (double Advance, double OriginX, double OriginY) GetVertical(int cid)
    {
        return _verticals.TryGet((ulong)cid, out (double Advance, double X, double Y) vertical, out _)
            ? (vertical.Advance / 1000, vertical.X / 1000, vertical.Y / 1000)
            : (_advance / 1000, GetWidth(cid) / 2, _originY / 1000);
    }

    // The two forms: "first [ values of first, first + 1, ... ]" and "first last values".
    private static void ReadRanges(PdfObjectStore store, PdfObject? value, int size, Action<ulong, ulong, double[]> add)
    {
        if (store.Resolve(value).AsArray() is not { } array)
        {
            return;
        }

        int i = 0;
        while (i + 1 < array.Count)
        {
            store.Guard.Tick();
            if (Number(store, array[i]) is not { } first)
            {
                i++;
                continue;
            }

            PdfObject second = store.Resolve(array[i + 1]);
            if (second.AsArray() is { } list)
            {
                for (int item = 0; item + size <= list.Count; item += size)
                {
                    store.Guard.Tick();
                    double cid = first + (item / size);
                    if (cid is >= 0 and <= MaxCid && ReadValues(store, list, item, size) is { } values)
                    {
                        add((ulong)cid, (ulong)cid, values);
                    }
                }

                i += 2;
                continue;
            }

            if (second.AsNumber() is { } last && first is >= 0 and <= MaxCid && last >= first && ReadValues(store, array, i + 2, size) is { } shared)
            {
                add((ulong)first, (ulong)Math.Min(last, MaxCid), shared);
            }

            i += 2 + size;
        }
    }

    private static double[]? ReadValues(PdfObjectStore store, PdfArray array, int start, int size)
    {
        double[] values = new double[size];
        for (int i = 0; i < size; i++)
        {
            if (Number(store, array[start + i]) is not { } number)
            {
                return null;
            }

            values[i] = number;
        }

        return values;
    }

    private static double? Number(PdfObjectStore store, PdfObject? value)
    {
        return store.Resolve(value).AsNumber() is { } number && double.IsFinite(number) ? Math.Clamp(number, -MaxMetric, MaxMetric) : null;
    }
}
