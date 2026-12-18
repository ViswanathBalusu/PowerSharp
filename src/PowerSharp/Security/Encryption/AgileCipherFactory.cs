// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The algorithm support matrix of agile encryption: which <c>cipherAlgorithm</c>, <c>cipherChaining</c> and <c>hashAlgorithm</c> values are decrypted and
/// produced, and the one place that turns them into .NET primitives (spec 32 section 4.2, FR-SEC-021, FR-SEC-031; [MS-OFFCRYPTO] 2.3.4.11).
/// </summary>
/// <remarks>
/// <para>
/// The matrix is AES with 128-, 192- and 256-bit keys, 3DES (192-bit keys) and 3DES_112 (128-bit keys, the two-key form of RFC 1851); chaining CBC and CFB; hash
/// SHA-1, SHA-256, SHA-384 and SHA-512. CFB is the cipher feedback mode with an 8-bit window, which [MS-OFFCRYPTO] 2.3.4.11 fixes for
/// <c>ChainingModeCFB</c>, so <see cref="SymmetricAlgorithm.DecryptCfb(ReadOnlySpan{byte}, ReadOnlySpan{byte}, Span{byte}, PaddingMode, int)"/> is called with a feedback
/// size of 8 bits. Everything else the reader recognizes (RC2, DES, MD5, RIPEMD, WHIRLPOOL, ...) or does not recognize is refused with PS3207 by
/// <see cref="RequireSupported(AgileCipherParameters, OperationScope)"/>, before any key is derived. The data is never padded by the cipher: the callers pass whole blocks (CBC) or any length (CFB).
/// </para>
/// <para>
/// Only <c>System.Security.Cryptography</c> primitives are used, which are NativeAOT and trimming safe. 3DES is read for files that Office wrote and written
/// only when a caller asks for it; the SHA-1 and 3DES analyzer warnings are suppressed on those lines for that reason.
/// </para>
/// </remarks>
internal static class AgileCipherFactory
{
    private const string EncryptionInfoPartName = "EncryptionInfo";
    private const int AesBlockBytes = 16;
    private const int TripleDesBlockBytes = 8;
    private const int TripleDesSingleKeyBytes = 8;
    private const int TripleDesKeyBytes = 3 * TripleDesSingleKeyBytes;

    /// <summary>The feedback size in bits of <c>ChainingModeCFB</c> ([MS-OFFCRYPTO] 2.3.4.11: cipher feedback with an 8-bit window).</summary>
    internal const int CfbFeedbackBits = 8;

    /// <summary>Gets whether the matrix has the cipher.</summary>
    /// <param name="cipher">The cipher.</param>
    /// <returns><see langword="true"/> for AES, 3DES and 3DES_112.</returns>
    internal static bool IsSupported(EncryptionCipherAlgorithm cipher)
    {
        return cipher is EncryptionCipherAlgorithm.Aes or EncryptionCipherAlgorithm.TripleDes or EncryptionCipherAlgorithm.TripleDes112;
    }

    /// <summary>Gets whether the matrix has the chaining mode.</summary>
    /// <param name="chaining">The chaining mode.</param>
    /// <returns><see langword="true"/> for CBC and CFB.</returns>
    internal static bool IsSupported(EncryptionCipherChaining chaining)
    {
        return chaining is EncryptionCipherChaining.Cbc or EncryptionCipherChaining.Cfb;
    }

    /// <summary>Gets whether the matrix has the hash.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns><see langword="true"/> for SHA-1, SHA-256, SHA-384 and SHA-512.</returns>
    internal static bool IsSupported(EncryptionHashAlgorithm hash)
    {
        return hash is EncryptionHashAlgorithm.Sha1 or EncryptionHashAlgorithm.Sha256 or EncryptionHashAlgorithm.Sha384 or EncryptionHashAlgorithm.Sha512;
    }

    /// <summary>
    /// Checks that the cipher, the chaining and the hash of the parameters are in the matrix, and that the block size and the key size fit the cipher.
    /// </summary>
    /// <param name="parameters">The parameters of <c>keyData</c> or of the password key encryptor.</param>
    /// <param name="scope">The operation scope, which reports the rejection.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher, the chaining or the hash is not in the matrix (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The block size or the key size does not fit the cipher (PS3208).</exception>
    internal static void RequireSupported(AgileCipherParameters parameters, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(scope);
        if (!IsSupported(parameters.Cipher))
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The cipher of the key encryptor is not AES or 3DES.", structural: false);
        }

