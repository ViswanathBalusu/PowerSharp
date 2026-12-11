// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// The scheme of the password encryption of a presentation (spec 32 section 3.3).
/// </summary>
public enum EncryptionKind
{
    /// <summary>
    /// Agile encryption of an OOXML package ([MS-OFFCRYPTO] 2.3.4.10 to 2.3.4.15): the strong default, with a data integrity check
    /// (FR-SEC-051).
    /// </summary>
    Agile,

    /// <summary>
    /// Standard encryption of an OOXML package ([MS-OFFCRYPTO] 2.3.4.5 to 2.3.4.9): AES-128 in ECB mode with SHA-1 and no integrity
    /// check. It is written only for compatibility and reported as weak (FR-SEC-054).
    /// </summary>
    Standard,

    /// <summary>
    /// RC4 CryptoAPI encryption of a PPT file ([MS-OFFCRYPTO] 2.3.5): the only scheme the binary format has, reported as weak
    /// (FR-SEC-079).
    /// </summary>
    Rc4CryptoApi,
}
