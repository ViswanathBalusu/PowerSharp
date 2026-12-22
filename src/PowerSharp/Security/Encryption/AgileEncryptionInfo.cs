// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// A <c>cipherAlgorithm</c> of an agile <c>EncryptionInfo</c> that the reader recognizes ([MS-OFFCRYPTO] 2.3.4.11). The spelling is case-sensitive
/// (SR-SEC-003); anything else is <see cref="Unknown"/>, which the reader accepts and a decryptor rejects with PS3207 (FR-SEC-021).
/// </summary>
internal enum EncryptionCipherAlgorithm
{
    /// <summary>A name that is not one of the others.</summary>
    Unknown = 0,

    /// <summary><c>AES</c>: 128-, 192- or 256-bit keys, 16-byte blocks.</summary>
    Aes,

    /// <summary><c>RC2</c>: 40- to 128-bit keys, 8-byte blocks.</summary>
    Rc2,

    /// <summary><c>DES</c>: 64-bit keys, 8-byte blocks.</summary>
    Des,

    /// <summary><c>3DES</c>: 192-bit keys, 8-byte blocks.</summary>
    TripleDes,

    /// <summary><c>3DES_112</c>: 128-bit keys, 8-byte blocks.</summary>
    TripleDes112,
}

/// <summary>A <c>cipherChaining</c> of an agile <c>EncryptionInfo</c> ([MS-OFFCRYPTO] 2.3.4.11).</summary>
internal enum EncryptionCipherChaining
{
    /// <summary>A mode that is not one of the others.</summary>
    Unknown = 0,

    /// <summary><c>ChainingModeCBC</c>.</summary>
    Cbc,

    /// <summary><c>ChainingModeCFB</c>.</summary>
    Cfb,
}

/// <summary>A <c>hashAlgorithm</c> of an agile <c>EncryptionInfo</c>, or the hash of a standard header ([MS-OFFCRYPTO] 2.3.4.5 and 2.3.4.11).</summary>
internal enum EncryptionHashAlgorithm
{
    /// <summary>A name that is not one of the others.</summary>
    Unknown = 0,

    /// <summary><c>SHA1</c>: 20 bytes.</summary>
    Sha1,

    /// <summary><c>SHA256</c>: 32 bytes.</summary>
    Sha256,

    /// <summary><c>SHA384</c>: 48 bytes.</summary>
    Sha384,

    /// <summary><c>SHA512</c>: 64 bytes.</summary>
    Sha512,

    /// <summary><c>MD5</c>: 16 bytes.</summary>
    Md5,

    /// <summary><c>MD4</c>: 16 bytes.</summary>
    Md4,

    /// <summary><c>MD2</c>: 16 bytes.</summary>
    Md2,

    /// <summary><c>RIPEMD-128</c>: 16 bytes.</summary>
    Ripemd128,

    /// <summary><c>RIPEMD-160</c>: 20 bytes.</summary>
    Ripemd160,

    /// <summary><c>WHIRLPOOL</c>: 64 bytes.</summary>
    Whirlpool,
}

/// <summary>
/// The cipher, hash and salt parameters that <c>keyData</c> and the password <c>p:encryptedKey</c> of an agile <c>EncryptionInfo</c> share
/// (FR-SEC-020). The reader has checked that they agree with each other (FR-SEC-022); it has not checked that the algorithms are supported.
/// </summary>
/// <param name="SaltSize">The <c>saltSize</c>: 1 to 65,536, equal to the length of <paramref name="Salt"/>.</param>
/// <param name="BlockSize">The <c>blockSize</c>: the block size of the cipher when it is recognized, else 2 to 4,096.</param>
/// <param name="KeyBits">The <c>keyBits</c>: valid for the cipher when it is recognized, else a multiple of 8 from 8 to 2,048.</param>
/// <param name="HashSize">The <c>hashSize</c>: the output size of the hash when it is recognized, else 1 to 1,024.</param>
/// <param name="Cipher">The <c>cipherAlgorithm</c>.</param>
/// <param name="Chaining">The <c>cipherChaining</c>.</param>
/// <param name="Hash">The <c>hashAlgorithm</c>.</param>
/// <param name="Salt">The <c>saltValue</c>, decoded.</param>
internal sealed record AgileCipherParameters(
    int SaltSize,
    int BlockSize,
    int KeyBits,
    int HashSize,
    EncryptionCipherAlgorithm Cipher,
    EncryptionCipherChaining Chaining,
    EncryptionHashAlgorithm Hash,
    ImmutableArray<byte> Salt);

