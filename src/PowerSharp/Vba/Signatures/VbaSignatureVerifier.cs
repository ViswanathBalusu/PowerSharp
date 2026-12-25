// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Vba.Signatures;

/// <summary>
/// Verifies the signatures of a loaded VBA project (T33.07.02, FR-VBA-122, FR-VBA-123): the CMS signature with its signer, the content hash of the scheme over the project as
/// it is stored, the time-stamp, and the certificate chain under the caller's policy ([MS-OSHARED] 2.3.2.4.6).
/// </summary>
/// <remarks>
/// <para>
/// Verification fails closed. A signature is <see cref="SignatureValidity.Valid"/> only when the signed hash is the one computed here, the signature value holds, the
/// certificate may sign code and its chain is trusted. An algorithm that is not known gives <see cref="SignatureValidity.Unsupported"/>, never a valid signature.
/// </para>
/// <para>
/// Office signs the legacy scheme with MD5 or SHA-1. Both are reported as weak and accepted only while <see cref="VerificationOptions.AllowSha1"/> says so; SHA-1 also
/// gives PS3307.
/// </para>
/// <para>
/// No signature that Office made was available for the tests. The algorithms follow the text of [MS-OVBA] 2.4.2 and [MS-OSHARED] 2.3.2; a project for which Office
/// differs from that text would be reported as changed, not as valid.
/// </para>
/// </remarks>
internal static class VbaSignatureVerifier
{
    private const string SpcIndirectDataOid = "1.3.6.1.4.1.311.2.1.4";
    private const string ContentTypeOid = "1.2.840.113549.1.9.3";
    private const string MessageDigestOid = "1.2.840.113549.1.9.4";
    private const string Rfc3161TokenOid = "1.3.6.1.4.1.311.3.3.1";
    private const string CodeSigningOid = "1.3.6.1.5.5.7.3.3";
    private const string TimeStampingOid = "1.3.6.1.5.5.7.3.8";
    private const string ExtendedKeyUsageOid = "2.5.29.37";
    private const int Md5Bytes = 16;

    /// <summary>Verifies the signatures of the project that a reader holds, as the file has it. The project of the presentation is not opened and its edits do not count.</summary>
    /// <param name="reader">The reader of the loaded project.</param>
    /// <param name="options">The caller's policy, or <see langword="null"/> for the defaults.</param>
    /// <returns>One result for each stored signature, the streams first; empty for a project that is not signed.</returns>
    /// <exception cref="ResourceLimitExceededException">A signature is larger than the security limits allow, or a stream of the project than its limits.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<VbaSignatureResult> Verify(VbaProjectReader reader, VerificationOptions? options)
    {
        ArgumentNullException.ThrowIfNull(reader);
        OperationScope scope = reader.Scope;
        IReadOnlyList<VbaProjectSignature> parts = reader.FindSignatureParts();
        using VbaProjectReader aside = reader.OpenAnother(scope);
        VbaProjectStorage? storage;
        try
        {
            storage = aside.GetProject()?.Storage;
        }
        catch (CorruptDocumentException)
        {
            // The project cannot be read, so nothing that signs it holds. Without a signature there is nothing to report here: opening the project says what is wrong.
            storage = null;
        }

        var signatures = new List<VbaProjectSignature>();
        if (storage is not null)
        {
            foreach (VbaPreservedEntry entry in storage.PreservedEntries)
            {
                if (entry.ParentPath.Length == 0 && entry.Entry is CfbStreamEntry stream && VbaSignatureLocator.SchemeOfStream(stream.Name) is { } scheme)
                {
                    signatures.Add(new VbaProjectSignature(scheme, stream.Name, isPart: false, () => Read(stream, scope)));
                }
            }

            signatures.Sort(static (left, right) => left.Scheme.CompareTo(right.Scheme));
        }

        signatures.AddRange(parts);
        var results = new List<VbaSignatureResult>(signatures.Count);
        foreach (VbaProjectSignature signature in signatures)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            results.Add(VerifyOne(signature, storage, options ?? new VerificationOptions(), scope));
        }

