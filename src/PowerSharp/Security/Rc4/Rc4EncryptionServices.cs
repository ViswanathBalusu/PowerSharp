// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Security.Rc4;

/// <summary>
/// The decryptor services of RC4 CryptoAPI encrypted PPT files (spec 32 section 4.5, story S32.02): the verifier of the password of the
/// <c>CryptSession10Container</c>, which <see cref="EncryptionServices.BuiltIn"/> lists so that <c>SecurityInspector.CheckPassword</c> reaches it (T32.02.03).
/// </summary>
/// <remarks>
/// <see cref="Describe"/> answers <see langword="null"/>: the inspector describes RC4 with PowerPoint's default key size until a later task reads the session
/// for <c>Inspect</c>. <see cref="OpenVerifier"/> opens the compound file, reads the <c>Current User</c> and <c>PowerPoint Document</c> streams, builds the
/// persist directory of the newest user edit like the PPT reader does, reads the session persist object named by <c>encryptSessionPersistIdRef</c> (the only
/// persist object that is not encrypted) and returns the verifier of its header. No other persist object is read or decrypted (FR-SEC-004).
/// </remarks>
internal sealed class Rc4EncryptionServices : IEncryptionServices
{
    /// <inheritdoc/>
    public EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        return null;
    }

    /// <inheritdoc/>
    /// <exception cref="UnsupportedFormatException">The algorithm of the session is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The compound file, the persist directory or the session is damaged (PS3208 and the PPT codes).</exception>
    public IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (container.Scheme != EncryptedContainerScheme.Rc4CryptoApi)
        {
            return null;
        }

        long start = source.Position;
        try
        {
            source.Position = 0;
            DiagnosticsReporter reporter = scope.Diagnostics;
            using CompoundFile file = OpenCompoundFile(source, scope);
            var streams = PptStreamSet.Open(file, container.Format ?? DocumentFormat.Ppt, reporter);
            ReadOnlyMemory<byte> document = ReadStream(streams.PowerPointDocument, PptStreamSet.PowerPointDocumentName, scope);
            CurrentUserAtom? currentUser = null;
            if (streams.CurrentUser is { } currentUserEntry)
            {
                ReadOnlyMemory<byte> bytes = ReadStream(currentUserEntry, PptStreamSet.CurrentUserName, scope);
                _ = CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), reporter, out currentUser, out _);
            }

            var limits = PptLimits.From(scope.Limits);
            limits.Validate();
            CancellationCheckpoint checkpoint = scope.CreateCheckpoint(RecordReader.CancellationInterval);
            var sequence = new ReadOnlySequence<byte>(document);
            PersistDirectory directory = UserEditRecovery.Open(sequence, currentUser, new PptLoadOptions().RecoverMissingCurrentUser, reporter, limits, scope.Cancellation);
            var records = new RecordReader(sequence, reporter, PptStreamSet.PowerPointDocumentName, limits, checkpoint);
            var store = new PersistObjectStore(records, directory, reporter, decryptor: null, limits, checkpoint);

            uint sessionId = directory.CurrentEdit.EncryptSessionPersistIdRef ?? 0;
            PersistObject session = default;
            if (sessionId == 0 || store.TryGet(sessionId, PersistObjectRecordKind.CryptSession, out session) != PersistLookupStatus.Found)
            {
                PptErrors.ThrowCorrupt(
                    reporter,
                    DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
                    "The presentation is encrypted but names no usable encryption session.",
                    PptStreamSet.PowerPointDocumentName,
                    null,
                    "CryptSession10Container");
            }

            CryptSessionInfo info = CryptSessionReader.Read(session.Reader.Body(session.Record), reporter);
            return new Rc4PasswordVerifier(info, scope);
        }
        finally
        {
            source.Position = start;
        }
    }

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

    // The buffer grows with the bytes that the sector chain delivers, never with the size that the directory states (FR-PPT-431).
    private static ReadOnlyMemory<byte> ReadStream(CfbStreamEntry entry, string name, OperationScope scope)
    {
        try
        {
            using Stream input = entry.OpenRead();
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (Exception exception) when (PptErrors.IsCompoundFileDamage(exception))
        {
            PptErrors.ThrowCompoundFile(scope.Diagnostics, exception, name);
            throw;
        }
    }
}
