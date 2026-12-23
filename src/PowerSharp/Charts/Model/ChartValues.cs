// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>A dimension of the data of a series.</summary>
public enum ChartDimension
{
    /// <summary>The name of the series.</summary>
    SeriesName = 0,

    /// <summary>The categories.</summary>
    Categories = 1,

    /// <summary>The values.</summary>
    Values = 2,

    /// <summary>The X values of a scatter or bubble series.</summary>
    XValues = 3,

    /// <summary>The Y values of a scatter or bubble series.</summary>
    YValues = 4,

    /// <summary>The sizes of the bubbles.</summary>
    BubbleSizes = 5,

    /// <summary>The sizes of a treemap or sunburst.</summary>
    Sizes = 6,

    /// <summary>The colors of a region map.</summary>
    ColorValues = 7,

    /// <summary>The entities of a region map.</summary>
    EntityIds = 8,

    /// <summary>The upward amounts of custom error bars.</summary>
    ErrorPlus = 9,

    /// <summary>The downward amounts of custom error bars.</summary>
    ErrorMinus = 10,

    /// <summary>The cells that data labels show.</summary>
    DataLabelRange = 11,
}

/// <summary>Where the values of a dimension come from.</summary>
public enum ChartValueSource
{
    /// <summary>The dimension is not declared.</summary>
    None = 0,

    /// <summary>Cells of a workbook, whose values the chart part caches.</summary>
    Reference = 1,

    /// <summary>Numbers in the chart part.</summary>
    NumberLiterals = 2,

    /// <summary>Texts in the chart part.</summary>
    StringLiterals = 3,
}

/// <summary>The values of one dimension, which come from exactly one source (spec 16 sections 3.5 and 3.21). Reading a value needs no workbook: it comes from the cache of the chart part.</summary>
/// <remarks><c>foreach</c> gives the values of the points in order without allocating per value (FR-CHM-068).</remarks>
public sealed partial class ChartValues : ChartElement
{
    private ChartValueContent _content = ChartValueContent.Empty;
    private bool _isCacheStale;
    private ChartDimension _dimension;

    internal ChartValues(ChartDimension dimension)
    {
        _dimension = dimension;
    }

    /// <summary>Gets the dimension.</summary>
    public ChartDimension Dimension => _dimension;

    /// <summary>Gets where the values come from.</summary>
    public ChartValueSource Source => _content.Source;

    /// <summary>Gets the reference as the file has it, or <see langword="null"/>.</summary>
    public string? Formula => _content.Formula;

    /// <summary>Gets the number format of the values, or <see langword="null"/>. Labels and axes that are linked to the source use it.</summary>
    public string? FormatCode => _content.FormatCode;

    /// <summary>Gets the number of points, the blank ones included.</summary>
    public int PointCount => _content.PointCount;

    /// <summary>Gets the number of levels: more than one only for multi-level categories, and 0 for a dimension without a source.</summary>
    public int LevelCount => _content.LevelCount;

    /// <summary>Gets a value indicating whether the source has numbers.</summary>
    public bool IsNumeric => _content.Numbers is not null;

    /// <summary>Gets a value indicating whether cells changed after the cache was written (FR-CHM-065).</summary>
    public bool IsCacheStale => _isCacheStale;

    /// <summary>Gets the content.</summary>
    internal ChartValueContent Content => _content;

