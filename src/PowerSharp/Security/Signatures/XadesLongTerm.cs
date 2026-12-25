// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// The certificate and revocation values of a XAdES signature of level B-LT (T32.08.01, FR-SEC-146; ETSI EN 319 132-1 V1.3.1 clauses 5.4.2, 5.4.3 and 5.5.1):
/// asks the caller for them, checks them and stores them, and reads them back for the verification.
/// </summary>
/// <remarks>
/// The values for the signing certificate go into <c>CertificateValues</c> and <c>RevocationValues</c>, those for the time-stamp into the
/// <c>TimeStampValidationData</c> that follows it immediately (clause 5.5.1.2). A value that the signature or the token already has is not repeated.
/// </remarks>
internal static class XadesLongTerm
{
    private const int MaxElements = 3 * RevocationEvidence.MaxValues;

    /// <summary>Obtains the validation data of a signature and of its time-stamp and appends them to the unsigned properties.</summary>
    /// <param name="timestamp">The <c>SignatureTimeStamp</c> element, the last of the unsigned signature properties.</param>
    /// <param name="token">Its token.</param>
    /// <param name="request">The request.</param>
    /// <param name="signingTime">The signing time.</param>
    /// <param name="scope">The operation.</param>
    /// <exception cref="ArgumentException">A value cannot be read, or what the validation of a certificate needs is missing or says that it is revoked.</exception>
    internal static void Append(XmlElement timestamp, ReadOnlyMemory<byte> token, SignatureRequest request, DateTimeOffset signingTime, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(timestamp);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        var unsigned = (XmlElement)timestamp.ParentNode!;
        var written = new HashSet<string>(StringComparer.Ordinal) { Convert.ToBase64String(request.Certificate.RawData) };

        SignatureValidationData own = Request(request, [request.Certificate], scope.Cancellation);
        Require(request, request.Certificate, [], own, signingTime);

        var stamp = new SignedCms();
        stamp.Decode(token.Span);
        X509Certificate2Collection carried = stamp.Certificates;
        SignatureValidationData theirs;
        try
        {
            using X509Certificate2 authority = stamp.SignerInfos[0].Certificate!;
            var chain = new List<X509Certificate2>(carried.Count);
            foreach (X509Certificate2 certificate in carried)
            {
                chain.Insert(certificate.Equals(authority) ? 0 : chain.Count, certificate);
            }

            theirs = Request(request, chain, scope.Cancellation);
            Rfc3161TimestampTokenInfo info = Rfc3161TimestampTokenInfo.TryDecode(stamp.ContentInfo.Content, out Rfc3161TimestampTokenInfo? decoded, out _)
                ? decoded
                : throw Refused(request, "cannot be read back from the time-stamp");
            Require(request, authority, chain, theirs, info.Timestamp);
        }
        finally
        {
            foreach (X509Certificate2 certificate in carried)
            {
                _ = written.Add(Convert.ToBase64String(certificate.RawData));
                certificate.Dispose();
            }
        }

        // The own values come first in what is not to be repeated, although the container of the time-stamp stands before them.
        var holder = (XmlElement)unsigned.CloneNode(deep: false);
        WriteCertificates(holder, own.Certificates, written);
        WriteRevocations(holder, own, written);
        XmlElement container = SignatureXml.Append(unsigned, "xa", "TimeStampValidationData", XadesVerifier.Xades141Namespace);
        SignatureXml.Declare(container);
        WriteCertificates(container, theirs.Certificates, written);
        WriteRevocations(container, theirs, written);
        while (holder.FirstChild is { } value)
        {
            _ = unsigned.AppendChild(value);
        }
    }

    /// <summary>Reads the values from the unsigned properties of a signature.</summary>
    /// <param name="unsigned">The <c>UnsignedSignatureProperties</c> element.</param>
    /// <returns>The values that can be read; they are untrusted. The caller disposes them.</returns>
    internal static RevocationEvidence Read(XmlElement unsigned)
    {
        ArgumentNullException.ThrowIfNull(unsigned);
        var evidence = new RevocationEvidence();
        int count = 0;
        Visit(unsigned, depth: 0);
        return evidence;

        // UnsignedSignatureProperties, TimeStampValidationData or AnyValidationData, CertificateValues or RevocationValues, CRLValues or OCSPValues, the value.
        void Visit(XmlElement parent, int depth)
        {
            for (XmlNode? child = parent.FirstChild; child is not null && count < MaxElements; child = child.NextSibling)
            {
                if (child is not XmlElement element)
                {
                    continue;
                }

                bool is132 = string.Equals(element.NamespaceURI, XadesVerifier.Xades132Namespace, StringComparison.Ordinal);
                bool is141 = string.Equals(element.NamespaceURI, XadesVerifier.Xades141Namespace, StringComparison.Ordinal);
                switch (element.LocalName)
                {
                    case "TimeStampValidationData" or "AnyValidationData" when is141 && depth == 0:
                    case "CertificateValues" or "RevocationValues" when is132 && depth <= 1:
                    case "CRLValues" or "OCSPValues" when is132 && depth is 1 or 2:
                        Visit(element, depth + 1);
                        break;
                    case "EncapsulatedX509Certificate" when is132 && depth > 0 && Decode(element) is { } certificate:
                        _ = evidence.TryAddCertificate(certificate);
                        break;
                    case "EncapsulatedCRLValue" when is132 && depth > 0 && Decode(element) is { } list:
                        _ = evidence.TryAddList(list);
                        break;
                    case "EncapsulatedOCSPValue" when is132 && depth > 0 && Decode(element) is { } response:
                        _ = evidence.TryAddResponse(response);
                        break;
                    default:
                        break;
                }
            }
        }

        byte[]? Decode(XmlElement element)
        {
            count++;
            if (element.GetAttributeNode("Encoding") is { } encoding && !string.Equals(encoding.Value, XadesVerifier.DerEncoding, StringComparison.Ordinal))
            {
                return null;
            }

            string text = element.InnerText;
            byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
            return Convert.TryFromBase64String(text, buffer, out int written) ? buffer[..written] : null;
        }
    }

