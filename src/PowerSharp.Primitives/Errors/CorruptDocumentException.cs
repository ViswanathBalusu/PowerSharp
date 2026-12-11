// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when the structure of a document cannot be repaired. It carries the part, the offset and
/// the reason, so that a caller can report where reading stopped.
/// </summary>
/// <remarks>
/// <see cref="PowerSharpException.Location"/> holds the part name and the byte offset (and anything else the raise site knows,
/// such as a line); <see cref="PartName"/>, <see cref="Offset"/> and <see cref="Reason"/> keep the values as given. The message
/// is built with <see cref="MessageText.Sanitize(string?)"/> for the part name, so a part name taken from a hostile document is
/// truncated to 64 characters and escaped (FR-DIA-114); <see cref="PartName"/> is not changed.
/// </remarks>
public sealed class CorruptDocumentException : PowerSharpException
{
    /// <summary>Initializes a new instance from a part name and a byte offset.</summary>
    /// <param name="code">The registered code of the failure (for example <c>PS0610</c>). It must not be <c>default</c>.</param>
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
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    public CorruptDocumentException(DiagnosticCode code, string reason, string? partName = null, long? offset = null, Exception? innerException = null)
        : base(code, BuildMessage(reason, partName, offset), LocationOf(partName, offset), innerException)
    {
        Reason = reason;
        PartName = partName;
        Offset = offset;
    }

    /// <summary>Initializes a new instance from a location.</summary>
    /// <param name="code">The registered code of the failure (for example <c>PS0610</c>). It must not be <c>default</c>.</param>
    /// <param name="reason">What is wrong with the document, in one sentence.</param>
    /// <param name="location">Where the problem was found. <see cref="PartName"/> and <see cref="Offset"/> are taken from its part name and byte offset.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> or <paramref name="location"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The byte offset of <paramref name="location"/> is negative.</exception>
    public CorruptDocumentException(DiagnosticCode code, string reason, DiagnosticLocation location, Exception? innerException)
        : base(code, BuildMessage(reason, location), location, innerException)
    {
        Reason = reason;
        PartName = location.PartName;
        Offset = location.ByteOffset;
    }

    /// <summary>Initializes a new instance from a location, without an inner exception.</summary>
    /// <param name="code">The registered code of the failure (for example <c>PS0610</c>). It must not be <c>default</c>.</param>
    /// <param name="reason">What is wrong with the document, in one sentence.</param>
    /// <param name="location">Where the problem was found. <see cref="PartName"/> and <see cref="Offset"/> are taken from its part name and byte offset.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> or <paramref name="location"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The byte offset of <paramref name="location"/> is negative.</exception>
    public CorruptDocumentException(DiagnosticCode code, string reason, DiagnosticLocation location)
        : this(code, reason, location, null)
    {
    }

    /// <summary>Gets what is wrong with the document.</summary>
    public string Reason { get; }

    /// <summary>Gets the name of the corrupt part or stream, or <see langword="null"/> when the problem is not tied to a part.</summary>
    public string? PartName { get; }

    /// <summary>Gets the zero-based byte offset inside the part (or the file) where the problem was detected, or <see langword="null"/> when unknown.</summary>
    public long? Offset { get; }

    private static string BuildMessage(string reason, DiagnosticLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return BuildMessage(reason, location.PartName, location.ByteOffset);
    }

    private static DiagnosticLocation? LocationOf(string? partName, long? offset)
    {
        return partName is null && offset is null ? null : new DiagnosticLocation(PartName: partName, ByteOffset: offset);
    }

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
        string partText = partName is null ? string.Empty : "part '" + MessageText.Sanitize(partName) + "'";
        string where = partText.Length > 0 && offsetText.Length > 0 ? partText + ", " + offsetText : partText + offsetText;
        return reason + " (" + where + ")";
    }
}
