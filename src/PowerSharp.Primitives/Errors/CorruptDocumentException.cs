// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when the structure of a document cannot be repaired. It carries the part, the offset and
/// the reason, so that a caller can report where reading stopped.
/// </summary>
public sealed class CorruptDocumentException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="reason">What is wrong with the document, in one sentence.</param>
    /// <param name="partName">
    /// The name of the package part or stream that is corrupt (for example <c>/ppt/slides/slide1.xml</c>), or
    /// <see langword="null"/> when the problem is not tied to a part.
    /// </param>
    /// <param name="offset">
    /// The zero-based byte offset inside the part (or inside the file when <paramref name="partName"/> is
    /// <see langword="null"/>) where the problem was detected, or <see langword="null"/> when unknown.
    /// </param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    public CorruptDocumentException(string reason, string? partName = null, long? offset = null, Exception? innerException = null)
        : base(BuildMessage(reason, partName, offset), innerException)
    {
        Reason = reason;
        PartName = partName;
        Offset = offset;
    }

    /// <summary>Gets what is wrong with the document.</summary>
    public string Reason { get; }

    /// <summary>Gets the name of the corrupt part or stream, or <see langword="null"/> when the problem is not tied to a part.</summary>
    public string? PartName { get; }

    /// <summary>Gets the zero-based byte offset inside the part (or the file) where the problem was detected, or <see langword="null"/> when unknown.</summary>
    public long? Offset { get; }

    private static string BuildMessage(string reason, string? partName, long? offset)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (offset is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset must not be negative.");
        }

        if (partName is null && offset is null)
        {
            return reason;
        }

        string offsetText = offset is { } value ? string.Create(CultureInfo.InvariantCulture, $"offset {value}") : string.Empty;
        string partText = partName is null ? string.Empty : "part '" + partName + "'";
        string where = partText.Length > 0 && offsetText.Length > 0 ? partText + ", " + offsetText : partText + offsetText;
        return reason + " (" + where + ")";
    }
}