/// <summary>The <c>dataIntegrity</c> element of an agile <c>EncryptionInfo</c> (FR-SEC-020, FR-SEC-027).</summary>
/// <param name="EncryptedHmacKey">The <c>encryptedHmacKey</c>, decoded: a positive multiple of the block size, at least the hash size.</param>
/// <param name="EncryptedHmacValue">The <c>encryptedHmacValue</c>, decoded: a positive multiple of the block size, at least the hash size.</param>
internal sealed record AgileDataIntegrity(ImmutableArray<byte> EncryptedHmacKey, ImmutableArray<byte> EncryptedHmacValue);

/// <summary>The password key encryptor (<c>p:encryptedKey</c>) of an agile <c>EncryptionInfo</c> (FR-SEC-020).</summary>
/// <param name="SpinCount">
/// The <c>spinCount</c>. It is not limited here: the limit of FR-SEC-230 is enforced before a key is derived, so that a descriptor with a huge
/// value can still be inspected.
/// </param>
/// <param name="Parameters">The salt, cipher and hash parameters of the key encryptor.</param>
/// <param name="EncryptedVerifierHashInput">The <c>encryptedVerifierHashInput</c>, decoded: a multiple of the block size, at least <c>saltSize</c> bytes.</param>
/// <param name="EncryptedVerifierHashValue">The <c>encryptedVerifierHashValue</c>, decoded: a multiple of the block size, at least <c>hashSize</c> bytes.</param>
/// <param name="EncryptedKeyValue">The <c>encryptedKeyValue</c>, decoded: a multiple of the block size, at least <c>keyBits</c> / 8 bytes.</param>
internal sealed record AgilePasswordKeyEncryptor(
    uint SpinCount,
    AgileCipherParameters Parameters,
    ImmutableArray<byte> EncryptedVerifierHashInput,
    ImmutableArray<byte> EncryptedVerifierHashValue,
    ImmutableArray<byte> EncryptedKeyValue);

/// <summary>
/// The agile <c>EncryptionInfo</c> of an encrypted OOXML package as typed values (spec 32 section 4.2, FR-SEC-020, FR-SEC-022; [MS-OFFCRYPTO]
/// 2.3.4.10 and 2.3.4.11). It holds what the file says and nothing that a password makes known.
/// </summary>
/// <param name="KeyData">The <c>keyData</c> element: the parameters of the package encryption.</param>
/// <param name="DataIntegrity">The <c>dataIntegrity</c> element, or <see langword="null"/> when the package has none (FR-SEC-028).</param>
/// <param name="PasswordKeyEncryptor">The first password key encryptor, or <see langword="null"/> when the descriptor has none (FR-SEC-030).</param>
/// <param name="CertificateKeyEncryptorCount">The number of certificate key encryptors; see <see cref="CertificateKeyEncryptors"/> (FR-SEC-030).</param>
/// <param name="IgnoredKeyEncryptorCount">The number of key encryptors that are neither the first password encryptor nor a certificate one (FR-SEC-031).</param>
internal sealed record AgileEncryptionInfo(
    AgileCipherParameters KeyData,
    AgileDataIntegrity? DataIntegrity,
    AgilePasswordKeyEncryptor? PasswordKeyEncryptor,
    int CertificateKeyEncryptorCount,
    int IgnoredKeyEncryptorCount)
{
    /// <summary>Gets the certificate key encryptors that could be read; a damaged one is counted but not listed (FR-SEC-030).</summary>
    public ImmutableArray<AgileCertificateKeyEncryptor> CertificateKeyEncryptors { get; init; } = [];
}
