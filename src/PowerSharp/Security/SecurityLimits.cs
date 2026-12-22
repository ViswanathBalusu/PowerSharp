// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// The fixed bounds of what security code reads (spec 32 section 8.1, FR-SEC-230). The readers of each structure enforce them; this is the one
/// place that states their values.
/// </summary>
/// <remarks>
/// The spin count bound is the default of <c>ResourceLimits.MaxEncryptionSpinCount</c>, which a host may set otherwise; the other bounds are
/// fixed, except that the signature reader accepts narrower ones for a call.
/// </remarks>
internal static class SecurityLimits
{
    /// <summary>The largest spin count that is read: a larger one would be a denial of service by key derivation.</summary>
    internal const int MaxSpinCount = 10_000_000;

    /// <summary>The largest <c>EncryptionInfo</c> stream in bytes.</summary>
    internal const int MaxEncryptionInfoBytes = 1024 * 1024;

    /// <summary>The largest salt in bytes.</summary>
    internal const int MaxSaltSize = 65_536;

    /// <summary>The most signatures of one package.</summary>
    internal const int MaxSignaturesPerPackage = 64;

    /// <summary>The most references of one signature.</summary>
    internal const int MaxReferencesPerSignature = 100_000;

    /// <summary>The largest signature part in bytes.</summary>
    internal const long MaxSignaturePartBytes = 16L * 1024 * 1024;

    /// <summary>The longest certificate chain that can be trusted.</summary>
    internal const int MaxChainLength = 16;

    /// <summary>The largest timestamp token in bytes.</summary>
    internal const int MaxTimestampTokenBytes = 64 * 1024;

    /// <summary>The most sensitivity labels of one document.</summary>
    internal const int MaxLabelsPerDocument = 256;

    /// <summary>The largest certificate of a certificate key encryptor or a signature in bytes.</summary>
    internal const int MaxCertificateBytes = 64 * 1024;

    /// <summary>The most certificate key encryptors of one <c>EncryptionInfo</c> that are read.</summary>
    internal const int MaxCertificateKeyEncryptors = 64;
}