        if (!IsSupported(parameters.Chaining))
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The chaining of the key encryptor is not CBC or CFB.", structural: false);
        }

        RequireSupported(parameters.Hash, scope);
        if (parameters.BlockSize != BlockBytes(parameters.Cipher) || !IsKeySizeValid(parameters.Cipher, parameters.KeyBits))
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The keyData parameters do not fit the cipher.", structural: true);
        }
    }

    /// <summary>Checks that the hash is in the matrix.</summary>
    /// <param name="hash">The hash.</param>
    /// <param name="scope">The operation scope, which reports the rejection.</param>
    /// <exception cref="UnsupportedFormatException">The hash is not SHA-1, SHA-256, SHA-384 or SHA-512 (PS3207).</exception>
    internal static void RequireSupported(EncryptionHashAlgorithm hash, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!IsSupported(hash))
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The hash of the key encryptor is not SHA-1, SHA-256, SHA-384 or SHA-512.", structural: false);
        }
    }

    /// <summary>
    /// Reports the key encryptors of a descriptor that are neither the password encryptor nor a certificate one as ignored (PS3210, FR-SEC-031). They are not
    /// decrypted with and are not written back; one diagnostic is reported for the descriptor, however many there are.
    /// </summary>
    /// <param name="info">The agile descriptor.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReportIgnoredKeyEncryptors(AgileEncryptionInfo info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        if (info.IgnoredKeyEncryptorCount > 0)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.UnknownKeyEncryptorIgnored, new DiagnosticLocation(PartName: EncryptionInfoPartName));
        }
    }

    /// <summary>Creates the block cipher of the parameters with a key, after <see cref="RequireSupported(AgileCipherParameters, OperationScope)"/>.</summary>
    /// <param name="parameters">The parameters: the cipher, the chaining and the key size.</param>
    /// <param name="key">The key, of <c>keyBits</c> / 8 bytes; it is copied by the primitive and stays the caller's, who clears it.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The cipher, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not as long as the key size of <paramref name="parameters"/>.</exception>
    /// <exception cref="UnsupportedFormatException">An algorithm is not in the matrix (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">A size does not fit the cipher, or the key is a weak 3DES key (PS3208).</exception>
    internal static AgileBlockCipher Create(AgileCipherParameters parameters, ReadOnlySpan<byte> key, OperationScope scope)
    {
        RequireSupported(parameters, scope);
        if (key.Length != parameters.KeyBits / 8)
        {
            throw new ArgumentException("The key must be as long as the key size of the parameters.", nameof(key));
        }

        SymmetricAlgorithm algorithm = parameters.Cipher == EncryptionCipherAlgorithm.Aes ? Aes.Create() : CreateTripleDes();
        Span<byte> expanded = stackalloc byte[TripleDesKeyBytes];
        try
        {
            if (parameters.Cipher == EncryptionCipherAlgorithm.TripleDes112)
            {
                // The two-key form is K1, K2 and K1 again (RFC 1851); the key is expanded here because the Windows provider refuses a 16-byte key.
                key.CopyTo(expanded);
                key[..TripleDesSingleKeyBytes].CopyTo(expanded[(2 * TripleDesSingleKeyBytes)..]);
                algorithm.SetKey(expanded);
            }
            else
            {
                algorithm.SetKey(key);
            }
        }
        catch (CryptographicException)
        {
            // Only 3DES refuses a key: a weak one, which a derived key is not in practice, so the file is taken to be damaged.
            algorithm.Dispose();
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The key is not a valid key of the cipher.", structural: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expanded);
        }

        return new AgileBlockCipher(algorithm, parameters.Chaining, BlockBytes(parameters.Cipher));
    }

    /// <summary>Gets the block size of a cipher of the matrix in bytes.</summary>
    /// <param name="cipher">AES, 3DES or 3DES_112.</param>
    /// <returns>16 for AES, else 8.</returns>
    /// <exception cref="ArgumentException">The cipher is not in the matrix.</exception>
    internal static int BlockBytes(EncryptionCipherAlgorithm cipher)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => AesBlockBytes,
            EncryptionCipherAlgorithm.TripleDes or EncryptionCipherAlgorithm.TripleDes112 => TripleDesBlockBytes,
            _ => throw new ArgumentException("The cipher is not supported.", nameof(cipher)),
        };
    }

    /// <summary>Gets the name of a hash of the matrix, for <see cref="IncrementalHash"/> and HMAC.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentException">The hash is not in the matrix.</exception>
    internal static HashAlgorithmName NameOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => HashAlgorithmName.SHA1,
            EncryptionHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
            EncryptionHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
            EncryptionHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
    }

    /// <summary>Hashes data with a hash of the matrix.</summary>
    /// <param name="hash">The hash.</param>
    /// <param name="data">The data.</param>
    /// <param name="destination">Receives the hash; at least as long as it (64 bytes hold every hash of the matrix).</param>
    /// <returns>The size of the hash in bytes.</returns>
    /// <exception cref="ArgumentException">The hash is not in the matrix, or <paramref name="destination"/> is too short.</exception>
#pragma warning disable CA5350 // [MS-OFFCRYPTO] agile encryption allows SHA-1; it is read-only support for files that Office wrote.
    internal static int HashData(EncryptionHashAlgorithm hash, ReadOnlySpan<byte> data, Span<byte> destination)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => SHA1.HashData(data, destination),
            EncryptionHashAlgorithm.Sha256 => SHA256.HashData(data, destination),
            EncryptionHashAlgorithm.Sha384 => SHA384.HashData(data, destination),
            EncryptionHashAlgorithm.Sha512 => SHA512.HashData(data, destination),
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
    }
