// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The exceptions of the ODF reader (spec 23 section 8, FR-ODP-453): one place that builds <see cref="CorruptDocumentException"/> and
/// <see cref="UnsupportedFormatException"/> for an unrecoverable ODF structure, with everything that locates it: the format, the entry path, and
/// for XML the line and position.
/// </summary>
/// <remarks>
/// <para>
/// The exception types of the library have no <c>Format</c> member (spec 01 section 10), so the format travels in
/// <see cref="Exception.Data"/> under <see cref="FormatDataKey"/>, the key that <see cref="PptErrors"/> uses; <see cref="GetFormat"/> reads it.
/// The format is the one that was being read: <see cref="DocumentFormat.Odp"/> for a package, <see cref="DocumentFormat.Otp"/> when the package
/// is known to be a template, and <see cref="DocumentFormat.Fodp"/> for a flat file. The entry path is
/// <see cref="CorruptDocumentException.PartName"/> (<c>content.xml</c>, <c>styles.xml</c>) and the line and column are those of the
/// <see cref="DiagnosticLocation"/> of <see cref="PowerSharpException.Location"/>.
/// </para>
/// <para>
/// <b>Codes.</b> The registry (<c>eng/diagnostics/registry.json</c>) has no code made for these failures, so the mapping keeps the two codes that the
/// ODF readers already used: <see cref="StructureCode"/> (PS0610) for a package whose core part is missing, and <see cref="ReadCode"/> (PSA3102,
/// source invalid or unsupported) for everything else, such as malformed XML, a document of another kind and the OpenOffice.org 1.x formats. The
/// encryption failures keep their own registered codes (PS2336 for an algorithm that is not supported, PS3208 for damaged encryption data), which
/// <c>OdfEntryDecryptor</c> raises. Every method reports the diagnostic of the failure through the reporter of the operation before it throws
/// (FR-DIA-112).
/// </para>
/// </remarks>
internal static class OdfErrors
{
    /// <summary>The key of <see cref="Exception.Data"/> that holds the format of an ODF failure (<c>PowerSharp.Format</c>).</summary>
    internal const string FormatDataKey = PptErrors.FormatDataKey;

    /// <summary>The code of a core part that the package lacks (PS0610, the package-structure code of the packaging layer).</summary>
    internal static readonly DiagnosticCode StructureCode = DiagnosticCode.Parse("PS0610", CultureInfo.InvariantCulture);

    /// <summary>The code of every other unrecoverable structure (PSA3102, source invalid or unsupported).</summary>
    internal static DiagnosticCode ReadCode => FormatErrorCodes.Read;

