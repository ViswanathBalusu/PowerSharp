// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>What a node of the <see cref="DependencyGraph"/> stands for.</summary>
internal enum DependencyNodeKind : byte
{
    /// <summary>A formula cell, which may be the anchor of an array or a dynamic array.</summary>
    Cell = 0,

    /// <summary>A defined name.</summary>
    Name,
}

/// <summary>What the dependency graph found in the formula of a node, beyond its precedents.</summary>
[Flags]
internal enum DependencyNodeFlags : byte
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The formula calls a volatile function: <c>TODAY</c>, <c>NOW</c>, <c>RAND</c> or <c>RANDBETWEEN</c> (spec 16 section 6.12.6).</summary>
    Volatile = 1,

    /// <summary>
    /// The formula calls <c>INDIRECT</c> or <c>OFFSET</c>, which build references at run time, so its precedents cannot all be found statically. Both
    /// are unsupported functions (section 6.11.9): the cell keeps its cached value. The reference arguments of <c>OFFSET</c> are precedents.
    /// </summary>
    IndirectReference = 2,

    /// <summary>The cell is the anchor of a dynamic array (<see cref="CellFormulaDetails.IsDynamicArray"/>).</summary>
    DynamicArray = 4,

    /// <summary>The cell is the anchor of a legacy array formula; its <see cref="DependencyNode.OutputRange"/> is the array range.</summary>
    LegacyArray = 8,

    /// <summary>The formula does not parse (or the name is a macro name), so it has no precedents and keeps its cached value (FR-CHM-313).</summary>
    Unparsed = 16,

    /// <summary>The formula holds a spill reference <c>A1#</c>, whose precedents follow the anchor's current spill range.</summary>
    SpillReference = 32,
}

/// <summary>One cell of the workbook as a key of the dependency graph.</summary>
/// <param name="Sheet">The worksheet.</param>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
internal readonly record struct CellKey(Worksheet Sheet, int Row, int Column);

/// <summary>A rectangle of one worksheet as a precedent of the dependency graph.</summary>
/// <param name="Sheet">The worksheet.</param>
/// <param name="Range">The rectangle.</param>
internal readonly record struct SheetRange(Worksheet Sheet, GridRange Range);

/// <summary>
/// A node of the <see cref="DependencyGraph"/>: a formula cell (with the anchors of arrays and dynamic arrays) or a defined name, with the precedents
/// that were found statically in its formula (spec 16 section 6.12.2).
/// </summary>
internal sealed class DependencyNode
{
    private static readonly CellKey[] s_noCells = [];
    private static readonly SheetRange[] s_noRanges = [];
    private static readonly DefinedName[] s_noNames = [];
    private static readonly string[] s_noText = [];

    internal DependencyNode(int id, Worksheet sheet, int row, int column)
    {
        Id = id;
        Kind = DependencyNodeKind.Cell;
        Sheet = sheet;
        Row = row;
        Column = column;
    }

    internal DependencyNode(int id, DefinedName name)
    {
        Id = id;
        Kind = DependencyNodeKind.Name;
        Name = name;
    }

    /// <summary>Gets the number of the node in its graph. A number is reused after its node was removed, so <see cref="IsRemoved"/> tells a stale node apart.</summary>
    internal int Id { get; }

    /// <summary>Gets what the node stands for.</summary>
    internal DependencyNodeKind Kind { get; }

    /// <summary>Gets the worksheet of a cell node, or <see langword="null"/> for a name.</summary>
    internal Worksheet? Sheet { get; }

    /// <summary>Gets the zero-based row of a cell node; 0 for a name.</summary>
    internal int Row { get; }

    /// <summary>Gets the zero-based column of a cell node; 0 for a name.</summary>
    internal int Column { get; }

    /// <summary>Gets the defined name of a name node, or <see langword="null"/> for a cell.</summary>
    internal DefinedName? Name { get; }

    /// <summary>Gets what the formula holds beyond its precedents.</summary>
    internal DependencyNodeFlags Flags { get; set; }

    /// <summary>
    /// Gets the cells that the formula of an array or dynamic-array anchor writes (<c>x:f@ref</c>), or <see langword="null"/> for a node that writes
    /// only its own cell. A formula that reads a cell of the range depends on the anchor.
    /// </summary>
    internal GridRange? OutputRange { get; set; }

    /// <summary>Gets the shared group of a shared formula (<c>x:f@si</c>), or <see langword="null"/>.</summary>
    internal int? SharedGroup { get; set; }

    /// <summary>Gets a value that tells whether the cell is the anchor of its shared group, which holds the text of the group.</summary>
    internal bool IsSharedAnchor { get; set; }

    /// <summary>Gets the single cells that the formula refers to, in (worksheet index, row, column) order.</summary>
    internal IReadOnlyList<CellKey> PrecedentCells { get; set; } = s_noCells;

    /// <summary>Gets the rectangles of more than one cell that the formula refers to, one per worksheet of a 3-D reference, in (worksheet index, rows, columns) order.</summary>
    internal IReadOnlyList<SheetRange> PrecedentRanges { get; set; } = s_noRanges;

    /// <summary>Gets the defined names that the formula refers to, in ordinal order of the name and then of the scope.</summary>
    internal IReadOnlyList<DefinedName> PrecedentNames { get; set; } = s_noNames;

    /// <summary>Gets the name texts that the formula looks up, whether they are defined or not, so that adding or removing a name updates the node.</summary>
    internal IReadOnlyList<string> MentionedNames { get; set; } = s_noText;

    /// <summary>Gets the table names that the structured references of the formula use, so that a table edit updates the node.</summary>
    internal IReadOnlyList<string> MentionedTables { get; set; } = s_noText;

    /// <summary>Gets a value that tells whether the node was removed from its graph by an edit.</summary>
    internal bool IsRemoved { get; set; }

    /// <summary>Gets the text that <see cref="Expression"/> was parsed from, or <see langword="null"/> when the text does not parse or the node is a name.</summary>
    internal string? FormulaText { get; private set; }

    /// <summary>Gets the tree of the formula, which nothing changes, so that a recalculation does not parse the text again.</summary>
    internal FormulaExpression? Expression { get; private set; }

    /// <summary>Sets the text and the tree of the formula.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expression">Its tree.</param>
    internal void SetFormula(string text, FormulaExpression expression)
    {
        FormulaText = text;
        Expression = expression;
    }

    /// <summary>Describes the node for tests and debugging: <c>Sheet1!B2</c> or the name.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return Kind == DependencyNodeKind.Name
            ? Name!.Name
            : CellReferenceFormatter.Format(new CellReference(Row, Column, RowAbsolute: false, ColumnAbsolute: false, Sheet!.Name));
    }
}

