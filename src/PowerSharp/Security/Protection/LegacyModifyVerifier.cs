// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security.Protection;

/// <summary>
/// Verifies the legacy form of <c>p:modifyVerifier</c>, the one of ECMA-376 1st edition that PowerPoint 2007 writes: <c>cryptProviderType</c>,
/// <c>cryptAlgorithmClass</c>, <c>cryptAlgorithmType</c>, <c>cryptAlgorithmSid</c>, <c>spinCount</c>, <c>saltData</c> and <c>hashData</c> (spec 32 section 4.6,
/// FR-SEC-092; ECMA-376 1st edition Part 4 section 4.3.1.17 and [MS-OFFCRYPTO] 2.4.1, which refers to it).
/// </summary>
/// <remarks>
/// <para>
/// <b>Algorithm.</b> The hash is that of the CryptoAPI identifier <c>cryptAlgorithmSid</c> (1 MD2, 2 MD4, 3 MD5, 4 SHA-1, 12 SHA-256, 13 SHA-384, 14 SHA-512; the
/// values that PowerPoint uses). With <c>saltData</c> as bytes (not as base64) and the password as UTF-16LE code units without normalization, H0 =
/// H(salt ‖ password); then, for the iterator counting from 0 to <c>spinCount</c> - 1, Hn = H(Hn-1 ‖ iterator) with the iterator as a 32-bit little-endian value.
/// The initial hash is not counted in <c>spinCount</c>. The last value is compared with <c>hashData</c> in constant time. This is the loop of the ISO form
/// (<see cref="ModifyVerifier.ComputeSaltedHash"/>) with the hash that the identifier names; the limit on the spin count, cancellation and the clearing of the
/// buffers are those of that loop (FR-SEC-230, FR-SEC-232).
/// </para>
/// <para>
/// <b>Sources and what is not confirmed.</b> [MS-OI29500] 2.1.1104 (part 1, 19.2.1.19) states the loop for PowerPoint as H[init] = H(password, salt) followed by
/// H[n] = H(H[n-1], count), count from 0 as a 32-bit little-endian value, and that the initial hash is not counted. The same chapter describes <c>saltData</c>
/// as the binary form of the base64 attribute, and ISO/IEC 29500 says the salt is prepended to the password; the notation H(password, salt) of the note is
/// read the same way, so that the salt comes first, as in Word (MS-OI29500 17.15.1.29: "Word prepends the salt") and in the ISO form. No PowerPoint 2007
/// file is in the repository (FR-SEC-092 asks for fixtures); the tests compute their vectors independently of this class. A fixture that disagrees on the order
/// of salt and password is a one-line change of <see cref="ModifyVerifier.ComputeSaltedHash"/>'s caller here.
/// </para>
/// <para>
/// <b>Not verifiable.</b> MD2 and MD4 have no implementation in the .NET shared framework and are not added (spec 02 section 2), so a verifier that names them,
/// an identifier that PowerPoint does not use, a <c>cryptAlgorithmClass</c> other than <c>hash</c>, a <c>cryptAlgorithmType</c> other than <c>typeAny</c> and an
/// extension algorithm (<c>algIdExt</c>) are preserved unverified and reported as PS3211. A missing or damaged <c>saltData</c>, <c>hashData</c> or
/// <c>spinCount</c> makes the verifier accept no password and is reported once as PS2308.
/// </para>
/// </remarks>
internal static class LegacyModifyVerifier
{
    private const string VerificationDeduplicationKey = "writeProtectionVerification";
    private const string ValueDeduplicationKey = "modifyVerifierValue";

    /// <summary>Checks a password against the legacy form of a verifier.</summary>
    /// <param name="verifier">The verifier; it is in the legacy form.</param>
    /// <param name="password">The password as UTF-16 code units.</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <returns>
    /// <see cref="WriteProtectionCheck.Accepted"/> or <see cref="WriteProtectionCheck.Rejected"/>; <see cref="WriteProtectionCheck.NotVerifiable"/> after PS3211 when
    /// the algorithm is not supported.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="verifier"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The verifier is in the ISO form.</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above the limit (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static WriteProtectionCheck Verify(ModifyVerifier verifier, ReadOnlySpan<char> password, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        ArgumentNullException.ThrowIfNull(scope);
        if (!verifier.IsLegacyForm)
        {
            throw new ArgumentException("The verifier is in the ISO form.", nameof(verifier));
        }

        EncryptionHashAlgorithm hash = ResolveHash(verifier);
        if (hash == EncryptionHashAlgorithm.Unknown)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.WriteProtectionHashAlgorithmNotSupported,
                verifier.PartName is null ? null : new DiagnosticLocation(PartName: verifier.PartName),
                deduplicationKey: VerificationDeduplicationKey);
            return WriteProtectionCheck.NotVerifiable;
        }

        if (!verifier.IsWellFormed || verifier.Hash.IsDefaultOrEmpty || verifier.Salt.IsDefaultOrEmpty || verifier.SpinCount is null)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidAttributeValueIgnored,
                verifier.PartName is null ? null : new DiagnosticLocation(PartName: verifier.PartName),
                deduplicationKey: ValueDeduplicationKey);
            return WriteProtectionCheck.Rejected;
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        Span<byte> computed = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        try
        {
            int size = ModifyVerifier.ComputeSaltedHash(hash, verifier.Salt.AsSpan(), password, verifier.SpinCount.Value, scope, computed);
            return CryptographicOperations.FixedTimeEquals(computed[..size], verifier.Hash.AsSpan())
                ? WriteProtectionCheck.Accepted
                : WriteProtectionCheck.Rejected;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(computed);
        }
    }

    /// <summary>
    /// Names the hash of a legacy verifier from its attributes.
    /// </summary>
    /// <param name="verifier">The verifier.</param>
    /// <returns>The hash, or <see cref="EncryptionHashAlgorithm.Unknown"/> when the verifier names no hash that can be computed here.</returns>
    internal static EncryptionHashAlgorithm ResolveHash(ModifyVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        string? algorithmClass = null;
        string? algorithmType = null;
        string? sid = null;
        bool extension = false;
        foreach (ModifyVerifierAttribute attribute in verifier.Attributes)
        {
            if (attribute.NamespaceUri.Length != 0)
            {
                continue;
            }

            switch (attribute.LocalName)
            {
                case "cryptAlgorithmClass":
                    algorithmClass = attribute.Value;
                    break;
                case "cryptAlgorithmType":
                    algorithmType = attribute.Value;
                    break;
                case "cryptAlgorithmSid":
                    sid = attribute.Value;
                    break;
                case "algIdExt":
                    extension = true;
                    break;
            }
        }

        if (extension
            || (algorithmClass is not null && !string.Equals(algorithmClass, "hash", StringComparison.Ordinal))
            || (algorithmType is not null && !string.Equals(algorithmType, "typeAny", StringComparison.Ordinal))
            || sid is null
            || !int.TryParse(sid, NumberStyles.None, CultureInfo.InvariantCulture, out int identifier))
        {
            return EncryptionHashAlgorithm.Unknown;
        }

        return identifier switch
        {
            3 => EncryptionHashAlgorithm.Md5,
            4 => EncryptionHashAlgorithm.Sha1,
            12 => EncryptionHashAlgorithm.Sha256,
            13 => EncryptionHashAlgorithm.Sha384,
            14 => EncryptionHashAlgorithm.Sha512,
            _ => EncryptionHashAlgorithm.Unknown,
        };
    }
}
