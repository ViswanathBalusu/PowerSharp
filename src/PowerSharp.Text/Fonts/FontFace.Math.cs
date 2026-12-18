// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts;

/// <summary>The <c>MATH</c> table of a face for the math layout of chapter 19 (FR-LYT-021).</summary>
public sealed partial class FontFace
{
    private readonly Lock _mathLock = new();
    private MathHolder? _mathTable;

    /// <summary>
    /// Gets the <c>MATH</c> table of the face, read on first use: constants, glyph information and variants in font units.
    /// </summary>
    /// <returns>
    /// The table, or <see langword="null"/> when the face has none or it is unusable (a table with a damaged header or an unsupported major
    /// version; PS1202 is reported once, to the reporter of the face's load).
    /// </returns>
    public FontMathTable? GetMathTable()
    {
        MathHolder? holder = Volatile.Read(ref _mathTable);
        if (holder is not null)
        {
            return holder.Table;
        }

        lock (_mathLock)
        {
            // Read under the lock, so that the faults of a damaged table are reported once.
            holder = _mathTable;
            if (holder is null)
            {
                MathTable? table = HasMathTable ? MathTable.Load(Checked(MathTable.Tag), _reporter) : null;
                holder = new MathHolder(table is null ? null : new FontMathTable(table));
                Volatile.Write(ref _mathTable, holder);
            }

            return holder.Table;
        }
    }

    private sealed record MathHolder(FontMathTable? Table);
}