    /// <summary>
    /// Gets the content as the file had it, or <see langword="null"/>. What the file keeps in the elements of the reference and its cache (<see cref="ChartElement.KeptChildren"/>), such as the full reference of filtered
    /// data, is only valid while it is still <see cref="Content"/>.
    /// </summary>
    internal ChartValueContent? ReadContent { get; private set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => Dimension.ToString();

    /// <summary>Gets a value of level 0.</summary>
    /// <param name="index">The index of the point, from 0 to <see cref="PointCount"/> - 1.</param>
    /// <returns>The value, which is blank for a point that has none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public ChartValue this[int index] => GetValue(index, 0);

    /// <summary>Gets a value of a level.</summary>
    /// <param name="index">The index of the point, from 0 to <see cref="PointCount"/> - 1.</param>
    /// <param name="level">The level; 0 is the one next to the axis.</param>
    /// <returns>The value as the level declares it. A group label is only at the first point of its group; see <see cref="ChartCategories.GetGroups"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> or <paramref name="level"/> is out of range.</exception>
    public ChartValue GetValue(int index, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PointCount);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, LevelCount);
        return _content.Get(index, level);
    }

    /// <summary>Enumerates the values of level 0.</summary>
    /// <returns>The enumerator.</returns>
    public Enumerator GetEnumerator()
    {
        return new Enumerator(_content);
    }

    /// <summary>Gets a value of level 0, or a blank for an index out of range.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The value.</returns>
    internal ChartValue GetOrBlank(int index)
    {
        return LevelCount == 0 || (uint)index >= (uint)PointCount ? ChartValue.Blank : _content.Get(index, 0);
    }

    /// <summary>Replaces source and values as one change. The cache is fresh then.</summary>
    /// <param name="content">The content.</param>
    internal void SetContent(ChartValueContent content)
    {
        ModelProperty.WillSet(this, ref _content);
        _content = content;
        SetCacheStaleCore(false);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Changes what the values are, when the series goes to a group with other dimensions.</summary>
    /// <param name="dimension">The dimension.</param>
    internal void SetDimension(ChartDimension dimension)
    {
        _ = ModelProperty.Set(this, ref _dimension, dimension);
    }

    /// <summary>Takes the content of the file.</summary>
    /// <param name="content">The content.</param>
    internal void LoadContent(ChartValueContent content)
    {
        SetContent(content);
        ReadContent = content;
    }

    /// <summary>Marks the cache as older than the cells. That is no change of the presentation.</summary>
    internal void MarkCacheStale()
    {
        if (Source == ChartValueSource.Reference)
        {
            SetCacheStaleCore(true);
        }
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new ChartValues(Dimension) { _content = _content, _isCacheStale = _isCacheStale, ReadContent = ReadContent };
    }

    private void SetCacheStaleCore(bool isStale)
    {
        if (_isCacheStale != isStale)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isCacheStale);
            _isCacheStale = isStale;
        }
    }

    /// <summary>Enumerates the values of a dimension in the order of the points.</summary>
    public struct Enumerator
    {
        private readonly ChartValueContent _content;
        private int _index;

        internal Enumerator(ChartValueContent content)
        {
            _content = content;
            _index = -1;
        }

        /// <summary>Gets the value.</summary>
        public readonly ChartValue Current => _content.Get(_index, 0);

        /// <summary>Goes to the next point.</summary>
        /// <returns><see langword="false"/> behind the last one.</returns>
        public bool MoveNext()
        {
            return _content.LevelCount > 0 && ++_index < _content.PointCount;
        }
    }
}

/// <summary>The element of a data source that a content was read from.</summary>
internal enum ChartSourceElement
{
    /// <summary>The content was not read: the writer chooses (SR-CHM-042).</summary>
    None,

    /// <summary><c>c:strRef</c>.</summary>
    StringReference,

    /// <summary><c>c:numRef</c>.</summary>
    NumberReference,

    /// <summary><c>c:multiLvlStrRef</c>.</summary>
    MultiLevelReference,

    /// <summary><c>c:strLit</c>.</summary>
    StringLiteral,

    /// <summary><c>c:numLit</c>.</summary>
    NumberLiteral,
}

/// <summary>The source and the values of a dimension. It does not change, so a chart and its copy share it.</summary>
internal sealed class ChartValueContent
{
    private int[]?[]? _groupStarts;
    private HierarchyNodes? _nodes;