        return results;
    }

    private static VbaSignatureResult VerifyOne(VbaProjectSignature signature, VbaProjectStorage? storage, VerificationOptions options, OperationScope scope)
    {
        var problems = new SignatureVerifier.ProblemList();
        var outcome = new SignatureVerifier.Outcome();
        VbaSignatureResult result = new(SignatureValidity.Invalid, []) { Location = signature.Location };
        SignedCms? cms = null;
        SignerInfo? signer = null;
        VbaSignatureBlob? blob = null;
        VbaSignedDigest? signed = null;
        try
        {
            blob = VbaSignatureBlob.Read(signature.Data);
            if (blob is not null)
            {
                cms = new SignedCms();
                cms.Decode(blob.Signature.Span);
                signer = cms.SignerInfos.Count == 1 && string.Equals(cms.ContentInfo.ContentType.Value, SpcIndirectDataOid, StringComparison.Ordinal) ? cms.SignerInfos[0] : null;
                signed = VbaSignatureBlob.ReadDigest(cms.ContentInfo.Content);
            }
        }
        catch (Exception exception) when (exception is CryptographicException or CorruptDocumentException)
        {
            signer = null;
        }

        if (storage is null || cms is null || signer is null || signed is null || !HasRequiredAttributes(signer))
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
            return Finish(result, outcome, problems);
        }

        var others = new List<X509Certificate2>(cms.Certificates);
        List<X509Certificate2> stored = LoadStore(blob!);
        others.AddRange(stored);
        X509Certificate2? certificate = signer.Certificate ?? FindSigner(signer, stored);
        HashAlgorithmName? signerHash = HashOf(signer.DigestAlgorithm.Value);
        HashAlgorithmName? contentHash = HashOf(signed.AlgorithmOid);

        // [MS-OVBA] 2.4.2.3: the hash of the first scheme has 16 bytes, whatever algorithm the structure around it names.
        if (signature.Scheme == VbaSignatureScheme.Legacy && signed.Digest.Length == Md5Bytes)
        {
            contentHash = HashAlgorithmName.MD5;
        }

        CheckAlgorithms(contentHash, signerHash, signature, options, scope, problems, outcome);
        if (contentHash is { } algorithm)
        {
            try
            {
                VbaContentDigests content = VbaContentHasher.Compute(storage, signature.Scheme, algorithm, scope);
                bool matches = false;
                foreach (byte[] digest in content.Digests)
                {
                    matches |= CryptographicOperations.FixedTimeEquals(digest, signed.Digest);
                }

                if (matches)
                {
                    result = result with { CoveredParts = content.Covered, UncoveredParts = content.Uncovered };
                }
                else
                {
                    outcome.Fail(problems, SignatureProblemKind.ContentChanged, signature.Location);
                }
            }
            catch (CorruptDocumentException)
            {
                outcome.Fail(problems, SignatureProblemKind.ContentChanged, signature.Location);
            }
        }

        TimestampInfo? timestamp = null;
        if (certificate is null)
        {
            problems.Add(SignatureProblemKind.CertificateMissing);
            outcome.Unverifiable = true;
        }
        else
        {
            if (stored.Count > 0 && !Contains(stored, certificate))
            {
                // The store holds the certificate that made the signature ([MS-OSHARED] 2.3.2.1); a program that shows it would show another signer.
                outcome.Fail(problems, SignatureProblemKind.CertificateMismatch);
            }

            if (signerHash is not null)
            {
                CheckSignatureValue(signer, certificate, stored, problems, outcome);
            }

            if (!MayBeUsedFor(certificate, CodeSigningOid, isRequired: false))
            {
                outcome.Fail(problems, SignatureProblemKind.CertificateUntrusted);
            }

            DateTimeOffset now = options.VerificationTime ?? scope.TimeProvider.GetUtcNow();
            timestamp = CheckTimestamp(signer, others, options, now, problems, outcome);
            DateTimeOffset time = timestamp is { IsTrusted: true } trusted ? trusted.Time : now;
            SignatureVerifier.CheckChain(SignatureVerifier.EvaluateChain(certificate, options.ChainPolicy, time, others), problems, outcome);
        }

        return Finish(result, outcome, problems) with
        {
            Certificate = certificate,
            SigningTime = SigningTimeOf(signer),
            SignatureAlgorithm = KeyAlgorithmOf(certificate),
            DigestAlgorithm = contentHash?.Name ?? signed.AlgorithmOid,
            Timestamp = timestamp,
        };
    }

    private static VbaSignatureResult Finish(VbaSignatureResult result, SignatureVerifier.Outcome outcome, SignatureVerifier.ProblemList problems)
    {
        SignatureProblem[] found = problems.ToArray();
        return result with { Validity = SignatureVerifier.Resolve(outcome.Validity, found), Problems = Array.ConvertAll(found, static problem => problem.Kind) };
    }

    private static void CheckAlgorithms(
        HashAlgorithmName? contentHash,
        HashAlgorithmName? signerHash,
        VbaProjectSignature signature,
        VerificationOptions options,
        OperationScope scope,
        SignatureVerifier.ProblemList problems,
        SignatureVerifier.Outcome outcome)
    {
        if (contentHash is null || signerHash is null)
        {
            outcome.Unsupport(problems);
        }

        bool isSha1 = contentHash == HashAlgorithmName.SHA1 || signerHash == HashAlgorithmName.SHA1;
        if (isSha1)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.VBASignatureUsesSHA1, new DiagnosticLocation(PartName: signature.Location));
        }

        if (!isSha1 && contentHash != HashAlgorithmName.MD5 && signerHash != HashAlgorithmName.MD5)
        {
            return;
        }

        if (options.AllowSha1)
        {
            problems.Add(SignatureProblemKind.WeakAlgorithm);
        }
        else
        {
            outcome.Fail(problems, SignatureProblemKind.WeakAlgorithm);
        }
    }

    // PKCS #7 section 9.3 and 9.4: the digest of the content is in the signed attributes, and the signature value is over them.
    private static void CheckSignatureValue(
        SignerInfo signer, X509Certificate2 certificate, List<X509Certificate2> stored, SignatureVerifier.ProblemList problems, SignatureVerifier.Outcome outcome)
    {
        using (RSA? rsa = certificate.GetRSAPublicKey())
        using (ECDsa? ecdsa = rsa is null ? certificate.GetECDsaPublicKey() : null)
        {
            if (rsa is null && ecdsa is null)
            {
                outcome.Unsupport(problems);
                return;
            }
        }

        if (!Holds(signer, stored))
        {
            outcome.Fail(problems, SignatureProblemKind.SignatureValueInvalid);
        }
    }

    private static bool Holds(SignerInfo signer, List<X509Certificate2> extra)
    {
        try
        {
            signer.CheckSignature([.. extra], verifySignatureOnly: true);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // [MS-OSHARED] 2.3.2.4.5 and 2.3.2.4.6.2: a countersignature of PKCS #9, or the token of RFC 3161 that newer programs write in its place.
    private static TimestampInfo? CheckTimestamp(
        SignerInfo signer,
        List<X509Certificate2> others,
        VerificationOptions options,
        DateTimeOffset now,
        SignatureVerifier.ProblemList problems,
        SignatureVerifier.Outcome outcome)
    {
        X509Certificate2? authority = null;
        DateTimeOffset? time = null;
        HashAlgorithmName? hash = null;
        IEnumerable<X509Certificate2> chain = others;
        if (signer.CounterSignerInfos.Count > 0)
        {
            SignerInfo counter = signer.CounterSignerInfos[0];
            authority = counter.Certificate;
            time = SigningTimeOf(counter);
            hash = HashOf(counter.DigestAlgorithm.Value);
            if (authority is null || hash is null)
            {
                problems.Add(SignatureProblemKind.TimestampUntrusted);
                return null;
            }

            if (time is null || signer.CounterSignerInfos.Count > 1 || !Holds(counter, []))
            {
                outcome.Fail(problems, SignatureProblemKind.TimestampInvalid);
                return null;
            }
        }
        else if (AttributeOf(signer.UnsignedAttributes, Rfc3161TokenOid) is { } token)
        {
            if (token.Length > SecurityLimits.MaxTimestampTokenBytes || !Rfc3161TimestampToken.TryDecode(token, out Rfc3161TimestampToken? decoded, out int read) || read != token.Length)
            {
                outcome.Fail(problems, SignatureProblemKind.TimestampInvalid);
                return null;
            }

            hash = HashOf(decoded.TokenInfo.HashAlgorithmId.Value);
            if (hash is null)
            {
                problems.Add(SignatureProblemKind.TimestampUntrusted);
                return null;
            }

            try
            {
                if (!decoded.VerifySignatureForData(signer.GetSignature(), out authority, [.. others]))
                {
                    outcome.Fail(problems, SignatureProblemKind.TimestampInvalid);
                    return null;
                }
            }
            catch (CryptographicException)
            {
                outcome.Fail(problems, SignatureProblemKind.TimestampInvalid);
                return null;
            }

            time = decoded.TokenInfo.Timestamp;
            chain = [.. others, .. decoded.AsSignedCms().Certificates];
        }

        if (authority is null || time is null || hash is not { } name)
        {
            return null;
        }

        bool isWeak = name == HashAlgorithmName.MD5 || (name == HashAlgorithmName.SHA1 && !options.AllowSha1);
        bool isTrusted = !isWeak
            && MayBeUsedFor(authority, TimeStampingOid, isRequired: true)
            && SignatureVerifier.EvaluateChain(authority, options.ChainPolicy, now, chain) == ChainProblems.None;
        if (!isTrusted)
        {
            problems.Add(SignatureProblemKind.TimestampUntrusted);
        }

        return new TimestampInfo(time.Value, name, authority, isTrusted);
    }

    private static bool HasRequiredAttributes(SignerInfo signer)
    {
        if (AttributeOf(signer.SignedAttributes, ContentTypeOid) is null || AttributeOf(signer.SignedAttributes, MessageDigestOid) is null)
        {
            return false;
        }

        foreach (CryptographicAttributeObject attribute in signer.SignedAttributes)
        {
            if (string.Equals(attribute.Oid.Value, ContentTypeOid, StringComparison.Ordinal)
                && attribute.Values is [Pkcs9ContentType { ContentType.Value: SpcIndirectDataOid }])
            {
                return true;
            }
        }

        return false;
    }

    private static byte[]? AttributeOf(CryptographicAttributeObjectCollection attributes, string oid)
    {
        foreach (CryptographicAttributeObject attribute in attributes)
        {
            if (string.Equals(attribute.Oid.Value, oid, StringComparison.Ordinal) && attribute.Values.Count > 0)
            {
                return attribute.Values[0].RawData;
            }
        }

        return null;
    }

    private static DateTimeOffset? SigningTimeOf(SignerInfo signer)
    {
        foreach (CryptographicAttributeObject attribute in signer.SignedAttributes)
        {
            foreach (AsnEncodedData value in attribute.Values)
            {
                if (value is Pkcs9SigningTime time)
                {
                    try
                    {
                        return new DateTimeOffset(DateTime.SpecifyKind(time.SigningTime, DateTimeKind.Utc));
                    }
                    catch (CryptographicException)
                    {
                        return null;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Gets whether a certificate may be used for something. One without the extension may be used for everything, except where the format requires the usage.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="usage">The identifier of the extended key usage.</param>
    /// <param name="isRequired">Whether the certificate has to name the usage.</param>
    /// <returns>Whether it may.</returns>
    internal static bool MayBeUsedFor(X509Certificate2 certificate, string usage, bool isRequired)
    {
        foreach (X509Extension extension in certificate.Extensions)
        {
            if (!string.Equals(extension.Oid?.Value, ExtendedKeyUsageOid, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                foreach (Oid oid in new X509EnhancedKeyUsageExtension(extension, extension.Critical).EnhancedKeyUsages)
                {
                    if (string.Equals(oid.Value, usage, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            catch (CryptographicException)
            {
                // An extension that cannot be read allows nothing.
            }

            return false;
        }

        return !isRequired;
    }

    private static List<X509Certificate2> LoadStore(VbaSignatureBlob blob)
    {
        var certificates = new List<X509Certificate2>(blob.Certificates.Count);
        foreach (byte[] der in blob.Certificates)
        {
            try
            {
                certificates.Add(X509CertificateLoader.LoadCertificate(der));
            }
            catch (CryptographicException)
            {
                // As if it were absent: the certificate of the CMS signature decides.
            }
        }

        return certificates;
    }

    private static X509Certificate2? FindSigner(SignerInfo signer, List<X509Certificate2> candidates)
    {
        if (signer.SignerIdentifier.Value is not X509IssuerSerial identifier)
        {
            return null;
        }

        foreach (X509Certificate2 candidate in candidates)
        {
            if (string.Equals(candidate.SerialNumber, identifier.SerialNumber, StringComparison.OrdinalIgnoreCase)
                && string.Equals(candidate.IssuerName.Name, identifier.IssuerName, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool Contains(List<X509Certificate2> certificates, X509Certificate2 certificate)
    {
        foreach (X509Certificate2 candidate in certificates)
        {
            if (candidate.RawDataMemory.Span.SequenceEqual(certificate.RawDataMemory.Span))
            {
                return true;
            }
        }

        return false;
    }

    private static string KeyAlgorithmOf(X509Certificate2? certificate)
    {
        return certificate?.GetKeyAlgorithm() switch
        {
            null => string.Empty,
            "1.2.840.113549.1.1.1" => "RSA",
            "1.2.840.10045.2.1" => "ECDSA",
            "1.2.840.10040.4.1" => "DSA",
            string other => other,
        };
    }

    private static HashAlgorithmName? HashOf(string? oid)
    {
        return oid switch
        {
            "1.2.840.113549.2.5" => HashAlgorithmName.MD5,
            "1.3.14.3.2.26" => HashAlgorithmName.SHA1,
            "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
            "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
            "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
            _ => null,
        };
    }

    private static byte[] Read(CfbStreamEntry stream, OperationScope scope)
    {
        if (stream.Length > SecurityLimits.MaxSignaturePartBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(SignatureReadLimits.MaxPartBytesName), SecurityLimits.MaxSignaturePartBytes, stream.Length, new DiagnosticLocation(PartName: stream.Name));
        }

        byte[] bytes = new byte[(int)stream.Length];
        using Stream content = stream.OpenRead();
        content.ReadExactly(bytes);
        return bytes;
    }
}
