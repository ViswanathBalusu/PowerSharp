// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.OutOfScope;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt;

/// <summary>What kind of pre-97 presentation a <c>PowerPoint Document</c> stream is (FR-PPT-380).</summary>
internal enum LegacyPptKind
{
    /// <summary>The stream has the structure of [MS-PPT]: the file is a PowerPoint 97-2003 presentation (or a damaged one), not a legacy file.</summary>
    None = 0,

    /// <summary>PowerPoint 95 (7.0): the document container record starts the stream, but no user edit leads to it.</summary>
    PowerPoint95,

    /// <summary>PowerPoint 4.0 or older: the stream has neither the structure of [MS-PPT] nor the document container of PowerPoint 95.</summary>
    PowerPoint4OrOlder,
}

/// <summary>
/// Tells PowerPoint 95 and older presentations from the PowerPoint 97-2003 binary format, and rejects them with <c>PS2218</c>
/// (spec 22 section 4.17, FR-PPT-380, FR-PPT-381).
/// </summary>
/// <remarks>
/// <para>
/// A compound file whose <c>PowerPoint Document</c> stream has no [MS-PPT] structure is a presentation of PowerPoint 95 or older.
/// <see cref="Classify"/> decides by the evidence that a file of PowerPoint 97 or later always carries and that the older formats cannot:
/// </para>
/// <list type="number">
/// <item><description>
/// A <c>Current User</c> stream. PowerPoint 97 introduced it ([MS-PPT] 2.1.1) and every later version writes it, so a file that has the
/// stream is a PowerPoint 97-2003 file, however damaged; its damage is the business of the recovery scan and of
/// <c>CorruptDocumentException</c>. This is also the rule of the container classifier of the packaging layer, which is how
/// <c>Inspect</c> reports <see cref="DocumentFormat.Ppt95"/> without opening the stream.
/// </description></item>
/// <item><description>
/// A reachable <c>UserEditAtom</c>. A file without the <c>Current User</c> stream is still a PowerPoint 97-2003 file when the scan of
/// FR-PPT-026 finds a <c>UserEditAtom</c> whose persist directory resolves a document container, because a producer or a repair tool may
/// have dropped the stream; the reader then recovers it with PS2201. The scan runs on a reporter of its own that keeps nothing.
/// </description></item>
/// </list>
/// <para>
/// A file with neither is legacy. It is <see cref="LegacyPptKind.PowerPoint95"/> when the stream starts with the record that PowerPoint
/// 95 shares with the later formats, a container of type <c>RT_Document</c> (0x03E8) with <c>recVer</c> 0xF, <c>recInstance</c> 0 and a
/// <c>recLen</c> that fits the stream, and <see cref="LegacyPptKind.PowerPoint4OrOlder"/> otherwise.
/// </para>
/// <para>
/// <b>Status of the signatures.</b> The rules above are derived from the structure of [MS-PPT] and from the presence rule of the
/// <c>Current User</c> stream; the repository has no PowerPoint 95 or PowerPoint 4.0 corpus files yet, so the signature of the
/// PowerPoint 95 document container has not been verified on real files as FR-PPT-380 asks (decision D-053 is pending). The tests build
/// their files from the rules. When corpus files exist, the check of <see cref="StartsWithDocumentContainer"/> is the one place to tighten.
/// </para>
/// <para>
/// <see cref="Reject"/> raises the failure for either kind: with <see cref="PowerPoint95Handling.Reject"/> and, until the best-effort
/// read (FR-PPT-382, priority P3) lands, with <see cref="PowerPoint95Handling.ReadBestEffort"/> too.
/// </para>
/// </remarks>
internal static class LegacyPptDetector
{
    /// <summary>The name that messages give to <see cref="LegacyPptKind.PowerPoint95"/>.</summary>
    internal const string PowerPoint95Name = "PowerPoint 95";

    /// <summary>The name that messages give to <see cref="LegacyPptKind.PowerPoint4OrOlder"/>.</summary>
    internal const string PowerPoint4Name = "PowerPoint 4.0 or older";

    /// <summary>The record path of the signature of the PowerPoint 95 document container.</summary>
    internal const string DocumentContainerPath = "DocumentContainer";

    /// <summary>Classifies the <c>PowerPoint Document</c> stream of a presentation (FR-PPT-380).</summary>
    /// <param name="hasCurrentUserStream">Whether the compound file has a <c>Current User</c> stream.</param>
    /// <param name="powerPointDocument">The bytes of the <c>PowerPoint Document</c> stream.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token of the load operation, checked on entry and once per candidate of the scan.</param>
    /// <returns><see cref="LegacyPptKind.None"/> for a file of PowerPoint 97 or later, or the kind of the legacy file.</returns>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static LegacyPptKind Classify(
        bool hasCurrentUserStream,
        ReadOnlySequence<byte> powerPointDocument,
        PptLimits? limits,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (hasCurrentUserStream)
        {
            return LegacyPptKind.None;
        }

