// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>One of the standard 14 fonts of ISO 32000-2 section 9.6.2.2.</summary>
/// <param name="Family">The family that has its metrics.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="IsItalic">Whether it is italic or oblique.</param>
/// <param name="BuiltInEncoding">The built-in encoding of Symbol and ZapfDingbats; <see langword="null"/> for the Latin fonts.</param>
internal sealed record StandardFont(string Family, bool IsBold, bool IsItalic, SimpleEncoding? BuiltInEncoding = null)
{
    /// <summary>Gets a value that tells whether this is Symbol.</summary>
    public bool IsSymbol => BuiltInEncoding is not null && Family == StandardFonts.SymbolFamily;

    /// <summary>Gets a value that tells whether this is ZapfDingbats.</summary>
    public bool IsZapfDingbats => BuiltInEncoding is not null && Family == StandardFonts.DingbatsFamily;
}

/// <summary>Recognizes the standard 14 fonts and the names of their Windows equivalents (T31.11.03, FR-IMP-182; ISO 32000-1 Annex H, note 5.5.1).</summary>
internal static class StandardFonts
{
    /// <summary>The family for Symbol.</summary>
    public const string SymbolFamily = "Symbol";

    /// <summary>The family for ZapfDingbats.</summary>
    public const string DingbatsFamily = "Zapf Dingbats";

    private static readonly Dictionary<string, string> s_families = new(StringComparer.Ordinal)
    {
        ["courier"] = "Courier New",
        ["couriernew"] = "Courier New",
        ["helvetica"] = "Arial",
        ["arial"] = "Arial",
        ["times"] = "Times New Roman",
        ["timesnewroman"] = "Times New Roman",
        ["symbol"] = SymbolFamily,
        ["zapfdingbats"] = DingbatsFamily,
    };

    /// <summary>Finds the standard font of a name.</summary>
    /// <param name="names">The parts of the name.</param>
    /// <returns>The font, or <see langword="null"/> for any other name.</returns>
    public static StandardFont? Find(FontNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return !s_families.TryGetValue(FontNames.MatchKey(names.Family), out string? family) ? null
            : family == SymbolFamily ? new StandardFont(family, names.IsBold, names.IsItalic, Encodings.Symbol)
            : family == DingbatsFamily ? new StandardFont(family, names.IsBold, names.IsItalic, Encodings.ZapfDingbats)
            : new StandardFont(family, names.IsBold, names.IsItalic);
    }
}
