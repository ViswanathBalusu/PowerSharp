// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Where in the source a diagnostic applies (FR-DIA-005): the package part, and when known the byte offset, the line and
/// column, a simplified XML path, a binary record path, and the slide or page index. Every member is optional.
/// </summary>
/// <remarks>
/// Counting conventions: <see cref="ByteOffset"/>, <see cref="SlideIndex"/> and <see cref="PageIndex"/> are zero-based;
/// <see cref="Line"/> and <see cref="Column"/> are one-based, as XML parsers and editors report them. Text that comes from
/// the document (<see cref="XmlPath"/>, <see cref="RecordPath"/>) is subject to the truncation and escaping of
/// <see cref="MessageText"/> when the raise site builds it. <see cref="ToString"/> gives the form of the text sink
/// (FR-DIA-024, SR-DIA-006) and never depends on the host culture.
/// </remarks>
/// <param name="PartName">The part name inside the package (<c>/ppt/slides/slide1.xml</c>), the stream path of a binary file, or the file name; <see langword="null"/> when unknown.</param>
/// <param name="ByteOffset">The zero-based byte offset inside the part or file, or <see langword="null"/>.</param>
/// <param name="Line">The one-based line number in an XML or text part, or <see langword="null"/>.</param>
/// <param name="Column">The one-based column number, or <see langword="null"/>.</param>
/// <param name="XmlPath">A simplified path to the XML element, for example <c>/p:sld/p:cSld/p:spTree</c>, or <see langword="null"/>.</param>
/// <param name="RecordPath">A path of record types and indexes inside a binary container, or <see langword="null"/>.</param>
/// <param name="SlideIndex">The zero-based slide index, or <see langword="null"/>.</param>
/// <param name="PageIndex">The zero-based page index of a render or export, or <see langword="null"/>.</param>
public sealed record DiagnosticLocation(
    string? PartName = null,
    long? ByteOffset = null,
    int? Line = null,
    int? Column = null,
    string? XmlPath = null,
    string? RecordPath = null,
    int? SlideIndex = null,
    int? PageIndex = null)
{
    /// <summary>
    /// Formats the location as the text sink writes it: <c>part:line:column</c>, with unknown fields left out, so a
    /// location with only a part is the part name and a location without part, line and column is empty (SR-DIA-006).
    /// </summary>
    /// <returns>The text, possibly empty.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        if (PartName is not null)
        {
            builder.Append(PartName);
        }

        if (Line is int line)
        {
            AppendSegment(builder, line);
        }

        if (Column is int column)
        {
            AppendSegment(builder, column);
        }

        return builder.ToString();
    }

    private static void AppendSegment(StringBuilder builder, int number)
    {
        if (builder.Length > 0)
        {
            builder.Append(':');
        }

        builder.Append(number.ToString(CultureInfo.InvariantCulture));
    }
}
