// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>Obtains RFC 3161 time-stamps through the callback of the caller and checks them before they are stored (spec 27 FR-PDF-464).</summary>
internal static class SignatureTimestamper
{
    private const int NonceLength = 8;

    /// <summary>Gets a time-stamp token over a digest.</summary>
    /// <param name="options">The options, with the callback, the hash and the signer.</param>
    /// <param name="digest">The digest: of the signature value, or of the document.</param>
    /// <param name="signingTime">The signing time, for messages.</param>
    /// <param name="ct">A token that cancels the request.</param>
    /// <returns>The DER token.</returns>
    /// <exception cref="CryptographicException">The authority refused the request, or its token is not one over the digest that verifies.</exception>
    public static async ValueTask<byte[]> GetTokenAsync(PdfSignatureOptions options, byte[] digest, DateTimeOffset signingTime, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(digest);
        byte[] nonce = new byte[NonceLength];
        RandomSource.System.Fill(nonce);
        var request = Rfc3161TimestampRequest.CreateFromHash(digest, options.Digest, nonce: nonce, requestSignerCertificates: true);
        byte[]? response = await options.Timestamp!(request.Encode(), ct).ConfigureAwait(false);
        if (response is null)
        {
            throw Refused("is missing");
        }

        Rfc3161TimestampToken token;
        try
        {
            token = request.ProcessResponse(response, out _);
        }
        catch (CryptographicException exception)
        {
            throw new CryptographicException("The response of the time-stamping authority is not one that grants the request.", exception);
        }

        byte[] encoded = token.AsSignedCms().Encode();
        return TimestampTokenCheck.FindFault(encoded, digest, options.Digest, options.Signer.Certificate, signingTime) is { } fault ? throw Refused(fault) : encoded;
    }

    private static CryptographicException Refused(string fault)
    {
        return new CryptographicException("The PDF cannot be signed with a time-stamp: the token of the authority " + fault + ".");
    }
}
