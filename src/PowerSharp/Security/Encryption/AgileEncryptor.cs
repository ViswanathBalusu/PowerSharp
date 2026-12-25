// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The algorithms and the spin count with which <see cref="AgileEncryptor"/> encrypts a package (spec 32 section 4.4, FR-SEC-051). <c>keyData</c> and the
/// password key encryptor use the same values; the salts are always 16 bytes.
/// </summary>
/// <param name="Cipher">The cipher: AES, 3DES or 3DES_112 (<see cref="AgileCipherFactory"/>).</param>
/// <param name="Chaining">The chaining: CBC or CFB.</param>
/// <param name="Hash">The hash: SHA-1, SHA-256, SHA-384 or SHA-512.</param>
/// <param name="KeyBits">The key size in bits: 128, 192 or 256 for AES, 192 for 3DES, 128 for 3DES_112.</param>
/// <param name="SpinCount">The number of hash iterations of the password key derivation, at least 0.</param>
internal sealed record AgileEncryptionParameters(
    EncryptionCipherAlgorithm Cipher,
    EncryptionCipherChaining Chaining,
    EncryptionHashAlgorithm Hash,
    int KeyBits,
    int SpinCount)
{
    /// <summary>The size of the salts of <c>keyData</c> and of the password key encryptor, and of the verifier input, in bytes (FR-SEC-051).</summary>
    internal const int SaltSize = 16;

    /// <summary>Gets the parameters of the public settings: AES with CBC chaining and the hash, key size and spin count of the settings (FR-SEC-051).</summary>
    /// <param name="settings">The settings; validated.</param>
    /// <returns>The parameters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    internal static AgileEncryptionParameters FromSettings(EncryptionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EncryptionHashAlgorithm hash = settings.Hash.Name switch
        {
            "SHA1" => EncryptionHashAlgorithm.Sha1,
            "SHA256" => EncryptionHashAlgorithm.Sha256,
            "SHA384" => EncryptionHashAlgorithm.Sha384,
            _ => EncryptionHashAlgorithm.Sha512,
        };
        return new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, hash, settings.KeyBits, settings.SpinCount);
    }
}

/// <summary>
/// Encrypts an OOXML package with agile encryption: it draws the salts and keys, builds the password key encryptor, encrypts the package stream and computes its
/// data integrity, and writes the <c>EncryptionInfo</c> stream as Office lays it out (spec 32 sections 4.4, 5 and 6.1, FR-SEC-051, FR-SEC-052, FR-SEC-053,
/// FR-SEC-055, FR-SEC-057, SR-SEC-001, SR-SEC-002; [MS-OFFCRYPTO] 2.3.4.10 to 2.3.4.15). It is the inverse of <see cref="AgileKeyDerivation"/>,
/// <see cref="EncryptedPackageReader"/> and <see cref="DataIntegrityVerifier"/>, and uses the same primitives (<see cref="AgileCipherFactory"/>).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> takes every random value from the <see cref="IRandomSource"/> it is given, in this order: the <c>keyData</c> salt (16 bytes), the salt of
/// the password key encryptor (16), the verifier input (16), the key of the package (<c>keyBits</c> / 8) and the HMAC key (<c>hashSize</c>). Nothing else is
/// random, so the deterministic source of the tests gives byte-identical output (FR-SEC-057). The password is hashed with the encryptor salt and iterated
/// <c>spinCount</c> times (<see cref="AgileKeyDerivation.DeriveIteratedHash"/>); the verifier input, its hash and the package key are each encrypted with the key
/// of their block key and the encryptor salt as the vector, padded with zeros to a whole number of blocks ([MS-OFFCRYPTO] 2.3.4.13).
/// </para>
/// <para>
/// The <c>EncryptedPackage</c> stream (<see cref="CreatePackageSource"/>) is the 8-byte little-endian plaintext length followed by the package in segments of 4,096
/// bytes, segment <c>i</c> encrypted with the package key and the vector H(<c>keyData</c> salt ‖ <c>i</c> as 32-bit little-endian) cut to the block size, the last
/// segment padded with zeros to the block size (FR-SEC-052). It is produced on demand from the plaintext blob, up to 64 segments at a time, whenever it is read: nothing but
/// two buffers of 256 KB is held, whatever the size of the package (FR-SEC-055). The segments do not depend on each other, so they are encrypted on up to four threads where the
/// platform has them. Because the HMAC over the whole stream goes into <c>EncryptionInfo</c>, which the
/// compound file stores before the package, the stream is read twice: once by <see cref="ComputeDataIntegrity"/> and once by the compound-file writer. Encryption
/// is deterministic once the keys are drawn, and a blob is immutable, so both reads see the same bytes. The HMAC key is a random value of the hash size, as Office
/// writes it and as <see cref="DataIntegrityVerifier"/> reads it (the specification's text says the salt size); key and value are encrypted with the package
/// key and the vectors of their block keys (FR-SEC-053).
/// </para>
/// <para>
/// Every buffer that holds the password, a hash derived from it, a key or a verifier is cleared when it is no longer needed; the package key and the HMAC key are
/// cleared by <see cref="Dispose"/>, after which the package source cannot be read (FR-SEC-232). An instance is used by one save; the package source may be read by
/// several streams, each with its own cipher.
/// </para>
/// </remarks>
internal sealed class AgileEncryptor : IDisposable
{
    /// <summary>The namespace of the agile descriptor (SR-SEC-002).</summary>
    internal const string EncryptionNamespace = "http://schemas.microsoft.com/office/2006/encryption";

