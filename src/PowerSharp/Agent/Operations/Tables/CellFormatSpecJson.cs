// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The vertical place of the text in a cell.</summary>
public enum CellAnchor
{
    /// <summary>At the top.</summary>
    Top,

    /// <summary>In the middle.</summary>
    Middle,

    /// <summary>At the bottom.</summary>
    Bottom,

    /// <summary>Spread over the height.</summary>
    Justified,

    /// <summary>Spread over the height, short lines too.</summary>
    Distributed,
}

/// <summary>The borders of a cell or a range of cells (spec 13 section 12.3). The wide members apply first: <c>all</c>, then <c>outer</c> and the inside ones, then the single sides.</summary>
public sealed record CellBordersJson
{
    /// <summary>Gets the left side of the range.</summary>
    public LineSpecJson? Left { get; init; }

    /// <summary>Gets the right side of the range.</summary>
    public LineSpecJson? Right { get; init; }

    /// <summary>Gets the top side of the range.</summary>
    public LineSpecJson? Top { get; init; }

    /// <summary>Gets the bottom side of the range.</summary>
    public LineSpecJson? Bottom { get; init; }

    /// <summary>Gets the lines between the rows of the range.</summary>
    public LineSpecJson? InsideHorizontal { get; init; }

    /// <summary>Gets the lines between the columns of the range.</summary>
    public LineSpecJson? InsideVertical { get; init; }

    /// <summary>Gets the four sides of the range.</summary>
    public LineSpecJson? Outer { get; init; }

    /// <summary>Gets the four sides of every cell.</summary>
    public LineSpecJson? All { get; init; }

    /// <summary>Gets the diagonal from the top left corner of every cell.</summary>
    public LineSpecJson? DiagonalDown { get; init; }

    /// <summary>Gets the diagonal from the bottom left corner of every cell.</summary>
    public LineSpecJson? DiagonalUp { get; init; }
}

/// <summary>The space between the sides of a cell and its text.</summary>
public sealed record CellMarginsJson
{
    /// <summary>Gets the left margin.</summary>
    public LengthJson? Left { get; init; }

    /// <summary>Gets the top margin.</summary>
    public LengthJson? Top { get; init; }

    /// <summary>Gets the right margin.</summary>
    public LengthJson? Right { get; init; }

    /// <summary>Gets the bottom margin.</summary>
    public LengthJson? Bottom { get; init; }
}

/// <summary>The formatting of cells (<c>CellFormatSpec</c> of spec 13 section 12.3, FR-TBL-401). What is left out stays as it is.</summary>
public sealed record CellFormatSpecJson
{
    /// <summary>Gets the fill; <c>inherit</c> gives the cell the fill of the table style again.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the borders.</summary>
    public CellBordersJson? Borders { get; init; }

    /// <summary>Gets the margins.</summary>
    public CellMarginsJson? Margins { get; init; }

    /// <summary>Gets the vertical place of the text.</summary>
    [JsonConverter(typeof(CellAnchorConverter))]
    public CellAnchor? Anchor { get; init; }

    /// <summary>Gets whether the text block is centered across the cell.</summary>
    public bool? AnchorCenter { get; init; }

    /// <summary>Gets the direction of the text: <c>horz</c>, <c>vert</c>, <c>vert270</c>, <c>wordArtVert</c>, <c>eaVert</c>, <c>mongolianVert</c> or <c>wordArtVertRtl</c>.</summary>
    public string? Vertical { get; init; }

    /// <summary>Gets what happens to text that is wider than the cell.</summary>
    [JsonConverter(typeof(TextHorizontalOverflowConverter))]
    public TextHorizontalOverflow? HorizontalOverflow { get; init; }
}