    // The save is synchronous. The callback runs on a pool thread, so that one that returns to a captured context cannot deadlock the save.
    private static SignatureValidationData Request(SignatureRequest request, IReadOnlyList<X509Certificate2> chain, CancellationToken cancellationToken)
    {
        return Task.Run(() => request.ValidationData!(chain, cancellationToken).AsTask(), cancellationToken).GetAwaiter().GetResult() ?? new SignatureValidationData([], [], []);
    }

    // Clause 5.4: the certificates up to the trust anchor, and a revocation value for each except the anchor. The anchor is the self-issued certificate, or the
    // one whose issuer the caller did not give; the signing certificate itself is one only when it is self-issued.
    private static void Require(SignatureRequest request, X509Certificate2 leaf, IReadOnlyList<X509Certificate2> known, SignatureValidationData data, DateTimeOffset time)
    {
        using var evidence = new RevocationEvidence();
        foreach (ReadOnlyMemory<byte> certificate in data.Certificates ?? [])
        {
            Accept(evidence.TryAddCertificate(certificate.Span), "certificate that is not a DER certificate of at most 64 KiB");
        }

        foreach (ReadOnlyMemory<byte> list in data.Crls ?? [])
        {
            Accept(evidence.TryAddList(list), "revocation list that is not a DER list of RFC 5280");
        }

        foreach (ReadOnlyMemory<byte> response in data.OcspResponses ?? [])
        {
            Accept(evidence.TryAddResponse(response), "OCSP response that is not a successful DER response of RFC 6960");
        }

        List<X509Certificate2> candidates = [.. known, .. evidence.Certificates];
        X509Certificate2 current = leaf;
        for (int i = 0; i < SecurityLimits.MaxChainLength && !CryptographicOperations.FixedTimeEquals(current.IssuerName.RawData, current.SubjectName.RawData); i++)
        {
            X509Certificate2? issuer = candidates.Find(candidate => RevocationEvidence.IsIssuedBy(current, candidate));
            if (issuer is null)
            {
                if (ReferenceEquals(current, leaf))
                {
                    throw Refused(request, $"has no certificate of the issuer '{current.Issuer}'");
                }

                return;
            }

            switch (evidence.Check(current, issuer, time, DateTimeOffset.MaxValue))
            {
                case RevocationStatus.Good:
                    current = issuer;
                    break;
                case RevocationStatus.Revoked:
                    throw Refused(request, $"says that the certificate '{current.Subject}' is revoked");
                default:
                    throw Refused(request, $"has no OCSP response or revocation list that '{current.Issuer}' signed and that shows the status of the certificate '{current.Subject}'");
            }
        }

        void Accept(bool accepted, string fault)
        {
            if (!accepted)
            {
                throw Refused(request, FormattableString.Invariant($"has a {fault}, or more than {RevocationEvidence.MaxValues} of them"));
            }
        }
    }

    private static void WriteCertificates(XmlElement parent, IReadOnlyList<ReadOnlyMemory<byte>>? values, HashSet<string> written)
    {
        XmlElement list = Xades(parent, "CertificateValues");
        Write(list, "EncapsulatedX509Certificate", values, written);
    }

    private static void WriteRevocations(XmlElement parent, SignatureValidationData data, HashSet<string> written)
    {
        XmlElement values = Xades(parent, "RevocationValues");
        foreach ((string container, string name, IReadOnlyList<ReadOnlyMemory<byte>>? items) in ((string, string, IReadOnlyList<ReadOnlyMemory<byte>>?)[])
            [("CRLValues", "EncapsulatedCRLValue", data.Crls), ("OCSPValues", "EncapsulatedOCSPValue", data.OcspResponses)])
        {
            // The lists of the schema are not empty.
            XmlElement list = Xades(values, container);
            Write(list, name, items, written);
            if (!list.HasChildNodes)
            {
                _ = values.RemoveChild(list);
            }
        }
    }

    private static void Write(XmlElement parent, string name, IReadOnlyList<ReadOnlyMemory<byte>>? values, HashSet<string> written)
    {
        foreach (ReadOnlyMemory<byte> value in values ?? [])
        {
            string text = Convert.ToBase64String(value.Span);
            if (written.Add(text))
            {
                Xades(parent, name, text);
            }
        }
    }

    private static ArgumentException Refused(SignatureRequest request, string reason)
    {
        return SignatureAlgorithmSelector.Refused(request.Certificate, "cannot sign with validation data (XAdES level B-LT): the data of the caller " + reason);
    }

    private static XmlElement Xades(XmlNode parent, string name, string? text = null)
    {
        return SignatureXml.Append(parent, "xd", name, XadesVerifier.Xades132Namespace, text);
    }
}
