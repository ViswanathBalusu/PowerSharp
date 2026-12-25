// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives;

namespace PowerSharp.Tables;

/// <summary>The place of a table cell in its table as it is laid out (spec 13 FR-TBL-008).</summary>
/// <param name="OffsetX">The distance of the left side from the left side of the table; in a right-to-left table column 0 is at the right.</param>
/// <param name="OffsetY">The distance of the top from the top of the table.</param>
/// <param name="Width">The width of the cell or of its merged area.</param>
/// <param name="Height">The height of the cell or of its merged area, with the growth of its rows.</param>
/// <param name="MinimalHeight">The height that the text and the margins of the cell need. It is not above <paramref name="Height"/>.</param>
/// <remarks>The box of an <c>a:tc</c> element (ECMA-376 Part 1).</remarks>
public readonly record struct TableCellBounds(Length OffsetX, Length OffsetY, Length Width, Length Height, Length MinimalHeight);

public sealed partial class TableCell
{
    /// <summary>Computes where the cell is in its table (FR-TBL-008). The table is laid out for every call; the model does not change.</summary>
    /// <param name="layout">The layout services, for example <c>RenderingLayoutServices.Default</c> of the package <c>PowerSharp.Rendering</c>.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>The place, or <see langword="null"/> when the cell is in no table or <paramref name="layout"/> has no <see cref="LayoutServices.TableFit"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public TableCellBounds? GetBounds(LayoutServices layout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Row?.Parent is Table ? layout.TableFit?.Measure(this, cancellationToken) : null;
    }
}