    private ChartValueContent(ChartValueSource source, string? formula, string? formatCode, int pointCount, NumericValueStore? numbers, ImmutableArray<string?[]> levels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pointCount);
        Source = source;
        Formula = formula;
        FormatCode = formatCode;
        PointCount = pointCount;
        Numbers = numbers;
        Levels = levels;
    }

    public static ChartValueContent Empty { get; } = new(ChartValueSource.None, null, null, 0, null, []);

    public ChartValueSource Source { get; }

    public string? Formula { get; }

    public string? FormatCode { get; }

    public int PointCount { get; }

    public NumericValueStore? Numbers { get; }

    /// <summary>Gets the texts of each level; an array ends behind the last text.</summary>
    public ImmutableArray<string?[]> Levels { get; }

    /// <summary>Gets the nodes that the texts are in a treemap or sunburst.</summary>
    public HierarchyNodes Nodes => _nodes ??= new HierarchyNodes(this);

    public int LevelCount => Numbers is not null ? 1 : Levels.Length;

    /// <summary>Gets the element that the content was read from.</summary>
    public ChartSourceElement Element { get; private init; }

    /// <summary>Gets the texts of a dimension of numbers that are no numbers, by point, or <see langword="null"/>. Their points are blank, and the writer puts the texts back (SR-CHM-041, SR-CHM-043).</summary>
    public IReadOnlyDictionary<int, string>? NonNumericTexts { get; private init; }

    /// <summary>Makes the content of a dimension of numbers.</summary>
    /// <param name="formula">The reference, or <see langword="null"/> for literals.</param>
    /// <param name="formatCode">The number format, or <see langword="null"/>.</param>
    /// <param name="pointCount">The number of points.</param>
    /// <param name="numbers">The values, which must not change any more.</param>
    /// <returns>The content.</returns>
    public static ChartValueContent OfNumbers(string? formula, string? formatCode, int pointCount, NumericValueStore numbers)
    {
        return new ChartValueContent(formula is null ? ChartValueSource.NumberLiterals : ChartValueSource.Reference, formula, formatCode, pointCount, numbers, []);
    }

    /// <summary>Makes the content of a dimension of texts.</summary>
    /// <param name="formula">The reference, or <see langword="null"/> for literals.</param>
    /// <param name="pointCount">The number of points.</param>
    /// <param name="levels">The texts of each level from the axis outwards, which must not change any more. An array can end behind its last text.</param>
    /// <returns>The content.</returns>
    public static ChartValueContent OfTexts(string? formula, int pointCount, params ReadOnlySpan<string?[]> levels)
    {
        return new ChartValueContent(formula is null ? ChartValueSource.StringLiterals : ChartValueSource.Reference, formula, null, pointCount, null, [.. levels]);
    }

    /// <summary>Makes a copy that knows where it was read.</summary>
    /// <param name="element">The element.</param>
    /// <param name="nonNumericTexts">The texts of points of numbers that are none, or <see langword="null"/>.</param>
    /// <returns>The copy.</returns>
    public ChartValueContent With(ChartSourceElement element, IReadOnlyDictionary<int, string>? nonNumericTexts)
    {
        return new ChartValueContent(Source, Formula, FormatCode, PointCount, Numbers, Levels) { Element = element, NonNumericTexts = nonNumericTexts };
    }

    /// <summary>Makes a copy with another reference and the same cache.</summary>
    /// <param name="formula">The reference.</param>
    /// <returns>The copy.</returns>
    public ChartValueContent WithFormula(string formula)
    {
        return new ChartValueContent(ChartValueSource.Reference, formula, FormatCode, PointCount, Numbers, Levels) { NonNumericTexts = NonNumericTexts };
    }

    public ChartValue Get(int index, int level)
    {
        if (Numbers is not null)
        {
            return Numbers.Get(index);
        }

        return GetText(index, level) is { } text ? new ChartValue(ChartValueKind.Text, 0, text, null) : ChartValue.Blank;
    }

    /// <summary>Gets the first point of the group of a level that contains each point. A group ends where its level or a level further out has a label.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The first points.</returns>
    public int[] GetGroupStarts(int level)
    {
        int[]?[] all = Volatile.Read(ref _groupStarts) ?? Interlocked.CompareExchange(ref _groupStarts, new int[]?[LevelCount], null) ?? _groupStarts!;
        if (Volatile.Read(ref all[level]) is { } known)
        {
            return known;
        }

        int[] starts = new int[PointCount];
        int start = 0;
        for (int index = 0; index < starts.Length; index++)
        {
            for (int outer = level; outer < Levels.Length; outer++)
            {
                if (GetText(index, outer) is not null)
                {
                    start = index;
                    break;
                }
            }

            starts[index] = start;
        }

        Volatile.Write(ref all[level], starts);
        return starts;
    }

    public string? GetText(int index, int level)
    {
        string?[] texts = Levels[level];
        return index < texts.Length ? texts[index] : null;
    }
}
