// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// The reporting that the readers of the document container share (spec 22 section 8.2): one place that locates a diagnostic in the
/// <c>PowerPoint Document</c> stream by the offset of the record and the path of the record, with the offset in the de-duplication key so that two
/// records at different offsets stay two diagnostics (FR-DIA-042).
/// </summary>
internal static class DocumentReports
{
    /// <summary>Reports a diagnostic located at a record.</summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="descriptor">The diagnostic: PS2203 to PS2208 for the readers of the document container.</param>
    /// <param name="offset">The offset of the record header in the stream.</param>
    /// <param name="what">A short description of the problem, which is also the de-duplication key together with the offset.</param>
    /// <param name="recordPath">The path of the record, for example <c>DocumentContainer/SoundCollection/Sound[2]</c>, or <see langword="null"/>.</param>
    internal static void Report(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor, long offset, string what, string? recordPath = null)
    {
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        reporter.Report(
            descriptor,
            new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset, RecordPath: recordPath),
            default,
            string.Create(CultureInfo.InvariantCulture, $"{what}@{offset}"));
    }

    /// <summary>
    /// Looks for the first child of a container that has a record type, reading the child through <see cref="RecordReader.TryGetBody"/> so that
    /// an atom shorter than its fixed structure is reported as PS2204 and skipped (FR-PPT-013).
    /// </summary>
    /// <param name="reader">The reader the container came from.</param>
    /// <param name="container">The container.</param>
    /// <param name="recordType">The <c>recType</c> that is looked for.</param>
    /// <param name="minimumLength">The size of the fixed structure of the atom in bytes.</param>
    /// <param name="record">The record, or <see langword="default"/> when none was found.</param>
    /// <param name="body">The body of the record, or an empty sequence.</param>
    /// <returns><see langword="true"/> when a child of the type exists and its body holds <paramref name="minimumLength"/> bytes.</returns>
    internal static bool TryFindAtom(
        RecordReader reader,
        in RecordEntry container,
        ushort recordType,
        int minimumLength,
        out RecordEntry record,
        out ReadOnlySequence<byte> body)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type != recordType)
            {
                continue;
            }

            record = child;
            return reader.TryGetBody(child, minimumLength, out body);
        }

        record = default;
        body = default;
        return false;
    }

    /// <summary>Reads a 32-bit little-endian integer at an offset of a body that holds at least <c>offset + 4</c> bytes.</summary>
    /// <param name="body">The body.</param>
    /// <param name="offset">The offset of the integer.</param>
    /// <returns>The value.</returns>
    internal static uint ReadUInt32(in ReadOnlySequence<byte> body, int offset)
    {
        Span<byte> data = stackalloc byte[sizeof(uint)];
        body.Slice(offset, sizeof(uint)).CopyTo(data);
        return BinaryPrimitives.ReadUInt32LittleEndian(data);
    }

    /// <summary>Copies the first bytes of a body into a span, the whole body when it is shorter.</summary>
    /// <param name="body">The body.</param>
    /// <param name="destination">The span that receives the bytes.</param>
    /// <returns>The number of bytes copied.</returns>
    internal static int CopyPrefix(in ReadOnlySequence<byte> body, Span<byte> destination)
    {
        int length = (int)Math.Min(body.Length, destination.Length);
        body.Slice(0, length).CopyTo(destination);
        return length;
    }
}

/// <summary>
/// Reads the <c>CString</c> atom (<c>RT_CString</c> 0x0FBA of [MS-PPT]): UTF-16 little-endian text without a terminator whose
/// <c>recInstance</c> tells what the text is. The sound, tag and hyperlink records of the document use it for names and values.
/// </summary>
internal static class CStringAtom
{
    /// <summary>The <c>recType</c> of the atom.</summary>
    internal const ushort RecordTypeValue = 0x0FBA;

    /// <summary>The most characters that are read from one atom; the text of a longer atom is cut and reported as PS2204.</summary>
    internal const int MaxCharacters = 4096;

    /// <summary>Reads the text of a <c>CString</c> atom.</summary>
    /// <param name="reader">The reader the record came from.</param>
    /// <param name="record">The record.</param>
    /// <param name="truncated"><see langword="true"/> when the text had more than <paramref name="maxCharacters"/> characters.</param>
    /// <param name="maxCharacters">The most characters to read.</param>
    /// <returns>The text; a trailing odd byte is ignored.</returns>
    internal static string Read(RecordReader reader, in RecordEntry record, out bool truncated, int maxCharacters = MaxCharacters)
    {
        ReadOnlySequence<byte> body = reader.Body(record);
        int length = (int)Math.Min(body.Length & ~1L, 2L * maxCharacters);
        truncated = (body.Length & ~1L) > length;
        if (length == 0)
        {
            return string.Empty;
        }

        byte[] bytes = new byte[length];
        body.Slice(0, length).CopyTo(bytes);
        return Encoding.Unicode.GetString(bytes);
    }

    /// <summary>
    /// Parses the text of a <c>CString</c> as a decimal unsigned integer, the way the sound identifier of a <c>SoundContainer</c> is stored.
    /// </summary>
    /// <param name="text">The text, possibly with surrounding white space.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the text is a number.</returns>
    internal static bool TryParseDecimal(string text, out uint value)
    {
        return uint.TryParse(text.AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
