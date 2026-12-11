// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// Maps the environments of the LaTeX syntax tree to matrices, delimiters and equation arrays (spec 19 section 6.3; T19.06.04, FR-MTH-113). It
/// works for <see cref="LatexStructureMapper"/>, which hands it every environment and every command that no other mapper owns, and takes its
/// nodes back into the sequence under construction.
/// </summary>
/// <remarks>
/// <para>
/// <c>matrix</c> is a matrix; <c>pmatrix</c>, <c>bmatrix</c>, <c>Bmatrix</c>, <c>vmatrix</c> and <c>Vmatrix</c> are the same matrix inside a delimiter
/// with the characters <c>( )</c>, <c>[ ]</c>, <c>{ }</c>, <c>| |</c> and <c>‖ ‖</c>; <c>smallmatrix</c> gives every cell the argument size -1. A row
/// with fewer cells than the widest row is completed with empty cells, as LaTeX does. <c>array</c> reads its column specification: <c>l</c> and
/// <c>r</c> declare the alignment of the column, <c>c</c> declares nothing because centred is the default of a column, vertical rules (<c>|</c>)
/// and the inter-column material of <c>@{…}</c>, <c>!{…}</c>, <c>&gt;{…}</c> and <c>&lt;{…}</c> are dropped with a warning, and a row with more cells
/// than the specification has columns is an error. The position <c>[t]</c> or <c>[b]</c> of <c>array</c>, <c>aligned</c> and <c>gathered</c> declares
/// the vertical alignment of the structure; <c>[c]</c> is the default and declares nothing.
/// </para>
/// <para>
/// <c>aligned</c>, <c>align</c>, <c>align*</c> and <c>split</c> are an equation array whose rows hold an alignment point at each <c>&amp;</c>: the
/// first run of the cell after the ampersand declares it, and an empty run stands in when the cell does not start with a run.
/// <c>gathered</c> and <c>gather</c> are the same array without alignment points, so an ampersand in them is an error, as in LaTeX.
/// <c>cases</c> and <c>dcases</c> are such an array inside a delimiter with the begin character <c>{</c> and no end character. <c>equation</c> and
/// <c>equation*</c> are only their content; a second row or an ampersand is an error.
/// </para>
/// <para>
/// The commands that belong in these environments and have no counterpart are dropped with a warning: <c>\hline</c>, <c>\label</c>,
/// <c>\tag</c>, <c>\nonumber</c> and <c>\notag</c> (spec 19 section 6.3).
/// </para>
/// </remarks>
internal sealed class LatexEnvironmentMapper
{
    private const string DoubleBar = "‖";
    private const int SmallMatrixArgumentSize = -1;

    private readonly LatexStructureMapper _owner;
    private readonly string _input;

