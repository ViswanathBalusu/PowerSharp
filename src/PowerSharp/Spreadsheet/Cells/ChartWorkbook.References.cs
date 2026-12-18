// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet;

/// <content>The rewriting of references after structural edits and worksheet renames (spec 16 FR-CHM-277, FR-CHM-278), and the reference holders.</content>
public sealed partial class ChartWorkbook
{
    private readonly List<IWorkbookReferenceHolder> _referenceHolders = [];

    /// <summary>Registers code that keeps reference text into the workbook, such as the owning chart (FR-CHM-277, FR-CHM-278).</summary>
    /// <param name="holder">The holder. A holder that is registered twice is called twice.</param>
    internal void AddReferenceHolder(IWorkbookReferenceHolder holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        _referenceHolders.Add(holder);
    }

    /// <summary>Unregisters a reference holder.</summary>
    /// <param name="holder">The holder.</param>
    /// <returns><see langword="true"/> when it was registered.</returns>
    internal bool RemoveReferenceHolder(IWorkbookReferenceHolder holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        return _referenceHolders.Remove(holder);
    }

    /// <summary>Puts a defined name in the place of the one at an index, as a rewrite of its formula does; the listeners are told by the caller.</summary>
    /// <param name="index">The index in <see cref="DefinedNames"/>.</param>
    /// <param name="name">The name that takes the place.</param>
    internal void ReplaceDefinedName(int index, DefinedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _definedNames[index] = name;
    }

    /// <summary>Loads every worksheet that is still in the package, so that a rewrite sees every formula.</summary>
    internal void EnsureAllLoaded()
    {
        foreach (Worksheet worksheet in _worksheets)
        {
            worksheet.EnsureLoaded();
        }
    }

    /// <summary>
    /// Ends a rewrite: the reference holders rewrite their texts, then the listeners are told of the changed cell formulas and of each replaced
    /// defined name (as the old name removed and the new one added), and last of the structural edit when there is one.
    /// </summary>
    /// <param name="rewriter">The rewriter of the edit.</param>
    /// <param name="changedCells">The cells whose formula the rewrite changed.</param>
    /// <param name="changedNames">The defined names that the rewrite replaced.</param>
    internal void CompleteRewrite(ReferenceRewriter rewriter, List<RewrittenCell> changedCells, List<(DefinedName Old, DefinedName New)> changedNames)
    {
        ArgumentNullException.ThrowIfNull(rewriter);
        ArgumentNullException.ThrowIfNull(changedCells);
        ArgumentNullException.ThrowIfNull(changedNames);
        for (int i = 0; i < _referenceHolders.Count; i++)
        {
            _referenceHolders[i].RewriteReferences(rewriter);
        }

        foreach (RewrittenCell cell in changedCells)
        {
            NotifyCellChanged(cell.Sheet, cell.Row, cell.Column, WorkbookCellChange.Formula);
        }

        foreach ((DefinedName oldName, DefinedName newName) in changedNames)
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                _listeners[i].OnDefinedNameChanged(oldName, added: false);
                _listeners[i].OnDefinedNameChanged(newName, added: true);
            }
        }

        if (rewriter.Edit is { } edit)
        {
            for (int i = 0; i < _listeners.Count; i++)
            {
                _listeners[i].OnWorksheetStructureChanged(rewriter.Worksheet, edit);
            }
        }
    }

    /// <summary>
    /// Rewrites the sheet-qualified references that name a renamed worksheet (FR-CHM-277): in the formulas of every worksheet, in defined names and
    /// in the texts of the reference holders; the tables of the worksheet take its new name.
    /// </summary>
    /// <param name="worksheet">The worksheet, which has its new name.</param>
    /// <param name="oldName">The name that it had.</param>
    private void RewriteReferencesForRename(Worksheet worksheet, string oldName)
    {
        worksheet.RenameTables(oldName);
        var rewriter = ReferenceRewriter.ForRename(worksheet, oldName);
        var changedCells = new List<RewrittenCell>();
        var changedNames = new List<(DefinedName Old, DefinedName New)>();
        rewriter.RewriteWorkbook(changedCells, changedNames);
        CompleteRewrite(rewriter, changedCells, changedNames);
    }
}