        limits ??= PptLimits.Default;
        limits.Validate();
        if (HasReachableUserEdit(powerPointDocument, limits, cancellationToken))
        {
            return LegacyPptKind.None;
        }

        return StartsWithDocumentContainer(powerPointDocument) ? LegacyPptKind.PowerPoint95 : LegacyPptKind.PowerPoint4OrOlder;
    }

    /// <summary>Gets the name of a legacy kind as messages give it.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name; empty for <see cref="LegacyPptKind.None"/>.</returns>
    internal static string Name(LegacyPptKind kind)
    {
        return kind switch
        {
            LegacyPptKind.PowerPoint95 => PowerPoint95Name,
            LegacyPptKind.PowerPoint4OrOlder => PowerPoint4Name,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Rejects a legacy file: reports <c>PS2218</c> and throws <see cref="UnsupportedFormatException"/> with a message that names the format
    /// (FR-PPT-381). Nothing happens for <see cref="LegacyPptKind.None"/>.
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="kind">The result of <see cref="Classify"/>.</param>
    /// <param name="handling">What the options say to do with a PowerPoint 95 file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The file is legacy (<c>PS2218</c>).</exception>
    internal static void Reject(DiagnosticsReporter reporter, LegacyPptKind kind, PowerPoint95Handling handling)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (kind == LegacyPptKind.None)
        {
            return;
        }

        ThrowUnsupported(reporter, kind, handling);
    }

    /// <summary>
    /// Returns whether the stream starts with the document container that PowerPoint 95 shares with the later formats: a record of type
    /// <c>RT_Document</c> with <c>recVer</c> 0xF, <c>recInstance</c> 0, whose stated length fits the stream.
    /// </summary>
    /// <param name="stream">The bytes of the <c>PowerPoint Document</c> stream.</param>
    /// <returns><see langword="true"/> when the signature is there.</returns>
    internal static bool StartsWithDocumentContainer(ReadOnlySequence<byte> stream)
    {
        if (stream.Length < RecordHeader.Size)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[RecordHeader.Size];
        stream.Slice(0, RecordHeader.Size).CopyTo(bytes);
        return RecordHeader.TryRead(bytes, out RecordHeader header)
            && header.IsContainer
            && header.Instance == 0
            && header.Type == (ushort)RecordType.Document
            && header.Length <= stream.Length - RecordHeader.Size;
    }

    // The scan of FR-PPT-026 on a reporter that keeps nothing: the candidates that fail leave no trace, and a limit that stops the scan means
    // the stream is a PowerPoint 97-2003 file that the load reports properly on its own reporter.
    private static bool HasReachableUserEdit(ReadOnlySequence<byte> stream, PptLimits limits, CancellationToken cancellationToken)
    {
        var trial = new DiagnosticsReporter(new CollectingDiagnosticsSink(0)) { EmitTelemetry = false };
        try
        {
            return UserEditRecovery.TryRecover(stream, encryptedHeaderToken: false, skipOffset: -1, trial, limits, cancellationToken, out _);
        }
        catch (ResourceLimitExceededException)
        {
            return true;
        }
    }

    [DoesNotReturn]
    private static void ThrowUnsupported(DiagnosticsReporter reporter, LegacyPptKind kind, PowerPoint95Handling handling)
    {
        string name = Name(kind);
        string message = kind == LegacyPptKind.PowerPoint95 && handling == PowerPoint95Handling.ReadBestEffort
            ? "The presentation was saved by " + name + ". PowerSharp detects the format, but the best-effort read of " + name + " is not implemented, so the file is not read."
            : "The presentation was saved by " + name + ". PowerSharp detects the format but reads only PowerPoint 97-2003 presentations (and later), so the file is not read.";
        if (kind == LegacyPptKind.PowerPoint95)
        {
            // FR-CMP-003, FR-CMP-011: the message of a refused PowerPoint 95 file names the alternatives of the out-of-scope register.
            message = OutOfScopeRegister.Get(OutOfScopeKeys.PowerPoint95).RefusalMessage(message);
        }

        string? recordPath = kind == LegacyPptKind.PowerPoint95 ? DocumentContainerPath : null;
        PptErrors.ThrowUnsupported(
            reporter,
            DiagnosticDescriptors.PowerPoint95,
            message,
            PptStreamSet.PowerPointDocumentName,
            offset: kind == LegacyPptKind.PowerPoint95 ? 0 : null,
            recordPath);
    }
}
