// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security.Signatures;

/// <summary>What revocation values say about a certificate at a time.</summary>
internal enum RevocationStatus
{
    /// <summary>No value that can be relied on says anything about the certificate at that time.</summary>
    Unknown,

    /// <summary>A value of the issuer says that the certificate was not revoked at that time.</summary>
    Good,

    /// <summary>A value of the issuer says that the certificate was revoked at that time.</summary>
    Revoked,
}

/// <summary>
/// The certificates, revocation lists and OCSP responses that a signature carries (T32.08.01, FR-SEC-121, FR-SEC-146), and what they prove about a
/// certificate. <see cref="X509Chain"/> cannot be given revocation data, so this reads it: RFC 5280 section 5 and RFC 6960 section 4.2.
/// </summary>
/// <remarks>
/// <para>
/// The values stand in the unsigned part of a signature, so everyone may have put them there. Each counts only when it is signed by the issuer of the
/// certificate in question, or for OCSP by a responder that this issuer certified for it (RFC 6960 section 4.2.2.2). Whether the issuer itself is trusted is
/// decided by the chain.
/// </para>
/// <para>
/// A value proves that a certificate was not revoked at a time when it was issued at or after that time, or is still in force then. One that was issued after
/// the certificate expired proves nothing, because an issuer may drop expired certificates. A list with a critical extension is not used, which excludes
/// partial and delta lists; neither is a value signed with SHA-1 or RSA-PSS. What cannot be used leaves the status unknown, never good.
/// </para>
/// </remarks>
internal sealed class RevocationEvidence : IDisposable
{
    /// <summary>The most certificates, lists and responses, of each kind; more are ignored.</summary>
    internal const int MaxValues = 64;

    private const string DeltaIndicatorOid = "2.5.29.27";
    private const string IssuingDistributionPointOid = "2.5.29.28";
    private const string OcspBasicOid = "1.3.6.1.5.5.7.48.1.1";
    private const string OcspSigningOid = "1.3.6.1.5.5.7.3.9";

    private readonly List<X509Certificate2> _certificates = [];
    private readonly List<RevocationList> _lists = [];
    private readonly List<OcspAnswer> _answers = [];

    // Not fields: a field of a type of another assembly has to be loaded with the class.
    private static Asn1Tag Context0 => new(TagClass.ContextSpecific, 0);

    private static Asn1Tag Context1 => new(TagClass.ContextSpecific, 1);

    private static Asn1Tag Context2 => new(TagClass.ContextSpecific, 2);

    /// <summary>Gets the certificates. They are untrusted.</summary>
    internal IReadOnlyList<X509Certificate2> Certificates => _certificates;

