// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Tables;

namespace PowerSharp.Formats;

/// <summary>What the operation <c>autoFitTable</c> needs from a table layout service; the one of the rendering package has it.</summary>
internal interface ITableAutoFitter
{
    /// <summary>Gives the columns widths that suit their content and returns the cells with a word that is wider than its cell.</summary>
    IReadOnlyList<TableRange> FitColumns(Table table, Length? targetWidth, CancellationToken cancellationToken);

    /// <summary>Makes the text smaller until the table is not higher than the target; returns whether it fits.</summary>
    bool ShrinkText(Table table, Length targetHeight, Length minimumSize, CancellationToken cancellationToken);
}
