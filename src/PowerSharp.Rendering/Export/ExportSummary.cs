// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// The result fields that every exporter reports (spec 27 section 3.3, IR-PDF-005): the format, the number of pages, the bytes written
/// and the diagnostics of the run. An exporter's own result record, such as the PDF result, holds one of these and adds what is
/// specific to its format.
/// </summary>
/// <remarks>
/// The values are checked when the record is created or copied, so a summary is always consistent in itself: a format name, counts that
/// are not negative and a list of diagnostics. Two summaries are equal when the lists are the same instance, as for any record with a
/// list; compare the diagnostics themselves to compare their contents.
/// </remarks>
/// <param name="Format">The short lower-case invariant name of the format, for example <c>pdf</c>, <c>xps</c> or <c>svg</c>; the <see cref="IPageExporter.Format"/> of the exporter.</param>
/// <param name="PageCount">The number of pages written; not negative.</param>
/// <param name="BytesWritten">The number of bytes written to the output; not negative.</param>
/// <param name="Diagnostics">The diagnostics that the run reported, in the order reported; empty when there were none.</param>
/// <exception cref="ArgumentNullException"><paramref name="Format"/> or <paramref name="Diagnostics"/> is <see langword="null"/>.</exception>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="PageCount"/> or <paramref name="BytesWritten"/> is negative.</exception>
public sealed record ExportSummary(string Format, int PageCount, long BytesWritten, IReadOnlyList<Diagnostic> Diagnostics)
{
    private string _format = CheckFormat(Format);

    private int _pageCount = CheckCount(PageCount);

    private long _bytesWritten = CheckBytes(BytesWritten);

    private IReadOnlyList<Diagnostic> _diagnostics = CheckDiagnostics(Diagnostics);

    /// <summary>Gets the short lower-case invariant name of the format.</summary>
    public string Format
    {
        get => _format;
        init => _format = CheckFormat(value);
    }

    /// <summary>Gets the number of pages written.</summary>
    public int PageCount
    {
        get => _pageCount;
        init => _pageCount = CheckCount(value);
    }

    /// <summary>Gets the number of bytes written to the output.</summary>
    public long BytesWritten
    {
        get => _bytesWritten;
        init => _bytesWritten = CheckBytes(value);
    }

    /// <summary>Gets the diagnostics that the run reported, in the order reported.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics
    {
        get => _diagnostics;
        init => _diagnostics = CheckDiagnostics(value);
    }

    private static string CheckFormat(string value)
    {
        ArgumentNullException.ThrowIfNull(value, nameof(Format));
        return value;
    }

    private static int CheckCount(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(PageCount));
        return value;
    }

    private static long CheckBytes(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(BytesWritten));
        return value;
    }

    private static IReadOnlyList<Diagnostic> CheckDiagnostics(IReadOnlyList<Diagnostic> value)
    {
        ArgumentNullException.ThrowIfNull(value, nameof(Diagnostics));
        return value;
    }
}
