// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>Sets or removes <c>a:highlight</c> on exactly the matched characters (spec 11 FR-TXT-300).</summary>
internal static class TextHighlighter
{
    internal static TextReplaceResult Highlight(object? owner, IEnumerable<TextScopeParagraph> scope, string pattern, ColorSpec? color, TextSearchOptions options)
    {
        Action<RunProperties> change = properties => properties.Highlight = color;
        return TextReplacer.Change(owner, scope, pattern, options, null, (range, _) => range.ChangeRunFormat(change), checkRoom: false);
    }
}
