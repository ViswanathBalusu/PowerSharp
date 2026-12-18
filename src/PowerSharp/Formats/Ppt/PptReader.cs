// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// The front of the PPT load pipeline (spec 22 section 6.1, steps 1 to 4): it opens the compound file, finds the streams, rejects
/// PowerPoint 95 and older files, reads the <c>Current User</c> stream, builds the persist directory and hands out the persist objects one at
/// a time. The stages after it (document container, masters, slides) read from <see cref="Store"/>.
/// </summary>
/// <remarks>
/// <para>
/// The reader lives as long as the operation scope that <see cref="Open"/> was given: the compound file is registered with the scope, which
/// closes it when the operation ends, whatever the outcome. The stream that the file is read from stays the caller's.
/// </para>
/// <para>
/// <b>Errors</b> (FR-PPT-383, FR-PPT-437, FR-PPT-436). A failure of the compound-file layer, when the file is opened and when a stream is read,
/// surfaces as <see cref="CorruptDocumentException"/> with the stream name, the offset and record path of the layer, and
/// <see cref="DocumentFormat.Ppt"/> as its format (<see cref="PptErrors"/>). A <c>PowerPoint Document</c> stream without a usable user edit or
/// document container fails the same way; one that is a PowerPoint 95 or older file fails with <see cref="UnsupportedFormatException"/> and
/// <c>PS2218</c> (<see cref="LegacyPptDetector"/>). Everything else the reader raises is a limit (<see cref="ResourceLimitExceededException"/>),
/// the encryption exceptions of the store, or cancellation.
/// </para>
/// <para>
/// <b>Limits and cancellation</b> (FR-PPT-432, FR-PPT-433, FR-PPT-434). The limits are those of the operation (<see cref="PptLimits.From"/>).
/// The record reader looks at the cancellation signals of the operation once per 1,000 records and the store once per persist object, on its
/// first access. ZLIB data is inflated only through <see cref="TryInflate"/>, which is <see cref="BoundedZlib"/> with the operation's budget;
/// ZIP payloads are opened only through <see cref="OpenZipPayload(ReadOnlyMemory{byte})"/>, which is the OPC reader under the limits of the operation.
/// </para>
/// </remarks>
internal sealed class PptReader
{
    private readonly OperationScope _scope;

    private PptReader(
        OperationScope scope,
        PptLimits limits,
        PptStreamSet streams,
        ReadOnlyMemory<byte> document,
        CurrentUserAtom? currentUser,
        PersistDirectory directory,
        RecordReader records,
        PersistObjectStore store)
    {
        _scope = scope;
        Limits = limits;
        Streams = streams;
        Document = document;
        CurrentUser = currentUser;
        Directory = directory;
        Records = records;
        Store = store;
    }

    /// <summary>Gets the limits of the load.</summary>
    internal PptLimits Limits { get; }

    /// <summary>Gets the streams of the compound file.</summary>
    internal PptStreamSet Streams { get; }

    /// <summary>Gets the bytes of the <c>PowerPoint Document</c> stream.</summary>
    internal ReadOnlyMemory<byte> Document { get; }

    /// <summary>Gets the parsed <c>Current User</c> atom, or <see langword="null"/> when the stream is missing or unusable (the directory was then recovered).</summary>
    internal CurrentUserAtom? CurrentUser { get; }

    /// <summary>Gets the persist directory of the newest user edit.</summary>
    internal PersistDirectory Directory { get; }

    /// <summary>Gets the record reader over the <c>PowerPoint Document</c> stream.</summary>
    internal RecordReader Records { get; }

    /// <summary>Gets the persist objects, parsed one at a time on access.</summary>
    internal PersistObjectStore Store { get; }

    /// <summary>Opens a PPT, PPS or POT file as far as the persist directory (spec 22 section 6.1, steps 1 to 4).</summary>
    /// <param name="source">The file, readable and seekable from position 0. The reader does not dispose it; it must stay open until the scope ends.</param>
    /// <param name="path">The path the file was loaded from, which tells <c>.ppt</c>, <c>.pps</c> and <c>.pot</c> apart, or <see langword="null"/> for a stream.</param>
    /// <param name="options">The options of the load.</param>
    /// <param name="scope">The operation: limits, diagnostics, cancellation and cleanup.</param>
    /// <param name="decryptor">The decryptor of an encrypted file, or <see langword="null"/> when none is available.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid, or <paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="UnsupportedFormatException">The file is a PowerPoint 95 or older presentation (PS2218).</exception>
    /// <exception cref="CorruptDocumentException">
    /// The compound file or the <c>PowerPoint Document</c> stream is damaged (FR-PPT-437), or the file has no usable user edit or document container (FR-PPT-383).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static PptReader Open(
        Stream source,
        string? path,
        PptLoadOptions options,
        OperationScope scope,
        IPptPersistDecryptor? decryptor = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        options.Validate();
        DiagnosticsReporter reporter = scope.Diagnostics;
        var limits = PptLimits.From(scope.Limits);
        limits.Validate();
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(RecordReader.CancellationInterval);

