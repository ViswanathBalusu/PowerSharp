// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Reads the Office Math structures from limits to scripts (ECMA-376-1 section 22.1.2; spec 19 section 5.2, SR-MTH-029 to SR-MTH-036, SR-MTH-038):
/// <c>m:limLow</c>, <c>m:limUpp</c>, <c>m:m</c>, <c>m:nary</c>, <c>m:phant</c>, <c>m:rad</c>, <c>m:sPre</c>, <c>m:sSub</c>, <c>m:sSup</c> and <c>m:sSubSup</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each structure reads its property element and its arguments through <see cref="StructureReadSupport"/>, declaring exactly what the file holds; the defaults of
/// section 5.2 come from the <c>Effective</c> members of the model (U+222B, the limit location of section 6.1, <c>m:show</c> on and the other flags off). An argument
/// that the file lacks stays empty with PS1907 (SR-MTH-038).
/// </para>
/// <para>
/// <b>Matrices.</b> <c>m:m</c> (SR-MTH-030, SR-MTH-031) grows its grid as it reads: a row for each <c>m:mr</c>, a column whenever a row has more <c>m:e</c> than the
/// grid has columns. The grid is rectangular, so rows with fewer cells than the widest row are padded with empty cells, and a row without <c>m:e</c> or a matrix
/// without <c>m:mr</c> keeps one empty cell; each of these repairs is reported with PS1907. The column properties of <c>m:mcs</c> are applied in order once the
/// grid is known: each <c>m:mc</c> declares the alignment (<c>m:mcJc</c>) of <c>m:count</c> columns (1 to 255, 1 when absent). When the counts do not sum to
/// the column count, the columns beyond the counts declare no alignment and counts beyond the columns are dropped, with PS1907, so the model holds the normalized
/// column properties that a writer writes (SR-MTH-031). A grid beyond <c>MathMaxMatrixCells</c> stops the read like the other limits: the item is preserved with
/// PS1904 (FR-MTH-230).
/// </para>
/// </remarks>
internal static class StructureReadersB
{
    private const int DefaultColumnCount = 1;

    /// <summary>Reads the structure element that the reader is on when it is one of this reader's; the caller entered a nesting level for it.</summary>
    /// <param name="state">The state of the read, whose reader is on an element of the math namespace.</param>
    /// <param name="node">The detached structure, or <see langword="null"/> when the element is not one of this reader's.</param>
    /// <returns><see langword="true"/> when the element was read.</returns>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when it is empty or not read.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static bool TryRead(MathReadState state, out MathNode? node)
    {
        ArgumentNullException.ThrowIfNull(state);
        node = state.Reader.LocalName switch
        {
            "limLow" => ReadLowerLimit(state),
            "limUpp" => ReadUpperLimit(state),
            "m" => ReadMatrix(state),
            "nary" => ReadNary(state),
            "phant" => ReadPhantom(state),
            "rad" => ReadRadical(state),
            "sPre" => ReadPreSubSuperscript(state),
            "sSub" => ReadSubscript(state),
            "sSup" => ReadSuperscript(state),
            "sSubSup" => ReadSubSuperscript(state),
            _ => null,
        };
        return node is not null;
    }

    // m:limLow (CT_LimLow): m:limLowPr (m:ctrlPr), m:e, m:lim (SR-MTH-029).
    private static MathLowerLimit ReadLowerLimit(MathReadState state)
    {
        var limit = new MathLowerLimit();
        StructureReadSupport.Read(state, limit, "limLowPr", properties: null, ("e", limit.Base), ("lim", limit.Limit));
        return limit;
    }

    // m:limUpp (CT_LimUpp): m:limUppPr (m:ctrlPr), m:e, m:lim (SR-MTH-029).
    private static MathUpperLimit ReadUpperLimit(MathReadState state)
    {
        var limit = new MathUpperLimit();
        StructureReadSupport.Read(state, limit, "limUppPr", properties: null, ("e", limit.Base), ("lim", limit.Limit));
        return limit;
    }