    /// <summary>Adds a certificate.</summary>
    /// <param name="der">The DER bytes.</param>
    /// <returns>Whether it is one and was added.</returns>
    internal bool TryAddCertificate(ReadOnlySpan<byte> der)
    {
        if (_certificates.Count == MaxValues || der.Length > SecurityLimits.MaxCertificateBytes)
        {
            return false;
        }

        try
        {
            _certificates.Add(X509CertificateLoader.LoadCertificate(der));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>Adds a revocation list.</summary>
    /// <param name="der">The DER bytes, which are kept.</param>
    /// <returns>Whether it is one and was added.</returns>
    internal bool TryAddList(ReadOnlyMemory<byte> der)
    {
        try
        {
            if (_lists.Count == MaxValues)
            {
                return false;
            }

            _lists.Add(ReadList(der));
            return true;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>Adds an OCSP response.</summary>
    /// <param name="der">The DER bytes, which are kept.</param>
    /// <returns>Whether it is a successful basic response and was added.</returns>
    internal bool TryAddResponse(ReadOnlyMemory<byte> der)
    {
        try
        {
            if (_answers.Count == MaxValues || ReadResponse(der) is not { } answer)
            {
                return false;
            }

            _answers.Add(answer);
            return true;
        }
        catch (Exception exception) when (exception is AsnContentException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>Tells what the values say about a certificate.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">The certificate of its issuer.</param>
    /// <param name="time">The time in question.</param>
    /// <param name="now">The time of the verification; a value from after it is not used.</param>
    /// <returns>The status. One usable value that says revoked outweighs every other.</returns>
    internal RevocationStatus Check(X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset time, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(issuer);
        RevocationStatus result = RevocationStatus.Unknown;
        foreach (RevocationList list in _lists)
        {
            Add(() => CheckList(list, certificate, issuer, time, now));
        }

        foreach (OcspAnswer answer in _answers)
        {
            Add(() => CheckAnswer(answer, certificate, issuer, time, now));
        }

        return result;

        void Add(Func<RevocationStatus> check)
        {
            if (result == RevocationStatus.Revoked)
            {
                return;
            }

            try
            {
                RevocationStatus status = check();
                result = status == RevocationStatus.Unknown ? result : status;
            }
            catch (Exception exception) when (exception is AsnContentException or CryptographicException)
            {
                // A value that turns out not to be readable proves nothing.
            }
        }
    }

    /// <summary>Tells whether a certificate is signed by the key of another one that names its issuer.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="issuer">The certificate that may be that of its issuer.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsIssuedBy(X509Certificate2 certificate, X509Certificate2 issuer)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(issuer);
        try
        {
            return CryptographicOperations.FixedTimeEquals(certificate.IssuerName.RawData, issuer.SubjectName.RawData) && IsSignedBy(ReadSigned(certificate.RawDataMemory), issuer);
        }
        catch (Exception exception) when (exception is AsnContentException or CryptographicException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (X509Certificate2 certificate in _certificates)
        {
            certificate.Dispose();
        }

        foreach (OcspAnswer answer in _answers)
        {
            foreach (X509Certificate2 certificate in answer.Certificates)
            {
                certificate.Dispose();
            }
        }
    }

    private static RevocationStatus CheckList(RevocationList list, X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset time, DateTimeOffset now)
    {
        if (!list.IsUsable || list.ThisUpdate > now || !CryptographicOperations.FixedTimeEquals(list.Issuer.Span, certificate.IssuerName.RawData) || !MaySignLists(issuer) || !IsSignedBy(list.Signed, issuer))
        {
            return RevocationStatus.Unknown;
        }

        DateTimeOffset? revoked = null;
        if (!list.Entries.IsEmpty)
        {
            AsnReader entries = new AsnReader(list.Entries, AsnEncodingRules.DER).ReadSequence();
            while (entries.HasData)
            {
                AsnReader entry = entries.ReadSequence();
                bool isSubject = IsSerialNumberOf(entry.ReadIntegerBytes().Span, certificate);
                DateTimeOffset date = ReadTime(entry);
                if (entry.HasData && HasUnknownExtension(entry))
                {
                    // RFC 5280 section 5.3: the whole list is not used, because the entry may stand for the certificate of another issuer.
                    return RevocationStatus.Unknown;
                }

                if (isSubject)
                {
                    revoked = date;
                }
            }
        }

        return Decide(revoked, list.ThisUpdate, list.NextUpdate, certificate, time);
    }

    private RevocationStatus CheckAnswer(OcspAnswer answer, X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset time, DateTimeOffset now)
    {
        OcspStatus? found = null;
        foreach (OcspStatus status in answer.Statuses)
        {
            if (IsSerialNumberOf(status.SerialNumber.Span, certificate)
                && CryptographicOperations.FixedTimeEquals(status.Hash.HashData(certificate.IssuerName.RawData), status.IssuerNameHash)
                && CryptographicOperations.FixedTimeEquals(status.Hash.HashData(issuer.PublicKey.EncodedKeyValue.RawData), status.IssuerKeyHash)
                && (found is null || status.ThisUpdate > found.ThisUpdate))
            {
                found = status;
            }
        }

        return found is null || found.IsUnknown || found.ThisUpdate > now || !IsAuthorized(answer, issuer)
            ? RevocationStatus.Unknown
            : Decide(found.Revoked, found.ThisUpdate, found.NextUpdate, certificate, time);
    }

    private static RevocationStatus Decide(DateTimeOffset? revoked, DateTimeOffset thisUpdate, DateTimeOffset? nextUpdate, X509Certificate2 certificate, DateTimeOffset time)
    {
        if (revoked <= time)
        {
            return RevocationStatus.Revoked;
        }

        return thisUpdate.UtcDateTime <= certificate.NotAfter.ToUniversalTime() && (thisUpdate >= time || nextUpdate >= time) ? RevocationStatus.Good : RevocationStatus.Unknown;
    }

    // RFC 6960 section 4.2.2.2: the issuer itself, or a certificate for signing OCSP responses that the issuer signed.
    private bool IsAuthorized(OcspAnswer answer, X509Certificate2 issuer)
    {
        if (IsSignedBy(answer.Signed, issuer))
        {
            return true;
        }

        foreach (IReadOnlyList<X509Certificate2> candidates in (IReadOnlyList<X509Certificate2>[])[answer.Certificates, _certificates])
        {
            foreach (X509Certificate2 responder in candidates)
            {
                if (answer.ProducedAt.UtcDateTime >= responder.NotBefore.ToUniversalTime()
                    && answer.ProducedAt.UtcDateTime <= responder.NotAfter.ToUniversalTime()
                    && MaySignResponses(responder)
                    && IsIssuedBy(responder, issuer)
                    && IsSignedBy(answer.Signed, responder))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // RFC 5280 section 6.3.3 step f.
    private static bool MaySignLists(X509Certificate2 issuer)
    {
        foreach (X509Extension extension in issuer.Extensions)
        {
            if (extension is X509KeyUsageExtension usage)
            {
                return (usage.KeyUsages & X509KeyUsageFlags.CrlSign) != 0;
            }
        }

        return true;
    }

    private static bool MaySignResponses(X509Certificate2 responder)
    {
        foreach (X509Extension extension in responder.Extensions)
        {
            if (extension is X509EnhancedKeyUsageExtension usage)
            {
                foreach (Oid oid in usage.EnhancedKeyUsages)
                {
                    if (string.Equals(oid.Value, OcspSigningOid, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // CertificateList (RFC 5280 section 5.1).
    private static RevocationList ReadList(ReadOnlyMemory<byte> der)
    {
        SignedBytes signed = ReadSigned(der);
        AsnReader fields = new AsnReader(signed.Content, AsnEncodingRules.DER).ReadSequence();
        if (fields.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
        {
            _ = fields.ReadInteger();
        }

        bool isUsable = CryptographicOperations.FixedTimeEquals(fields.ReadEncodedValue().Span, signed.Algorithm.Span);
        ReadOnlyMemory<byte> issuer = fields.ReadEncodedValue();
        DateTimeOffset thisUpdate = ReadTime(fields);
        DateTimeOffset? nextUpdate = fields.HasData && IsTime(fields.PeekTag()) ? ReadTime(fields) : null;
        ReadOnlyMemory<byte> entries = fields.HasData && fields.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence) ? fields.ReadEncodedValue() : default;
        if (fields.HasData)
        {
            isUsable &= !HasUnknownExtension(fields.ReadSequence(Context0));
        }

        fields.ThrowIfNotEmpty();
        return new RevocationList(signed, issuer, thisUpdate, nextUpdate, entries, isUsable);
    }

    // OCSPResponse (RFC 6960 section 4.2.1); null for one that is not successful, not basic, or has a critical extension.
    private static OcspAnswer? ReadResponse(ReadOnlyMemory<byte> der)
    {
        var root = new AsnReader(der, AsnEncodingRules.DER);
        AsnReader response = root.ReadSequence();
        root.ThrowIfNotEmpty();
        if (response.ReadEnumeratedBytes().Span is not [0] || !response.HasData)
        {
            return null;
        }

        AsnReader body = response.ReadSequence(Context0).ReadSequence();
        if (!string.Equals(body.ReadObjectIdentifier(), OcspBasicOid, StringComparison.Ordinal))
        {
            return null;
        }

        SignedBytes signed = ReadSigned(body.ReadOctetString(), out AsnReader rest);
        AsnReader fields = new AsnReader(signed.Content, AsnEncodingRules.DER).ReadSequence();
        if (fields.PeekTag().HasSameClassAndValue(Context0))
        {
            _ = fields.ReadEncodedValue();
        }

        if (!fields.PeekTag().HasSameClassAndValue(Context1) && !fields.PeekTag().HasSameClassAndValue(Context2))
        {
            return null;
        }

        _ = fields.ReadEncodedValue();
        DateTimeOffset producedAt = fields.ReadGeneralizedTime();
        AsnReader responses = fields.ReadSequence();
        if (fields.HasData && HasUnknownExtension(fields.ReadSequence(Context1)))
        {
            return null;
        }

        var statuses = new List<OcspStatus>();
        while (responses.HasData)
        {
            if (ReadStatus(responses.ReadSequence()) is { } status)
            {
                statuses.Add(status);
            }
        }

        var certificates = new List<X509Certificate2>();
        if (rest.HasData)
        {
            AsnReader carried = rest.ReadSequence(Context0).ReadSequence();
            while (carried.HasData && certificates.Count < SecurityLimits.MaxChainLength)
            {
                certificates.Add(X509CertificateLoader.LoadCertificate(carried.ReadEncodedValue().Span));
            }
        }

        return new OcspAnswer(signed, producedAt, statuses, certificates);
    }

    // SingleResponse; null when the certificate is named with a hash that is not known here, or a critical extension stands beside it.
    private static OcspStatus? ReadStatus(AsnReader single)
    {
        AsnReader id = single.ReadSequence();
        string hashOid = id.ReadSequence().ReadObjectIdentifier();
        byte[] nameHash = id.ReadOctetString();
        byte[] keyHash = id.ReadOctetString();
        ReadOnlyMemory<byte> serial = id.ReadIntegerBytes();

        DateTimeOffset? revoked = null;
        bool isUnknown = false;
        Asn1Tag tag = single.PeekTag();
        if (tag.HasSameClassAndValue(Context1))
        {
            revoked = single.ReadSequence(Context1).ReadGeneralizedTime();
        }
        else
        {
            isUnknown = !tag.HasSameClassAndValue(Context0);
            _ = single.ReadEncodedValue();
        }

        DateTimeOffset thisUpdate = single.ReadGeneralizedTime();
        DateTimeOffset? nextUpdate = single.HasData && single.PeekTag().HasSameClassAndValue(Context0) ? single.ReadSequence(Context0).ReadGeneralizedTime() : null;
        return (single.HasData && HasUnknownExtension(single.ReadSequence(Context1))) || !XadesVerifier.TryGetHash(hashOid, out DigestAlgorithm? hash)
            ? null
            : new OcspStatus(hash!, nameHash, keyHash, serial, isUnknown, revoked, thisUpdate, nextUpdate);
    }

    // Extensions. A partial or a delta list is not used even where its extension is wrongly not marked as critical: a certificate that is missing in it may be revoked.
    private static bool HasUnknownExtension(AsnReader reader)
    {
        AsnReader extensions = reader.ReadSequence();
        bool isUnknown = false;
        while (extensions.HasData)
        {
            AsnReader extension = extensions.ReadSequence();
            string oid = extension.ReadObjectIdentifier();
            isUnknown |= extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && extension.ReadBoolean();
            isUnknown |= oid is DeltaIndicatorOid or IssuingDistributionPointOid;
        }

        return isUnknown;
    }

    private static bool IsSerialNumberOf(ReadOnlySpan<byte> number, X509Certificate2 certificate)
    {
        return new BigInteger(number, isBigEndian: true) == new BigInteger(certificate.SerialNumberBytes.Span, isBigEndian: true);
    }

    private static bool IsTime(Asn1Tag tag)
    {
        return tag.HasSameClassAndValue(Asn1Tag.UtcTime) || tag.HasSameClassAndValue(Asn1Tag.GeneralizedTime);
    }

    private static DateTimeOffset ReadTime(AsnReader reader)
    {
        return reader.PeekTag().HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime() : reader.ReadGeneralizedTime();
    }

    private static SignedBytes ReadSigned(ReadOnlyMemory<byte> der)
    {
        SignedBytes signed = ReadSigned(der, out AsnReader rest);
        rest.ThrowIfNotEmpty();
        return signed;
    }

    // Certificate, CertificateList and BasicOCSPResponse start alike: what is signed, the algorithm, the signature.
    private static SignedBytes ReadSigned(ReadOnlyMemory<byte> der, out AsnReader rest)
    {
        var root = new AsnReader(der, AsnEncodingRules.DER);
        rest = root.ReadSequence();
        root.ThrowIfNotEmpty();
        ReadOnlyMemory<byte> content = rest.ReadEncodedValue();
        ReadOnlyMemory<byte> algorithm = rest.ReadEncodedValue();
        byte[] signature = rest.ReadBitString(out int unused);
        return unused == 0 ? new SignedBytes(content, algorithm, signature) : throw new AsnContentException();
    }

    // The algorithms of RFC 4055 section 5 and RFC 5758 section 3.2.
    private static bool IsSignedBy(SignedBytes signed, X509Certificate2 signer)
    {
        string oid = new AsnReader(signed.Algorithm, AsnEncodingRules.DER).ReadSequence().ReadObjectIdentifier();
        (HashAlgorithmName Hash, bool IsRsa)? method = oid switch
        {
            "1.2.840.113549.1.1.11" => (HashAlgorithmName.SHA256, true),
            "1.2.840.113549.1.1.12" => (HashAlgorithmName.SHA384, true),
            "1.2.840.113549.1.1.13" => (HashAlgorithmName.SHA512, true),
            "1.2.840.10045.4.3.2" => (HashAlgorithmName.SHA256, false),
            "1.2.840.10045.4.3.3" => (HashAlgorithmName.SHA384, false),
            "1.2.840.10045.4.3.4" => (HashAlgorithmName.SHA512, false),
            _ => null,
        };
        if (method is not { } known)
        {
            return false;
        }

        try
        {
            if (known.IsRsa)
            {
                using RSA? rsa = signer.GetRSAPublicKey();
                return rsa?.VerifyData(signed.Content.Span, signed.Signature, known.Hash, RSASignaturePadding.Pkcs1) == true;
            }

            using ECDsa? ecdsa = signer.GetECDsaPublicKey();
            return ecdsa?.VerifyData(signed.Content.Span, signed.Signature, known.Hash, DSASignatureFormat.Rfc3279DerSequence) == true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private sealed record SignedBytes(ReadOnlyMemory<byte> Content, ReadOnlyMemory<byte> Algorithm, byte[] Signature);

    private sealed record RevocationList(
        SignedBytes Signed, ReadOnlyMemory<byte> Issuer, DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, ReadOnlyMemory<byte> Entries, bool IsUsable);

    private sealed record OcspAnswer(SignedBytes Signed, DateTimeOffset ProducedAt, List<OcspStatus> Statuses, List<X509Certificate2> Certificates);

    private sealed record OcspStatus(
        DigestAlgorithm Hash,
        byte[] IssuerNameHash,
        byte[] IssuerKeyHash,
        ReadOnlyMemory<byte> SerialNumber,
        bool IsUnknown,
        DateTimeOffset? Revoked,
        DateTimeOffset ThisUpdate,
        DateTimeOffset? NextUpdate);
}
