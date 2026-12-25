// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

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
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="MarkdownLimits.Default"/>.</param>
    /// <param name="extensions">The GFM inline extensions to recognize; GFM tables and task list items are always recognized by the block phase.</param>
    /// <param name="diagnostics">
    /// The reporter that receives PS0511 before a limit exception is thrown (FR-DIA-112), or <see langword="null"/> for a
    /// reporter of default options, whose diagnostics nobody collects.
    /// </param>
    /// <returns>The document, whose paragraphs, headings and table cells now have their inline children, and the link reference definitions.</returns>
    /// <exception cref="ResourceLimitExceededException">
    /// The source is longer than <see cref="MarkdownLimits.MaxInputLength"/>, block containers nest deeper than
    /// <see cref="MarkdownLimits.MaxBlockDepth"/>, or inline containers nest deeper than <see cref="MarkdownLimits.MaxInlineDepth"/>.
    /// </exception>
    public static BlockParseResult Parse(
        string markdown,
        MarkdownLimits? limits = null,
        InlineExtensions extensions = InlineExtensions.All,
        DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        limits ??= MarkdownLimits.Default;
        diagnostics ??= DiagnosticsOptions.Default.CreateReporter();
        BlockParseResult result = BlockParser.Parse(markdown, limits, diagnostics, (extensions & InlineExtensions.MathBlocks) != 0);
        InlineParser.ParseDocument(result.Document, result.References, extensions, limits, diagnostics);
        return result;
    }
}