    // m:nary (CT_Nary): m:naryPr (m:chr, m:limLoc, m:grow, m:subHide, m:supHide, m:ctrlPr), m:sub, m:sup, m:e (SR-MTH-032).
    private static MathNary ReadNary(MathReadState state)
    {
        var nary = new MathNary();
        StructureReadSupport.Read(state, nary, "naryPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "chr":
                    if (MathValueReader.TryReadCharacter(current, out string? character))
                    {
                        nary.Operator = character;
                    }

                    return true;
                case "limLoc":
                    MathValueReader.ReadToken(current, MathTokens.LimitLocations, nary.SetLimitLocationFromToken);
                    return true;
                case "grow":
                    nary.Grow = OnOffValue.Read(current);
                    return true;
                case "subHide":
                    nary.HideSubscript = OnOffValue.Read(current);
                    return true;
                case "supHide":
                    nary.HideSuperscript = OnOffValue.Read(current);
                    return true;
                default:
                    return false;
            }
        }, ("sub", nary.Subscript), ("sup", nary.Superscript), ("e", nary.Base));
        return nary;
    }

    // m:phant (CT_Phant): m:phantPr (m:show, m:zeroWid, m:zeroAsc, m:zeroDesc, m:transp, m:ctrlPr), m:e (SR-MTH-033).
    private static MathPhantom ReadPhantom(MathReadState state)
    {
        var phantom = new MathPhantom();
        StructureReadSupport.Read(state, phantom, "phantPr", current =>
        {
            switch (current.Reader.LocalName)
            {
                case "show":
                    phantom.Show = OnOffValue.Read(current);
                    return true;
                case "zeroWid":
                    phantom.ZeroWidth = OnOffValue.Read(current);
                    return true;
                case "zeroAsc":
                    phantom.ZeroAscent = OnOffValue.Read(current);
                    return true;
                case "zeroDesc":
                    phantom.ZeroDescent = OnOffValue.Read(current);
                    return true;
                case "transp":
                    phantom.Transparent = OnOffValue.Read(current);
                    return true;
                default:
                    return false;
            }
        }, ("e", phantom.Base));
        return phantom;
    }

    // m:rad (CT_Rad): m:radPr (m:degHide, m:ctrlPr), m:deg, m:e (SR-MTH-034).
    private static MathRadical ReadRadical(MathReadState state)
    {
        var radical = new MathRadical();
        StructureReadSupport.Read(state, radical, "radPr", current =>
        {
            if (current.Reader.LocalName != "degHide")
            {
                return false;
            }

            radical.HideDegree = OnOffValue.Read(current);
            return true;
        }, ("deg", radical.Degree), ("e", radical.Base));
        return radical;
    }

    // m:sPre (CT_SPre): m:sPrePr (m:ctrlPr), m:sub, m:sup, m:e (SR-MTH-035).
    private static MathPreSubSuperscript ReadPreSubSuperscript(MathReadState state)
    {
        var scripts = new MathPreSubSuperscript();
        StructureReadSupport.Read(state, scripts, "sPrePr", properties: null, ("sub", scripts.Subscript), ("sup", scripts.Superscript), ("e", scripts.Base));
        return scripts;
    }

    // m:sSub (CT_SSub): m:sSubPr (m:ctrlPr), m:e, m:sub (SR-MTH-036).
    private static MathSubscript ReadSubscript(MathReadState state)
    {
        var script = new MathSubscript();
        StructureReadSupport.Read(state, script, "sSubPr", properties: null, ("e", script.Base), ("sub", script.Subscript));
        return script;
    }

    // m:sSup (CT_SSup): m:sSupPr (m:ctrlPr), m:e, m:sup (SR-MTH-036).
    private static MathSuperscript ReadSuperscript(MathReadState state)
    {
        var script = new MathSuperscript();
        StructureReadSupport.Read(state, script, "sSupPr", properties: null, ("e", script.Base), ("sup", script.Superscript));
        return script;
    }

    // m:sSubSup (CT_SSubSup): m:sSubSupPr (m:alnScr, m:ctrlPr), m:e, m:sub, m:sup (SR-MTH-036).
    private static MathSubSuperscript ReadSubSuperscript(MathReadState state)
    {
        var scripts = new MathSubSuperscript();
        StructureReadSupport.Read(state, scripts, "sSubSupPr", current =>
        {
            if (current.Reader.LocalName != "alnScr")
            {
                return false;
            }

            scripts.AlignScripts = OnOffValue.Read(current);
            return true;
        }, ("e", scripts.Base), ("sub", scripts.Subscript), ("sup", scripts.Superscript));
        return scripts;
    }

    // m:m (CT_M): m:mPr (m:baseJc, m:plcHide, m:rSpRule, m:cGpRule, m:rSp, m:cSp, m:cGp, m:mcs, m:ctrlPr), m:mr+ of m:e+ (SR-MTH-030, SR-MTH-031). See the remarks of the class.
    private static MathMatrix ReadMatrix(MathReadState state)
    {
        var matrix = new MathMatrix(1, DefaultColumnCount);
        List<(int Count, string? Alignment)>? columns = null;
        var cellsPerRow = new List<int>();
        var kept = new List<GridKept>();
        StructureReadSupport.ReadChildren(state, matrix, "mPr", current => ReadMatrixProperty(current, matrix, ref columns), current =>
        {
            if (!string.Equals(current.Reader.LocalName, "mr", StringComparison.Ordinal))
            {
                return false;
            }

            if (cellsPerRow.Count > 0 && !TryGrow(current, matrix.RowCount + 1, matrix.ColumnCount))
            {
                return true;
            }

            if (cellsPerRow.Count > 0)
            {
                matrix.InsertRow(matrix.RowCount);
            }

            cellsPerRow.Add(ReadMatrixRow(current, matrix, cellsPerRow.Count, kept));
            return true;
        }, kept);

        if (state.Exceeded)
        {
            return matrix;
        }

        if (cellsPerRow.Count == 0)
        {
            // CT_M needs one m:mr: the matrix keeps its single empty cell.
            state.ReportRepaired("missing m:mr");
        }
        else if (cellsPerRow.Exists(count => count != matrix.ColumnCount))
        {
            state.ReportRepaired("padded");
        }

        if (columns is not null)
        {
            ApplyColumns(state, matrix, columns);
        }

        // The grid is final: the content that the matrix does not model is anchored to its cells.
        MathPreservation.PlaceGridContent(matrix, kept);
        return matrix;
    }

    // Reads a child of m:mPr other than m:ctrlPr into the matrix; m:mcs is collected and applied when the grid is known.
    private static bool ReadMatrixProperty(MathReadState state, MathMatrix matrix, ref List<(int Count, string? Alignment)>? columns)
    {
        int value;
        switch (state.Reader.LocalName)
        {
            case "baseJc":
                MathValueReader.ReadToken(state, MathTokens.VerticalAlignments, matrix.SetBaseJustificationFromToken);
                return true;
            case "plcHide":
                matrix.HidePlaceholders = OnOffValue.Read(state);
                return true;
            case "rSpRule":
                MathValueReader.ReadSpacingRule(state, matrix.SetRowSpacingRuleFromToken);
                return true;
            case "cGpRule":
                MathValueReader.ReadSpacingRule(state, matrix.SetColumnGapRuleFromToken);
                return true;
            case "rSp":
                if (MathValueReader.TryReadInteger(state, 0, int.MaxValue, out value))
                {
                    matrix.RowSpacing = value;
                }

                return true;
            case "cSp":
                if (MathValueReader.TryReadInteger(state, 0, int.MaxValue, out value))
                {
                    matrix.MinColumnWidth = value;
                }

                return true;
            case "cGp":
                if (MathValueReader.TryReadInteger(state, 0, int.MaxValue, out value))
                {
                    matrix.ColumnGap = value;
                }

                return true;
            case "mcs":
                columns = ReadColumns(state, matrix);
                return true;
            default:
                return false;
        }
    }

    // m:mcs (CT_MCS): m:mc+ of m:mcPr (m:count, m:mcJc). Each entry is a count of columns, 1 when absent, and the alignment token, null when absent.
    private static List<(int Count, string? Alignment)> ReadColumns(MathReadState state, MathMatrix matrix)
    {
        var columns = new List<(int Count, string? Alignment)>();
        MathReader.ReadChildren(state, current =>
        {
            if (!MathReader.IsMathElement(current.Reader, "mc"))
            {
                _ = MathPreservation.KeepChild(current, matrix, PreservedAnchor.PartLevel);
                return;
            }

            int count = 1;
            string? alignment = null;
            bool hasProperties = false;
            MathReader.ReadChildren(current, child =>
            {
                if (!MathReader.IsMathElement(child.Reader, "mcPr"))
                {
                    _ = MathPreservation.KeepChild(child, matrix, PreservedAnchor.PartLevel);
                    return;
                }

                if (!child.Claim(ref hasProperties))
                {
                    return;
                }

                MathPreservation.ReportUnknownAttributes(child, allowValue: false);
                MathValueReader.ReadPropertyChildren(child, property =>
                {
                    switch (property.Reader.LocalName)
                    {
                        case "count":
                            if (MathValueReader.TryReadInteger(property, 1, 255, out int value))
                            {
                                count = value;
                            }

                            return true;
                        case "mcJc":
                            MathValueReader.ReadToken(property, MathTokens.HorizontalAlignments, token => alignment = token);
                            return true;
                        default:
                            return false;
                    }
                }, matrix);
            });

            columns.Add((count, alignment));
        });

        return columns;
    }

    // Reads the cells of the m:mr that the reader is on into a row of the grid, adding columns as needed. Returns the number of m:e of the row.
    private static int ReadMatrixRow(MathReadState state, MathMatrix matrix, int row, List<GridKept> kept)
    {
        int cells = 0;
        MathReader.ReadChildren(state, current =>
        {
            // CT_MR holds only m:e; anything else is kept with the number of cells in front of it (SR-MTH-011).
            if (!MathReader.IsMathElement(current.Reader, "e"))
            {
                if (MathPreservation.ReadUnknownChild(current) is { } payload)
                {
                    kept.Add(new GridKept(payload, row, cells));
                }

                return;
            }

            if (cells == matrix.ColumnCount)
            {
                if (!TryGrow(current, matrix.RowCount, matrix.ColumnCount + 1))
                {
                    return;
                }

                matrix.InsertColumn(matrix.ColumnCount);
            }

            MathReader.ReadArgument(current, matrix[row, cells]);
            cells++;
        });

        return cells;
    }

    // Checks that a grid of the given size is within MathMaxMatrixCells; otherwise the read stops (PS1904).
    private static bool TryGrow(MathReadState state, int rows, int columns)
    {
        if ((long)rows * columns <= MathLimits.ForReading(state.Context.Scope.Limits.MathMaxMatrixCells, MathLimits.MaxMatrixCells))
        {
            return true;
        }

        state.MarkExceeded();
        return false;
    }

    // Declares the column alignments of m:mcs in order, and reports PS1907 when the counts do not sum to the column count (SR-MTH-031).
    private static void ApplyColumns(MathReadState state, MathMatrix matrix, List<(int Count, string? Alignment)> columns)
    {
        int column = 0;
        foreach ((int count, string? alignment) in columns)
        {
            for (int i = 0; i < count && column < matrix.ColumnCount; i++, column++)
            {
                if (alignment is not null)
                {
                    matrix.SetColumnAlignmentFromToken(column, alignment);
                }
            }
        }

        long total = 0;
        foreach ((int count, _) in columns)
        {
            total += count;
        }

        if (total != matrix.ColumnCount)
        {
            state.ReportRepaired("mcs");
        }
    }
}
