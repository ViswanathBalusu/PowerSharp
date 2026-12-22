// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Security;

/// <summary>The kind of a digital signature of a presentation (spec 32 section 3.3).</summary>
public enum SignatureKind
{
    /// <summary>An XML-DSig signature of an OPC package (PPTX), ECMA-376 Part 2.</summary>
    OpcXmlDsig,

    /// <summary>An XML-DSig signature of a binary PPT file ([MS-OFFCRYPTO] 2.5).</summary>
    BinaryXmlDsig,

    /// <summary>A CryptoAPI signature of a binary PPT file ([MS-OFFCRYPTO] 2.5).</summary>
    BinaryCryptoApi,

    /// <summary>An XML-DSig signature of an ODF package.</summary>
    OdfXmlDsig,

    /// <summary>The signature of a VBA project.</summary>
    VbaProject,
}

/// <summary>The outcome of the verification of a signature (FR-SEC-119).</summary>
public enum SignatureValidity
{
    /// <summary>Every check passed: the signed content is unchanged, the signature value verifies, and the certificate chains to a trust anchor of the caller's policy.</summary>
    Valid,

    /// <summary>A check failed: <see cref="DigitalSignature.Problems"/> says which. An invalid signature must not be trusted.</summary>
    Invalid,

    /// <summary>
    /// The signature could not be checked completely and nothing failed: the certificate is missing, or its revocation status is not known offline.
    /// It must not be trusted.
    /// </summary>
    Unverified,

    /// <summary>The signature uses an algorithm that the verifier does not support (PS3204), and nothing else failed. It must not be trusted.</summary>
    Unsupported,
}

/// <summary>A kind of problem that the verification of a signature found (FR-SEC-119).</summary>
public enum SignatureProblemKind
{
    /// <summary>Signed content changed after signing: a part (named by <see cref="SignatureProblem.Part"/>) or an object of the signature no longer has its signed digest, or a signed part is gone.</summary>
    ContentChanged,

    /// <summary>The signature value does not verify with the public key of the signing certificate.</summary>
    SignatureValueInvalid,

    /// <summary>The signature is not in the form of an OPC signature, or breaks a signature-wrapping rule (FR-SEC-234); it is not verified further.</summary>
    MalformedSignature,

    /// <summary>The signature carries no signing certificate that can be read (FR-SEC-115), so its value cannot be checked.</summary>
    CertificateMissing,

    /// <summary>The XAdES signed properties name another certificate than the one that signed.</summary>
    CertificateMismatch,

    /// <summary>The certificate does not chain to a trust anchor of the caller's policy, or the chain breaks another rule of the policy.</summary>
    CertificateUntrusted,

    /// <summary>A certificate of the chain was not valid at the time of evaluation (expired or not yet valid).</summary>
    CertificateExpired,

    /// <summary>A certificate of the chain is revoked, by revocation data that the caller supplied.</summary>
    CertificateRevoked,

    /// <summary>The revocation status of a certificate of the chain is not known from the data available offline (FR-SEC-121).</summary>
    RevocationUnknown,

    /// <summary>The signature uses SHA-1 (PS3205): accepted as weak when <see cref="VerificationOptions.AllowSha1"/> is set, a failure otherwise.</summary>
    WeakAlgorithm,

    /// <summary>The signature uses an algorithm or transform that the verifier does not support (PS3204).</summary>
    UnsupportedAlgorithm,

    /// <summary>A signature time-stamp is not a valid RFC 3161 token over the signature value.</summary>
    TimestampInvalid,

    /// <summary>A signature time-stamp cannot be relied on: its authority is not trusted under the caller's policy, or it cannot be checked. Its time is not used.</summary>
    TimestampUntrusted,

    /// <summary>The signature does not cover the whole document as the Office signing profile requires (FR-SEC-120).</summary>
    IncompleteCoverage,
}

/// <summary>One problem that the verification of a signature found (FR-SEC-119).</summary>
public sealed class SignatureProblem
{
    internal SignatureProblem(SignatureProblemKind kind, string? part)
    {
        Kind = kind;
        Part = part;
    }

    /// <summary>Gets the kind of problem.</summary>
    public SignatureProblemKind Kind { get; }

    /// <summary>Gets the name of the part concerned, such as <c>/ppt/slides/slide1.xml</c>, or <see langword="null"/> when the problem is not about one part.</summary>
    public string? Part { get; }

    /// <summary>Describes the problem.</summary>
    /// <returns>The kind, and the part when there is one.</returns>
    public override string ToString()
    {
        return Part is null ? Kind.ToString() : Kind + " " + Part;
    }
}

