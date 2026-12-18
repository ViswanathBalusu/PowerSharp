// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// The XAdES baseline level of a signature (ETSI EN 319 132-1; spec 32 section 3.3, FR-SEC-118): what the qualifying properties of a verified
/// signature hold, or what a new signature is to hold.
/// </summary>
public enum XadesLevel
{
    /// <summary>B-B: signed properties with the signing time and the digest of the signing certificate.</summary>
    BaselineB,

    /// <summary>B-T: B-B and a signature time-stamp, an RFC 3161 token over the signature value.</summary>
    BaselineT,

    /// <summary>B-LT: B-T and the certificate and revocation values needed to validate the signature later.</summary>
    BaselineLT,

    /// <summary>B-LTA: B-LT and an archive time-stamp.</summary>
    BaselineLTA,
}
