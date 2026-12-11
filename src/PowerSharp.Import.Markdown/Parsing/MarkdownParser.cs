// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// Parses Markdown into a syntax tree: the block phase (<see cref="BlockParser"/>) and then the inline phase
/// (<see cref="InlineParser"/>) for every paragraph, heading and table cell, as the CommonMark 0.31.2 appendix "A
/// parsing strategy" describes.
/// </summary>
internal static class MarkdownParser
{
    /// <summary>Parses a Markdown source.</summary>
    /// <param name="markdown">The source.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="MarkdownParserLimits.Default"/>.</param>
    /// <param name="extensions">The GFM inline extensions to recognize; GFM tables and task list items are always recognized by the block phase.</param>
    /// <returns>The document, whose paragraphs, headings and table cells now have their inline children, and the link reference definitions.</returns>
    /// <exception cref="MarkdownLimitExceededException">The source is longer than <see cref="MarkdownParserLimits.MaxInputLength"/>.</exception>
    public static BlockParseResult Parse(string markdown, MarkdownParserLimits? limits = null, InlineExtensions extensions = InlineExtensions.All)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        BlockParseResult result = BlockParser.Parse(markdown, limits);
        InlineParser.ParseDocument(result.Document, result.References, extensions);
        return result;
    }
}