        CompoundFile file = scope.Register(OpenCompoundFile(source, scope));
        var streams = PptStreamSet.Open(file, path, reporter);
        ReadOnlyMemory<byte> document = ReadStream(streams.PowerPointDocument, PptStreamSet.PowerPointDocumentName, scope);
        var documentBytes = new ReadOnlySequence<byte>(document);

        LegacyPptKind legacy = LegacyPptDetector.Classify(streams.CurrentUser is not null, documentBytes, limits, scope.Cancellation);
        LegacyPptDetector.Reject(reporter, legacy, options.PowerPoint95);

        CurrentUserAtom? currentUser = null;
        if (streams.CurrentUser is not null)
        {
            ReadOnlyMemory<byte> currentUserBytes = ReadStream(streams.CurrentUser, PptStreamSet.CurrentUserName, scope);
            _ = CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(currentUserBytes), reporter, out currentUser, out _);
        }

        PersistDirectory directory = UserEditRecovery.Open(documentBytes, currentUser, options.RecoverMissingCurrentUser, reporter, limits, scope.Cancellation);
        var records = new RecordReader(documentBytes, reporter, PptStreamSet.PowerPointDocumentName, limits, checkpoint);
        var store = new PersistObjectStore(records, directory, reporter, decryptor, limits, checkpoint);
        return new PptReader(scope, limits, streams, document, currentUser, directory, records, store);
    }

    /// <summary>
    /// Inflates a ZLIB payload (a compressed blip, OLE storage or the VBA storage) under the size and ratio limits, charging the operation's
    /// budget (FR-PPT-432). It is the only way that this reader inflates.
    /// </summary>
    /// <param name="compressed">The ZLIB data.</param>
    /// <param name="declaredSize">The uncompressed size that the file declares, or a negative value when it declares none.</param>
    /// <param name="location">Where the payload is.</param>
    /// <param name="output">The inflated bytes when the result is <see cref="ZlibInflateStatus.Ok"/>; empty otherwise.</param>
    /// <returns>How the inflation ended; PS2210 was reported for a status other than <see cref="ZlibInflateStatus.Ok"/>.</returns>
    /// <exception cref="ResourceLimitExceededException">A size or ratio limit is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal ZlibInflateStatus TryInflate(ReadOnlySequence<byte> compressed, long declaredSize, DiagnosticLocation? location, out byte[] output)
    {
        return BoundedZlib.TryInflate(compressed, declaredSize, Limits, _scope.Diagnostics, location, _scope.Cancellation, out output, _scope.Budget);
    }

    /// <summary>
    /// Opens a ZIP package that a round-trip record or a <c>metroBlob</c> holds, with the OPC reader of the packaging layer: the entry count,
    /// total size and ratio limits of the operation apply (FR-PPT-433). The package and its stream belong to the operation scope.
    /// </summary>
    /// <param name="payload">The bytes of the ZIP package.</param>
    /// <returns>The package; the scope disposes it.</returns>
    /// <exception cref="ResourceLimitExceededException">A limit of the OPC reader is exceeded (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The payload is not a readable ZIP package.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal OpcPackage OpenZipPayload(ReadOnlyMemory<byte> payload)
    {
        return OpenZipPayload(payload, _scope);
    }

    /// <summary>The same as <see cref="OpenZipPayload(ReadOnlyMemory{byte})"/>, for a caller that has no reader.</summary>
    /// <param name="payload">The bytes of the ZIP package.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The package; the scope disposes it.</returns>
    internal static OpcPackage OpenZipPayload(ReadOnlyMemory<byte> payload, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        MemoryStream stream = MemoryMarshal.TryGetArray(payload, out ArraySegment<byte> segment) && segment.Array is not null
            ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(payload.ToArray(), writable: false);
        _ = scope.Register(stream);
        return scope.Register(OpcPackage.Open(stream, PackageReadOptions.Default, scope));
    }

    // FR-PPT-437: damage that the compound-file layer finds while the file is opened is a CorruptDocumentException of the PPT reader.
    private static CompoundFile OpenCompoundFile(Stream source, OperationScope scope)
    {
        try
        {
            return CompoundFile.Open(source, scope);
        }
        catch (Exception exception) when (PptErrors.IsCompoundFileDamage(exception))
        {
            PptErrors.ThrowCompoundFile(scope.Diagnostics, exception, PptErrors.RootEntryName);
            throw;
        }
    }

    // Reads a whole stream of the compound file. The buffer grows with the bytes that the sector chain delivers, never with the size that the
    // directory states (FR-PPT-431), and a failure of the layer names the stream (FR-PPT-437).
    private static ReadOnlyMemory<byte> ReadStream(CfbStreamEntry entry, string name, OperationScope scope)
    {
        try
        {
            using Stream input = entry.OpenRead();
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            if (!buffer.TryGetBuffer(out ArraySegment<byte> segment))
            {
                return buffer.ToArray();
            }

            return new ReadOnlyMemory<byte>(segment.Array!, segment.Offset, segment.Count);
        }
        catch (Exception exception) when (PptErrors.IsCompoundFileDamage(exception))
        {
            PptErrors.ThrowCompoundFile(scope.Diagnostics, exception, name);
            throw;
        }
    }
}
