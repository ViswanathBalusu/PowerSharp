// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// The exceptions of the PPT reader (spec 22 section 8, FR-PPT-383, FR-PPT-385, FR-PPT-436, FR-PPT-437): one place that builds
/// <see cref="CorruptDocumentException"/> and <see cref="UnsupportedFormatException"/> with everything that locates a PPT failure, and that
/// turns the failures of the compound-file layer into the same exception.
/// </summary>
/// <remarks>
/// <para>
/// A PPT failure carries, besides the registered code of the raise site, <see cref="DocumentFormat.Ppt"/> as its format
/// (<see cref="GetFormat"/>), the name of the stream (<see cref="CorruptDocumentException.PartName"/>), the offset in that stream
/// (<see cref="CorruptDocumentException.Offset"/>) and the path of the record (<see cref="DiagnosticLocation.RecordPath"/> of
/// <see cref="PowerSharpException.Location"/>), for example <c>UserEditAtom/DocumentContainer</c>. The exception types of the library have no
/// <c>Format</c> member (spec 01 section 10), so the format travels in <see cref="System.Exception.Data"/> under <see cref="FormatDataKey"/>;
/// <see cref="GetFormat"/> reads it. The format is always <see cref="DocumentFormat.Ppt"/>, also for a <c>.pps</c> or <c>.pot</c> file,
/// because the three formats are one format family (FR-PPT-001).
/// </para>
/// <para>
/// Every method reports the diagnostic of the failure through the reporter of the operation before it throws (FR-DIA-112). The reader
/// raises only the exceptions that FR-PPT-436 lists: <see cref="CorruptDocumentException"/>, <see cref="UnsupportedFormatException"/>,
/// <see cref="EncryptedDocumentException"/>, <see cref="InvalidPasswordException"/>, <see cref="ResourceLimitExceededException"/> and
/// <see cref="OperationCanceledException"/>. Model edits never fail for PPT reasons (FR-PPT-385): nothing in this class is used by the
/// model, and the limits of the binary format apply at save time through the loss policy or <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
internal static class PptErrors
{
    /// <summary>The key of <see cref="System.Exception.Data"/> that holds the format of a PPT failure (<c>PowerSharp.Format</c>).</summary>
    internal const string FormatDataKey = "PowerSharp.Format";

    /// <summary>The name of the root storage of a compound file, which names the failure of a file whose directory cannot be read.</summary>
    internal const string RootEntryName = "Root Entry";

    /// <summary>Gets the format that a failure of the PPT reader reports (FR-PPT-383).</summary>
    internal static DocumentFormat FailureFormat => DocumentFormat.Ppt;

