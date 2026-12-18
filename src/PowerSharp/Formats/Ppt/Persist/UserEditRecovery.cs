// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// Opens the persist directory of a PPT file from its <c>Current User</c> stream, and finds the newest user edit by scanning the
/// <c>PowerPoint Document</c> stream when that stream is missing or leads nowhere (FR-PPT-026, PS2201).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Open"/> is the entry of the load pipeline after the <c>Current User</c> stream was parsed (spec 22 section 6.1, steps 2 and 3).
/// When the atom is usable it builds the directory from <c>offsetToCurrentEdit</c> with <see cref="PersistDirectory.TryBuild"/>. When the atom
/// is missing, or its offset gives no directory (<see cref="PersistDirectoryError"/>), the result depends on <c>RecoverMissingCurrentUser</c>:
/// the scan of <see cref="TryRecover"/> runs and PS2201 is reported, or <see cref="CorruptDocumentException"/> is thrown.
/// </para>
/// <para>
/// The scan looks for the bytes of a <c>UserEditAtom</c> header anywhere in the stream, one byte at a time, because a damaged file gives
/// no reliable record boundary: <c>recType</c> 0x0FF5, <c>recLen</c> 0x1C or 0x20, and the whole record inside the stream. The offset is the
/// start of the header, two bytes before the type. The candidates are tried from the highest offset down, the way incremental saves append
/// edits, and the first one that gives a directory whose document container resolves wins (the same test that
/// <see cref="PersistDirectory.TryBuild"/> applies to a regular load). A candidate that fails is dropped silently, so a byte pattern that
/// only looks like an edit does not put diagnostics in the report; the winner is built again on the reporter of the load, so the
/// diagnostics of its chain reach the caller. A stream that holds no valid candidate (including random data) gives no result.
/// </para>
/// <para>
/// Nothing is allocated from a value of the file. The scan keeps at most <see cref="PptLimits.MaxUserEdits"/> candidates, the ones with the
/// highest offsets, and tries no more than that; when candidates were left out and none of the others validates, PS2202 is reported for the
/// lowest candidate that was tried (the scan stopped at the edit limit, FR-PPT-022). The scan checks for cancellation once per candidate
/// (FR-PPT-434). A <see cref="ResourceLimitExceededException"/> that a candidate raises is not swallowed: the candidate is built again on
/// the reporter of the load, which reports PS0511 and throws.
/// </para>
/// </remarks>
internal static class UserEditRecovery
{
    // The header bytes at the offset of a candidate: recVer and recInstance (2 bytes), then recType as 0x0FF5 little-endian.
    private const int TypeOffsetInHeader = 2;

    private static ReadOnlySpan<byte> UserEditTypeBytes => [0xF5, 0x0F];

    /// <summary>
    /// Builds the persist directory from the <c>Current User</c> atom, or recovers it by scanning the stream when the atom is missing or
    /// unusable and <paramref name="recoverMissingCurrentUser"/> is set (FR-PPT-026).
    /// </summary>
    /// <param name="stream">The bytes of the <c>PowerPoint Document</c> stream.</param>
    /// <param name="currentUser">The parsed <c>Current User</c> atom, or <see langword="null"/> when the stream is missing or did not parse.</param>
    /// <param name="recoverMissingCurrentUser"><c>PptLoadOptions.RecoverMissingCurrentUser</c>.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2201 and every diagnostic of <see cref="PersistDirectory.TryBuild"/>.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token of the load operation.</param>
    /// <returns>The persist directory, built from the newest user edit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    /// <exception cref="CorruptDocumentException">
    /// The atom is unusable and recovery is off, or the scan finds no user edit whose directory validates (PS2201, severity error).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <paramref name="limits"/> is exceeded.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static PersistDirectory Open(
        ReadOnlySequence<byte> stream,
        CurrentUserAtom? currentUser,
        bool recoverMissingCurrentUser,
        DiagnosticsReporter reporter,
        PptLimits? limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();

        bool encryptedToken = currentUser is { IsEncrypted: true };
        long failedOffset = -1;
        PersistDirectoryError error = PersistDirectoryError.InvalidCurrentEdit;
        if (currentUser is not null)
        {
            var reader = new RecordReader(stream, reporter, PptStreamSet.PowerPointDocumentName, limits);
            if (PersistDirectory.TryBuild(
                reader,
                currentUser.OffsetToCurrentEdit,
                encryptedToken,
                reporter,
                limits,
                cancellationToken,
                out PersistDirectory? built,
                out error))
            {
                return built;
            }

            failedOffset = currentUser.OffsetToCurrentEdit;
        }

        string cause = currentUser is null
            ? "The Current User stream is missing or unusable"
            : "The Current User stream names no user edit with a usable persist directory";
        string recordPath = RecordPathOf(error);
        long? failedAt = failedOffset >= 0 ? failedOffset : null;
        if (!recoverMissingCurrentUser)
        {
            ThrowCorrupt(reporter, cause + ", and recovery of the newest user edit is off.", failedAt, recordPath);
        }

        if (TryRecover(stream, encryptedToken, failedOffset, reporter, limits, cancellationToken, out PersistDirectory? recovered))
        {
            return recovered;
        }

