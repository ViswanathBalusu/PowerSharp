// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Adds the signature time-stamp of a XAdES signature of level B-T and above (T32.06.06, FR-SEC-145; ETSI EN 319 132-1 clause 5.3): an RFC 3161 token over the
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
    /// <returns>The <c>SignatureTimeStamp</c> element and its token.</returns>
    /// <exception cref="ArgumentException">The token is not one over the signature value, or does not verify; nothing is written.</exception>
    internal static (XmlElement Element, ReadOnlyMemory<byte> Token) Append(
        XmlElement qualifyingProperties, XmlElement signatureValue, SignatureRequest request, DateTimeOffset signingTime, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(qualifyingProperties);
        ArgumentNullException.ThrowIfNull(signatureValue);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        byte[] imprint = HashOf(request).HashData(CanonicalizationAlgorithm.C14N10.CanonicalizeElement(signatureValue, includeComments: false, prefixList: null));
        ReadOnlyMemory<byte> token = GetToken(request, imprint, signingTime, "B-T", scope);

        XmlElement unsigned = Xades(Xades(qualifyingProperties, "UnsignedProperties"), "UnsignedSignatureProperties");
        XmlElement timestamp = Xades(unsigned, "SignatureTimeStamp");

        // An ODF package has all signatures in one document, where an identifier may occur once.
        string? owner = (signatureValue.ParentNode as XmlElement)?.GetAttribute("Id");
        timestamp.SetAttribute("Id", string.IsNullOrEmpty(owner) || owner == SignatureXml.SignatureId ? TimestampId : TimestampId + "_" + owner);
        AppendToken(timestamp, token);
        return (timestamp, token);
    }

    /// <summary>Gets the hash of the time-stamps of a request.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The algorithm.</returns>
    internal static DigestAlgorithm HashOf(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Hash == HashAlgorithmName.SHA384 ? DigestAlgorithm.Sha384
            : request.Hash == HashAlgorithmName.SHA512 ? DigestAlgorithm.Sha512
            : DigestAlgorithm.Sha256;
    }

    /// <summary>Obtains a token through the client of the caller and checks it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="imprint">The hash that the token is to be over.</param>
    /// <param name="signingTime">The signing time.</param>
    /// <param name="level">The level that needs the token, for the message.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The DER token.</returns>
    /// <exception cref="ArgumentException">The token is not one over the hash, or does not verify.</exception>
    internal static ReadOnlyMemory<byte> GetToken(SignatureRequest request, byte[] imprint, DateTimeOffset signingTime, string level, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        ReadOnlyMemory<byte> token = Request(request, imprint, scope.Cancellation);
        return TimestampTokenCheck.FindFault(token, imprint, request.Hash, request.Certificate, signingTime) is { } fault
            ? throw SignatureAlgorithmSelector.Refused(request.Certificate, "cannot sign at XAdES level " + level + ": the time-stamp token of the client " + fault)
            : token;
    }

    /// <summary>Appends the canonicalization and the token to a time-stamp element.</summary>
    /// <param name="timestamp">The element.</param>
    /// <param name="token">The DER token.</param>
    internal static void AppendToken(XmlElement timestamp, ReadOnlyMemory<byte> token)
    {
        SignatureXml.Algorithm(timestamp, "CanonicalizationMethod", CanonicalizationAlgorithm.C14N10Uri);
        Xades(timestamp, "EncapsulatedTimeStamp", Convert.ToBase64String(token.Span));
    }

    // The save is synchronous. The client runs on a pool thread, so that one that returns to a captured context cannot deadlock the save.
    private static ReadOnlyMemory<byte> Request(SignatureRequest request, byte[] imprint, CancellationToken cancellationToken)
    {
        ITimestampClient client = request.TimestampClient!;
        return Task.Run(() => client.GetTimestampTokenAsync(imprint, request.Hash, cancellationToken).AsTask(), cancellationToken).GetAwaiter().GetResult();
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}