internal sealed class CellAnchorConverter() : JsonStringEnumConverter<CellAnchor>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Checks a <see cref="CellFormatSpecJson"/> and applies it to a range of cells.</summary>
internal sealed class CellFormatRequest
{
    private static readonly FrozenDictionary<string, VerticalTextKind> s_directions = new Dictionary<string, VerticalTextKind>
    {
        ["horz"] = VerticalTextKind.Horizontal,
        ["vert"] = VerticalTextKind.Vertical,
        ["vert270"] = VerticalTextKind.Vertical270,
        ["wordArtVert"] = VerticalTextKind.WordArtVertical,
        ["eaVert"] = VerticalTextKind.EastAsianVertical,
        ["mongolianVert"] = VerticalTextKind.MongolianVertical,
        ["wordArtVertRtl"] = VerticalTextKind.WordArtVerticalRtl,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // The requests of the checked values, so that applying does not read them again.
    private static readonly ConditionalWeakTable<CellFormatSpecJson, CellFormatRequest> s_parsed = [];

    private readonly CellFormatSpecJson _spec;
    private FillRequest? _fill;
    private LineRequest? _left;
    private LineRequest? _right;
    private LineRequest? _top;
    private LineRequest? _bottom;
    private LineRequest? _insideHorizontal;
    private LineRequest? _insideVertical;
    private LineRequest? _outer;
    private LineRequest? _all;
    private LineRequest? _diagonalDown;
    private LineRequest? _diagonalUp;
    private VerticalTextKind? _vertical;

    private CellFormatRequest(CellFormatSpecJson spec)
    {
        _spec = spec;
    }

    /// <summary>Reports what is wrong with a value and keeps the parsed parts for applying it.</summary>
    public static void Validate(CellFormatSpecJson spec, ValidationContext context, string pointer)
    {
        if (spec == new CellFormatSpecJson())
        {
            context.Report(
                PsaCodes.SchemaViolation, pointer, "The format has no member.", null, ["fill", "borders", "margins", "anchor", "anchorCenter", "vertical", "horizontalOverflow"], "an empty object", "Give at least one member.");
            return;
        }

        var reader = new SpecReader(context);
        var request = new CellFormatRequest(spec);
        if (spec.Fill is { } fill)
        {
            request._fill = FillRequest.Parse(reader, fill.Value, pointer + "/fill", FillUse.Background);
        }

        if (spec.Borders is { } borders)
        {
            if (borders == new CellBordersJson())
            {
                context.Report(PsaCodes.SchemaViolation, pointer + "/borders", "borders has no member.", null, ["all", "outer", "insideHorizontal", "insideVertical", "left", "right", "top", "bottom", "diagonalDown", "diagonalUp"], "an empty object", "Give at least one border.");
            }

            request._left = Line(borders.Left, "left");
            request._right = Line(borders.Right, "right");
            request._top = Line(borders.Top, "top");
            request._bottom = Line(borders.Bottom, "bottom");
            request._insideHorizontal = Line(borders.InsideHorizontal, "insideHorizontal");
            request._insideVertical = Line(borders.InsideVertical, "insideVertical");
            request._outer = Line(borders.Outer, "outer");
            request._all = Line(borders.All, "all");
            request._diagonalDown = Line(borders.DiagonalDown, "diagonalDown");
            request._diagonalUp = Line(borders.DiagonalUp, "diagonalUp");
        }

        if (spec.Margins is { } margins)
        {
            _ = TextFormatChecks.Length(context, margins.Left, 0, int.MaxValue, pointer + "/margins/left");
            _ = TextFormatChecks.Length(context, margins.Top, 0, int.MaxValue, pointer + "/margins/top");
            _ = TextFormatChecks.Length(context, margins.Right, 0, int.MaxValue, pointer + "/margins/right");
            _ = TextFormatChecks.Length(context, margins.Bottom, 0, int.MaxValue, pointer + "/margins/bottom");
        }

        if (spec.Vertical is { } vertical)
        {
            request._vertical = reader.TokenOf(vertical, pointer + "/vertical", s_directions, PsaCodes.ValueOutOfRange);
        }

        TextFormatChecks.Known(context, spec.HorizontalOverflow is TextHorizontalOverflow.Unknown, pointer + "/horizontalOverflow", "horizontal overflow", "clip");
        s_parsed.AddOrUpdate(spec, request);

        LineRequest? Line(LineSpecJson? line, string name)
        {
            return line is null ? null : LineRequest.Parse(reader, line.Value, pointer + "/borders/" + name);
        }
    }

    /// <summary>Applies a checked value to a range, which grows to the whole of the merged areas that it touches.</summary>
    public static void Apply(CellFormatSpecJson spec, Table table, TableRange range, ApplyContext context)
    {
        CellFormatRequest request = s_parsed.TryGetValue(spec, out CellFormatRequest? parsed) ? parsed : throw new InvalidOperationException("The cell format was not checked.");
        request.Apply(table, Whole(table, range), context);
    }

    private static TableRange Whole(Table table, TableRange range)
    {
        IReadOnlyList<TableRange> areas = MergeMap.Build(table).Areas;
        while (areas.FirstOrDefault(area => area.IntersectsWith(range) && !range.Contains(area)) is { CellCount: > 0 } cut)
        {
            int row = Math.Min(range.Row, cut.Row);
            int column = Math.Min(range.Column, cut.Column);
            range = new TableRange(row, column, Math.Max(range.LastRow, cut.LastRow) - row + 1, Math.Max(range.LastColumn, cut.LastColumn) - column + 1);
        }

        return range;
    }

    private void Apply(Table table, TableRange range, ApplyContext context)
    {
        // All lines are worked out before the first is written: a line that a value changes only in part starts from the one that is shown.
        var lines = new List<(CellFormat Format, CellEdge Edge, LineProperties? Line)>();
        for (int r = range.Row; r <= range.LastRow; r++)
        {
            for (int c = range.Column; c <= range.LastColumn; c++)
            {
                TableCell cell = table[r, c];
                if (cell.IsHorizontalContinuation || cell.IsVerticalContinuation)
                {
                    continue;
                }

                int lastRow = r + cell.RowSpan - 1;
                int lastColumn = c + cell.ColumnSpan - 1;
                Add(CellEdge.Left, c == range.Column, _left, _insideVertical);
                Add(CellEdge.Right, lastColumn == range.LastColumn, _right, _insideVertical);
                Add(CellEdge.Top, r == range.Row, _top, _insideHorizontal);
                Add(CellEdge.Bottom, lastRow == range.LastRow, _bottom, _insideHorizontal);
                ApplyToCell(table, cell, context);

                void Add(CellEdge edge, bool outside, LineRequest? side, LineRequest? inside)
                {
                    LineRequest?[] requests = outside ? [_all, _outer, side] : [_all, inside];
                    if (Array.TrueForAll(requests, static request => request is null))
                    {
                        return;
                    }

                    LineProperties? line = cell.FormatOrNull?.GetDeclaredBorder(edge) ?? Shown(table.GetEffectiveCellFormat(r, edge == CellEdge.Right ? lastColumn : c), edge, () => table.GetEffectiveCellFormat(lastRow, c));
                    foreach (LineRequest? request in requests)
                    {
                        line = request is null ? line : Visible(request.Change(line));
                    }

                    lines.Add((cell.Format, edge, line));
                }
            }
        }

        foreach ((CellFormat format, CellEdge edge, LineProperties? line) in lines)
        {
            format.SetSharedBorder(edge, line);
        }
    }

    private static LineProperties? Shown(EffectiveCellFormat format, CellEdge edge, Func<EffectiveCellFormat> last)
    {
        return edge switch
        {
            CellEdge.Left => format.BorderLeft.Value,
            CellEdge.Right => format.BorderRight.Value,
            CellEdge.Top => format.BorderTop.Value,
            _ => last().BorderBottom.Value,
        };
    }

    // A width or a dash without a paint draws nothing, so a border that had none gets the text color, as PowerPoint's pen has at first.
    private static LineProperties? Visible(LineProperties? line)
    {
        return line is { Fill: null } ? line with { Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Text1)) } : line;
    }

    private void ApplyToCell(Table table, TableCell cell, ApplyContext context)
    {
        CellFormat format = cell.Format;
        if (_fill is { } fill)
        {
            format.Fill = fill.Inherit ? null : fill.Resolve(context, BoxOf(table, cell));
        }

        if (_diagonalDown is { } down)
        {
            format.BorderDiagonalDown = Visible(down.Change(format.BorderDiagonalDown));
        }

        if (_diagonalUp is { } up)
        {
            format.BorderDiagonalUp = Visible(up.Change(format.BorderDiagonalUp));
        }

        format.MarginLeft = _spec.Margins?.Left?.AbsoluteLength ?? format.MarginLeft;
        format.MarginTop = _spec.Margins?.Top?.AbsoluteLength ?? format.MarginTop;
        format.MarginRight = _spec.Margins?.Right?.AbsoluteLength ?? format.MarginRight;
        format.MarginBottom = _spec.Margins?.Bottom?.AbsoluteLength ?? format.MarginBottom;
        if (_spec.Anchor is { } anchor)
        {
            format.Anchor = anchor switch
            {
                CellAnchor.Top => TextAnchor.Top,
                CellAnchor.Middle => TextAnchor.Center,
                CellAnchor.Bottom => TextAnchor.Bottom,
                CellAnchor.Justified => TextAnchor.Justified,
                _ => TextAnchor.Distributed,
            };
        }

        if (_spec.AnchorCenter is { } center)
        {
            format.AnchorCenter = center;
        }

        if (_vertical is { } vertical)
        {
            format.Vertical = vertical;
        }

        if (_spec.HorizontalOverflow is { } overflow)
        {
            format.HorizontalOverflow = overflow;
        }
    }

    private static Size2D BoxOf(Table table, TableCell cell)
    {
        long width = 0;
        long height = 0;
        for (int i = 0; i < cell.ColumnSpan; i++)
        {
            width += table.Columns[cell.ColumnIndex + i].Width.Emu;
        }

        for (int i = 0; i < cell.RowSpan; i++)
        {
            height += table.Rows[cell.RowIndex + i].Height.Emu;
        }

        return new Size2D(new Length(Math.Min(width, Length.MaxCoordinate.Emu)), new Length(Math.Min(height, Length.MaxCoordinate.Emu)));
    }
}