    /// <summary>Gets the format that a failure carries.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see cref="DocumentFormat.Ppt"/> for a failure that the PPT reader raised through this class; otherwise <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat? GetFormat(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data[FormatDataKey] is string text && Enum.TryParse(text, ignoreCase: false, out DocumentFormat format) ? format : null;
    }

    /// <summary>
    /// Returns whether an exception that came out of the compound-file layer is damage of the file, which FR-PPT-437 wraps: the exception of
    /// the layer for a structure that cannot be read, and the exceptions that the runtime raises for a stream that ends or is not valid.
    /// Cancellation, exhaustion of memory, a limit and an I/O failure of the caller's stream are not damage.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> when <paramref name="exception"/> is damage of the compound file.</returns>
    internal static bool IsCompoundFileDamage(Exception exception)
    {
        return exception is CorruptDocumentException or InvalidDataException or EndOfStreamException;
    }

    /// <summary>
    /// Reports and throws a <see cref="CorruptDocumentException"/> of the PPT reader with the code and category of a registered diagnostic
    /// (FR-PPT-383): the failure is reported as an error.
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="descriptor">The descriptor of the code of the failure.</param>
    /// <param name="reason">What is wrong with the file, in one sentence.</param>
    /// <param name="stream">The name of the stream, for example <c>PowerPoint Document</c>.</param>
    /// <param name="offset">The offset in the stream where the problem was found, or <see langword="null"/> when unknown.</param>
    /// <param name="recordPath">The path of the record, for example <c>DocumentContainer/SlideListWithTextContainer[0]/SlidePersistAtom[3]</c>, or <see langword="null"/>.</param>
    /// <param name="inner">The exception that caused the failure, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/>, <paramref name="descriptor"/>, <paramref name="reason"/> or <paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowCorrupt(
        DiagnosticsReporter reporter,
        DiagnosticDescriptor descriptor,
        string reason,
        string stream,
        long? offset = null,
        string? recordPath = null,
        Exception? inner = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ThrowCorrupt(reporter, descriptor.Code, descriptor.Category, reason, stream, offset, recordPath, inner);
    }

    /// <summary>
    /// Reports and throws a <see cref="CorruptDocumentException"/> of the PPT reader for a code whose descriptor lives in another assembly
    /// (the codes of the packaging layer), so that the code is given by value (FR-PPT-383).
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="code">The registered code of the failure.</param>
    /// <param name="category">The category of the diagnostic.</param>
    /// <param name="reason">What is wrong with the file, in one sentence.</param>
    /// <param name="stream">The name of the stream, for example <c>PowerPoint Document</c>.</param>
    /// <param name="offset">The offset in the stream where the problem was found, or <see langword="null"/> when unknown.</param>
    /// <param name="recordPath">The path of the record, or <see langword="null"/>.</param>
    /// <param name="inner">The exception that caused the failure, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/>, <paramref name="reason"/> or <paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default</c>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowCorrupt(
        DiagnosticsReporter reporter,
        DiagnosticCode code,
        DiagnosticCategory category,
        string reason,
        string stream,
        long? offset = null,
        string? recordPath = null,
        Exception? inner = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(stream);
        var location = new DiagnosticLocation(PartName: stream, ByteOffset: offset, RecordPath: recordPath);
        var exception = new CorruptDocumentException(code, reason, location, inner);
        Tag(exception);
        reporter.ReportAndThrow(Error(code, category, reason, location), exception);
    }

    /// <summary>
    /// Reports and throws the <see cref="UnsupportedFormatException"/> of a PPT file that cannot be read, such as PowerPoint 95 (FR-PPT-381).
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="descriptor">The descriptor of the code of the failure (<c>PS2218</c>).</param>
    /// <param name="message">The message, one sentence that names the format.</param>
    /// <param name="stream">The name of the stream, or <see langword="null"/> when the failure is not tied to one.</param>
    /// <param name="offset">The offset in the stream, or <see langword="null"/>.</param>
    /// <param name="recordPath">The path of the record, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/>, <paramref name="descriptor"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowUnsupported(
        DiagnosticsReporter reporter,
        DiagnosticDescriptor descriptor,
        string message,
        string? stream = null,
        long? offset = null,
        string? recordPath = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(message);
        DiagnosticLocation? location = stream is null && offset is null && recordPath is null
            ? null
            : new DiagnosticLocation(PartName: stream, ByteOffset: offset, RecordPath: recordPath);
        var exception = new UnsupportedFormatException(descriptor.Code, message, location);
        Tag(exception);
        reporter.ReportAndThrow(Error(descriptor.Code, descriptor.Category, message, location), exception);
    }

    /// <summary>
    /// Wraps a failure of the compound-file layer into the <see cref="CorruptDocumentException"/> of the PPT reader (FR-PPT-437): the code,
    /// the offset and the path of the entry are those of the failure, the stream is the one that was being read, and the original exception
    /// is the inner exception.
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="failure">The damage that the compound-file layer found (see <see cref="IsCompoundFileDamage"/>).</param>
    /// <param name="stream">The name of the stream that was being read; <see cref="RootEntryName"/> when the file as a whole could not be opened.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowCompoundFile(DiagnosticsReporter reporter, Exception failure, string stream)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(stream);
        if (failure is CorruptDocumentException corrupt)
        {
            string reason = "The compound file of the presentation cannot be read: " + corrupt.Reason;
            ThrowCorrupt(
                reporter,
                corrupt.Code,
                DiagnosticCategory.SourceCorruption,
                reason,
                stream,
                corrupt.Offset ?? corrupt.Location?.ByteOffset,
                corrupt.Location?.RecordPath,
                corrupt);
        }

        // The runtime's own exceptions for a stream that ends too early or is not valid carry no code of the packaging layer; its code for
        // a sector chain or structure that cannot be read (PS0671) is the registered one.
        ThrowCorrupt(
            reporter,
            DiagnosticCode.Parse("PS0671", CultureInfo.InvariantCulture),
            DiagnosticCategory.SourceCorruption,
            "The compound file of the presentation cannot be read: " + failure.Message,
            stream,
            offset: null,
            recordPath: null,
            inner: failure);
    }

    private static void Tag(PowerSharpException exception)
    {
        exception.Data[FormatDataKey] = nameof(DocumentFormat.Ppt);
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
