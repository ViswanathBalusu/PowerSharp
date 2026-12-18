// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts;

/// <summary>The parts of a face that the subsetter of <c>PowerSharp.Text.Embedding</c> reads (chapter 12 section 6.18.3).</summary>
public sealed partial class FontFace
{
    /// <summary>Gets the table directory of the face: the tables of this face only, also for a face of a collection.</summary>
    internal SfntDirectory Directory => _directory;

    /// <summary>Gets the reporter of the load of the face, which receives the faults found later.</summary>
    internal DiagnosticsReporter Reporter => _reporter;

    /// <summary>Gets the font header.</summary>
    internal HeadTable Head => _head;

    /// <summary>Gets the character mapping, with the subtable that lookups use.</summary>
    internal CmapTable Cmap => _cmap;

    /// <summary>Gets the PostScript table, or <see langword="null"/> when the face has none or it is unusable.</summary>
    internal PostTable? Post => _post;

    /// <summary>Gets the horizontal metrics, read on first use; <see langword="null"/> when the face has none.</summary>
    internal HmtxTable? Hmtx => _hmtx.Value;

    /// <summary>Gets the <c>CFF </c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1201).</summary>
    internal CffTable? Cff => _cff.Value;
}
