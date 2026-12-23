// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Tables;

/// <summary>
/// The definitions of the built-in table styles (FR-TBL-060, FR-TBL-061), as PowerPoint writes them into the table styles part. The generated part of the class has them as code
/// (tools/TableStyleCapture); a definition is made when it is asked for first.
/// </summary>
/// <remarks>The definitions are shared by all presentations: nothing may change them or hand them to a caller who can. <see cref="TableStyle.CopyForImport"/> makes a copy for a presentation.</remarks>
internal static partial class BuiltInTableStyleCatalog
{
    private static readonly TableBorderStyle s_noBorders = new(null, null, null, null, null, null, null, null);
    private static readonly TableStyle?[] s_definitions = new TableStyle?[BuiltInTableStyleIds.Count];

    /// <summary>Gets the definition of a built-in style.</summary>
    internal static TableStyle Get(BuiltInTableStyle style)
    {
        ref TableStyle? slot = ref s_definitions[(int)style];
        if (Volatile.Read(ref slot) is { } known)
        {
            return known;
        }

        var definition = new TableStyle(BuiltInTableStyleIds.IdOf(style), BuiltInTableStyleIds.NameOf(style));
        Fill(style, definition);
        return Interlocked.CompareExchange(ref slot, definition, null) ?? definition;
    }

    /// <summary>Finds a definition by the GUID of the style.</summary>
    internal static TableStyle? Find(Guid styleId)
    {
        return BuiltInTableStyleIds.TryFind(styleId, out BuiltInTableStyle style) ? Get(style) : null;
    }

    /// <summary>Finds a definition by the name of the style, in any case.</summary>
    internal static TableStyle? Find(string name)
    {
        return BuiltInTableStyleIds.TryFind(name, out BuiltInTableStyle style) ? Get(style) : null;
    }
}
