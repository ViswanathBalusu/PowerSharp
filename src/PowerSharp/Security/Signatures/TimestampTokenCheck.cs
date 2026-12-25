// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Checks an RFC 3161 token before a signature stores it, for XAdES (FR-SEC-145) and PAdES (spec 27 FR-PDF-464) alike. The chain of the
/// time-stamping authority is evaluated by verification, not here.
/// </summary>
internal static class TimestampTokenCheck
{
    /// <summary>Finds what is wrong with a token.</summary>
    /// <param name="encoded">The DER token.</param>
    /// <param name="imprint">The hash that the token must be over.</param>
    /// <param name="hash">The hash algorithm of <paramref name="imprint"/>.</param>
    /// <param name="signer">The certificate of the signature that is time-stamped.</param>
    /// <param name="signingTime">The signing time, for the message.</param>
    /// <returns>The fault, to follow "the token", or <see langword="null"/> for a good token.</returns>
    internal static string? FindFault(ReadOnlyMemory<byte> encoded, byte[] imprint, HashAlgorithmName hash, X509Certificate2 signer, DateTimeOffset signingTime)
    {
        ArgumentNullException.ThrowIfNull(imprint);
        ArgumentNullException.ThrowIfNull(signer);
        if (encoded.Length > XadesVerifier.MaxTimestampTokenBytes)
        {
            return "is larger than 64 KiB";
        }

        Rfc3161TimestampToken? token;
        try
        {
            if (!Rfc3161TimestampToken.TryDecode(encoded, out token, out int consumed) || consumed != encoded.Length)
            {
                return "is not a DER RFC 3161 token";
            }
        }
        catch (CryptographicException)
        {
            return "is not a DER RFC 3161 token";
        }

        Rfc3161TimestampTokenInfo info = token.TokenInfo;
        if (!CryptographicOperations.FixedTimeEquals(imprint, info.GetMessageHash().Span))
        {
            return "is over another value than the signature value";
        }

        X509Certificate2? authority = null;
        bool verified;
        try
        {
            // Checks the signature of the token, the imprint hash, and that the certificate is one for time-stamping that was valid at that time.
            verified = token.VerifySignatureForHash(imprint, hash, out authority);
        }
        catch (CryptographicException)
        {
            verified = false;
        }

        using (authority)
        {
            if (!verified)
            {
                return "has no signature of a time-stamping certificate that it carries and that verifies";
            }
        }

        // A signature whose time-stamp lies outside the validity of its certificate would verify as expired.
        DateTimeOffset time = info.Timestamp;
        return time.UtcDateTime < signer.NotBefore.ToUniversalTime() || time.UtcDateTime > signer.NotAfter.ToUniversalTime()
            ? FormattableString.Invariant($"has the time {time:u}, when the signing certificate was not valid (signing time {signingTime:u})")
            : null;
    }
}