        ThrowCorrupt(reporter, cause + ", and no user edit with a usable persist directory was found in the PowerPoint Document stream.", failedAt, recordPath);
        return null;
    }

    /// <summary>
    /// Scans the stream for the <c>UserEditAtom</c> with the highest offset whose persist directory validates, builds the directory from it
    /// and reports PS2201 (FR-PPT-026).
    /// </summary>
    /// <param name="stream">The bytes of the <c>PowerPoint Document</c> stream.</param>
    /// <param name="encryptedHeaderToken">Whether the <c>Current User</c> stream says the file is encrypted; <see langword="false"/> when there is none.</param>
    /// <param name="skipOffset">An offset that is not a candidate because it was tried and failed already, or a negative value for none.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token of the load operation.</param>
    /// <param name="directory">The directory, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when a candidate validated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <paramref name="limits"/> is exceeded while a candidate is built.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static bool TryRecover(
        ReadOnlySequence<byte> stream,
        bool encryptedHeaderToken,
        long skipOffset,
        DiagnosticsReporter reporter,
        PptLimits? limits,
        CancellationToken cancellationToken,
        [NotNullWhen(true)] out PersistDirectory? directory)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();
        directory = null;

        long[] candidates = FindCandidates(stream, skipOffset, limits.MaxUserEdits, cancellationToken, out bool leftOut);

        // The trial reporter swallows what the failed candidates report. It has a sink that keeps nothing and no telemetry.
        var trial = new DiagnosticsReporter(new CollectingDiagnosticsSink(0)) { EmitTelemetry = false };
        for (int i = candidates.Length - 1; i >= 0; i--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long offset = candidates[i];
            if (!Validates(stream, offset, encryptedHeaderToken, trial, limits, cancellationToken))
            {
                continue;
            }

            var reader = new RecordReader(stream, reporter, PptStreamSet.PowerPointDocumentName, limits);
            if (PersistDirectory.TryBuild(reader, offset, encryptedHeaderToken, reporter, limits, cancellationToken, out directory, out _))
            {
                ReportRecovered(reporter, offset);
                return true;
            }
        }

        if (leftOut && reporter.IsEnabled(DiagnosticDescriptors.UserEditChainCycleOrOverflow))
        {
            reporter.Report(
                DiagnosticDescriptors.UserEditChainCycleOrOverflow,
                new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: candidates.Length > 0 ? candidates[0] : null),
                default,
                "recoveryCandidates");
        }

        return false;
    }

    // Finds the offsets of the header bytes of every UserEditAtom candidate, in ascending order, keeping the highest `maxCount` of them.
    private static long[] FindCandidates(ReadOnlySequence<byte> stream, long skipOffset, int maxCount, CancellationToken cancellationToken, out bool leftOut)
    {
        leftOut = false;
        var found = new Queue<long>();
        long length = stream.Length;
        Span<byte> header = stackalloc byte[RecordHeader.Size];
        var reader = new SequenceReader<byte>(stream);
        while (reader.TryReadTo(out ReadOnlySequence<byte> _, UserEditTypeBytes, advancePastDelimiter: false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            long headerOffset = reader.Consumed - TypeOffsetInHeader;
            if (headerOffset >= 0 && headerOffset != skipOffset && headerOffset <= length - RecordHeader.Size)
            {
                stream.Slice(headerOffset, RecordHeader.Size).CopyTo(header);
                uint recLen = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
                if (recLen is UserEditAtom.FixedLength or UserEditAtom.EncryptedLength && headerOffset + RecordHeader.Size + recLen <= length)
                {
                    if (found.Count >= maxCount)
                    {
                        _ = found.Dequeue();
                        leftOut = true;
                    }

                    found.Enqueue(headerOffset);
                }
            }

            reader.Advance(1);
        }

        return [.. found];
    }

    // Builds the directory of a candidate on the trial reporter: true when it validates, or when a limit stops it (which the caller
    // then raises again on the reporter of the load, so that its diagnostic is delivered).
    private static bool Validates(
        ReadOnlySequence<byte> stream,
        long offset,
        bool encryptedHeaderToken,
        DiagnosticsReporter trial,
        PptLimits limits,
        CancellationToken cancellationToken)
    {
        var reader = new RecordReader(stream, trial, PptStreamSet.PowerPointDocumentName, limits);
        try
        {
            return PersistDirectory.TryBuild(reader, offset, encryptedHeaderToken, trial, limits, cancellationToken, out _, out _);
        }
        catch (ResourceLimitExceededException)
        {
            return true;
        }
    }

    private static void ReportRecovered(DiagnosticsReporter reporter, long offset)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.CurrentUserMissingOrInvalid))
        {
            reporter.Report(
                DiagnosticDescriptors.CurrentUserMissingOrInvalid,
                new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
                default,
                "recoveredUserEdit");
        }
    }

    // The registry has no code for "the newest user edit cannot be found", so the code of the recovery (PS2201) is used, raised as an error.
    [DoesNotReturn]
    private static void ThrowCorrupt(DiagnosticsReporter reporter, string reason, long? offset, string recordPath)
    {
        PptErrors.ThrowCorrupt(
            reporter,
            DiagnosticDescriptors.CurrentUserMissingOrInvalid,
            reason,
            PptStreamSet.PowerPointDocumentName,
            offset,
            recordPath);
    }

    // The record where the walk of the chain stopped (FR-PPT-383): a missing document container is the failure of the last step.
    private static string RecordPathOf(PersistDirectoryError error)
    {
        return error switch
        {
            PersistDirectoryError.InvalidCurrentPersistDirectory => "UserEditAtom/PersistDirectoryAtom",
            PersistDirectoryError.DocumentNotFound => "UserEditAtom/DocumentContainer",
            _ => "UserEditAtom",
        };
    }
}