    /// <summary>Initializes the mapper of one structure mapper.</summary>
    /// <param name="owner">The structure mapper that hands over the constructs and takes the nodes.</param>
    /// <param name="input">The text that the tree was parsed from; positions of errors refer to it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="input"/> is <see langword="null"/>.</exception>
    internal LatexEnvironmentMapper(LatexStructureMapper owner, string input)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(input);
        _owner = owner;
        _input = input;
    }

    /// <summary>Maps an environment and adds its nodes to the sequence under construction.</summary>
    /// <param name="atom">The item of the tree.</param>
    /// <param name="sink">The sequence under construction.</param>
    /// <returns><see langword="true"/> when the item is an environment of this mapper and was mapped; <see langword="false"/> for any other item.</returns>
    /// <exception cref="MathParseException">The environment is malformed (PSA1901), has a construct that is not supported (PSA1902), or exceeds a limit (PSA1906).</exception>
    internal bool TryMapAtom(LatexSyntax atom, LatexStructureMapper.NodeSink sink)
    {
        ArgumentNullException.ThrowIfNull(atom);
        ArgumentNullException.ThrowIfNull(sink);
        if (atom is not LatexEnvironment environment)
        {
            return false;
        }

        switch (environment.Name)
        {
            case "matrix":
                sink.Add(Matrix(environment, null, null, small: false, null));
                return true;
            case "pmatrix":
                sink.Add(Matrix(environment, "(", ")", small: false, null));
                return true;
            case "bmatrix":
                sink.Add(Matrix(environment, "[", "]", small: false, null));
                return true;
            case "Bmatrix":
                sink.Add(Matrix(environment, "{", "}", small: false, null));
                return true;
            case "vmatrix":
                sink.Add(Matrix(environment, "|", "|", small: false, null));
                return true;
            case "Vmatrix":
                sink.Add(Matrix(environment, DoubleBar, DoubleBar, small: false, null));
                return true;
            case "smallmatrix":
                sink.Add(Matrix(environment, null, null, small: true, null));
                return true;
            case "array":
                sink.Add(Matrix(environment, null, null, small: false, ParseColumns(environment)));
                return true;
            case "cases" or "dcases":
                MathEquationArray cases = EquationArray(environment, alignmentPoints: true);
                sink.Add(_owner.Build(environment, () => MathBuilder.Delimited("{", string.Empty, MathSpec.FromNode(cases))));
                return true;
            case "aligned" or "align" or "align*" or "split":
                sink.Add(EquationArray(environment, alignmentPoints: true));
                return true;
            case "gathered" or "gather":
                sink.Add(EquationArray(environment, alignmentPoints: false));
                return true;
            case "equation" or "equation*":
                sink.AddRange(Equation(environment));
                return true;
            default:
                return false;
        }
    }

    /// <summary>Maps a command that belongs in an environment and has no counterpart: it is dropped with a warning.</summary>
    /// <param name="command">The command, as it is in the command table.</param>
    /// <returns><see langword="true"/> when the command belongs to this mapper and was dropped; <see langword="false"/> when it is another mapper's.</returns>
    internal bool TryMapCommand(LatexCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        string? what = command.Name switch
        {
            "hline" => "a horizontal rule has no counterpart",
            "label" => "a label has no counterpart",
            "tag" => "an equation tag has no counterpart",
            "nonumber" or "notag" => "the equation number switch has no counterpart",
            _ => null,
        };
        if (what is null)
        {
            return false;
        }

        _owner.Warn(command, what + " and \\" + command.Name + " was dropped");
        return true;
    }

    // ------------------------------------------------------------------ matrices

    // The matrix of an environment, inside a delimiter when open and close are given. A column specification (array) fixes the columns;
    // otherwise the widest row does.
    private MathNode Matrix(LatexEnvironment environment, string? open, string? close, bool small, List<MathHorizontalAlignment?>? columnAlignments)
    {
        int rows = environment.Rows.Count;
        int columns = columnAlignments?.Count ?? 0;
        foreach (IReadOnlyList<LatexGroup> row in environment.Rows)
        {
            if (columnAlignments is not null && row.Count > columns)
            {
                _owner.Fail(
                    LatexErrorCodes.Syntax,
                    AmpersandBefore(row[columns], environment),
                    "at most " + MessageText.Invariant(columns) + " cells in a row",
                    "the row has more cells than the column specification has columns");
            }

            columns = Math.Max(columns, row.Count);
        }

        long cellCount = (long)rows * columns;
        if (cellCount > MathLimits.MaxMatrixCells)
        {
            _owner.Fail(
                LatexErrorCodes.Limit,
                environment,
                null,
                "the matrix has " + MessageText.Invariant(cellCount) + " cells; at most " + MessageText.Invariant(MathLimits.MaxMatrixCells) + " are allowed (Math.MaxMatrixCells)");
        }

        var cells = new MathSpec[rows, columns];
        for (int r = 0; r < rows; r++)
        {
            IReadOnlyList<LatexGroup> row = environment.Rows[r];
            for (int c = 0; c < row.Count; c++)
            {
                cells[r, c] = LatexStructureMapper.Spec(_owner.MapGroup(row[c]));
            }
        }

        MathMatrix matrix = _owner.Build(environment, () => MathBuilder.Matrix(rows, columns, (r, c) => cells[r, c]));
        if (columnAlignments is not null)
        {
            for (int c = 0; c < columns; c++)
            {
                if (columnAlignments[c] is { } alignment)
                {
                    matrix.SetColumnAlignment(c, alignment);
                }
            }
        }

        if (small)
        {
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    matrix[r, c].ArgumentSize = SmallMatrixArgumentSize;
                }
            }
        }

        if (PositionOf(environment) is { } position)
        {
            matrix.BaseJustification = position;
        }

        if (open is null || close is null)
        {
            return matrix;
        }

        return _owner.Build(environment, () => MathBuilder.Delimited(open, close, MathSpec.FromNode(matrix)));
    }

    // The column specification of array: l, c and r, with the rules and inter-column material that have no counterpart dropped. A column that
    // is centred declares nothing, because that is the default of a column (null in the result).
    private List<MathHorizontalAlignment?> ParseColumns(LatexEnvironment environment)
    {
        if (environment.Columns is not { } specification)
        {
            // The parser reads the column specification of every array.
            throw new UnreachableException();
        }

        string text = specification.Value;
        var columns = new List<MathHorizontalAlignment?>();
        bool ruleWarned = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case 'l':
                    columns.Add(MathHorizontalAlignment.Left);
                    break;
                case 'c':
                    columns.Add(null);
                    break;
                case 'r':
                    columns.Add(MathHorizontalAlignment.Right);
                    break;
                case '|':
                    if (!ruleWarned)
                    {
                        ruleWarned = true;
                        _owner.Warn(Character(specification, i), "a vertical rule between columns has no counterpart and was dropped");
                    }

                    break;
                case ' ' or '\t' or '\r' or '\n':
                    break;
                case '@' or '!' or '>' or '<':
                    int close = SkipBraced(specification, i, environment);
                    _owner.Warn(new LatexRaw(specification.Start + i, close - i + 1, string.Empty), "the column material '" + c + "{…}' has no counterpart and was dropped");
                    i = close;
                    break;
                case 'p' or 'm' or 'b' or 'X' or '*':
                    _owner.Fail(
                        LatexErrorCodes.Unsupported,
                        Character(specification, i),
                        "a column type l, c or r",
                        "the column type '" + c + "' is not supported");
                    break;
                default:
                    _owner.Fail(
                        LatexErrorCodes.Syntax,
                        Character(specification, i),
                        "a column type l, c or r",
                        "the character is not a column type");
                    break;
            }
        }

        if (columns.Count == 0)
        {
            _owner.Fail(LatexErrorCodes.Syntax, specification.Length > 0 ? specification : environment, "a column type l, c or r", "the column specification has no column");
        }

        return columns;
    }

    // The index of the brace that closes the group which follows the specifier at text[index]; the raw argument is balanced, so it exists
    // whenever the group does.
    private int SkipBraced(LatexRaw specification, int index, LatexEnvironment environment)
    {
        string text = specification.Value;
        int i = index + 1;
        while (i < text.Length && text[i] is ' ' or '\t' or '\r' or '\n')
        {
            i++;
        }

        if (i >= text.Length || text[i] != '{')
        {
            _owner.Fail(LatexErrorCodes.Syntax, Character(specification, index), "'{' after the column specifier '" + text[index] + "'", null);
            throw new UnreachableException();
        }

        int level = 0;
        for (; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\\':
                    i++;
                    break;
                case '{':
                    level++;
                    break;
                case '}':
                    if (--level == 0)
                    {
                        return i;
                    }

                    break;
                default:
                    break;
            }
        }

        _owner.Fail(LatexErrorCodes.Syntax, environment, "'}'", "the group of the column specifier is not closed");
        throw new UnreachableException();
    }

    // ------------------------------------------------------------------ equation arrays

    // One row for each row of the environment. With alignment points, the first run of every cell after the first declares one; without, a
    // second cell is an error.
    private MathEquationArray EquationArray(LatexEnvironment environment, bool alignmentPoints)
    {
        var rows = new MathSpec[environment.Rows.Count];
        for (int r = 0; r < rows.Length; r++)
        {
            IReadOnlyList<LatexGroup> cells = environment.Rows[r];
            List<MathNode> nodes = _owner.MapGroup(cells[0]);
            if (cells.Count > 1 && !alignmentPoints)
            {
                _owner.Fail(
                    LatexErrorCodes.Syntax,
                    AmpersandBefore(cells[1], environment),
                    null,
                    "'&' sets an alignment point and " + environment.Name + " has none; use aligned to align the rows");
            }

            for (int c = 1; c < cells.Count; c++)
            {
                List<MathNode> cell = _owner.MapGroup(cells[c]);
                MarkAlignmentPoint(cell);
                nodes.AddRange(cell);
            }

            rows[r] = LatexStructureMapper.Spec(nodes);
        }

        MathEquationArray array = _owner.Build(environment, () => MathBuilder.Equations(rows));
        if (PositionOf(environment) is { } position)
        {
            array.BaseJustification = position;
        }

        return array;
    }

    // The alignment point stands at the start of the cell: its first run declares it, or an empty run when the cell starts with a structure.
    private static void MarkAlignmentPoint(List<MathNode> cell)
    {
        if (cell.Count > 0 && cell[0] is MathRun run)
        {
            run.Properties.AlignmentPoint = true;
            return;
        }

        var point = new MathRun(string.Empty);
        point.Properties.AlignmentPoint = true;
        cell.Insert(0, point);
    }

    // equation and equation*: the content of the one row.
    private List<MathNode> Equation(LatexEnvironment environment)
    {
        if (environment.Rows.Count > 1)
        {
            _owner.Fail(
                LatexErrorCodes.Syntax,
                RowBreakBefore(environment.Rows[1][0], environment),
                null,
                environment.Name + " holds one equation; use aligned or gathered for several rows");
        }

        IReadOnlyList<LatexGroup> cells = environment.Rows[0];
        if (cells.Count > 1)
        {
            _owner.Fail(
                LatexErrorCodes.Syntax,
                AmpersandBefore(cells[1], environment),
                null,
                "'&' sets an alignment point and " + environment.Name + " has none; use aligned to align the rows");
        }

        return _owner.MapGroup(cells[0]);
    }

    // ------------------------------------------------------------------ helpers

    // The declared vertical alignment of the position argument: [t] top, [b] bottom, [c] and no position leave the default.
    private MathVerticalAlignment? PositionOf(LatexEnvironment environment)
    {
        if (environment.Position is not { } position)
        {
            return null;
        }

        switch (position.Value.Trim())
        {
            case "t":
                return MathVerticalAlignment.Top;
            case "b":
                return MathVerticalAlignment.Bottom;
            case "c":
                return null;
            default:
                _owner.Fail(LatexErrorCodes.Syntax, position.Length > 0 ? position : environment, "'t', 'c' or 'b' as the position", "the position is not supported");
                throw new UnreachableException();
        }
    }

    // One character of a raw argument as a node of its own, to anchor a diagnostic at it.
    private static LatexRaw Character(LatexRaw raw, int index)
    {
        return new LatexRaw(raw.Start + index, 1, raw.Value.Substring(index, 1));
    }

    // The ampersand before a cell, found by looking back over white space; the fallback when a comment or anything else is in the way.
    private LatexSyntax AmpersandBefore(LatexGroup cell, LatexSyntax fallback)
    {
        int i = Math.Min(cell.Start, _input.Length) - 1;
        while (i >= 0 && char.IsWhiteSpace(_input[i]))
        {
            i--;
        }

        return i >= 0 && _input[i] == '&' ? new LatexRaw(i, 1, "&") : fallback;
    }

    // The row break before the first cell of a row, found the same way.
    private LatexSyntax RowBreakBefore(LatexGroup cell, LatexSyntax fallback)
    {
        int i = Math.Min(cell.Start, _input.Length) - 1;
        while (i >= 0 && char.IsWhiteSpace(_input[i]))
        {
            i--;
        }

        return i >= 1 && _input[i] == '\\' && _input[i - 1] == '\\' ? new LatexRaw(i - 1, 2, "\\\\") : fallback;
    }
}
