// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// Reads and writes <c>cx:chartData</c> (table 5.11.1, SR-CHM-101 and SR-CHM-102). A block is shared by every series that names it; the series show its dimensions as their values, and the writer finds out from them which
/// blocks are still what the file has.
/// </summary>
internal static class ChartExDataMapper
{
    private const string Name = "chartData";

    private static readonly ChartSchema s_chartData = new("externalData", "data");
    private static readonly ChartSchema s_data = new("numDim|strDim");
    private static readonly ChartSchema s_dimension = new("f", "nf", "lvl");
    private static readonly ChartSchema s_level = new("pt");

    // The types in the order of table 5.11.1, which new dimensions are written in.
    private static readonly (string Type, bool IsNumeric, ChartDimension Dimension)[] s_types =
    [
        ("val", true, ChartDimension.Values), ("x", true, ChartDimension.Categories), ("y", true, ChartDimension.Values), ("size", true, ChartDimension.Sizes),
        ("colorVal", true, ChartDimension.ColorValues), ("cat", false, ChartDimension.Categories), ("colorStr", false, ChartDimension.ColorValues), ("entityId", false, ChartDimension.EntityIds),
    ];

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    public static void Read(ChartReadContext content, Chart chart)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(chart);
        content.ReadInto(
            chart,
            name =>
            {
                switch (name)
                {
                    case "externalData":
                        ChartSpaceReader.ReadExternalData(content, chart);
                        return true;
                    case "data":
                        return ReadBlock(content, chart);
                    default:
                        return false;
                }
            },
            isAlwaysKept: true);
    }

    /// <summary>Gives a series the dimensions of the block that it names.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="series">The series.</param>
    /// <returns>The block, or <see langword="null"/> when the series names none, or one that the file does not have, which is reported.</returns>
    public static ExtendedDataBlock? Assign(ChartReadContext content, Chart chart, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(series);
        if (series.DataBlockId is not { } id)
        {
            return null;
        }

        if (FindBlock(chart, id) is not { } block)
        {
            content.Report(ChartDiagnostics.InvalidChartValue, "/cx:chartSpace/cx:chartData/cx:data[@id=" + ChartExAttributes.Format(id) + "]");
            return null;
        }

        block.WasUsed = true;
        foreach ((ExtendedDataDimension dimension, ChartDimension slot) in GetSlots(block))
        {
            series.GetOrCreateDimension(slot).LoadContent(dimension.Content);
        }

        return block;
    }

    /// <summary>Finds the blocks to write.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The blocks and the IDs that the series name.</returns>
    public static ChartExDataPlan Plan(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ChartSeries[] all = [.. chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList).OrderBy(static series => series.Order)];
        var blocks = new List<ChartExDataBlock>();
        var ids = new Dictionary<ChartSeries, uint>();
        ILookup<uint, ChartSeries> users = all.Where(static series => series.DataBlockId is not null).ToLookup(static series => series.DataBlockId!.Value);
        foreach (ExtendedDataBlock block in chart.ExtendedData)
        {
            if (!users.Contains(block.Id) && !block.WasUsed)
            {
                blocks.Add(new ChartExDataBlock(block.Id, block, [.. block.Dimensions.Select(static dimension => new ChartExDataDimension(dimension.Type, dimension.IsNumeric, dimension.Content, dimension))]));
            }
        }

        uint last = Math.Max(chart.ExtendedData.Select(static block => block.Id).DefaultIfEmpty().Max(), all.Select(static series => series.DataBlockId ?? 0).DefaultIfEmpty().Max());
        bool hasAny = chart.ExtendedData.Count > 0 || all.Any(static series => series.DataBlockId is not null);
        foreach (ChartSeries series in all)
        {
            ExtendedDataBlock? source = series.DataBlockId is { } named ? FindBlock(chart, named) : null;
            List<ChartExDataDimension> dimensions = GetDimensions(series, source, out bool isChanged);
            if (series.DataBlockId is { } id && (!isChanged || source is null || users[id].Count() == 1) && (source is not null || dimensions.Count == 0))
            {
                ids.Add(series, id);
                if (source is not null && !blocks.Exists(block => block.Id == id))
                {
                    blocks.Add(new ChartExDataBlock(id, source, dimensions));
                }
            }
            else if (dimensions.Count > 0)
            {
                // The other series of the block keep it as it is.
                uint next = hasAny ? checked(last + 1) : 0;
                (last, hasAny) = (next, true);
                ids.Add(series, next);
                blocks.Add(new ChartExDataBlock(next, null, dimensions));
            }
        }

        blocks.Sort(static (x, y) => x.Id.CompareTo(y.Id));
        return new ChartExDataPlan(blocks, ids);
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of <c>cx:chartSpace</c>.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="plan">The blocks.</param>
    /// <param name="workbookRelationship">The relationship to the workbook, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, Chart chart, ChartExDataPlan plan, string? workbookRelationship)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(plan);
        children.Inline(Name, s_chartData, own =>
        {
            if (workbookRelationship is not null)
            {
                own.Writer.Use("r");
                own.Inline("externalData", ChartSchema.Empty, null, xml =>
                {
                    xml.WriteAttribute("r:id", workbookRelationship);
                    xml.WriteAttribute("cx:autoUpdate", ChartValueFormatter.Format(chart.Data.AutoUpdate));
                });
            }

            foreach (ChartExDataBlock block in plan.Blocks)
            {
                own.Element("data", block.Source, s_data, data => AddDimensions(data, block), xml => xml.WriteAttribute("id", ChartExAttributes.Format(block.Id)));
            }
        });
    }

    /// <summary>Reads <c>cx:f</c>. Its direction is kept with the formula that it belongs to.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="owner">The node that keeps the rest of the element.</param>
    /// <returns>The formula.</returns>
    public static string ReadFormula(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(owner);
        string formula = content.ReadString(owner);
        if (!owner.KeptChildren.TryGetValue("f", out KeptChartContent? kept))
        {
            kept = new KeptChartContent();
            owner.KeepChild("f", kept);
        }

        kept.Text = formula;
        return formula;
    }

    /// <summary>Adds <c>cx:f</c>. An edited formula gets the direction that its range has.</summary>
    /// <param name="children">The children of the element with the formula.</param>
    /// <param name="owner">The node that keeps the rest of the element, or <see langword="null"/>.</param>
    /// <param name="formula">The formula.</param>
    public static void AddFormula(ChartChildren children, ChartElement? owner, string formula)
    {
        ArgumentNullException.ThrowIfNull(children);
        KeptChartContent? kept = owner?.KeptChildren.GetValueOrDefault("f");
        bool isRead = kept?.Text == formula;
        bool isRow = !isRead && IsRow(formula);
        children.Add("f", () => children.Writer.WriteElement("f", isRead ? kept : null, null, ChartSchema.Empty, null, xml =>
        {
            if (isRow)
            {
                xml.WriteAttribute("dir", "row");
            }
        }, text: formula));
    }

    /// <summary>Tells whether a formula is a range of cells of one row.</summary>
    /// <param name="formula">The formula.</param>
    /// <returns><see langword="true"/> for several cells of one row.</returns>
    internal static bool IsRow(string formula)
    {
        ReadOnlySpan<char> range = formula.AsSpan(formula.LastIndexOf('!') + 1);
        int colon = range.IndexOf(':');
        return colon > 0 && Split(range[..colon], out ReadOnlySpan<char> firstColumn, out int firstRow) && Split(range[(colon + 1)..], out ReadOnlySpan<char> lastColumn, out int lastRow)
            && firstRow == lastRow && !firstColumn.Equals(lastColumn, StringComparison.OrdinalIgnoreCase);

        static bool Split(ReadOnlySpan<char> cell, out ReadOnlySpan<char> column, out int row)
        {
            cell = cell.TrimStart('$');
            int letters = 0;
            while (letters < cell.Length && char.IsAsciiLetter(cell[letters]))
            {
                letters++;
            }

            column = cell[..letters];
            ReadOnlySpan<char> number = cell[letters..];
            return int.TryParse(number.StartsWith("$") ? number[1..] : number, NumberStyles.None, CultureInfo.InvariantCulture, out row) && letters > 0;
        }
    }

    private static ExtendedDataBlock? FindBlock(Chart chart, uint id)
    {
        foreach (ExtendedDataBlock block in chart.ExtendedData)
        {
            if (block.Id == id)
            {
                return block;
            }
        }

        return null;
    }

    // Two dimensions of a block can stand for the same values of a series. The first one has them; the other one stays in the block.
    private static IEnumerable<(ExtendedDataDimension Dimension, ChartDimension Slot)> GetSlots(ExtendedDataBlock block)
    {
        var used = new HashSet<ChartDimension>();
        foreach (ExtendedDataDimension dimension in block.Dimensions)
        {
            ChartDimension slot = Array.Find(s_types, type => type.Type == dimension.Type).Dimension;
            if (used.Add(slot))
            {
                yield return (dimension, slot);
            }
        }
    }

    private static List<ChartExDataDimension> GetDimensions(ChartSeries series, ExtendedDataBlock? block, out bool isChanged)
    {
        isChanged = false;
        List<ChartExDataDimension> result = [];
        var slots = new Dictionary<ExtendedDataDimension, ChartDimension>();
        foreach ((ExtendedDataDimension dimension, ChartDimension slot) in block is null ? [] : GetSlots(block))
        {
            slots.Add(dimension, slot);
        }

        foreach (ExtendedDataDimension dimension in block is null ? [] : block.Dimensions.ToArray())
        {
            if (!slots.TryGetValue(dimension, out ChartDimension slot))
            {
                result.Add(new ChartExDataDimension(dimension.Type, dimension.IsNumeric, dimension.Content, dimension));
                continue;
            }

            ChartValueContent content = Find(series, slot)?.Content ?? ChartValueContent.Empty;
            isChanged |= !ReferenceEquals(content, dimension.Content);
            if (content.Source == ChartValueSource.None && dimension.Content.Source != ChartValueSource.None)
            {
                continue;
            }

            (string type, bool isNumeric) = GetType(slot, content);
            bool isSame = isNumeric == dimension.IsNumeric || ReferenceEquals(content, dimension.Content);
            result.Add(isSame
                ? new ChartExDataDimension(dimension.Type, dimension.IsNumeric, content, content.Formula == dimension.Content.Formula ? dimension : null)
                : new ChartExDataDimension(type, isNumeric, content, null));
        }

        foreach ((_, _, ChartDimension slot) in s_types.DistinctBy(static type => type.Dimension))
        {
            if (!slots.ContainsValue(slot) && Find(series, slot) is { Source: not ChartValueSource.None } values)
            {
                (string type, bool isNumeric) = GetType(slot, values.Content);
                result.Add(new ChartExDataDimension(type, isNumeric, values.Content, null));
                isChanged = true;
            }
        }

        return result;
    }

    private static ChartValues? Find(ChartSeries series, ChartDimension slot)
    {
        return slot switch
        {
            ChartDimension.Categories => series.Categories,
            ChartDimension.Values => series.Values,
            ChartDimension.Sizes => series.Sizes,
            ChartDimension.ColorValues => series.ColorValues,
            _ => series.EntityIds,
        };
    }

    // Categories are texts: the numeric types are for values.
    private static (string Type, bool IsNumeric) GetType(ChartDimension slot, ChartValueContent content)
    {
        return slot switch
        {
            ChartDimension.Categories => ("cat", false),
            ChartDimension.Values => ("val", true),
            ChartDimension.Sizes => ("size", true),
            ChartDimension.ColorValues => content.Numbers is null ? ("colorStr", false) : ("colorVal", true),
            _ => ("entityId", false),
        };
    }

    private static bool ReadBlock(ChartReadContext content, Chart chart)
    {
        if (ChartExAttributes.ReadUnsigned(content, "id") is not { } id || FindBlock(chart, id) is not null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return false;
        }

        var block = new ExtendedDataBlock(id);
        long points = 0;
        content.ReadElement(
            block,
            name =>
            {
                if (name is not ("numDim" or "strDim") || content.Reader.GetAttribute("type") is not { } type)
                {
                    return false;
                }

                bool isNumeric = name == "numDim";
                if (!Array.Exists(s_types, known => known.Type == type && known.IsNumeric == isNumeric))
                {
                    content.Report(ChartDiagnostics.InvalidChartValue);
                    return false;
                }

                var dimension = new ExtendedDataDimension(type, isNumeric);
                ReadDimension(content, dimension);
                points = Math.Max(points, (long)dimension.Content.PointCount * Math.Max(1, dimension.Content.LevelCount));
                block.Dimensions.AttachLastForRead(dimension);
                return true;
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name == "id");
        content.UsePoints(points);
        chart.ExtendedData.AttachLastForRead(block);
        return true;
    }

    private static void ReadDimension(ChartReadContext content, ExtendedDataDimension dimension)
    {
        string? formula = null;
        string? formatCode = null;
        var index = new CacheIndex(content);
        var numbers = new NumberPoints(content, index);
        List<string?[]> levels = [];
        int count = 0;
        bool hasCount = false;
        content.ReadElement(
            dimension,
            name =>
            {
                switch (name)
                {
                    case "f":
                        formula = ReadFormula(content, dimension);
                        return true;
                    case "lvl" when !dimension.IsNumeric || levels.Count == 0:
                        ReadLevel();
                        return true;
                    default:
                        return false;
                }
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name == "type");
        int total = index.Complete();
        dimension.Content = (dimension.IsNumeric
            ? ChartValueContent.OfNumbers(formula, formatCode, total, numbers.Numbers)
            : ChartValueContent.OfTexts(formula, total, [.. levels.Select(Trim)])).With(ChartSourceElement.None, numbers.Texts);

        void ReadLevel()
        {
            int level = levels.Count;
            if (!content.CheckLevels(level + 1))
            {
                return;
            }

            levels.Add([]);
            if (level > 0 && !index.AddLevel())
            {
                // The model is dropped, so nothing is lost here.
                return;
            }

            // The levels of a hierarchy have one count each, and the dimension has the largest.
            int? own = ChartExAttributes.ReadIndex(content, "ptCount");
            if (own is { } declared)
            {
                count = Math.Max(count, declared);
                hasCount = true;
            }

            index.SetCount(hasCount ? count : null);
            formatCode ??= dimension.IsNumeric ? content.Reader.GetAttribute("formatCode") : null;
            content.ReadInto(
                dimension,
                name =>
                {
                    if (name != "pt")
                    {
                        return false;
                    }

                    CachePoint point = content.ReadTextPoint(dimension, level);
                    if (index.Take(point.Index) is { } position)
                    {
                        if (dimension.IsNumeric)
                        {
                            numbers.Add(position, point);
                        }
                        else
                        {
                            AddText(level, position, point.Text!);
                        }
                    }

                    return true;
                },
                (namespaceUri, name) => namespaceUri.Length == 0 && (name == "ptCount" || (name == "formatCode" && dimension.IsNumeric)),
                key: StringCacheReader.GetLevelKey(level));
            if (own is { } written && dimension.KeptChildren.TryGetValue(StringCacheReader.GetLevelKey(level), out KeptChartContent? kept))
            {
                kept.Text = ChartValueFormatter.Format(written);
            }
        }

        void AddText(int level, int position, string text)
        {
            string?[] texts = levels[level];
            if (position >= texts.Length)
            {
                Array.Resize(ref texts, (int)Math.Min(Array.MaxLength, Math.Max(position + 1L, Math.Max(4L, texts.Length * 2L))));
                levels[level] = texts;
            }
            else if (texts[position] is not null)
            {
                index.ReportIgnored();
                return;
            }

            texts[position] = text;
        }

        static string?[] Trim(string?[] texts)
        {
            Array.Resize(ref texts, Array.FindLastIndex(texts, static text => text is not null) + 1);
            return texts;
        }
    }

    private static void AddDimensions(ChartChildren children, ChartExDataBlock block)
    {
        foreach (ChartExDataDimension dimension in block.Dimensions)
        {
            ExtendedDataDimension? node = dimension.Source;
            children.Element(
                dimension.IsNumeric ? "numDim" : "strDim",
                node,
                s_dimension,
                own =>
                {
                    ChartValueContent content = dimension.Content;
                    if (content.Formula is { } formula)
                    {
                        AddFormula(own, node, formula);
                    }

                    // A dimension without points has no level unless the file had one.
                    int levels = content.Numbers is not null || !dimension.IsNumeric ? Math.Max(content.LevelCount, dimension.IsNumeric ? 1 : 0) : 1;
                    bool isRead = node is not null && ReferenceEquals(node.Content, content);
                    for (int i = 0; i < levels && (!isRead || own.WasRead("lvl")); i++)
                    {
                        AddLevel(own, dimension, i, isRead);
                    }
                },
                xml => xml.WriteAttribute("type", dimension.Type));
        }
    }

    private static void AddLevel(ChartChildren children, ChartExDataDimension dimension, int level, bool isRead)
    {
        ChartValueContent content = dimension.Content;
        KeptChartContent? kept = dimension.Source?.KeptChildren.GetValueOrDefault(StringCacheReader.GetLevelKey(level));
        children.Element(
            "lvl",
            kept,
            s_level,
            points => AddPoints(points, dimension, level, isRead ? dimension.Source : null),
            xml =>
            {
                xml.WriteAttribute("ptCount", (isRead ? kept?.Text : null) ?? ChartValueFormatter.Format(content.PointCount));
                if (dimension.IsNumeric && (content.FormatCode is not null || !isRead))
                {
                    xml.WriteAttribute("formatCode", content.FormatCode ?? "General");
                }
            });
    }

    // As in a cache of a classic chart, only the points with kept content have something to plan.
    private static void AddPoints(ChartChildren children, ChartExDataDimension dimension, int level, ExtendedDataDimension? source)
    {
        ChartXmlWriter writer = children.Writer;
        bool hasKept = source is { KeptChildren.Count: > 0 };
        children.Add("pt", () =>
        {
            for (int i = 0; i < dimension.Content.PointCount && (hasKept || !writer.IsPlanning); i++)
            {
                int index = i;
                KeptChartContent? kept = hasKept ? source!.KeptChildren.GetValueOrDefault(ChartReadContext.GetPointKey(index, level)) : null;
                if ((writer.IsPlanning && kept is null) || GetText(dimension, index, level) is not { } text)
                {
                    continue;
                }

                if (kept is not null)
                {
                    writer.WriteElement("pt", kept, null, ChartSchema.Empty, null, xml => xml.WriteAttribute("idx", ChartValueFormatter.Format(index)), text: text);
                    continue;
                }

                writer.Start("pt");
                writer.Xml.WriteAttribute("idx", ChartValueFormatter.Format(index));
                writer.Xml.WriteText(text);
                writer.Xml.EndElement();
            }
        });
    }

    private static string? GetText(ChartExDataDimension dimension, int index, int level)
    {
        ChartValueContent content = dimension.Content;
        if (content.Numbers is not null)
        {
            return content.Numbers.Get(index) switch
            {
                { Kind: ChartValueKind.Number } value => ChartValueFormatter.Format(value.Number),
                { Kind: ChartValueKind.Error } error => error.Text,
                _ => content.NonNumericTexts?.GetValueOrDefault(index),
            };
        }

        return level < content.LevelCount ? content.GetText(index, level) : null;
    }
}

/// <summary>The data blocks that a save writes.</summary>
/// <param name="Blocks">The blocks in ascending order of their IDs.</param>
/// <param name="Ids">The block of each series that has data.</param>
internal sealed record ChartExDataPlan(IReadOnlyList<ChartExDataBlock> Blocks, IReadOnlyDictionary<ChartSeries, uint> Ids);

/// <summary>A data block that a save writes.</summary>
/// <param name="Id">The ID.</param>
/// <param name="Source">The block of the file that it is, or <see langword="null"/> for a new one.</param>
/// <param name="Dimensions">The dimensions in the order that they are written in.</param>
internal sealed record ChartExDataBlock(uint Id, ExtendedDataBlock? Source, IReadOnlyList<ChartExDataDimension> Dimensions);

/// <summary>A dimension that a save writes.</summary>
/// <param name="Type">The token of the type.</param>
/// <param name="IsNumeric">Whether the element is <c>cx:numDim</c>.</param>
/// <param name="Content">The formula and the points.</param>
/// <param name="Source">The dimension of the file whose other content goes with it, or <see langword="null"/>.</param>
internal sealed record ChartExDataDimension(string Type, bool IsNumeric, ChartValueContent Content, ExtendedDataDimension? Source);