/// <summary>
/// The dependency graph of the formula engine (spec 16 section 6.12.2, FR-CHM-320): nodes are formula cells, defined names and dynamic-array
/// anchors, and the edges go from each node to the cells, ranges and names that its formula refers to. The recalculation (S16.22) reads the
/// precedents of a node to order the evaluation and the dependants of a changed cell to mark them dirty.
/// </summary>
/// <remarks>
/// <para>
/// Precedents are found statically in the syntax tree: each cell, range, whole row or column and three-dimensional reference (one area per
/// worksheet); each defined name, through the name's node; each structured reference, through the current range of its table (the whole table when
/// the specifier does not resolve); each spill reference <c>A1#</c>, through its anchor cell and the anchor's current spill range; and, for an
/// expression that returns a reference (the range operator with a function or name operand, <c>INDEX</c>, <c>OFFSET</c>), every reference argument
/// of the expression. A range operator whose operands do not resolve statically, as in <c>A1:INDEX(C:C,5)</c>, also gets the smallest rectangle per
/// worksheet that holds all the references of its operands, because its result can lie between them. Everything is an over-approximation that keeps
/// the evaluation order correct. <c>INDIRECT</c> and <c>OFFSET</c> mark the node with <see cref="DependencyNodeFlags.IndirectReference"/>.
/// </para>
/// <para>
/// Defined names. A name node holds the precedents of the name that do not depend on the formula cell that uses it: references with a <c>$</c> on
/// every coordinate that are qualified by a worksheet (or are in a sheet-scoped name, where an unqualified reference addresses the scope sheet),
/// structured references to a named table, and names: a qualified name as written, an unqualified one as looked up from the name's scope (the scope
/// sheet's names and then the workbook's, or the workbook's names for a workbook-scoped name). The parts that do depend on the cell (relative
/// references, which are offsets from <c>A1</c>; unqualified references of a workbook-scoped name; unqualified names) are resolved in the cell's
/// context and become precedents of the cell itself, for every name that the cell reaches. So a cycle through a name, <c>A1 = N + 1</c> with
/// <c>N = Sheet1!$A$1</c>, runs through the name's node.
/// </para>
/// <para>
/// Indexes. Single-cell precedents are indexed in a hash map from cell to dependants; precedents of more than one cell are indexed per worksheet in
/// a <see cref="RangeIntervalIndex"/>. The dependants of a changed cell are then found without expanding ranges, so a whole-column reference costs
/// one entry, not 1,048,576. Formula cells are also indexed per worksheet by position, and the output ranges of array anchors in a second interval
/// index, so that the precedent nodes of a range are found without visiting its empty cells. Nothing is ever expanded into cells, so the graph's size
/// follows the number of formula cells, which <see cref="ChartWorkbookOptions.MaxCells"/> bounds, and the length of their formulas, which
/// <see cref="ChartWorkbookOptions.MaxFormulaLength"/> bounds.
/// </para>
/// <para>
/// Life cycle. The graph registers as a change listener of the workbook when it is made and is built on first use (any query or
/// <see cref="EnsureBuilt"/>). A formula edit removes the old edges of the cell and adds the new ones; a structural edit rebuilds the formula cells
/// of its worksheet and the formulas that use its tables; clearing a worksheet removes its nodes; adding or removing a defined name rebuilds the
/// name's node and every formula that looks up its text. Adding or renaming a worksheet can change what any reference resolves to, so the graph is
/// rebuilt on its next use. Table resizes and spill ranges change without a listener event; their owners call <see cref="UpdateTable"/> and
/// <see cref="UpdateSpillRange"/>.
/// </para>
/// <para>
/// Determinism. Queries return nodes in the order of spec 16 section 6.12.4: cells by (worksheet index, row, column), then names in ordinal order of
/// the name and of the scope. The graph is not safe for concurrent use.
/// </para>
/// </remarks>
internal sealed class DependencyGraph : IWorkbookChangeListener
{
    private readonly ChartWorkbook _workbook;
    private readonly PrecedentCollector _collector;
    private readonly List<DependencyNode?> _nodes = [];
    private readonly Stack<int> _freeIds = new();
    private readonly Dictionary<CellKey, DependencyNode> _cellNodes = [];
    private readonly Dictionary<DefinedName, DependencyNode> _nameNodes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Worksheet, SheetIndex> _sheets = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CellKey, List<int>> _cellDependants = [];
    private readonly Dictionary<DefinedName, List<int>> _nameDependants = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<int>> _nameMentions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<int>> _tableMentions = new(StringComparer.OrdinalIgnoreCase);
    private bool _built;
    private int _singleCellEntries;

    // Every node in the order of Order, until a node is added or removed.
    private DependencyNode[]? _ordered;

