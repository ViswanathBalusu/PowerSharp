// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// The bounds of the Markdown parser (FR-ENH-401). Spec 40 requires the bounds but states no values; the defaults
/// here are the choice of T40.10.02 and are tracked with the spec gap noted in the task report.
/// </summary>
internal sealed class MarkdownParserLimits
{
    /// <summary>The default for <see cref="MaxInputLength"/>: 16 Mi UTF-16 code units (32 MiB of text).</summary>
    public const int DefaultMaxInputLength = 16 * 1024 * 1024;

    /// <summary>The default for <see cref="MaxContainerDepth"/>.</summary>
    public const int DefaultMaxContainerDepth = 256;

    /// <summary>The default for <see cref="MaxTableColumns"/>.</summary>
    public const int DefaultMaxTableColumns = 1000;

    private int _maxInputLength = DefaultMaxInputLength;
    private int _maxContainerDepth = DefaultMaxContainerDepth;
    private int _maxTableColumns = DefaultMaxTableColumns;

    /// <summary>Gets the limits with their default values.</summary>
    public static MarkdownParserLimits Default { get; } = new();

    /// <summary>
    /// Gets the longest source, in UTF-16 code units, that is parsed. A longer source throws
    /// <see cref="MarkdownLimitExceededException"/>.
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
    /// Gets the deepest nesting of container blocks (block quotes, lists and list items each count one level). A
    /// block quote marker or list marker that would nest deeper is not recognized and stays text, so the tree is
    /// never deeper than this and the parser never recurses.
    /// </summary>
    public int MaxContainerDepth
    {
        get => _maxContainerDepth;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 2);
            _maxContainerDepth = value;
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

/// <summary>The exception thrown when a Markdown source is larger than <see cref="MarkdownParserLimits.MaxInputLength"/>.</summary>
internal sealed class MarkdownLimitExceededException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="limitName">The name of the limit.</param>
    /// <param name="limit">The value of the limit.</param>
    /// <param name="actual">The value that exceeded it.</param>
    public MarkdownLimitExceededException(string limitName, long limit, long actual)
        : base(string.Create(CultureInfo.InvariantCulture, $"The Markdown source exceeds the limit {limitName}: {actual} is more than {limit}."))
    {
        LimitName = limitName;
        Limit = limit;
        Actual = actual;
    }

    /// <summary>Gets the name of the limit.</summary>
    public string LimitName { get; }

    /// <summary>Gets the value of the limit.</summary>
    public long Limit { get; }

    /// <summary>Gets the value that exceeded the limit.</summary>
    public long Actual { get; }
}
