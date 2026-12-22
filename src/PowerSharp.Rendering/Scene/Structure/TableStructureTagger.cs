// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The rows and cells of a table in the structure of a page (FR-SCN-404): a <c>TR</c> for every row, also for one that merged cells of the rows above
/// cover, and in it a <c>TH</c> or <c>TD</c> for every cell that starts there, also without text. The element of the shape is the <c>Table</c>.
/// </summary>
internal sealed class TableStructureTagger : IDisposable
{
    private readonly DisplayListBuilder _builder;
    private readonly Table _table;
    private readonly bool _isTagged;
    private readonly int _depth;
    private int _row = -1;

    internal TableStructureTagger(ElementContext element, Table table)
    {
        _builder = element.Builder;
        _table = table;
        _isTagged = element.Structure != ElementStructure.None;
        _depth = _builder.ScopeDepth;
    }

    /// <summary>Opens the element of a cell. The cells come row by row.</summary>
    internal void Enter(CellLayout cell)
    {
        if (!_isTagged)
        {
            return;
        }

        _builder.CloseScopesTo(cell.Row == _row ? _depth + 1 : _depth);
        EnterRow(cell.Row);
        TableOptions options = _table.Options;
        Begin((options.FirstRow && cell.Row == 0) || (options.FirstColumn && cell.Column == 0) ? StructureRole.TH : StructureRole.TD);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isTagged)
        {
            _builder.CloseScopesTo(_depth);
            EnterRow(_table.Rows.Count - 1);
            _builder.CloseScopesTo(_depth);
        }
    }

    private void EnterRow(int row)
    {
        while (_row < row)
        {
            _builder.CloseScopesTo(_depth);
            Begin(StructureRole.TR);
            _row++;
        }
    }

    private void Begin(StructureRole role)
    {
        _builder.BeginTag(_builder.AddTag(new StructureTag(role)));
    }
}
