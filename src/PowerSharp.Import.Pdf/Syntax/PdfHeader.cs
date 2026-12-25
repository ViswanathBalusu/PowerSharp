// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>A PDF version, <c>major.minor</c> (ISO 32000-2 section 7.5.2), ordered by major and then minor number.</summary>
/// <param name="Major">The major number, 1 or 2 for the published versions.</param>
/// <param name="Minor">The minor number.</param>
internal readonly record struct PdfVersion(int Major, int Minor) : IComparable<PdfVersion>
{
    // The digits read for one number; more are not a version (no PDF version has a number above 9, and this keeps the value in range).
    private const int MaxDigits = 4;

    /// <summary>Compares two versions.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is earlier.</returns>
    public static bool operator <(PdfVersion left, PdfVersion right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Compares two versions.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is later.</returns>
    public static bool operator >(PdfVersion left, PdfVersion right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Compares two versions.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is earlier or the same.</returns>
    public static bool operator <=(PdfVersion left, PdfVersion right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Compares two versions.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is later or the same.</returns>
    public static bool operator >=(PdfVersion left, PdfVersion right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>Reads a version written as <c>major.minor</c>, both decimal digits (one to four of them), the form of the header and of the catalog's <c>/Version</c> name.</summary>
    /// <param name="text">The bytes, for example <c>1.7</c>; nothing may follow.</param>
    /// <param name="version">The version, when the bytes are one.</param>
    /// <returns><see langword="true"/> when the bytes are a version.</returns>
    public static bool TryParse(ReadOnlySpan<byte> text, out PdfVersion version)
    {
        int length = Read(text, out version);
        return length > 0 && length == text.Length;
    }

    /// <inheritdoc />
    public int CompareTo(PdfVersion other)
    {
        int major = Major.CompareTo(other.Major);
        return major != 0 ? major : Minor.CompareTo(other.Minor);
    }

    /// <summary>Returns the version as <c>major.minor</c>, for example <c>1.7</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Major.ToString(CultureInfo.InvariantCulture) + "." + Minor.ToString(CultureInfo.InvariantCulture);
    }

    // Reads major.minor at the start of the bytes; returns the number of bytes read, or 0 when they do not start with a version.
    internal static int Read(ReadOnlySpan<byte> text, out PdfVersion version)
    {
        version = default;
        int majorDigits = Digits(text, out int major);
        if (majorDigits == 0 || majorDigits >= text.Length || text[majorDigits] != (byte)'.')
        {
            return 0;
        }

        int minorDigits = Digits(text.Slice(majorDigits + 1), out int minor);
        if (minorDigits == 0)
        {
            return 0;
        }

        version = new PdfVersion(major, minor);
        return majorDigits + 1 + minorDigits;
    }

    private static int Digits(ReadOnlySpan<byte> text, out int value)
    {
        value = 0;
        int count = 0;
        while (count < text.Length && text[count] is >= (byte)'0' and <= (byte)'9')
        {
            if (count == MaxDigits)
            {
                return 0;
            }

            value = (value * 10) + (text[count] - (byte)'0');
            count++;
        }

        return count;
    }
}

/// <summary>
/// The header of a PDF file (ISO 32000-2 section 7.5.2, spec 31 FR-IMP-032): <c>%PDF-</c> and the version, which the standard puts at the start of the file and
/// readers find within the first 1,024 bytes, after any bytes that something put before it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Offset"/> is where <c>%PDF-</c> starts. Bytes before it shift every offset of the file, which the cross-reference reader takes into account
/// when the offsets it reads are off by that amount. A header whose version is not <c>major.minor</c> (<c>%PDF-1</c>, <c>%PDF-x</c>) is still a header,
/// with no version and PS3104; a file without a header is read anyway, through its trailer or the repair scan (PS3101), which is the business of the
/// file structure reader.
/// </para>
/// <para>
/// The catalog's <c>/Version</c> (section 7.7.2) overrides the header when it is later, because an incremental update cannot rewrite the header
/// (<see cref="ResolveVersion"/>).
/// </para>
/// </remarks>
/// <param name="Offset">The offset of <c>%PDF-</c> in the file.</param>
/// <param name="Version">The version of the header, or <see langword="null"/> when it was not readable.</param>
internal readonly record struct PdfHeader(int Offset, PdfVersion? Version)
{
    /// <summary>The number of bytes at the start of a file in which the header must start.</summary>
    public const int SearchBytes = 1024;

    private static ReadOnlySpan<byte> Marker => "%PDF-"u8;

    /// <summary>Finds the header: <c>%PDF-</c> starting within the first <see cref="SearchBytes"/> bytes, and the version after it.</summary>
    /// <param name="file">The start of the file; at least <see cref="SearchBytes"/> plus 16 bytes when the file is that long, so that a version that starts near the end of the window is read whole.</param>
    /// <param name="header">The header, when one was found.</param>
    /// <param name="recovered"><see langword="true"/> when the header was found but its version was not readable.</param>
    /// <returns><see langword="true"/> when the marker was found.</returns>
    public static bool TryFind(ReadOnlySpan<byte> file, out PdfHeader header, out bool recovered)
    {
        header = default;
        recovered = false;

        // The marker must start inside the window; it may end after it.
        ReadOnlySpan<byte> window = file.Slice(0, Math.Min(file.Length, SearchBytes - 1 + Marker.Length));
        int offset = window.IndexOf(Marker);
        if (offset < 0)
        {
            return false;
        }

        int length = PdfVersion.Read(file.Slice(offset + Marker.Length), out PdfVersion version);
        int end = offset + Marker.Length + length;
        if (length == 0 || (end < file.Length && file[end] is >= (byte)'0' and <= (byte)'9'))
        {
            recovered = true;
            header = new PdfHeader(offset, null);
            return true;
        }

        header = new PdfHeader(offset, version);
        return true;
    }

    /// <summary>Finds the header and reports PS3104 to an aggregator when its version was not readable.</summary>
    /// <param name="file">The start of the file.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The header, or <see langword="null"/> when the file has none within the first <see cref="SearchBytes"/> bytes.</returns>
    public static PdfHeader? Find(ReadOnlySpan<byte> file, ImportDiagnosticAggregator? diagnostics)
    {
        if (!TryFind(file, out PdfHeader header, out bool recovered))
        {
            return null;
        }

        if (recovered)
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return header;
    }

    /// <summary>
    /// Gets the version of a document from the version of its header and the catalog's <c>/Version</c> name: the later of the two (FR-IMP-032). A
    /// <c>/Version</c> that is not a name of the form <c>major.minor</c> is ignored with PS3104.
    /// </summary>
    /// <param name="header">The version of the header, or <see langword="null"/> when there is none.</param>
    /// <param name="catalogVersion">The value of the catalog's <c>/Version</c> entry, or <see langword="null"/> or the null object when it is absent.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The version, or <see langword="null"/> when neither gives one.</returns>
    public static PdfVersion? ResolveVersion(PdfVersion? header, PdfObject? catalogVersion, ImportDiagnosticAggregator? diagnostics = null)
    {
        // An entry whose value is null is one that is absent (ISO 32000-2 section 7.3.7), and the object store resolves an absent one to null.
        if (catalogVersion is null or { IsNull: true })
        {
            return header;
        }

        if (catalogVersion is not PdfName name || !PdfVersion.TryParse(name.Bytes, out PdfVersion version))
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return header;
        }

        return header is { } fromHeader && fromHeader >= version ? fromHeader : version;
    }
}