/// <summary>The signature time-stamp of a signature that was used or found (FR-SEC-115, FR-SEC-118).</summary>
public sealed class TimestampInfo
{
    internal TimestampInfo(DateTimeOffset time, HashAlgorithmName hashAlgorithm, X509Certificate2? authority, bool isTrusted)
    {
        Time = time;
        HashAlgorithm = hashAlgorithm;
        Authority = authority;
        IsTrusted = isTrusted;
    }

    /// <summary>Gets the time of the token (its <c>genTime</c>).</summary>
    public DateTimeOffset Time { get; }

    /// <summary>Gets the hash of the message imprint of the token.</summary>
    public HashAlgorithmName HashAlgorithm { get; }

    /// <summary>Gets the certificate of the time-stamping authority whose signature of the token verified.</summary>
    public X509Certificate2? Authority { get; }

    /// <summary>
    /// Gets a value indicating whether the token verified and its authority chains to a trust anchor of the caller's policy; only then is
    /// <see cref="Time"/> the time at which the signing certificate was evaluated.
    /// </summary>
    public bool IsTrusted { get; }
}

/// <summary>
/// A digital signature of a presentation and the outcome of its verification (spec 32 section 3.3, FR-SEC-110..121): the signer, the claimed signing
/// time and comments, the validity with its problems, the algorithms, the parts it covers and does not cover, the time-stamp and the XAdES level.
/// </summary>
/// <remarks>
/// <para>
/// A signature is <see cref="SignatureValidity.Valid"/> only when every check passed; <see cref="Problems"/> may still hold a weak algorithm or an
/// untrusted time-stamp. Every other validity means it must not be trusted. <see cref="SigningTime"/> and <see cref="Comments"/> are what the signer
/// claims, given only when the signature covers them; they are not evidence of anything else.
/// </para>
/// <para>
/// <see cref="CoveredParts"/> lists the parts and relationships parts whose references verified. <see cref="UncoveredParts"/> lists the parts of the
/// package that no verified reference covers, the parts of the signature structure (origin, signatures, certificates) excepted.
/// </para>
/// </remarks>
public sealed class DigitalSignature
{
    internal DigitalSignature(SignatureKind kind, PartName? part, SignatureValidity validity, IReadOnlyList<SignatureProblem> problems)
    {
        Kind = kind;
        Part = part;
        Validity = validity;
        Problems = problems;
    }

    /// <summary>Gets the kind of signature.</summary>
    public SignatureKind Kind { get; }

    /// <summary>Gets the signing certificate, from <c>KeyInfo/X509Data</c> (FR-SEC-115), or <see langword="null"/> when the signature carries none that can be read.</summary>
    public X509Certificate2? Certificate { get; internal init; }

    /// <summary>Gets the signing time that the signer claims (FR-SEC-117), when the signature covers it; otherwise <see langword="null"/>.</summary>
    public DateTimeOffset? SigningTime { get; internal init; }

    /// <summary>Gets the signer's comments (<c>SignatureComments</c>, FR-SEC-116), when the signature covers them; otherwise <see langword="null"/>.</summary>
    public string? Comments { get; internal init; }

    /// <summary>Gets the outcome of the verification.</summary>
    public SignatureValidity Validity { get; }

    /// <summary>Gets the problems found, in the order of the checks; empty for a valid signature without remarks.</summary>
    public IReadOnlyList<SignatureProblem> Problems { get; }

    /// <summary>Gets the identifier of the signature method as written, or empty when there is none.</summary>
    public string SignatureAlgorithm { get; internal init; } = string.Empty;

    /// <summary>Gets the identifier of the digest method of the signed parts as written, or empty when there is none.</summary>
    public string DigestAlgorithm { get; internal init; } = string.Empty;

    /// <summary>Gets the names of the parts and relationships parts that the signature covers, in the order of its references.</summary>
    public IReadOnlyList<string> CoveredParts { get; internal init; } = [];

    /// <summary>Gets the names of the parts of the package that the signature does not cover, in package order, the signature parts excepted.</summary>
    public IReadOnlyList<string> UncoveredParts { get; internal init; } = [];

    /// <summary>
    /// Gets a value indicating whether the signature verifies and covers the whole document as the signing profile requires (FR-SEC-120).
    /// </summary>
    public bool CoversDocument { get; internal init; }

    /// <summary>Gets the signature time-stamp: the trusted one that the chain was evaluated at, else the first that verified; <see langword="null"/> when there is none.</summary>
    public TimestampInfo? Timestamp { get; internal init; }

    /// <summary>Gets the XAdES baseline level that the qualifying properties hold, or <see langword="null"/> for a signature without covered XAdES properties.</summary>
    public XadesLevel? XadesLevel { get; internal init; }

    /// <summary>Gets the signature part, or <see langword="null"/> for a signature that is not stored in a part.</summary>
    internal PartName? Part { get; }
}
