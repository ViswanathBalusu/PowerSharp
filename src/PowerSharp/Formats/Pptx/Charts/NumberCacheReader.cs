// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads the content of <c>c:numCache</c> and <c>c:numLit</c> (<c>CT_NumData</c>, SR-CHM-043, SR-CHM-046).</summary>
internal static class NumberCacheReader
{
    private static readonly string[] s_errors = ["#N/A", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?", "#NUM!", "#NULL!"];

    /// <summary>Gives the error that a text is.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    public static string? FindError(ReadOnlySpan<char> text)
    {
        foreach (string error in s_errors)
        {
            if (text.SequenceEqual(error))
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node that keeps what the values do not have.</param>
    /// <returns>The numbers.</returns>
    public static NumberCache Read(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        string? formatCode = null;
        var points = new CacheIndex(content);
        var numbers = new NumberPoints(content, points);
        content.ReadInto(owner, name =>
        {
            switch (name)
            {
                case "formatCode":
                    formatCode = OoxmlValues.DecodeXstring(content.ReadString(owner)).Value;
                    return true;
                case "ptCount":
                    points.SetCount(content.ReadIndex(owner));
                    return true;
                case "pt":
                    CachePoint point = content.ReadPoint(owner);
                    if (points.Take(point.Index) is { } index)
                    {
                        numbers.Add(index, point);
                    }

                    return true;
                default:
                    return false;
            }
        });
        return new NumberCache(formatCode, points.Complete(), numbers.Numbers, numbers.Texts);
    }
}

/// <summary>Takes the points of a dimension with numbers, which can be errors and texts too (SR-CHM-043).</summary>
/// <param name="content">The context of the part.</param>
/// <param name="points">The indices of the points.</param>
internal sealed class NumberPoints(ChartReadContext content, CacheIndex points)
{
    private Dictionary<int, string>? _texts;
    private HashSet<int>? _blanks;
    private bool _isTextReported;

    /// <summary>Gets the numbers and errors.</summary>
    public NumericValueStore Numbers { get; } = new();

    /// <summary>Gets the texts of points that are no numbers, or <see langword="null"/>.</summary>
    public IReadOnlyDictionary<int, string>? Texts => _texts;

    /// <summary>Adds a point.</summary>
    /// <param name="index">The index, which was checked.</param>
    /// <param name="point">The point.</param>
    public void Add(int index, CachePoint point)
    {
        if (Numbers.Has(index) || _blanks?.Contains(index) == true)
        {
            points.ReportIgnored();
            return;
        }

        ReadOnlySpan<char> text = point.Text.AsSpan().Trim();
        if (ChartSimpleTypes.ParseDouble(text) is { } number)
        {
            _ = Numbers.TryAdd(index, number, point.FormatCode is null ? null : OoxmlValues.DecodeXstring(point.FormatCode).Value);
        }
        else if (NumberCacheReader.FindError(text) is { } error)
        {
            _ = Numbers.TryAddError(index, error);
        }
        else
        {
            _ = (_blanks ??= []).Add(index);
            if (text is not ("" or "INF" or "-INF" or "NaN"))
            {
                (_texts ??= []).Add(index, point.Text!);
                if (!_isTextReported)
                {
                    _isTextReported = true;
                    content.Report(ChartDiagnostics.CacheValueNotNumeric);
                }
            }
        }
    }
}

/// <summary>What a cache or a literal of numbers has.</summary>
/// <param name="FormatCode">The number format, or <see langword="null"/>.</param>
/// <param name="PointCount">The number of points.</param>
/// <param name="Numbers">The numbers and errors.</param>
/// <param name="Texts">The texts of points that are no numbers, or <see langword="null"/>.</param>
internal sealed record NumberCache(string? FormatCode, int PointCount, NumericValueStore Numbers, IReadOnlyDictionary<int, string>? Texts);

/// <summary>Checks the indices of the points of a cache against its number of points and the limit of the chart, before a point takes memory (SR-CHM-046).</summary>
/// <param name="content">The context of the part.</param>
internal sealed class CacheIndex(ChartReadContext content)
{
    private int? _count;
    private int _length;
    private int _levels = 1;
    private bool _isReported;

    /// <summary>Sets the number of points that the file declares.</summary>
    /// <param name="count">The number, or <see langword="null"/> when it is not valid.</param>
    public void SetCount(int? count)
    {
        _count = count;
        _ = Fits(count ?? 0);
    }

    /// <summary>Starts a level behind the first one.</summary>
    /// <returns><see langword="false"/> when the levels together have too many points.</returns>
    public bool AddLevel()
    {
        _levels++;
        return Fits(_count ?? Math.Max(1, _length));
    }

    /// <summary>Checks the index of a point.</summary>
    /// <param name="index">The index, or <see langword="null"/> when the point has no valid one.</param>
    /// <returns>The index, or <see langword="null"/> for a point that is ignored.</returns>
    public int? Take(int? index)
    {
        if (index is not { } position || position >= _count)
        {
            ReportIgnored();
            return null;
        }

        if (_count is null && position >= _length)
        {
            if (!Fits(position + 1L))
            {
                return null;
            }

            _length = position + 1;
        }

        return content.IsLimitExceeded ? null : position;
    }

    /// <summary>Reports an ignored point, once for the cache.</summary>
    public void ReportIgnored()
    {
        if (!_isReported)
        {
            _isReported = true;
            content.Report(ChartDiagnostics.CacheIndexOutOfRange);
        }
    }

    /// <summary>Gets the number of points after the last one was read.</summary>
    /// <returns>The number.</returns>
    public int Complete()
    {
        // The count came behind the points, where the schema does not allow it.
        if (_length > _count)
        {
            ReportIgnored();
        }

        return content.IsLimitExceeded ? 0 : _count ?? _length;
    }

    private bool Fits(long count)
    {
        return content.CheckDimension(count) && content.CheckPoints(count * _levels);
    }
}
