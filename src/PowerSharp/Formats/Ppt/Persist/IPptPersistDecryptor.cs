// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Security;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// The encryption session of an encrypted PPT file as <see cref="PersistObjectStore"/> hands it to an <see cref="IPptPersistDecryptor"/>:
/// the <c>CryptSession10Container</c> persist object, which is the only persist object of the file that is not encrypted (FR-PPT-027).
/// </summary>
/// <param name="PersistId">The persist identifier of the session: <c>encryptSessionPersistIdRef</c> of the newest user edit.</param>
/// <param name="Offset">The offset of the record header of the session in the <c>PowerPoint Document</c> stream.</param>
/// <param name="Body">
/// The body of the <c>CryptSession10Container</c> record, as the file has it: <c>EncryptionVersionInfo</c>, the flags, the header size, the
/// <c>EncryptionHeader</c> and the <c>EncryptionVerifier</c> of [MS-OFFCRYPTO] 2.3.5.1. At least the 8 bytes of version and flags are there;
/// the decryptor validates the rest (PS3208, FR-SEC-070).
/// </param>
/// <param name="Scheme">
/// What <see cref="EncryptedContainerDetector.ClassifyCryptSession"/> made of the version and flags: always a supported
/// <see cref="EncryptedContainerScheme.Rc4CryptoApi"/> here, because the store rejects every other scheme before it reaches the decryptor.
/// </param>
internal readonly record struct PptEncryptionSession(uint PersistId, long Offset, ReadOnlySequence<byte> Body, EncryptedContainerInfo Scheme);

/// <summary>
/// The seam between the PPT reader (chapter 22) and the RC4 CryptoAPI decryptor of chapter 32 (story S32.02): it opens the encryption
/// session of an encrypted PPT file and decrypts its persist objects one at a time, on access (FR-PPT-027, FR-SEC-074).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PersistObjectStore"/> drives the calls and guarantees their order: <see cref="OpenSession"/> is called exactly once, first,
/// before the store reads or classifies any other persist object, and <see cref="DecryptPersistObject"/> is called only after
/// <see cref="OpenSession"/> returned. The <c>UserEditAtom</c> and <c>PersistDirectoryAtom</c> records are plaintext and never reach the
/// decryptor; neither does the session object itself.
/// </para>
/// <para>
/// The decryptor owns everything about the password: it is created with the load options and the operation scope and finds the password
/// with <see cref="PasswordResolution.Unlock"/> inside <see cref="OpenSession"/>, so a wrong password is found from the verifier before any
/// persist object is decrypted (FR-SEC-004). The creator of the decryptor also owns it and disposes whatever key material it holds after
/// the load; the store never disposes it. An implementation is used by one load at a time and need not be thread-safe.
/// </para>
/// </remarks>
internal interface IPptPersistDecryptor
{
    /// <summary>Opens the encryption session: validates it, finds the password and verifies it against the verifier of the session.</summary>
    /// <param name="session">The session persist object, which is not encrypted.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.EncryptedDocumentException">No password was given (FR-PPT-027).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.InvalidPasswordException">A password was given and rejected.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The session container is damaged (PS3208).</exception>
    void OpenSession(in PptEncryptionSession session);

    /// <summary>Decrypts one persist object, from its first byte, with the key of its persist identifier (FR-SEC-074).</summary>
    /// <param name="persistId">The persist identifier of the object, which is the block number of its key.</param>
    /// <param name="encrypted">
    /// The <c>PowerPoint Document</c> stream from the first byte of the encrypted object to the end of the stream. The length of the object is
    /// in its record header, which is encrypted too, so the decryptor decrypts the header first and takes the length from it.
    /// </param>
    /// <returns>
    /// The plaintext of the one record that starts the object: its 8-byte header and as many body bytes as the header states and the stream
    /// holds, never more than <paramref name="encrypted"/> has. A header that states more than the stream holds gives the bytes that exist,
    /// and the record reader clamps and reports it (PS2204). The decryptor does not parse the record.
    /// </returns>
    ReadOnlyMemory<byte> DecryptPersistObject(uint persistId, ReadOnlySequence<byte> encrypted);
}
