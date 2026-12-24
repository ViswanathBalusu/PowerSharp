// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security.Signatures;

/// <summary>What the verification of one VBA project signature found; the VBA half (spec 33) makes it.</summary>
/// <param name="Validity">The validity that it decided.</param>
/// <param name="Problems">The problems that it found.</param>
internal sealed record VbaSignatureResult(SignatureValidity Validity, IReadOnlyList<SignatureProblemKind> Problems)
{
    /// <summary>Gets the signing certificate.</summary>
    public X509Certificate2? Certificate { get; init; }

    /// <summary>Gets the signing time.</summary>
    public DateTimeOffset? SigningTime { get; init; }

    /// <summary>Gets the signature algorithm.</summary>
    public string SignatureAlgorithm { get; init; } = string.Empty;

    /// <summary>Gets the digest algorithm.</summary>
    public string DigestAlgorithm { get; init; } = string.Empty;

    /// <summary>Gets where the signature is stored, or <see langword="null"/>: the name of a stream of the project or of a part.</summary>
    public string? Location { get; init; }

    /// <summary>Gets the streams and storages of the project whose content the signature holds for.</summary>
    public IReadOnlyList<string> CoveredParts { get; init; } = [];

    /// <summary>Gets the streams and storages with code or forms that the scheme of the signature leaves out.</summary>
    public IReadOnlyList<string> UncoveredParts { get; init; } = [];

    /// <summary>Gets the time-stamp.</summary>
    public TimestampInfo? Timestamp { get; init; }
}

/// <summary>Turns the verification of a VBA project signature into an entry of the signature list (FR-SEC-174, T32.09.04).</summary>
internal static class VbaSignatureAdapter
{
    /// <summary>Makes the signature of the list; the validity is never better than its problems allow.</summary>
    /// <param name="result">The verification.</param>
    /// <returns>A signature of kind <see cref="SignatureKind.VbaProject"/>.</returns>
    internal static DigitalSignature ToSignature(VbaSignatureResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var problems = new SignatureProblem[result.Problems.Count];
        for (int i = 0; i < problems.Length; i++)
        {
            problems[i] = new SignatureProblem(result.Problems[i], result.Location);
        }

        return new DigitalSignature(SignatureKind.VbaProject, null, SignatureVerifier.Resolve(result.Validity, problems), problems)
        {
            Certificate = result.Certificate,
            SigningTime = result.SigningTime,
            SignatureAlgorithm = result.SignatureAlgorithm,
            DigestAlgorithm = result.DigestAlgorithm,
            CoveredParts = result.CoveredParts,
            UncoveredParts = result.UncoveredParts,
            Timestamp = result.Timestamp,
        };
    }
}
