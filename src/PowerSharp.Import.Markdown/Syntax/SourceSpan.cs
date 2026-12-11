// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>
/// A region of the Markdown source, given by the position of its first and of its last character.
/// </summary>
/// <remarks>
/// Lines and columns are 1-based. A column is the 1-based index of a UTF-16 code unit in its line; a tab is one
/// column. Both ends are inclusive, as in the source positions of the CommonMark reference implementation. The
/// default value is <see cref="None"/>, used by nodes that were not read from a source text.
/// </remarks>
internal readonly record struct SourceSpan
{
    /// <summary>Creates a span.</summary>
    /// <param name="startLine">The 1-based line of the first character.</param>
    /// <param name="startColumn">The 1-based column of the first character.</param>
    /// <param name="endLine">The 1-based line of the last character.</param>
    /// <param name="endColumn">The 1-based column of the last character.</param>
    /// <exception cref="ArgumentOutOfRangeException">A line or column is below 1, or the end lies before the start.</exception>
    public SourceSpan(int startLine, int startColumn, int endLine, int endColumn)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(startLine, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(startColumn, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(endLine, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(endColumn, 1);
        if (endLine < startLine || (endLine == startLine && endColumn < startColumn))
        {
            throw new ArgumentOutOfRangeException(nameof(endLine), "The end of a span must not lie before its start.");
        }

        StartLine = startLine;
        StartColumn = startColumn;
        EndLine = endLine;
        EndColumn = endColumn;
    }

    /// <summary>Gets the span of a node without a source position.</summary>
    public static SourceSpan None => default;

    /// <summary>Gets the 1-based line of the first character, or 0 for <see cref="None"/>.</summary>
    public int StartLine { get; }

    /// <summary>Gets the 1-based column of the first character, or 0 for <see cref="None"/>.</summary>
    public int StartColumn { get; }

    /// <summary>Gets the 1-based line of the last character, or 0 for <see cref="None"/>.</summary>
    public int EndLine { get; }

    /// <summary>Gets the 1-based column of the last character, or 0 for <see cref="None"/>.</summary>
    public int EndColumn { get; }

    /// <summary>Gets a value that tells whether this is <see cref="None"/>.</summary>
    public bool IsNone => StartLine == 0;

    /// <summary>Tells whether the character at a position lies inside the span.</summary>
    /// <param name="line">The 1-based line.</param>
    /// <param name="column">The 1-based column.</param>
    /// <returns><see langword="true"/> when the position is between the start and the end, both included.</returns>
    public bool Contains(int line, int column)
    {
        if (IsNone)
        {
            return false;
        }

        bool afterStart = line > StartLine || (line == StartLine && column >= StartColumn);
        bool beforeEnd = line < EndLine || (line == EndLine && column <= EndColumn);
        return afterStart && beforeEnd;
    }

    /// <summary>Returns the smallest span that covers this span and another one.</summary>
    /// <param name="other">The other span. <see cref="None"/> is ignored.</param>
    /// <returns>The covering span.</returns>
    public SourceSpan Union(SourceSpan other)
    {
        if (IsNone)
        {
            return other;
        }

        if (other.IsNone)
        {
            return this;
        }

        bool otherStartsFirst = other.StartLine < StartLine || (other.StartLine == StartLine && other.StartColumn < StartColumn);
        bool otherEndsLast = other.EndLine > EndLine || (other.EndLine == EndLine && other.EndColumn > EndColumn);
        return new SourceSpan(
            otherStartsFirst ? other.StartLine : StartLine,
            otherStartsFirst ? other.StartColumn : StartColumn,
            otherEndsLast ? other.EndLine : EndLine,
            otherEndsLast ? other.EndColumn : EndColumn);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return IsNone
            ? "none"
            : string.Create(CultureInfo.InvariantCulture, $"{StartLine}:{StartColumn}-{EndLine}:{EndColumn}");
    }
}
