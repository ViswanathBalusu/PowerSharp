// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Verification;

/// <summary>What a check of a C2PA manifest found. It says nothing about whom to trust: see <see cref="SignerTrust"/>.</summary>
public enum ManifestStatus
{
    /// <summary>The file has no manifest.</summary>
    None = 0,

    /// <summary>The manifest is as it was signed, and it belongs to these bytes.</summary>
    Valid = 1,

    /// <summary>The manifest is damaged, was changed, belongs to other bytes, or uses something that cannot be checked. <see cref="VerificationResult.Reason"/> says which.</summary>
    Invalid = 2,
}

/// <summary>Whether the certificate of the signer leads to an anchor of the caller.</summary>
public enum SignerTrust
{
    /// <summary>The caller gave no anchors, or the manifest is not valid. Anybody can have signed it, under any name.</summary>
    NotChecked = 0,

    /// <summary>The certificate leads to one of the anchors and is valid at the time of the check.</summary>
    Trusted = 1,

    /// <summary>It does not.</summary>
    Untrusted = 2,
}

/// <summary>Where a manifest was found.</summary>
public enum ManifestLocation
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>In the <c>caBX</c> chunk of a PNG file.</summary>
    Png = 1,

    /// <summary>In the <c>APP11</c> segments of a JPEG file.</summary>
    Jpeg = 2,

    /// <summary>In a file of its own (<c>.c2pa</c>).</summary>
    Sidecar = 3,

    /// <summary>In a part of a package of the PPTX family (see <see cref="Pptx.ProvenancePart"/>).</summary>
    Pptx = 4,

    /// <summary>In an associated file of a PDF file.</summary>
    Pdf = 5,
}

/// <summary>The result of <see cref="ProvenanceVerifier"/> (spec 40 FR-ENH-164). Its texts come from the file: they are data, and only a trusted signer vouches for them.</summary>
public sealed class VerificationResult
{
    internal VerificationResult(ManifestStatus status, ManifestLocation location, string? reason = null)
    {
        Status = status;
        Location = location;
        Reason = reason;
    }

    /// <summary>Gets the outcome.</summary>
    public ManifestStatus Status { get; }

    /// <summary>Gets where the manifest was found.</summary>
    public ManifestLocation Location { get; }

    /// <summary>Gets why the manifest is invalid, in English, else <see langword="null"/>.</summary>
    public string? Reason { get; }

    /// <summary>Gets whether the signer is trusted.</summary>
    public SignerTrust Trust { get; internal init; }

    /// <summary>Gets why the signer is not trusted, in English, else <see langword="null"/>.</summary>
    public string? TrustReason { get; internal init; }

    /// <summary>Gets the subject of the certificate that signed the manifest, or <see langword="null"/>. It is known only for a valid manifest.</summary>
    public string? Signer { get; internal init; }

    /// <summary>Gets the algorithm of the signature, or <see langword="null"/>.</summary>
    public ProvenanceSigningAlgorithm? Algorithm { get; internal init; }

    /// <summary>Gets the name of the program that made the manifest, or <see langword="null"/>.</summary>
    public string? ClaimGenerator { get; internal init; }

    /// <summary>Gets the title of the file by the manifest, or <see langword="null"/>.</summary>
    public string? Title { get; internal init; }

    /// <summary>Gets the digital source types that the actions of the manifest name, each once.</summary>
    public IReadOnlyList<string> DigitalSourceTypes { get; internal init; } = [];

    /// <summary>
    /// Gets a value indicating whether the signer left out more bytes of the file than those of the manifest. The manifest is still valid, and it says nothing about those bytes.
    /// </summary>
    public bool HasUncoveredBytes { get; internal init; }

    /// <summary>Gets a value indicating whether the manifest says that a model made the file or parts of it.</summary>
    public bool IsAiGenerated => DigitalSourceTypes.Any(static type => type
        is Manifest.DigitalSourceTypes.TrainedAlgorithmicMedia
        or Manifest.DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia);

    /// <inheritdoc/>
    public override string ToString()
    {
        return Reason is null ? Status.ToString() : Status + ": " + Reason;
    }
}