    /// <summary>The namespace and key-encryptor URI of the password key encryptor (SR-SEC-002).</summary>
    internal const string PasswordKeyEncryptorNamespace = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";

    /// <summary>The namespace of the certificate key encryptor, which Office declares on the root as <c>c</c>.</summary>
    internal const string CertificateKeyEncryptorNamespace = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";

    /// <summary>The XML declaration and the line break that start the descriptor (SR-SEC-001).</summary>
    internal const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const ushort AgileVersion = 4;
    private const uint AgileReserved = 0x40;
    private const int VersionHeaderBytes = 8;
    private const int MaxLanes = 4;
    private const int LaneBytes = EncryptedPackageReader.ProgressGroupBytes;

    [SensitiveBuffer]
    private readonly byte[] _packageKey;
    [SensitiveBuffer]
    private readonly byte[] _hmacKey;
    private readonly List<AgileCertificateKeyEncryptor> _certificateEncryptors = [];
    private bool _disposed;

    private AgileEncryptor(AgileCipherParameters keyData, AgilePasswordKeyEncryptor passwordKeyEncryptor, byte[] packageKey, byte[] hmacKey)
    {
        KeyData = keyData;
        PasswordKeyEncryptor = passwordKeyEncryptor;
        _packageKey = packageKey;
        _hmacKey = hmacKey;
    }

    /// <summary>Gets the <c>keyData</c> parameters: the algorithms and the random salt of the package encryption.</summary>
    internal AgileCipherParameters KeyData { get; }

    /// <summary>Gets the password key encryptor: its parameters, spin count and encrypted verifier and key.</summary>
    internal AgilePasswordKeyEncryptor PasswordKeyEncryptor { get; }

    /// <summary>Draws the salts and keys and builds the password key encryptor of a password.</summary>
    /// <param name="parameters">The algorithms and the spin count.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005). It is not kept.</param>
    /// <param name="random">The source of every random value.</param>
    /// <param name="scope">The operation scope: limits (the spin count), diagnostics and cancellation.</param>
    /// <returns>The encryptor, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The spin count is negative.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher, the chaining or the hash is not in the matrix of <see cref="AgileCipherFactory"/> (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The key size does not fit the cipher (PS3208).</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above <c>MaxEncryptionSpinCount</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static AgileEncryptor Create(AgileEncryptionParameters parameters, ReadOnlySpan<char> password, IRandomSource random, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegative(parameters.SpinCount);
        AgileCipherFactory.RequireSupported(parameters.Hash, scope);
        int hashSize = EncryptionInfoReader.HashOutputSize(parameters.Hash) ?? AgileKeyDerivation.MaxHashBytes;
        int blockSize = EncryptionInfoReader.CipherBlockSize(parameters.Cipher) ?? 0;