    /// <summary>Initializes the graph of a workbook and registers it as a change listener of the workbook. Nothing is built yet.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal DependencyGraph(ChartWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        _workbook = workbook;
        _collector = new PrecedentCollector(workbook);
        workbook.AddChangeListener(this);
    }

    /// <summary>Gets the order of nodes of spec 16 section 6.12.4: cells by (worksheet index, row, column), then names in ordinal order.</summary>
    internal static IComparer<DependencyNode> Order { get; } = Comparer<DependencyNode>.Create(Compare);

    /// <summary>Gets a value that tells whether the graph has been built since it was made or invalidated.</summary>
    internal bool IsBuilt => _built;

    /// <summary>Gets a number above the <see cref="DependencyNode.Id"/> of every node, for tables that hold something for each node.</summary>
    internal int IdLimit => _nodes.Count;

    /// <summary>Gets the number of nodes; builds the graph first.</summary>
    internal int NodeCount
    {
        get
        {
            EnsureBuilt();
            return _cellNodes.Count + _nameNodes.Count;
        }
    }

    /// <summary>Gets the number of entries in the hash map of single-cell precedents: one per formula and cell it refers to; builds the graph first.</summary>
    internal int SingleCellEntryCount
    {
        get
        {
            EnsureBuilt();
            return _singleCellEntries;
        }
    }

    /// <summary>Gets the number of entries in the interval indexes of range precedents: one per formula and rectangle it refers to; builds the graph first.</summary>
    internal int RangeEntryCount
    {
        get
        {
            EnsureBuilt();
            int count = 0;
            foreach (SheetIndex index in _sheets.Values)
            {
                count += index.Ranges.Count;
            }

            return count;
        }
    }

    /// <summary>Compares two nodes in the order of spec 16 section 6.12.4.</summary>
    /// <param name="x">The first node.</param>
    /// <param name="y">The second node.</param>
    /// <returns>A negative number, zero or a positive number as <paramref name="x"/> sorts before, with or after <paramref name="y"/>.</returns>
    internal static int Compare(DependencyNode? x, DependencyNode? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null || y is null)
        {
            return x is null ? -1 : 1;
        }

        if (x.Kind != y.Kind)
        {
            return x.Kind == DependencyNodeKind.Cell ? -1 : 1;
        }

        int order = x.Kind == DependencyNodeKind.Cell
            ? CompareCells(new CellKey(x.Sheet!, x.Row, x.Column), new CellKey(y.Sheet!, y.Row, y.Column))
            : CompareNames(x.Name!, y.Name!);
        return order != 0 ? order : x.Id.CompareTo(y.Id);
    }

    /// <summary>Builds the graph when it has not been built since it was made or invalidated.</summary>
    internal void EnsureBuilt()
    {
        if (!_built)
        {
            Build();
        }
    }

    /// <summary>Forgets every node; the graph is built again on its next use.</summary>
    internal void Invalidate()
    {
        ClearAll();
        _built = false;
    }

    /// <summary>Unregisters the graph from the workbook's change listeners.</summary>
    internal void Detach()
    {
        _workbook.RemoveChangeListener(this);
    }

    /// <summary>Gets every node in the order of <see cref="Order"/>; builds the graph first.</summary>
    /// <returns>The nodes. The array is kept until a formula or a name changes, so the caller must not write to it.</returns>
    internal DependencyNode[] GetNodes()
    {
        EnsureBuilt();
        if (_ordered is not null)
        {
            return _ordered;
        }

        var nodes = new DependencyNode[_cellNodes.Count + _nameNodes.Count];
        int count = 0;
        foreach (DependencyNode node in _cellNodes.Values)
        {
            nodes[count++] = node;
        }

        foreach (DependencyNode node in _nameNodes.Values)
        {
            nodes[count++] = node;
        }

        Array.Sort(nodes, Order);
        _ordered = nodes;
        return nodes;
    }

    /// <summary>Finds the node of a formula cell; builds the graph first.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="node">The node, when the cell holds a formula.</param>
    /// <returns><see langword="true"/> when the cell has a node.</returns>
    internal bool TryGetCellNode(Worksheet sheet, int row, int column, [NotNullWhen(true)] out DependencyNode? node)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        EnsureBuilt();
        return _cellNodes.TryGetValue(new CellKey(sheet, row, column), out node);
    }

    /// <summary>Finds the node of a defined name; builds the graph first.</summary>
    /// <param name="name">The defined name of the workbook.</param>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the name has a node.</returns>
    internal bool TryGetNameNode(DefinedName name, [NotNullWhen(true)] out DependencyNode? node)
    {
        ArgumentNullException.ThrowIfNull(name);
        EnsureBuilt();
        return _nameNodes.TryGetValue(name, out node);
    }

    /// <summary>
    /// Gets the nodes that a node depends on directly: the formula cells inside its precedent cells and ranges, the array anchors whose output range
    /// meets them, and the nodes of its precedent names. A node that refers to itself is among its own precedents.
    /// </summary>
    /// <param name="node">A node of this graph.</param>
    /// <returns>The precedent nodes in the order of <see cref="Order"/>, each once.</returns>
    internal DependencyNode[] GetPrecedents(DependencyNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        EnsureBuilt();
        if (node.PrecedentRanges.Count == 0 && node.PrecedentNames.Count == 0 && node.PrecedentCells.Count <= 1)
        {
            // Most formulas refer to one cell or none, which needs no set.
            return GetSinglePrecedent(node.PrecedentCells);
        }

        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        var owners = new List<int>();
        for (int i = 0; i < node.PrecedentCells.Count; i++)
        {
            CellKey cell = node.PrecedentCells[i];
            if (_cellNodes.TryGetValue(cell, out DependencyNode? precedent))
            {
                found.Add(precedent);
            }

            if (_sheets.TryGetValue(cell.Sheet, out SheetIndex? index) && index.Outputs.Count > 0)
            {
                index.Outputs.FindContaining(cell.Row, cell.Column, owners);
            }
        }

        foreach (SheetRange range in node.PrecedentRanges)
        {
            if (!_sheets.TryGetValue(range.Sheet, out SheetIndex? index))
            {
                continue;
            }

            GridRange area = range.Range;
            long low = Position(area.FirstRow, area.FirstColumn);
            long high = Position(area.LastRow, area.LastColumn);
            foreach (long position in index.Positions.GetViewBetween(low, high))
            {
                int column = (int)(position % SpreadsheetGrid.MaxColumns);
                if (column >= area.FirstColumn && column <= area.LastColumn)
                {
                    found.Add(_cellNodes[new CellKey(range.Sheet, (int)(position / SpreadsheetGrid.MaxColumns), column)]);
                }
            }

            index.Outputs.FindOverlapping(area, owners);
        }

        foreach (DefinedName name in node.PrecedentNames)
        {
            if (_nameNodes.TryGetValue(name, out DependencyNode? precedent))
            {
                found.Add(precedent);
            }
        }

        AddOwners(owners, found);
        return Sorted(found);
    }

    /// <summary>
    /// Gets the nodes that depend on a node directly: for a cell node, the formulas that refer to its cell or, for an array anchor, to any cell of
    /// its output range; for a name node, the formulas and names that refer to the name.
    /// </summary>
    /// <param name="node">A node of this graph.</param>
    /// <returns>The dependant nodes in the order of <see cref="Order"/>, each once.</returns>
    internal DependencyNode[] GetDependants(DependencyNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        EnsureBuilt();
        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        if (node.Kind == DependencyNodeKind.Name)
        {
            if (_nameDependants.TryGetValue(node.Name!, out List<int>? ids))
            {
                AddOwners(ids, found);
            }
        }
        else
        {
            CollectDependants(node.Sheet!, node.OutputRange ?? new GridRange(node.Row, node.Column, node.Row, node.Column), found);
        }

        return Sorted(found);
    }

    /// <summary>Gets the nodes whose formulas refer to a cell, directly or through a range that holds it; what a value edit of the cell changes first.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The dependant nodes in the order of <see cref="Order"/>, each once.</returns>
    internal DependencyNode[] GetCellDependants(Worksheet sheet, int row, int column)
    {
        return GetRangeDependants(sheet, new GridRange(row, column, row, column));
    }

    /// <summary>Gets the nodes whose formulas refer to at least one cell of a range, as a spill range or a cleared area changes them.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="range">The range, inside the grid.</param>
    /// <returns>The dependant nodes in the order of <see cref="Order"/>, each once.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is empty or outside the grid.</exception>
    internal DependencyNode[] GetRangeDependants(Worksheet sheet, GridRange range)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        CheckRange(range);
        EnsureBuilt();
        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        CollectDependants(sheet, range, found);
        return Sorted(found);
    }

    /// <summary>
    /// Gets the array and dynamic-array anchors whose output range (<see cref="DependencyNode.OutputRange"/>, more than one cell) meets a range: what
    /// the spill algorithm checks a target range against (spec 16 section 6.12.8).
    /// </summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="range">The range, inside the grid.</param>
    /// <returns>The anchors in the order of <see cref="Order"/>, each once.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is empty or outside the grid.</exception>
    internal DependencyNode[] GetOutputOwners(Worksheet sheet, GridRange range)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        CheckRange(range);
        EnsureBuilt();
        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        if (_sheets.TryGetValue(sheet, out SheetIndex? index))
        {
            var owners = new List<int>();
            index.Outputs.FindOverlapping(range, owners);
            AddOwners(owners, found);
        }

        return Sorted(found);
    }

    /// <summary>Rebuilds the node of one cell after its formula was set, changed or removed; the shared group of an anchor is rebuilt with it.</summary>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    internal void UpdateCell(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!_built)
        {
            return;
        }

        var cells = new List<(int Row, int Column)> { (row, column) };
        if (_cellNodes.TryGetValue(new CellKey(sheet, row, column), out DependencyNode? old) && old.IsSharedAnchor && _sheets.TryGetValue(sheet, out SheetIndex? index))
        {
            foreach (long position in index.Positions)
            {
                DependencyNode member = _cellNodes[new CellKey(sheet, (int)(position / SpreadsheetGrid.MaxColumns), (int)(position % SpreadsheetGrid.MaxColumns))];
                if (!ReferenceEquals(member, old) && member.SharedGroup == old.SharedGroup)
                {
                    cells.Add((member.Row, member.Column));
                }
            }
        }

        RebuildCells(sheet, cells);
    }

    /// <summary>Rebuilds every formula cell of a worksheet and every formula that uses one of its tables, after rows or columns were inserted or deleted.</summary>
    /// <param name="sheet">The worksheet.</param>
    internal void RebuildWorksheet(Worksheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!_built)
        {
            return;
        }

        RemoveNodes(NodesOf(sheet));
        AddSheetNodes(sheet);
        foreach (SpreadsheetTable table in sheet.Tables)
        {
            RebuildMentions(_tableMentions, table.Name, table.DisplayName);
        }
    }

    /// <summary>Rebuilds the formulas that use a table, after the table was resized or replaced (FR-CHM-283).</summary>
    /// <param name="table">The table as it is now.</param>
    internal void UpdateTable(SpreadsheetTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (_built)
        {
            RebuildMentions(_tableMentions, table.Name, table.DisplayName);
        }
    }

    /// <summary>
    /// Updates the graph after the spill range of a dynamic-array anchor changed (spec 16 section 6.12.8): the anchor's output range, and the formulas
    /// that refer to the anchor through a spill reference.
    /// </summary>
    /// <param name="sheet">The worksheet of the anchor.</param>
    /// <param name="row">The zero-based row of the anchor.</param>
    /// <param name="column">The zero-based column of the anchor.</param>
    internal void UpdateSpillRange(Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!_built)
        {
            return;
        }

        var spillUsers = new List<DependencyNode>();
        if (_cellDependants.TryGetValue(new CellKey(sheet, row, column), out List<int>? ids))
        {
            foreach (int id in ids)
            {
                if (_nodes[id] is { } user && (user.Flags & DependencyNodeFlags.SpillReference) != 0)
                {
                    spillUsers.Add(user);
                }
            }
        }

        RebuildCells(sheet, [(row, column)]);
        RebuildNodes(spillUsers);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
    {
        if ((change & WorkbookCellChange.Formula) != 0)
        {
            UpdateCell(worksheet, row, column);
        }
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetCleared(Worksheet worksheet)
    {
        if (_built)
        {
            RemoveNodes(NodesOf(worksheet));
        }
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetAdded(Worksheet worksheet)
    {
        // A reference to a worksheet that did not exist, or a 3-D span, can now resolve differently.
        Invalidate();
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetRenamed(Worksheet worksheet, string oldName)
    {
        Invalidate();
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnDefinedNameChanged(DefinedName name, bool added)
    {
        if (!_built)
        {
            return;
        }

        if (_nameNodes.TryGetValue(name, out DependencyNode? old))
        {
            RemoveNodes([old]);
        }

        if (added)
        {
            AddNameNode(name);
        }

        RebuildMentions(_nameMentions, name.Name, null);
    }

    /// <inheritdoc/>
    void IWorkbookChangeListener.OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
    {
        RebuildWorksheet(worksheet);
    }

    private static long Position(int row, int column)
    {
        return ((long)row * SpreadsheetGrid.MaxColumns) + column;
    }

    private static int CompareCells(CellKey x, CellKey y)
    {
        int order = x.Sheet.Index.CompareTo(y.Sheet.Index);
        if (order == 0)
        {
            order = x.Row.CompareTo(y.Row);
        }

        return order != 0 ? order : x.Column.CompareTo(y.Column);
    }

    private static int CompareRanges(SheetRange x, SheetRange y)
    {
        int order = x.Sheet.Index.CompareTo(y.Sheet.Index);
        if (order == 0)
        {
            order = x.Range.FirstRow.CompareTo(y.Range.FirstRow);
        }

        if (order == 0)
        {
            order = x.Range.FirstColumn.CompareTo(y.Range.FirstColumn);
        }

        if (order == 0)
        {
            order = x.Range.LastRow.CompareTo(y.Range.LastRow);
        }

        return order != 0 ? order : x.Range.LastColumn.CompareTo(y.Range.LastColumn);
    }

    private static int CompareNames(DefinedName x, DefinedName y)
    {
        int order = string.CompareOrdinal(x.Name, y.Name);
        return order != 0 ? order : (x.LocalSheetIndex ?? -1).CompareTo(y.LocalSheetIndex ?? -1);
    }

    private static DependencyNode[] Sorted(HashSet<DependencyNode> nodes)
    {
        if (nodes.Count == 0)
        {
            return [];
        }

        var sorted = new DependencyNode[nodes.Count];
        nodes.CopyTo(sorted);
        Array.Sort(sorted, Order);
        return sorted;
    }

    private static void CheckRange(GridRange range)
    {
        if (range.FirstRow < 0 || range.FirstColumn < 0 || range.LastRow < range.FirstRow || range.LastColumn < range.FirstColumn
            || range.LastRow >= SpreadsheetGrid.MaxRows || range.LastColumn >= SpreadsheetGrid.MaxColumns)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "The range must hold at least one cell and lie inside the grid.");
        }
    }

    private static GridRange ToGrid(CellRange range)
    {
        return new GridRange(
            Math.Min(range.Start.Row, range.End.Row),
            Math.Min(range.Start.Column, range.End.Column),
            Math.Max(range.Start.Row, range.End.Row),
            Math.Max(range.Start.Column, range.End.Column));
    }

    private static void AddTo<TKey>(Dictionary<TKey, List<int>> map, TKey key, int id)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out List<int>? ids))
        {
            ids = [];
            map.Add(key, ids);
        }

        ids.Add(id);
    }

    // Removes the given ids from the buckets of the given keys; returns how many entries went.
    private static int RemoveFrom<TKey>(Dictionary<TKey, List<int>> map, IEnumerable<TKey> keys, HashSet<int> ids)
        where TKey : notnull
    {
        int removed = 0;
        foreach (TKey key in keys)
        {
            if (map.TryGetValue(key, out List<int>? bucket))
            {
                removed += bucket.RemoveAll(ids.Contains);
                if (bucket.Count == 0)
                {
                    map.Remove(key);
                }
            }
        }

        return removed;
    }

    private void Build()
    {
        ClearAll();
        _built = true;
        foreach (Worksheet sheet in _workbook.Worksheets)
        {
            AddSheetNodes(sheet);
        }

        foreach (DefinedName name in _workbook.DefinedNames)
        {
            AddNameNode(name);
        }
    }

    private void ClearAll()
    {
        _ordered = null;
        _nodes.Clear();
        _freeIds.Clear();
        _cellNodes.Clear();
        _nameNodes.Clear();
        _sheets.Clear();
        _cellDependants.Clear();
        _nameDependants.Clear();
        _nameMentions.Clear();
        _tableMentions.Clear();
        _singleCellEntries = 0;
    }

    private SheetIndex IndexOf(Worksheet sheet)
    {
        if (!_sheets.TryGetValue(sheet, out SheetIndex? index))
        {
            index = new SheetIndex();
            _sheets.Add(sheet, index);
        }

        return index;
    }

    private List<DependencyNode> NodesOf(Worksheet sheet)
    {
        var nodes = new List<DependencyNode>();
        if (_sheets.TryGetValue(sheet, out SheetIndex? index))
        {
            foreach (long position in index.Positions)
            {
                nodes.Add(_cellNodes[new CellKey(sheet, (int)(position / SpreadsheetGrid.MaxColumns), (int)(position % SpreadsheetGrid.MaxColumns))]);
            }
        }

        return nodes;
    }

    private void AddOwners(List<int> ids, HashSet<DependencyNode> found)
    {
        foreach (int id in ids)
        {
            if (_nodes[id] is { } node)
            {
                found.Add(node);
            }
        }
    }

    // The nodes that give one cell its value: the formula in it, and the arrays whose ranges it lies in.
    private DependencyNode[] GetSinglePrecedent(IReadOnlyList<CellKey> cells)
    {
        if (cells.Count == 0)
        {
            return [];
        }

        CellKey cell = cells[0];
        _ = _cellNodes.TryGetValue(cell, out DependencyNode? precedent);
        if (!_sheets.TryGetValue(cell.Sheet, out SheetIndex? index) || index.Outputs.Count == 0)
        {
            return precedent is null ? [] : [precedent];
        }

        var found = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        if (precedent is not null)
        {
            found.Add(precedent);
        }

        var owners = new List<int>();
        index.Outputs.FindContaining(cell.Row, cell.Column, owners);
        AddOwners(owners, found);
        return Sorted(found);
    }

    // The formulas that refer to a cell of the range: single-cell precedents from the hash map, rectangles from the interval index.
    private void CollectDependants(Worksheet sheet, GridRange range, HashSet<DependencyNode> found)
    {
        var owners = new List<int>();
        long cells = ((long)range.LastRow - range.FirstRow + 1) * ((long)range.LastColumn - range.FirstColumn + 1);
        if (cells <= _cellDependants.Count)
        {
            for (int row = range.FirstRow; row <= range.LastRow; row++)
            {
                for (int column = range.FirstColumn; column <= range.LastColumn; column++)
                {
                    if (_cellDependants.TryGetValue(new CellKey(sheet, row, column), out List<int>? ids))
                    {
                        owners.AddRange(ids);
                    }
                }
            }
        }
        else
        {
            foreach (KeyValuePair<CellKey, List<int>> entry in _cellDependants)
            {
                CellKey key = entry.Key;
                if (ReferenceEquals(key.Sheet, sheet) && key.Row >= range.FirstRow && key.Row <= range.LastRow && key.Column >= range.FirstColumn && key.Column <= range.LastColumn)
                {
                    owners.AddRange(entry.Value);
                }
            }
        }

        if (_sheets.TryGetValue(sheet, out SheetIndex? index))
        {
            index.Ranges.FindOverlapping(range, owners);
        }

        AddOwners(owners, found);
    }

    private int NextId()
    {
        if (_freeIds.Count > 0)
        {
            return _freeIds.Pop();
        }

        _nodes.Add(null);
        return _nodes.Count - 1;
    }

    // Adds the formula cells of a worksheet in row-major order; the members of a shared group take the text of their anchor, moved.
    private void AddSheetNodes(Worksheet sheet)
    {
        StoredCell[] cells = sheet.Store.GetOrdered();
        Dictionary<int, (int Row, int Column, string Text)>? anchors = SharedAnchors(cells);
        foreach (StoredCell cell in cells)
        {
            AddCellNode(sheet, cell.Row, cell.Column, cell.Record, anchors);
        }
    }

    private static Dictionary<int, (int Row, int Column, string Text)>? SharedAnchors(StoredCell[] cells)
    {
        Dictionary<int, (int Row, int Column, string Text)>? anchors = null;
        foreach (StoredCell cell in cells)
        {
            if (cell.Record.FormulaDetails is { IsSharedAnchor: true, SharedIndex: { } group } && cell.Record.Formula is { } text)
            {
                anchors ??= [];
                anchors[group] = (cell.Row, cell.Column, text);
            }
        }

        return anchors;
    }

    private void AddCellNode(Worksheet sheet, int row, int column, in CellRecord record, Dictionary<int, (int Row, int Column, string Text)>? anchors)
    {
        CellFormulaDetails? details = record.FormulaDetails;
        if (details is { Kind: CellFormulaKind.DataTable })
        {
            // A what-if data table is kept as a constant (FR-CHM-273).
            return;
        }

        string? text = record.Formula;
        if (text is null && details is { Kind: CellFormulaKind.Shared, SharedIndex: { } group } && anchors is not null && anchors.TryGetValue(group, out (int Row, int Column, string Text) anchor))
        {
            text = FormulaReferenceShifter.Shift(anchor.Text, row - anchor.Row, column - anchor.Column);
        }

        if (text is null)
        {
            return;
        }

        var node = new DependencyNode(NextId(), sheet, row, column);
        if (details is { Kind: CellFormulaKind.Array })
        {
            node.Flags |= details.IsDynamicArray ? DependencyNodeFlags.DynamicArray : DependencyNodeFlags.LegacyArray;
            if (details.Range is { } output && output != new GridRange(row, column, row, column))
            {
                node.OutputRange = output;
            }
        }
        else if (details is { Kind: CellFormulaKind.Shared })
        {
            node.SharedGroup = details.SharedIndex;
            node.IsSharedAnchor = details.IsSharedAnchor;
        }

        if (FormulaParser.TryParse(text, FormulaParseContext.CellFormula, _workbook.Options, null, out FormulaExpression? tree, out _, out _))
        {
            _collector.Reset();
            _collector.CollectCell(tree, sheet, row, column);
            _collector.CopyTo(node);
            node.SetFormula(text, tree);
        }
        else
        {
            node.Flags |= DependencyNodeFlags.Unparsed;
        }

        Register(node);
    }

    private void AddNameNode(DefinedName name)
    {
        var node = new DependencyNode(NextId(), name);
        string text = name.Formula.Length > 0 && name.Formula[0] == '=' ? name.Formula[1..] : name.Formula;
        if (!name.IsMacro && FormulaParser.TryParse(text, FormulaParseContext.DefinedName, _workbook.Options, null, out FormulaExpression? tree, out _, out _))
        {
            Worksheet? scope = name.LocalSheetIndex is int index && index >= 0 && index < _workbook.Worksheets.Count ? _workbook.Worksheets[index] : null;
            _collector.Reset();
            _collector.CollectName(tree, scope);
            _collector.CopyTo(node);
        }
        else
        {
            node.Flags |= DependencyNodeFlags.Unparsed;
        }

        Register(node);
    }

    private void Register(DependencyNode node)
    {
        _ordered = null;
        _nodes[node.Id] = node;
        int id = node.Id;
        if (node.Kind == DependencyNodeKind.Cell)
        {
            Worksheet sheet = node.Sheet!;
            _cellNodes.Add(new CellKey(sheet, node.Row, node.Column), node);
            SheetIndex index = IndexOf(sheet);
            index.Positions.Add(Position(node.Row, node.Column));
            if (node.OutputRange is { } output)
            {
                index.Outputs.Add(output, id);
            }
        }
        else
        {
            _nameNodes.Add(node.Name!, node);
        }

        foreach (CellKey cell in node.PrecedentCells)
        {
            AddTo(_cellDependants, cell, id);
            _singleCellEntries++;
        }

        foreach (SheetRange range in node.PrecedentRanges)
        {
            IndexOf(range.Sheet).Ranges.Add(range.Range, id);
        }

        foreach (DefinedName name in node.PrecedentNames)
        {
            AddTo(_nameDependants, name, id);
        }

        foreach (string name in node.MentionedNames)
        {
            AddTo(_nameMentions, name, id);
        }

        foreach (string table in node.MentionedTables)
        {
            AddTo(_tableMentions, table, id);
        }
    }

    // Removes nodes and their entries; buckets are filtered once per key, so removing many nodes that share a precedent stays linear.
    private void RemoveNodes(List<DependencyNode> nodes)
    {
        if (nodes.Count == 0)
        {
            return;
        }

        _ordered = null;
        var ids = new HashSet<int>();
        var cells = new HashSet<CellKey>();
        var names = new HashSet<DefinedName>(ReferenceEqualityComparer.Instance);
        var nameTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tableTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DependencyNode node in nodes)
        {
            if (node.IsRemoved)
            {
                continue;
            }

            ids.Add(node.Id);
            cells.UnionWith(node.PrecedentCells);
            names.UnionWith(node.PrecedentNames);
            nameTexts.UnionWith(node.MentionedNames);
            tableTexts.UnionWith(node.MentionedTables);
            foreach (SheetRange range in node.PrecedentRanges)
            {
                _sheets[range.Sheet].Ranges.Remove(range.Range, node.Id);
            }

            if (node.Kind == DependencyNodeKind.Cell)
            {
                _cellNodes.Remove(new CellKey(node.Sheet!, node.Row, node.Column));
                SheetIndex index = _sheets[node.Sheet!];
                index.Positions.Remove(Position(node.Row, node.Column));
                if (node.OutputRange is { } output)
                {
                    index.Outputs.Remove(output, node.Id);
                }
            }
            else
            {
                _nameNodes.Remove(node.Name!);
            }

            node.IsRemoved = true;
            _nodes[node.Id] = null;
        }

        _singleCellEntries -= RemoveFrom(_cellDependants, cells, ids);
        RemoveFrom(_nameDependants, names, ids);
        RemoveFrom(_nameMentions, nameTexts, ids);
        RemoveFrom(_tableMentions, tableTexts, ids);
        foreach (int id in ids)
        {
            _freeIds.Push(id);
        }
    }

    // Removes the nodes at the cells and adds them again from what the worksheet holds now.
    private void RebuildCells(Worksheet sheet, IReadOnlyList<(int Row, int Column)> cells)
    {
        var old = new List<DependencyNode>();
        foreach ((int row, int column) in cells)
        {
            if (_cellNodes.TryGetValue(new CellKey(sheet, row, column), out DependencyNode? node))
            {
                old.Add(node);
            }
        }

        RemoveNodes(old);
        var positions = new SortedSet<long>();
        foreach ((int row, int column) in cells)
        {
            positions.Add(Position(row, column));
        }

        Dictionary<int, (int Row, int Column, string Text)>? anchors = null;
        bool anchorsRead = false;
        foreach (long position in positions)
        {
            int row = (int)(position / SpreadsheetGrid.MaxColumns);
            int column = (int)(position % SpreadsheetGrid.MaxColumns);
            if (!sheet.Store.TryGet(row, column, out CellRecord record))
            {
                continue;
            }

            if (record.Formula is null && record.FormulaDetails is { Kind: CellFormulaKind.Shared } && !anchorsRead)
            {
                anchors = SharedAnchors(sheet.Store.GetOrdered());
                anchorsRead = true;
            }

            AddCellNode(sheet, row, column, record, anchors);
        }
    }

    // Rebuilds nodes of any kind: cells grouped by worksheet, names one by one.
    private void RebuildNodes(List<DependencyNode> nodes)
    {
        var bySheet = new Dictionary<Worksheet, List<(int Row, int Column)>>(ReferenceEqualityComparer.Instance);
        var sheets = new List<Worksheet>();
        var names = new List<DefinedName>();
        nodes.Sort(Order);
        foreach (DependencyNode node in nodes)
        {
            if (node.IsRemoved)
            {
                continue;
            }

            if (node.Kind == DependencyNodeKind.Name)
            {
                names.Add(node.Name!);
                continue;
            }

            if (!bySheet.TryGetValue(node.Sheet!, out List<(int Row, int Column)>? cells))
            {
                cells = [];
                bySheet.Add(node.Sheet!, cells);
                sheets.Add(node.Sheet!);
            }

            cells.Add((node.Row, node.Column));
        }

        foreach (Worksheet sheet in sheets)
        {
            RebuildCells(sheet, bySheet[sheet]);
        }

        foreach (DefinedName name in names)
        {
            if (_nameNodes.TryGetValue(name, out DependencyNode? node))
            {
                RemoveNodes([node]);
                AddNameNode(name);
            }
        }
    }

    private void RebuildMentions(Dictionary<string, List<int>> mentions, string text, string? otherText)
    {
        var nodes = new HashSet<DependencyNode>(ReferenceEqualityComparer.Instance);
        foreach (string? key in new[] { text, otherText })
        {
            if (key is not null && mentions.TryGetValue(key, out List<int>? ids))
            {
                AddOwners(ids, nodes);
            }
        }

        RebuildNodes([.. nodes]);
    }

    /// <summary>The per-worksheet indexes: range precedents, output ranges of array anchors, and the positions of the formula cells.</summary>
    private sealed class SheetIndex
    {
        internal RangeIntervalIndex Ranges { get; } = new();

        internal RangeIntervalIndex Outputs { get; } = new();

        internal SortedSet<long> Positions { get; } = [];
    }

    /// <summary>How a walk of a formula tree treats the references it meets.</summary>
    private enum WalkMode : byte
    {
        /// <summary>Every reference: the formula of a cell, or a part of a name that is taken whole.</summary>
        Full = 0,

        /// <summary>The formula of a name, for its node: only the parts that do not depend on the formula cell that uses the name.</summary>
        NameNode,

        /// <summary>The formula of a name that a cell uses, for the cell: only the parts that depend on the cell.</summary>
        NameInCell,
    }

    /// <summary>One step of the walk: a node with its mode, or the end of a range operator whose bounding box is due.</summary>
    private readonly record struct WalkItem(FormulaExpression? Node, WalkMode Mode, int RangeDepth, bool Covered, int MarkerStart);

    /// <summary>Finds the precedents of one formula by walking its tree with an explicit stack (spec 16 section 6.12.2).</summary>
    private sealed class PrecedentCollector
    {
        private readonly ChartWorkbook _workbook;
        private readonly HashSet<CellKey> _cells = [];
        private readonly HashSet<SheetRange> _ranges = [];
        private readonly HashSet<DefinedName> _names = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _nameTexts = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _tableTexts = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<DefinedName> _visited = new(ReferenceEqualityComparer.Instance);
        private readonly Queue<DefinedNameDefinition> _pendingNames = new();
        private readonly List<SheetRange> _trail = [];
        private DependencyNodeFlags _flags;

        internal PrecedentCollector(ChartWorkbook workbook)
        {
            _workbook = workbook;
        }

        // Forgets the formula collected last, so that one collector serves every node of the graph.
        internal void Reset()
        {
            _cells.Clear();
            _ranges.Clear();
            _names.Clear();
            _nameTexts.Clear();
            _tableTexts.Clear();
            _visited.Clear();
            _pendingNames.Clear();
            _trail.Clear();
            _flags = DependencyNodeFlags.None;
        }

        // The formula of a cell, then the cell-dependent parts of every name it reaches.
        internal void CollectCell(FormulaExpression tree, Worksheet sheet, int row, int column)
        {
            var names = new DefinedNameResolver(_workbook, sheet, row, column);
            Walk(tree, WalkMode.Full, names.CreateReferenceResolver(), names, (row, column), scoped: false, recordFlags: true);
            while (_pendingNames.Count > 0)
            {
                DefinedNameDefinition definition = _pendingNames.Dequeue();
                Walk(definition.Expression!, WalkMode.NameInCell, definition.Resolver, names, (row, column), definition.Scope is not null, recordFlags: false);
            }
        }

        // The formula of a name, for its node; unqualified references and names resolve in the name's scope.
        internal void CollectName(FormulaExpression tree, Worksheet? scope)
        {
            var names = new DefinedNameResolver(_workbook, scope);
            Walk(tree, WalkMode.NameNode, names.CreateReferenceResolver(), names, null, scope is not null, recordFlags: true);
        }

        internal void CopyTo(DependencyNode node)
        {
            node.Flags |= _flags;
            var cells = new CellKey[_cells.Count];
            _cells.CopyTo(cells);
            Array.Sort(cells, CompareCells);
            var ranges = new SheetRange[_ranges.Count];
            _ranges.CopyTo(ranges);
            Array.Sort(ranges, CompareRanges);
            var names = new DefinedName[_names.Count];
            _names.CopyTo(names);
            Array.Sort(names, CompareNames);
            node.PrecedentCells = cells;
            node.PrecedentRanges = ranges;
            node.PrecedentNames = names;
            node.MentionedNames = SortedTexts(_nameTexts);
            node.MentionedTables = SortedTexts(_tableTexts);
        }

        private static string[] SortedTexts(HashSet<string> texts)
        {
            string[] sorted = new string[texts.Count];
            int count = 0;
            foreach (string text in texts)
            {
                sorted[count++] = text.ToUpperInvariant();
            }

            Array.Sort(sorted, StringComparer.Ordinal);
            return sorted;
        }

        // Whether a part of a name's formula means the same cells whichever cell uses the name: references with a $ on every coordinate that name
        // their worksheet (or lie in a sheet-scoped name), qualified names, and structured references to a named table outside "#This Row".
        private static bool IsContextFree(FormulaExpression subtree, bool scoped)
        {
            var pending = new Stack<FormulaExpression>();
            pending.Push(subtree);
            while (pending.Count > 0)
            {
                FormulaExpression node = pending.Pop();
                switch (node)
                {
                    case FormulaCellExpression cell:
                        if (!cell.Cell.RowAbsolute || !cell.Cell.ColumnAbsolute || !Qualified(cell.Sheet, scoped))
                        {
                            return false;
                        }

                        break;
                    case FormulaAreaExpression area:
                        if (!area.First.RowAbsolute || !area.First.ColumnAbsolute || !area.Last.RowAbsolute || !area.Last.ColumnAbsolute || !Qualified(area.Sheet, scoped))
                        {
                            return false;
                        }

                        break;
                    case FormulaLineRangeExpression line:
                        if (!line.FirstAbsolute || !line.LastAbsolute || !Qualified(line.Sheet, scoped))
                        {
                            return false;
                        }

                        break;
                    case FormulaNameExpression { Prefix: not FormulaPrefix.Parameter } name:
                        if (name.Sheet is null)
                        {
                            return false;
                        }

                        break;
                    case FormulaStructuredReferenceExpression structured:
                        string specifier = structured.Reference.Specifier;
                        if (structured.Reference.TableName is null || specifier.Contains('@', StringComparison.Ordinal) || specifier.Contains("#This Row", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        break;
                    default:
                        IReadOnlyList<FormulaExpression> children = node.Children;
                        for (int i = 0; i < children.Count; i++)
                        {
                            pending.Push(children[i]);
                        }

                        break;
                }
            }

            return true;
        }

        private static bool Qualified(FormulaSheetPrefix? prefix, bool scoped)
        {
            return scoped || prefix?.FirstSheet is not null || prefix is { WorkbookIndex: > 0 };
        }

        private static bool Include(WalkMode mode, FormulaExpression node, bool scoped)
        {
            return mode switch
            {
                WalkMode.Full => true,
                WalkMode.NameNode => IsContextFree(node, scoped),
                _ => !IsContextFree(node, scoped),
            };
        }

        private static bool IsIndirect(string name)
        {
            return string.Equals(name, "INDIRECT", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "OFFSET", StringComparison.OrdinalIgnoreCase);
        }

        private void Walk(
            FormulaExpression tree,
            WalkMode mode,
            ReferenceResolver resolver,
            DefinedNameResolver names,
            (int Row, int Column)? formulaCell,
            bool scoped,
            bool recordFlags)
        {
            var pending = new Stack<WalkItem>();
            pending.Push(new WalkItem(tree, mode, 0, false, -1));
            while (pending.Count > 0)
            {
                WalkItem item = pending.Pop();
                if (item.Node is null)
                {
                    AddBoundingBoxes(item.MarkerStart);
                    continue;
                }

                FormulaExpression node = item.Node;
                switch (node)
                {
                    case FormulaCellExpression or FormulaAreaExpression or FormulaLineRangeExpression:
                        if (!item.Covered && Include(item.Mode, node, scoped))
                        {
                            AddResolved(resolver, node);
                        }

                        break;

                    case FormulaNameExpression name:
                        WalkName(name, item, resolver, names, formulaCell, scoped);
                        break;

                    case FormulaStructuredReferenceExpression structured:
                        MentionTable(structured.Reference, resolver, formulaCell);
                        if (Include(item.Mode, node, scoped))
                        {
                            AddStructured(resolver, structured.Reference, formulaCell);
                        }

                        break;

                    case FormulaUnaryExpression { Operator: FormulaUnaryOperator.Spill } spill:
                        if (recordFlags)
                        {
                            _flags |= DependencyNodeFlags.SpillReference;
                        }

                        if (item.Mode == WalkMode.Full || Include(item.Mode, node, scoped))
                        {
                            if (!item.Covered)
                            {
                                AddResolved(resolver, spill);
                            }

                            pending.Push(item with { Node = spill.Operand, Mode = WalkMode.Full });
                        }
                        else
                        {
                            pending.Push(item with { Node = spill.Operand });
                        }

                        break;

                    case FormulaBinaryExpression { Operator: FormulaBinaryOperator.Range } range:
                        if (item.Mode != WalkMode.Full && !Include(item.Mode, node, scoped))
                        {
                            PushChildren(pending, item, range);
                            break;
                        }

                        if (item.Covered)
                        {
                            PushChildren(pending, item with { Mode = WalkMode.Full }, range);
                        }
                        else if (resolver.TryResolve(range, out ReferenceValue? value) && value.Kind == ReferenceValueKind.Blocks)
                        {
                            // The span is known; the operands only add the edges of their names.
                            AddBlocks(value);
                            PushChildren(pending, item with { Mode = WalkMode.Full, Covered = true }, range);
                        }
                        else
                        {
                            // The result lies between the references of the operands, so the bounding box of all of them is a precedent too.
                            pending.Push(new WalkItem(null, WalkMode.Full, item.RangeDepth, false, _trail.Count));
                            PushChildren(pending, item with { Mode = WalkMode.Full, RangeDepth = item.RangeDepth + 1 }, range);
                        }

                        break;

                    case FormulaFunctionCallExpression call:
                        if (recordFlags)
                        {
                            if (FunctionTable.TryFind(call.Name, out FunctionDescriptor descriptor) && descriptor.IsVolatile)
                            {
                                _flags |= DependencyNodeFlags.Volatile;
                            }
                            else if (IsIndirect(call.Name))
                            {
                                _flags |= DependencyNodeFlags.IndirectReference;
                            }
                        }

                        PushChildren(pending, item, call);
                        break;

                    default:
                        PushChildren(pending, item, node);
                        break;
                }
            }
        }

        private static void PushChildren(Stack<WalkItem> pending, WalkItem item, FormulaExpression node)
        {
            IReadOnlyList<FormulaExpression> children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(item with { Node = children[i] });
            }
        }

        private void WalkName(FormulaNameExpression name, WalkItem item, ReferenceResolver resolver, DefinedNameResolver names, (int Row, int Column)? formulaCell, bool scoped)
        {
            if (name.Prefix == FormulaPrefix.Parameter || name.Sheet is { WorkbookIndex: > 0 })
            {
                // A LET parameter is bound by the evaluation; a name of another workbook is read from the external-link cache.
                return;
            }

            _nameTexts.Add(name.Name);
            bool qualified = name.Sheet is not null;
            FormulaNameExpression lookup = name;
            if (item.Mode == WalkMode.NameNode && !qualified && !scoped)
            {
                // A workbook-scoped name looks up its unqualified names in the workbook scope, as [0]!Name does.
                lookup = new FormulaNameExpression(name.Start, name.Length, new FormulaSheetPrefix(0, null, null), name.Prefix, name.Name);
            }

            DefinedNameDefinition? definition = names.Find(lookup, resolver, out _);
            if (definition is null)
            {
                return;
            }

            switch (item.Mode)
            {
                case WalkMode.NameNode:
                    _names.Add(definition.Name);
                    break;
                case WalkMode.NameInCell:
                    if (!qualified)
                    {
                        _names.Add(definition.Name);
                    }

                    Enqueue(definition);
                    break;
                default:
                    _names.Add(definition.Name);
                    if (formulaCell is not null)
                    {
                        Enqueue(definition);
                    }

                    break;
            }

            if (item.RangeDepth > 0 && !item.Covered && resolver.TryResolve(name, out ReferenceValue? value) && value.Kind == ReferenceValueKind.Blocks)
            {
                // A name that is an operand of a range operator counts with all of its cells toward the bounding box.
                AddBlocks(value);
            }
        }

        private void Enqueue(DefinedNameDefinition definition)
        {
            if (definition.Expression is not null && _visited.Add(definition.Name))
            {
                _pendingNames.Enqueue(definition);
            }
        }

        private void MentionTable(FormulaStructuredReference reference, ReferenceResolver resolver, (int Row, int Column)? formulaCell)
        {
            if (reference.TableName is not null)
            {
                _tableTexts.Add(reference.TableName);
                return;
            }

            if (resolver.CurrentSheet is { } sheet && formulaCell is { } cell)
            {
                foreach (SpreadsheetTable table in sheet.Tables)
                {
                    GridRange area = ToGrid(table.Range);
                    if (cell.Row >= area.FirstRow && cell.Row <= area.LastRow && cell.Column >= area.FirstColumn && cell.Column <= area.LastColumn)
                    {
                        _tableTexts.Add(table.DisplayName);
                    }
                }
            }
        }

        private void AddStructured(ReferenceResolver resolver, FormulaStructuredReference reference, (int Row, int Column)? formulaCell)
        {
            ReferenceValue value = StructuredReferences.Resolve(resolver, reference, formulaCell);
            if (value.Kind == ReferenceValueKind.Blocks)
            {
                AddBlocks(value);
            }
            else if (reference.TableName is not null && StructuredReferences.TryFindTable(_workbook, reference.TableName, out Worksheet? sheet, out SpreadsheetTable? table))
            {
                // A specifier that does not resolve now may after a table edit: the whole table is the precedent.
                AddRange(sheet!, ToGrid(table!.Range));
            }
        }

        private void AddResolved(ReferenceResolver resolver, FormulaExpression expression)
        {
            if (resolver.TryResolve(expression, out ReferenceValue? value) && value.Kind == ReferenceValueKind.Blocks)
            {
                AddBlocks(value);
            }
        }

        private void AddBlocks(ReferenceValue value)
        {
            foreach (ReferenceBlock block in value.Blocks)
            {
                if (!block.IsEmpty)
                {
                    AddRange(block.Sheet, new GridRange(block.FirstRow, block.FirstColumn, block.LastRow, block.LastColumn));
                }
            }
        }

        private void AddRange(Worksheet sheet, GridRange range)
        {
            if (range.FirstRow == range.LastRow && range.FirstColumn == range.LastColumn)
            {
                _cells.Add(new CellKey(sheet, range.FirstRow, range.FirstColumn));
            }
            else
            {
                _ranges.Add(new SheetRange(sheet, range));
            }

            _trail.Add(new SheetRange(sheet, range));
        }

        // The smallest rectangle per worksheet that holds every reference met since the start of a range operator.
        private void AddBoundingBoxes(int start)
        {
            var boxes = new List<SheetRange>();
            for (int i = start; i < _trail.Count; i++)
            {
                SheetRange entry = _trail[i];
                int at = boxes.FindIndex(box => ReferenceEquals(box.Sheet, entry.Sheet));
                if (at < 0)
                {
                    boxes.Add(entry);
                    continue;
                }

                GridRange box = boxes[at].Range;
                boxes[at] = new SheetRange(
                    entry.Sheet,
                    new GridRange(
                        Math.Min(box.FirstRow, entry.Range.FirstRow),
                        Math.Min(box.FirstColumn, entry.Range.FirstColumn),
                        Math.Max(box.LastRow, entry.Range.LastRow),
                        Math.Max(box.LastColumn, entry.Range.LastColumn)));
            }

            foreach (SheetRange box in boxes)
            {
                AddRange(box.Sheet, box.Range);
            }
        }
    }
}
