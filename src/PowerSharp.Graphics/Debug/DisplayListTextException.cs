// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// The text of a display list that <see cref="DisplayListTextReader"/> cannot accept (docs/formats/psdl-text.md section 7, FR-DLS-092):
/// it names the first token that cannot be accepted by its line and column.
/// </summary>
/// <remarks>
/// <see cref="Exception.Message"/> reads <c>line 12, column 18: unknown keyword 'FillPth'</c>; <see cref="Detail"/> is the part after
/// the position. When the display-list builder or a resource type rejected a value (a value that is invalid after rounding, a scope
/// that does not match, a resource limit), the exception that it threw is <see cref="Exception.InnerException"/>.
/// </remarks>
public sealed class DisplayListTextException : FormatException
{
    /// <summary>Creates the exception for a position in the text.</summary>
    /// <param name="detail">What is wrong, without the position.</param>
    /// <param name="line">The 1-based line of the first token that cannot be accepted.</param>
    /// <param name="column">The 1-based column of that token, in UTF-16 code units; a tab counts as one.</param>
    /// <param name="innerException">The exception of the builder or of a resource type that rejected a value, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="detail"/> is <see langword="null"/>.</exception>
    public DisplayListTextException(string detail, int line, int column, Exception? innerException = null)
        : base(Format(detail, line, column), innerException)
    {
        Detail = detail;
        Line = line;
        Column = column;
    }

    /// <summary>Gets the 1-based line of the first token that cannot be accepted.</summary>
    public int Line { get; }

    /// <summary>Gets the 1-based column of that token, in UTF-16 code units; a tab counts as one.</summary>
    public int Column { get; }

    /// <summary>Gets what is wrong, without the position.</summary>
    public string Detail { get; }

    private static string Format(string detail, int line, int column)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return string.Create(CultureInfo.InvariantCulture, $"line {line}, column {column}: {detail}");
    }
}