    /// <summary>Gets the format that a failure carries.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The format that the ODF reader recorded on the exception; otherwise <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat? GetFormat(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data[FormatDataKey] is string text && Enum.TryParse(text, ignoreCase: false, out DocumentFormat format) ? format : null;
    }

    /// <summary>
    /// Records the format on an exception that came out of a lower layer (the ZIP reader, the XML reader), unless it carries a format already.
    /// It is meant for an exception filter, <c>catch (PowerSharpException e) when (OdfErrors.Tag(e, format))</c>, which never catches: the
    /// result is always <see langword="false"/>, so the exception goes on unchanged apart from its <see cref="Exception.Data"/>.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="format">The format that was being read.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    internal static bool Tag(Exception exception, DocumentFormat format)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (!exception.Data.Contains(FormatDataKey))
        {
            exception.Data[FormatDataKey] = format.ToString();
        }

        return false;
    }

    /// <summary>Makes the location of an XML failure: the entry path, the line and the position (column) of the failure.</summary>
    /// <param name="partName">The entry path, or <see langword="null"/>.</param>
    /// <param name="line">The line of the failure; a value that is not positive means that it is unknown.</param>
    /// <param name="position">The position in the line; a value that is not positive means that it is unknown.</param>
    /// <returns>The location, or <see langword="null"/> when there is neither a path nor a line.</returns>
    internal static DiagnosticLocation? Locate(string? partName, int line, int position)
    {
        int? lineNumber = line > 0 ? line : null;
        int? column = lineNumber is not null && position > 0 ? position : null;
        return partName is null && lineNumber is null ? null : new DiagnosticLocation(PartName: partName, Line: lineNumber, Column: column);
    }

    /// <summary>
    /// Reports and throws the <see cref="CorruptDocumentException"/> of a core part that the package does not have, such as <c>content.xml</c>
    /// (FR-ODP-453). The code is <see cref="StructureCode"/>.
    /// </summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="partName">The entry path that is missing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowMissingPart(DiagnosticsReporter reporter, DocumentFormat format, string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        ThrowCorrupt(reporter, format, StructureCode, "The ODF package has no readable " + MessageText.Sanitize(partName) + ".", new DiagnosticLocation(PartName: partName));
    }

    /// <summary>
    /// Reports and throws the <see cref="CorruptDocumentException"/> of a part that is not well-formed XML (FR-ODP-453): the entry path, the line
    /// and the position are those of the <see cref="XmlException"/>, which is the inner exception. The code is <see cref="ReadCode"/>.
    /// </summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="partName">The entry path of the part (<c>content.xml</c>, <c>styles.xml</c>), or <see langword="null"/> for a flat file.</param>
    /// <param name="cause">The failure of the XML reader.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> or <paramref name="cause"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowMalformedXml(DiagnosticsReporter reporter, DocumentFormat format, string? partName, XmlException cause)
    {
        ArgumentNullException.ThrowIfNull(cause);
        DiagnosticLocation? location = Locate(partName, cause.LineNumber, cause.LinePosition);
        string subject = partName is null ? "The OpenDocument file" : "The part " + MessageText.Sanitize(partName);
        string where = cause.LineNumber > 0
            ? string.Create(CultureInfo.InvariantCulture, $" (line {cause.LineNumber}, position {Math.Max(cause.LinePosition, 0)})")
            : string.Empty;
        ThrowCorrupt(reporter, format, ReadCode, subject + " is not well-formed XML" + where + ".", location ?? new DiagnosticLocation(), cause);
    }

    /// <summary>Reports and throws a <see cref="CorruptDocumentException"/> of the ODF reader (FR-ODP-453).</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="code">The registered code of the failure, <see cref="ReadCode"/> unless the raise site has a registered one of its own.</param>
    /// <param name="reason">What is wrong with the document, in one sentence.</param>
    /// <param name="location">Where the problem is.</param>
    /// <param name="inner">The exception that caused the failure, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/>, <paramref name="reason"/> or <paramref name="location"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default</c>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowCorrupt(
        DiagnosticsReporter reporter,
        DocumentFormat format,
        DiagnosticCode code,
        string reason,
        DiagnosticLocation location,
        Exception? inner = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(location);
        var exception = new CorruptDocumentException(code, reason, location, inner);
        exception.Data[FormatDataKey] = format.ToString();
        reporter.ReportAndThrow(Error(code, DiagnosticCategory.SourceCorruption, reason, location), exception);
    }

    /// <summary>
    /// Reports and throws the <see cref="UnsupportedFormatException"/> of a file that is not an OpenDocument presentation or that uses the
    /// OpenOffice.org 1.x format (FR-ODP-032, FR-ODP-453). The code is <see cref="ReadCode"/>.
    /// </summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="message">The message, one sentence that names what the file is.</param>
    /// <param name="location">Where it was found, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowUnsupported(DiagnosticsReporter reporter, DocumentFormat format, string message, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(message);
        var exception = new UnsupportedFormatException(ReadCode, message, location);
        exception.Data[FormatDataKey] = format.ToString();
        reporter.ReportAndThrow(Error(ReadCode, DiagnosticCategory.Compatibility, message, location), exception);
    }

    private static Diagnostic Error(DiagnosticCode code, DiagnosticCategory category, string message, DiagnosticLocation? location)
    {
        return new Diagnostic
        {
            Code = code,
            Severity = DiagnosticSeverity.Error,
            Category = category,
            Message = message,
            Location = location,
        };
    }
}
