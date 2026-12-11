// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// The parameters of the encryption of a presentation, as <see cref="SecuritySettings.Encryption"/> reports them (spec 32 section 3.3,
/// FR-SEC-006, FR-SEC-008). It describes the scheme only and carries no salt, key, verifier or password.
/// </summary>
/// <param name="Kind">The scheme.</param>
/// <param name="Cipher">The cipher and its chaining mode: <c>AES-CBC</c> (agile), <c>AES-ECB</c> (standard) or <c>RC4</c> (RC4 CryptoAPI).</param>
/// <param name="KeyBits">The key size in bits.</param>
/// <param name="Hash">The hash algorithm of the key derivation by its [MS-OFFCRYPTO] name: <c>SHA1</c>, <c>SHA256</c>, <c>SHA384</c> or <c>SHA512</c>.</param>
/// <param name="SpinCount">The number of hash iterations of the key derivation, or <see langword="null"/> when the source does not say.</param>
/// <param name="HasIntegrity">Whether the encrypted package carries a data integrity value (HMAC); only agile encryption does.</param>
public sealed record EncryptionInfo(EncryptionKind Kind, string Cipher, int KeyBits, string Hash, int? SpinCount, bool HasIntegrity);
