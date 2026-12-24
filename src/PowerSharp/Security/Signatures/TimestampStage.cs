// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Adds the signature time-stamp of a XAdES baseline B-T signature (T32.06.06, FR-SEC-145; ETSI EN 319 132-1 clause 5.3): an RFC 3161 token over the
/// canonicalized <c>SignatureValue</c> element, obtained through the caller's <see cref="ITimestampClient"/> and checked before it is stored. The
/// library makes no network call, and the chain of the time-stamping authority is evaluated by verification, not here.
/// </summary>
internal static class TimestampStage
{
    private const string TimestampId = "idSignatureTimeStamp";

    /// <summary>Obtains a token over a signature value and appends it to the qualifying properties of the signature.</summary>
    /// <param name="qualifyingProperties">The <c>QualifyingProperties</c> element.</param>
    /// <param name="signatureValue">The <c>SignatureValue</c> element, with its value.</param>
    /// <param name="request">The request.</param>
    /// <param name="signingTime">The signing time.</param>
    /// <param name="scope">The operation.</param>
    /// <exception cref="ArgumentException">The token is not one over the signature value, or does not verify; nothing is written.</exception>
    internal static void Append(XmlElement qualifyingProperties, XmlElement signatureValue, SignatureRequest request, DateTimeOffset signingTime, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(qualifyingProperties);
        ArgumentNullException.ThrowIfNull(signatureValue);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        DigestAlgorithm hash = request.Hash == HashAlgorithmName.SHA384 ? DigestAlgorithm.Sha384
            : request.Hash == HashAlgorithmName.SHA512 ? DigestAlgorithm.Sha512
            : DigestAlgorithm.Sha256;
        byte[] imprint = hash.HashData(CanonicalizationAlgorithm.C14N10.CanonicalizeElement(signatureValue, includeComments: false, prefixList: null));
        ReadOnlyMemory<byte> token = Request(request, imprint, scope.Cancellation);
        Check(request, imprint, token, signingTime);

        XmlElement unsigned = Xades(Xades(qualifyingProperties, "UnsignedProperties"), "UnsignedSignatureProperties");
        XmlElement timestamp = Xades(unsigned, "SignatureTimeStamp");

        // An ODF package has all signatures in one document, where an identifier may occur once.
        string? owner = (signatureValue.ParentNode as XmlElement)?.GetAttribute("Id");
        timestamp.SetAttribute("Id", string.IsNullOrEmpty(owner) || owner == SignatureXml.SignatureId ? TimestampId : TimestampId + "_" + owner);
        SignatureXml.Algorithm(timestamp, "CanonicalizationMethod", CanonicalizationAlgorithm.C14N10Uri);
        Xades(timestamp, "EncapsulatedTimeStamp", Convert.ToBase64String(token.Span));
    }

    // The save is synchronous. The client runs on a pool thread, so that one that returns to a captured context cannot deadlock the save.
    private static ReadOnlyMemory<byte> Request(SignatureRequest request, byte[] imprint, CancellationToken cancellationToken)
    {
        ITimestampClient client = request.TimestampClient!;
        return Task.Run(() => client.GetTimestampTokenAsync(imprint, request.Hash, cancellationToken).AsTask(), cancellationToken).GetAwaiter().GetResult();
    }

    private static void Check(SignatureRequest request, byte[] imprint, ReadOnlyMemory<byte> encoded, DateTimeOffset signingTime)
    {
        if (encoded.Length > XadesVerifier.MaxTimestampTokenBytes)
        {
            throw Refused(request, "is larger than 64 KiB");
        }

        Rfc3161TimestampToken? token;
        try
        {
            if (!Rfc3161TimestampToken.TryDecode(encoded, out token, out int consumed) || consumed != encoded.Length)
            {
                throw Refused(request, "is not a DER RFC 3161 token");
            }
        }
        catch (CryptographicException)
        {
            throw Refused(request, "is not a DER RFC 3161 token");
        }

        Rfc3161TimestampTokenInfo info = token.TokenInfo;
        if (!CryptographicOperations.FixedTimeEquals(imprint, info.GetMessageHash().Span))
        {
            throw Refused(request, "is over another value than the signature value");
        }

        X509Certificate2? authority = null;
        bool verified;
        try
        {
            // Checks the signature of the token, the imprint hash, and that the certificate is one for time-stamping that was valid at that time.
            verified = token.VerifySignatureForHash(imprint, request.Hash, out authority);
        }
        catch (CryptographicException)
        {
            verified = false;
        }

        using (authority)
        {
            if (!verified)
            {
                throw Refused(request, "has no signature of a time-stamping certificate that it carries and that verifies");
            }
        }

        // A signature whose time-stamp lies outside the validity of its certificate would verify as expired.
        DateTimeOffset time = info.Timestamp;
        if (time.UtcDateTime < request.Certificate.NotBefore.ToUniversalTime() || time.UtcDateTime > request.Certificate.NotAfter.ToUniversalTime())
        {
            throw Refused(request, FormattableString.Invariant($"has the time {time:u}, when the signing certificate was not valid (signing time {signingTime:u})"));
        }
    }

    private static ArgumentException Refused(SignatureRequest request, string reason)
    {
        return SignatureAlgorithmSelector.Refused(request.Certificate, "cannot sign at XAdES level B-T: the time-stamp token of the client " + reason);
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}