#pragma warning restore CA5350

    private static bool IsKeySizeValid(EncryptionCipherAlgorithm cipher, int keyBits)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => keyBits is 128 or 192 or 256,
            EncryptionCipherAlgorithm.TripleDes => keyBits == 192,
            EncryptionCipherAlgorithm.TripleDes112 => keyBits == 128,
            _ => false,
        };
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.4.11 defines 3DES and 3DES_112 for agile encryption; Office wrote such files.
    private static TripleDES CreateTripleDes()
    {
        return TripleDES.Create();
    }
#pragma warning restore CA5350
}

/// <summary>
/// A block cipher of the matrix of <see cref="AgileCipherFactory"/> with its key and chaining: it encrypts and decrypts whole blocks (CBC) or any length (CFB) with
/// a vector that the caller derives, without padding. It is not thread-safe.
/// </summary>
internal sealed class AgileBlockCipher : IDisposable
{
    private readonly SymmetricAlgorithm _algorithm;
    private readonly EncryptionCipherChaining _chaining;

    internal AgileBlockCipher(SymmetricAlgorithm algorithm, EncryptionCipherChaining chaining, int blockBytes)
    {
        _algorithm = algorithm;
        _chaining = chaining;
        BlockBytes = blockBytes;
    }

    /// <summary>Gets the block size in bytes, which is also the size of the initialization vector.</summary>
    internal int BlockBytes { get; }

    /// <summary>Decrypts into a destination that is as long as the ciphertext; the ranges may be the same memory.</summary>
    /// <param name="iv">The initialization vector, <see cref="BlockBytes"/> long.</param>
    /// <param name="ciphertext">The ciphertext; a multiple of <see cref="BlockBytes"/> for CBC.</param>
    /// <param name="destination">Receives the plaintext.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The vector or a length does not fit.</exception>
    internal int Decrypt(ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext, Span<byte> destination)
    {
        CheckInput(iv, ciphertext.Length);
        return _chaining == EncryptionCipherChaining.Cbc
            ? _algorithm.DecryptCbc(ciphertext, iv, destination, PaddingMode.None)
            : _algorithm.DecryptCfb(ciphertext, iv, destination, PaddingMode.None, AgileCipherFactory.CfbFeedbackBits);
    }

    /// <summary>Decrypts into a new array.</summary>
    /// <param name="iv">The initialization vector, <see cref="BlockBytes"/> long.</param>
    /// <param name="ciphertext">The ciphertext; a multiple of <see cref="BlockBytes"/> for CBC.</param>
    /// <returns>The plaintext, which the caller clears when it is secret.</returns>
    /// <exception cref="ArgumentException">The vector or a length does not fit.</exception>
    internal byte[] Decrypt(ReadOnlySpan<byte> iv, ReadOnlySpan<byte> ciphertext)
    {
        byte[] plaintext = new byte[ciphertext.Length];
        _ = Decrypt(iv, ciphertext, plaintext);
        return plaintext;
    }

    /// <summary>Encrypts into a destination that is as long as the plaintext; the ranges may be the same memory.</summary>
    /// <param name="iv">The initialization vector, <see cref="BlockBytes"/> long.</param>
    /// <param name="plaintext">The plaintext; a multiple of <see cref="BlockBytes"/> for CBC.</param>
    /// <param name="destination">Receives the ciphertext.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The vector or a length does not fit.</exception>
    internal int Encrypt(ReadOnlySpan<byte> iv, ReadOnlySpan<byte> plaintext, Span<byte> destination)
    {
        CheckInput(iv, plaintext.Length);
        return _chaining == EncryptionCipherChaining.Cbc
            ? _algorithm.EncryptCbc(plaintext, iv, destination, PaddingMode.None)
            : _algorithm.EncryptCfb(plaintext, iv, destination, PaddingMode.None, AgileCipherFactory.CfbFeedbackBits);
    }

    /// <summary>Encrypts into a new array.</summary>
    /// <param name="iv">The initialization vector, <see cref="BlockBytes"/> long.</param>
    /// <param name="plaintext">The plaintext; a multiple of <see cref="BlockBytes"/> for CBC.</param>
    /// <returns>The ciphertext.</returns>
    /// <exception cref="ArgumentException">The vector or a length does not fit.</exception>
    internal byte[] Encrypt(ReadOnlySpan<byte> iv, ReadOnlySpan<byte> plaintext)
    {
        byte[] ciphertext = new byte[plaintext.Length];
        _ = Encrypt(iv, plaintext, ciphertext);
        return ciphertext;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _algorithm.Dispose();
    }

    private void CheckInput(ReadOnlySpan<byte> iv, int length)
    {
        if (iv.Length != BlockBytes)
        {
            throw new ArgumentException("The initialization vector must be as long as a block.", nameof(iv));
        }

        if (_chaining == EncryptionCipherChaining.Cbc && length % BlockBytes != 0)
        {
            throw new ArgumentException("CBC data must be a whole number of blocks.");
        }
    }
}
