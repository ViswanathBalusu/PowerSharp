// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Markdown;

/// <summary>
/// The bounds of Markdown import (FR-ENH-401): the size of the source, the nesting of block containers and the nesting
/// of inline containers. A source that exceeds one of them is not parsed further: the parser delivers PS0511 through
/// its <see cref="DiagnosticsReporter"/> and throws <see cref="ResourceLimitExceededException"/> (FR-DIA-111,
/// FR-DIA-112), so that hostile input cannot exhaust memory or the stack of a later tree walk.
/// </summary>
/// <remarks>
/// <para>
/// Spec 40 requires the bounds (FR-ENH-401) and names no values; the defaults are the ones the backlog gives
/// (T40.10.06): 10 Mi characters of input, 64 levels of block nesting and 64 levels of inline nesting. Spec 05 section
/// 8.1 does not list these limits, so they are not members of <c>ResourceLimits</c> and carry their own
/// <see cref="LimitId"/> names (<see cref="InputLengthLimitName"/>, <see cref="BlockDepthLimitName"/>,
/// <see cref="InlineDepthLimitName"/>), as the nesting limit of the binding parser does.
/// </para>
/// <para>
/// Tests that measure the running time of the parser raise the depth limits, because the nested inputs of the reference
/// implementations' suites are deeper than any document should be.
/// </para>
/// </remarks>
internal sealed class MarkdownLimits
{
    /// <summary>The default for <see cref="MaxInputLength"/>: 10 Mi UTF-16 code units, which is 10 MiB for ASCII text.</summary>
    public const int DefaultMaxInputLength = 10 * 1024 * 1024;

    /// <summary>The default for <see cref="MaxBlockDepth"/>.</summary>
    public const int DefaultMaxBlockDepth = 64;

    /// <summary>The default for <see cref="MaxInlineDepth"/>.</summary>
    public const int DefaultMaxInlineDepth = 64;

    /// <summary>The default for <see cref="MaxTableColumns"/>.</summary>
    public const int DefaultMaxTableColumns = 1000;

    /// <summary>The name of the <see cref="LimitId"/> reported when the source is longer than <see cref="MaxInputLength"/>.</summary>
    public const string InputLengthLimitName = "MaxMarkdownInputLength";

    /// <summary>The name of the <see cref="LimitId"/> reported when block containers nest deeper than <see cref="MaxBlockDepth"/>.</summary>
    public const string BlockDepthLimitName = "MaxMarkdownBlockDepth";

    /// <summary>The name of the <see cref="LimitId"/> reported when inline containers nest deeper than <see cref="MaxInlineDepth"/>.</summary>
    public const string InlineDepthLimitName = "MaxMarkdownInlineDepth";

    private int _maxInputLength = DefaultMaxInputLength;
    private int _maxBlockDepth = DefaultMaxBlockDepth;
    private int _maxInlineDepth = DefaultMaxInlineDepth;
    private int _maxTableColumns = DefaultMaxTableColumns;

    /// <summary>Gets the limits with their default values.</summary>
    public static MarkdownLimits Default { get; } = new();

    /// <summary>Gets the limits that <paramref name="limits"/> configures for Markdown import (FR-ENH-401, spec 40 section 8).</summary>
    /// <param name="limits">The enhancement limits.</param>
    /// <returns>The input length, the block and inline nesting depths and the table column limit of <paramref name="limits"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    public static MarkdownLimits From(EnhancementLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new MarkdownLimits
        {
            MaxInputLength = limits.MaxMarkdownInputLength,
            MaxBlockDepth = limits.MaxMarkdownBlockDepth,
            MaxInlineDepth = limits.MaxMarkdownInlineDepth,
            MaxTableColumns = limits.MaxMarkdownTableColumns,
        };
    }

    /// <summary>
    /// Gets the longest source, in UTF-16 code units, that is parsed (default 10 Mi). A longer source throws
    /// <see cref="ResourceLimitExceededException"/> before it is read.
    /// </summary>
    public int MaxInputLength
    {
        get => _maxInputLength;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _maxInputLength = value;
        }
    }

    /// <summary>
    /// Gets the deepest nesting of container blocks (default 64): block quotes, lists and list items each count one
    /// level, so a list item inside a list counts two. A block quote marker or list marker that would nest deeper
    /// throws <see cref="ResourceLimitExceededException"/>, so the block tree is never deeper than this and the
    /// parser never recurses.
    /// </summary>
    public int MaxBlockDepth
    {
        get => _maxBlockDepth;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxBlockDepth = value;
        }
    }

    /// <summary>
    /// Gets the deepest nesting of inline containers inside one paragraph, heading or table cell (default 64):
    /// emphasis, strong emphasis, strikethrough, links and images each count one level. A deeper nesting throws
    /// <see cref="ResourceLimitExceededException"/>.
    /// </summary>
    public int MaxInlineDepth
    {
        get => _maxInlineDepth;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxInlineDepth = value;
        }
    }

    /// <summary>
    /// Gets the largest number of columns of a GFM table. A header and delimiter row with more columns is not a
    /// table and stays a paragraph.
    /// </summary>
    public int MaxTableColumns
    {
        get => _maxTableColumns;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxTableColumns = value;
        }
    }
}
