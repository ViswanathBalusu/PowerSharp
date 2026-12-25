// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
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
        if (TimestampTokenCheck.FindFault(token, imprint, request.Hash, request.Certificate, signingTime) is { } fault)
        {
            throw Refused(request, fault);
        }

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

    private static ArgumentException Refused(SignatureRequest request, string reason)
    {
        return SignatureAlgorithmSelector.Refused(request.Certificate, "cannot sign at XAdES level B-T: the time-stamp token of the client " + reason);
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}