        byte[] keySalt = RandomSource.GetBytes(random, AgileEncryptionParameters.SaltSize);
        byte[] encryptorSalt = RandomSource.GetBytes(random, AgileEncryptionParameters.SaltSize);
        var keyData = new AgileCipherParameters(
            AgileEncryptionParameters.SaltSize, blockSize, parameters.KeyBits, hashSize, parameters.Cipher, parameters.Chaining, parameters.Hash, [.. keySalt]);
        AgileCipherParameters encryptorParameters = keyData with { Salt = [.. encryptorSalt] };
        AgileCipherFactory.RequireSupported(keyData, scope);

        int keyBytes = parameters.KeyBits / 8;
        byte[] verifierInput = RandomSource.GetBytes(random, AgileEncryptionParameters.SaltSize);
        byte[]? packageKey = null;
        byte[]? hmacKey = null;
        byte[]? iteratedHash = null;
        byte[]? iv = null;
        Span<byte> verifierHash = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        try
        {
            packageKey = RandomSource.GetBytes(random, keyBytes);
            hmacKey = RandomSource.GetBytes(random, hashSize);

            // The encrypted values are not known yet; the derivation reads only the salt, the hash and the spin count.
            var draft = new AgilePasswordKeyEncryptor((uint)parameters.SpinCount, encryptorParameters, [], [], []);
            iteratedHash = AgileKeyDerivation.DeriveIteratedHash(draft, password, scope);
            iv = AgileKeyDerivation.Fit(encryptorSalt, blockSize);
            int written = AgileCipherFactory.HashData(parameters.Hash, verifierInput, verifierHash);
            byte[] encryptedInput = EncryptWithPasswordKey(iteratedHash, AgileKeyDerivation.VerifierHashInputBlockKey, encryptorParameters, iv, verifierInput, scope);
            byte[] encryptedHash = EncryptWithPasswordKey(iteratedHash, AgileKeyDerivation.VerifierHashValueBlockKey, encryptorParameters, iv, verifierHash[..written], scope);
            byte[] encryptedKey = EncryptWithPasswordKey(iteratedHash, AgileKeyDerivation.KeyValueBlockKey, encryptorParameters, iv, packageKey, scope);
            var encryptor = new AgilePasswordKeyEncryptor((uint)parameters.SpinCount, encryptorParameters, [.. encryptedInput], [.. encryptedHash], [.. encryptedKey]);
            var result = new AgileEncryptor(keyData, encryptor, packageKey, hmacKey);
            packageKey = null;
            hmacKey = null;
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(verifierInput);
            CryptographicOperations.ZeroMemory(verifierHash);
            Clear(iteratedHash);
            Clear(iv);
            Clear(packageKey);
            Clear(hmacKey);
        }
    }

    /// <summary>
    /// Gets the content of the <c>EncryptedPackage</c> stream of a plaintext package: a source that encrypts the package segment by segment whenever it is read
    /// (FR-SEC-052, FR-SEC-055). It reads the plaintext source and needs this encryptor until it is no longer read.
    /// </summary>
    /// <param name="plaintext">The plaintext package; it must not change while the source is used.</param>
    /// <param name="scope">The operation scope: diagnostics (PS0553 when the plaintext changed its length) and cancellation.</param>
    /// <returns>The source; its length is 8 plus the plaintext length rounded up to the block size.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor was disposed.</exception>
    /// <exception cref="ArgumentException">The plaintext has more segments than a 32-bit segment number counts.</exception>
    internal IBlobSource CreatePackageSource(IBlobSource plaintext, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new EncryptedPackageSource(this, plaintext, scope);
    }

    /// <summary>
    /// Computes the data integrity of the <c>EncryptedPackage</c> stream: the HMAC of every byte of it with the HMAC key, then the HMAC key and the HMAC each encrypted
    /// with the package key and the vector of their block key (FR-SEC-053, [MS-OFFCRYPTO] 2.3.4.14).
    /// </summary>
    /// <param name="encryptedPackage">The content of the stream, as <see cref="CreatePackageSource"/> made it; it is read once, to its end.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The <c>dataIntegrity</c> values.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor was disposed.</exception>
    /// <exception cref="CorruptDocumentException">The plaintext changed its length while it was read (PS0553).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal AgileDataIntegrity ComputeDataIntegrity(IBlobSource encryptedPackage, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(encryptedPackage);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Span<byte> mac = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        byte[] buffer = new byte[EncryptedPackageReader.SegmentSize];
        try
        {
            int written;
            using (var hmac = IncrementalHash.CreateHMAC(AgileCipherFactory.NameOf(KeyData.Hash), _hmacKey))
            using (Stream stream = encryptedPackage.OpenRead())
            {
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    hmac.AppendData(buffer.AsSpan(0, read));
                }

                written = hmac.GetHashAndReset(mac);
            }

            byte[] encryptedKey = EncryptWithPackageKey(DataIntegrityVerifier.HmacKeyBlockKey, _hmacKey, scope);
            byte[] encryptedValue = EncryptWithPackageKey(DataIntegrityVerifier.HmacValueBlockKey, mac[..written], scope);
            return new AgileDataIntegrity([.. encryptedKey], [.. encryptedValue]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(mac);
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    /// <summary>Adds a certificate key encryptor, so that the holder of the private key of the certificate opens the package too (FR-SEC-030).</summary>
    /// <param name="certificate">An RSA certificate; only its public key is used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The certificate cannot be used, or there are too many.</exception>
    /// <exception cref="ObjectDisposedException">The encryptor was disposed.</exception>
    internal void AddCertificateKeyEncryptor(X509Certificate2 certificate)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_certificateEncryptors.Count >= SecurityLimits.MaxCertificateKeyEncryptors)
        {
            throw new ArgumentException("A package has too many certificate key encryptors.", nameof(certificate));
        }

        _certificateEncryptors.Add(CertificateKeyEncryptor.Create(certificate, _packageKey, KeyData.Hash));
    }

    /// <summary>Gets the descriptor of the encrypted package: <c>keyData</c>, the data integrity and the password key encryptor.</summary>
    /// <param name="integrity">The result of <see cref="ComputeDataIntegrity"/>.</param>
    /// <returns>The descriptor, which <see cref="WriteEncryptionInfo"/> serializes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="integrity"/> is <see langword="null"/>.</exception>
    internal AgileEncryptionInfo Describe(AgileDataIntegrity integrity)
    {
        ArgumentNullException.ThrowIfNull(integrity);
        return new AgileEncryptionInfo(KeyData, integrity, PasswordKeyEncryptor, _certificateEncryptors.Count, IgnoredKeyEncryptorCount: 0)
        {
            CertificateKeyEncryptors = [.. _certificateEncryptors],
        };
    }

    /// <summary>
    /// Writes an agile <c>EncryptionInfo</c> stream as Office lays it out (SR-SEC-001, SR-SEC-002): version 4.4, the reserved value 0x40, then the UTF-8 XML
    /// descriptor with the declaration and a CRLF, the root <c>encryption</c> with the default namespace and the prefixes <c>p</c> (password) and <c>c</c>
    /// (certificate), <c>keyData</c>, <c>dataIntegrity</c> when there is one, and one <c>keyEncryptor</c> with the password <c>p:encryptedKey</c>. Attributes are in
    /// the order <c>spinCount</c> (encrypted key only), <c>saltSize</c>, <c>blockSize</c>, <c>keyBits</c>, <c>hashSize</c>, <c>cipherAlgorithm</c>,
    /// <c>cipherChaining</c>, <c>hashAlgorithm</c>, <c>saltValue</c>, then the encrypted values; binary values are base64 without line breaks. There is no white
    /// space between elements and no line break after the root.
    /// </summary>
    /// <param name="info">The descriptor; it has a password key encryptor and only algorithms of the matrix.</param>
    /// <returns>The bytes of the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The descriptor has no password key encryptor, or an algorithm that has no name to write.</exception>
    internal static byte[] WriteEncryptionInfo(AgileEncryptionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        AgilePasswordKeyEncryptor encryptor = info.PasswordKeyEncryptor
            ?? throw new ArgumentException("The descriptor has no password key encryptor.", nameof(info));

        var xml = new StringBuilder(1400);
        xml.Append(XmlDeclaration);
        xml.Append("<encryption xmlns=\"").Append(EncryptionNamespace)
            .Append("\" xmlns:p=\"").Append(PasswordKeyEncryptorNamespace)
            .Append("\" xmlns:c=\"").Append(CertificateKeyEncryptorNamespace).Append("\">");
        xml.Append("<keyData");
        AppendParameters(xml, info.KeyData);
        xml.Append("/>");
        if (info.DataIntegrity is { } integrity)
        {
            xml.Append("<dataIntegrity");
            AppendBinary(xml, "encryptedHmacKey", integrity.EncryptedHmacKey);
            AppendBinary(xml, "encryptedHmacValue", integrity.EncryptedHmacValue);
            xml.Append("/>");
        }

        xml.Append("<keyEncryptors><keyEncryptor uri=\"").Append(PasswordKeyEncryptorNamespace).Append("\"><p:encryptedKey");
        AppendNumber(xml, "spinCount", encryptor.SpinCount);
        AppendParameters(xml, encryptor.Parameters);
        AppendBinary(xml, "encryptedVerifierHashInput", encryptor.EncryptedVerifierHashInput);
        AppendBinary(xml, "encryptedVerifierHashValue", encryptor.EncryptedVerifierHashValue);
        AppendBinary(xml, "encryptedKeyValue", encryptor.EncryptedKeyValue);
        xml.Append("/></keyEncryptor>");
        foreach (AgileCertificateKeyEncryptor certificate in info.CertificateKeyEncryptors)
        {
            xml.Append("<keyEncryptor uri=\"").Append(CertificateKeyEncryptorNamespace).Append("\"><c:encryptedKey");
            AppendBinary(xml, "encryptedKeyValue", certificate.EncryptedKeyValue);
            AppendBinary(xml, "X509Certificate", certificate.Certificate);
            AppendBinary(xml, "certVerifier", certificate.CertVerifier);
            xml.Append("/></keyEncryptor>");
        }

        xml.Append("</keyEncryptors></encryption>");

        string text = xml.ToString();
        byte[] bytes = new byte[VersionHeaderBytes + Encoding.UTF8.GetByteCount(text)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, AgileVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(sizeof(ushort)), AgileVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(sizeof(uint)), AgileReserved);
        _ = Encoding.UTF8.GetBytes(text, bytes.AsSpan(VersionHeaderBytes));
        return bytes;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CryptographicOperations.ZeroMemory(_packageKey);
        CryptographicOperations.ZeroMemory(_hmacKey);
    }

    /// <summary>Gets the name that a cipher has in the descriptor (SR-SEC-003).</summary>
    /// <param name="cipher">A cipher of the matrix.</param>
    /// <returns><c>AES</c>, <c>3DES</c> or <c>3DES_112</c>.</returns>
    /// <exception cref="ArgumentException">The cipher has no name to write.</exception>
    internal static string NameOf(EncryptionCipherAlgorithm cipher)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => "AES",
            EncryptionCipherAlgorithm.TripleDes => "3DES",
            EncryptionCipherAlgorithm.TripleDes112 => "3DES_112",
            _ => throw new ArgumentException("The cipher has no name that is written.", nameof(cipher)),
        };
    }

    /// <summary>Gets the name that a chaining mode has in the descriptor (SR-SEC-003).</summary>
    /// <param name="chaining">CBC or CFB.</param>
    /// <returns><c>ChainingModeCBC</c> or <c>ChainingModeCFB</c>.</returns>
    /// <exception cref="ArgumentException">The chaining has no name to write.</exception>
    internal static string NameOf(EncryptionCipherChaining chaining)
    {
        return chaining switch
        {
            EncryptionCipherChaining.Cbc => "ChainingModeCBC",
            EncryptionCipherChaining.Cfb => "ChainingModeCFB",
            _ => throw new ArgumentException("The chaining has no name that is written.", nameof(chaining)),
        };
    }

    /// <summary>Gets the name that a hash has in the descriptor (SR-SEC-003).</summary>
    /// <param name="hash">A hash of the matrix.</param>
    /// <returns><c>SHA1</c>, <c>SHA256</c>, <c>SHA384</c> or <c>SHA512</c>.</returns>
    /// <exception cref="ArgumentException">The hash has no name to write.</exception>
    internal static string NameOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => "SHA1",
            EncryptionHashAlgorithm.Sha256 => "SHA256",
            EncryptionHashAlgorithm.Sha384 => "SHA384",
            EncryptionHashAlgorithm.Sha512 => "SHA512",
            _ => throw new ArgumentException("The hash has no name that is written.", nameof(hash)),
        };
    }

    private static void AppendParameters(StringBuilder xml, AgileCipherParameters parameters)
    {
        AppendNumber(xml, "saltSize", (uint)parameters.SaltSize);
        AppendNumber(xml, "blockSize", (uint)parameters.BlockSize);
        AppendNumber(xml, "keyBits", (uint)parameters.KeyBits);
        AppendNumber(xml, "hashSize", (uint)parameters.HashSize);
        xml.Append(" cipherAlgorithm=\"").Append(NameOf(parameters.Cipher)).Append('"');
        xml.Append(" cipherChaining=\"").Append(NameOf(parameters.Chaining)).Append('"');
        xml.Append(" hashAlgorithm=\"").Append(NameOf(parameters.Hash)).Append('"');
        AppendBinary(xml, "saltValue", parameters.Salt);
    }

    private static void AppendNumber(StringBuilder xml, string name, uint value)
    {
        xml.Append(' ').Append(name).Append("=\"").Append(value.ToString(CultureInfo.InvariantCulture)).Append('"');
    }

    private static void AppendBinary(StringBuilder xml, string name, ImmutableArray<byte> value)
    {
        xml.Append(' ').Append(name).Append("=\"").Append(Convert.ToBase64String(value.AsSpan())).Append('"');
    }

    // Encrypts a value of the password key encryptor: the key of the block key, the encryptor salt as the vector, the value padded with zeros to whole blocks.
    private static byte[] EncryptWithPasswordKey(
        ReadOnlySpan<byte> iteratedHash,
        ReadOnlySpan<byte> blockKey,
        AgileCipherParameters parameters,
        ReadOnlySpan<byte> iv,
        ReadOnlySpan<byte> value,
        OperationScope scope)
    {
        byte[] key = AgileKeyDerivation.DeriveKey(iteratedHash, blockKey, parameters.Hash, parameters.KeyBits / 8);
        try
        {
            using AgileBlockCipher cipher = AgileCipherFactory.Create(parameters, key, scope);
            return EncryptPadded(cipher, iv, value);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    // Encrypts a value of dataIntegrity with the package key and the vector H(keyData salt ‖ block key) cut to the block size.
    private byte[] EncryptWithPackageKey(ReadOnlySpan<byte> blockKey, ReadOnlySpan<byte> value, OperationScope scope)
    {
        AgileCipherParameters keyData = KeyData;
        Span<byte> input = stackalloc byte[keyData.Salt.Length + blockKey.Length];
        Span<byte> digest = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        byte[]? iv = null;
        try
        {
            keyData.Salt.AsSpan().CopyTo(input);
            blockKey.CopyTo(input[keyData.Salt.Length..]);
            int written = AgileCipherFactory.HashData(keyData.Hash, input, digest);
            iv = AgileKeyDerivation.Fit(digest[..written], keyData.BlockSize);
            using AgileBlockCipher cipher = AgileCipherFactory.Create(keyData, _packageKey, scope);
            return EncryptPadded(cipher, iv, value);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digest);
            Clear(iv);
        }
    }

    // The value padded with zeros to a whole number of blocks ([MS-OFFCRYPTO] 2.3.4.13 and 2.3.4.14), encrypted; CFB is padded too, so that every
    // encrypted value is a whole number of blocks as the reader expects.
    private static byte[] EncryptPadded(AgileBlockCipher cipher, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> value)
    {
        int block = cipher.BlockBytes;
        byte[] padded = new byte[(value.Length + block - 1) / block * block];
        try
        {
            value.CopyTo(padded);
            return cipher.Encrypt(iv, padded);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
        }
    }

    private static void Clear(byte[]? bytes)
    {
        if (bytes is not null)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>The <c>EncryptedPackage</c> stream of a plaintext package, encrypted whenever it is read.</summary>
    private sealed class EncryptedPackageSource : IBlobSource
    {
        private readonly AgileEncryptor _owner;
        private readonly IBlobSource _plaintext;
        private readonly OperationScope _scope;
        private readonly long _plaintextLength;

        internal EncryptedPackageSource(AgileEncryptor owner, IBlobSource plaintext, OperationScope scope)
        {
            _owner = owner;
            _plaintext = plaintext;
            _scope = scope;
            _plaintextLength = plaintext.Length;
            int block = owner.KeyData.BlockSize;
            long padded = (_plaintextLength + block - 1) / block * block;
            if ((_plaintextLength + EncryptedPackageReader.SegmentSize - 1) / EncryptedPackageReader.SegmentSize > uint.MaxValue)
            {
                throw new ArgumentException("The package has more segments than a 32-bit segment number counts.", nameof(plaintext));
            }

            Length = EncryptedPackageReader.StreamSizeBytes + padded;
        }

        public long Length { get; }

        public Stream OpenRead()
        {
            ObjectDisposedException.ThrowIf(_owner._disposed, _owner);
            int count = (int)Math.Clamp((_plaintextLength + LaneBytes - 1) / LaneBytes, 1, MaxLanes);
            var lanes = new List<EncryptingLane>(Math.Min(count, ParallelismPolicy.EffectiveDegree(requested: null)));
            try
            {
                while (lanes.Count < lanes.Capacity)
                {
                    lanes.Add(new EncryptingLane(_owner.KeyData, AgileCipherFactory.Create(_owner.KeyData, _owner._packageKey, _scope)));
                }

                return new EncryptingStream([.. lanes], _plaintext.OpenRead(), _plaintextLength, Length, _scope);
            }
            catch
            {
                foreach (EncryptingLane lane in lanes)
                {
                    lane.Dispose();
                }

                throw;
            }
        }
    }

    /// <summary>
    /// The encrypted package as a read-only, seekable stream: the 8-byte size, then the segments, each encrypted from the plaintext when it is first read at its
    /// position. One group of plaintext segments and one of ciphertext segments are held; the lanes encrypt equal parts of a group at the same time.
    /// </summary>
    private sealed class EncryptingStream : Stream
    {
        private const string EncryptedPackageName = "EncryptedPackage";

        private readonly EncryptingLane[] _lanes;
        private readonly Stream _plaintext;
        private readonly long _plaintextLength;
        private readonly long _length;
        private readonly OperationScope _scope;
        private readonly byte[] _header = new byte[EncryptedPackageReader.StreamSizeBytes];
        private readonly byte[] _input;
        private readonly byte[] _output;
        private readonly int _groupBytes;
        private CancellationCheckpoint _checkpoint;
        private long _position;
        private long _plaintextPosition;
        private long _group = -1;
        private int _outputBytes;
        private bool _disposed;

        internal EncryptingStream(EncryptingLane[] lanes, Stream plaintext, long plaintextLength, long length, OperationScope scope)
        {
            _lanes = lanes;
            _plaintext = plaintext;
            _plaintextLength = plaintextLength;
            _length = length;
            _scope = scope;
            _checkpoint = scope.CreateCheckpoint(1);
            _groupBytes = lanes.Length * LaneBytes;
            _input = new byte[(int)Math.Min(_groupBytes, length - EncryptedPackageReader.StreamSizeBytes)];
            _output = new byte[_input.Length];
            BinaryPrimitives.WriteUInt64LittleEndian(_header, (ulong)plaintextLength);
            _plaintextPosition = plaintext.CanSeek ? plaintext.Position : 0;
        }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => !_disposed;

        public override bool CanWrite => false;

        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (buffer.IsEmpty || _position >= _length)
            {
                return 0;
            }

            int count;
            if (_position < EncryptedPackageReader.StreamSizeBytes)
            {
                count = (int)Math.Min(buffer.Length, EncryptedPackageReader.StreamSizeBytes - _position);
                _header.AsSpan((int)_position, count).CopyTo(buffer);
            }
            else
            {
                long offset = _position - EncryptedPackageReader.StreamSizeBytes;
                long group = offset / _groupBytes;
                int within = (int)(offset % _groupBytes);
                if (group != _group)
                {
                    Encrypt(group);
                }

                count = Math.Min(buffer.Length, _outputBytes - within);
                _output.AsSpan(within, count).CopyTo(buffer);
            }

            _position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            Position = target;
            return target;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                foreach (EncryptingLane lane in _lanes)
                {
                    lane.Dispose();
                }

                _plaintext.Dispose();
                CryptographicOperations.ZeroMemory(_input);
                CryptographicOperations.ZeroMemory(_output);
            }

            base.Dispose(disposing);
        }

        // Reads group `group` of the plaintext, pads the last one with zeros to the block size and encrypts its segments (FR-SEC-052).
        private void Encrypt(long group)
        {
            _checkpoint.Tick();
            _group = -1;
            long start = group * _groupBytes;
            int plainBytes = (int)Math.Min(_groupBytes, _plaintextLength - start);
            int block = _lanes[0].BlockBytes;
            int paddedBytes = (plainBytes + block - 1) / block * block;
            if (_plaintextPosition != start)
            {
                _plaintext.Position = start;
                _plaintextPosition = start;
            }

            Span<byte> input = _input.AsSpan(0, paddedBytes);
            Span<byte> probe = stackalloc byte[1];
            try
            {
                int read = _plaintext.ReadAtLeast(input[..plainBytes], plainBytes, throwOnEndOfStream: false);
                _plaintextPosition += read;
                bool last = start + plainBytes == _plaintextLength;
                if (read != plainBytes || (last && _plaintext.Read(probe) != 0))
                {
                    // The source ended before its length or goes on after it: it changed after the length was taken.
                    _plaintextPosition = -1;
                    _scope.Diagnostics.ThrowSourceModified(EncryptedPackageName);
                }

                input[plainBytes..].Clear();
                uint firstSegment = (uint)(start / EncryptedPackageReader.SegmentSize);
                var used = new ArraySegment<EncryptingLane>(_lanes, 0, (paddedBytes + LaneBytes - 1) / LaneBytes);
                ParallelismPolicy.ForEach(
                    used,
                    used.Count,
                    (lane, index) =>
                    {
                        int from = index * LaneBytes;
                        int count = Math.Min(LaneBytes, paddedBytes - from);
                        lane.Encrypt(firstSegment + (uint)(from / EncryptedPackageReader.SegmentSize), _input.AsSpan(from, count), _output.AsSpan(from, count));
                    },
                    CancellationToken.None);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(input);
                CryptographicOperations.ZeroMemory(probe);
            }

            _group = group;
            _outputBytes = paddedBytes;
        }
    }

    /// <summary>What one thread needs to encrypt segments: a cipher of its own and the buffers of the vector.</summary>
    private sealed class EncryptingLane : IDisposable
    {
        private readonly AgileCipherParameters _keyData;
        private readonly AgileBlockCipher _cipher;
        private readonly byte[] _hashInput;
        private readonly byte[] _digest = new byte[AgileKeyDerivation.MaxHashBytes];

        internal EncryptingLane(AgileCipherParameters keyData, AgileBlockCipher cipher)
        {
            _keyData = keyData;
            _cipher = cipher;
            _hashInput = new byte[keyData.Salt.Length + sizeof(uint)];
            keyData.Salt.AsSpan().CopyTo(_hashInput);
        }

        internal int BlockBytes => _cipher.BlockBytes;

        public void Dispose()
        {
            _cipher.Dispose();
            CryptographicOperations.ZeroMemory(_digest);
        }

        // Encrypts whole segments, the first of which has the number `segment`, each with the vector of its number.
        internal void Encrypt(uint segment, ReadOnlySpan<byte> input, Span<byte> output)
        {
            for (int start = 0; start < input.Length; start += EncryptedPackageReader.SegmentSize, segment++)
            {
                int count = Math.Min(EncryptedPackageReader.SegmentSize, input.Length - start);
                BinaryPrimitives.WriteUInt32LittleEndian(_hashInput.AsSpan(_keyData.Salt.Length), segment);
                _ = AgileCipherFactory.HashData(_keyData.Hash, _hashInput, _digest);

                // Every supported hash is at least as long as a block (8 or 16 bytes), so the vector is cut and never padded.
                _ = _cipher.Encrypt(_digest.AsSpan(0, _cipher.BlockBytes), input.Slice(start, count), output.Slice(start, count));
            }
        }
    }
}
