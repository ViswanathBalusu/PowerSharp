// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Primitives;

namespace PowerSharp.Security;

/// <summary>
/// How the digital signatures of a presentation are verified (spec 32 section 3.3, FR-SEC-113, FR-SEC-115, FR-SEC-121): the caller's trust policy,
/// the verification time and whether SHA-1 is accepted.
/// </summary>
/// <remarks>
/// <para>
/// The signing certificate is chained with a copy of <see cref="ChainPolicy"/>; the caller's object is never changed. Without a policy the system trust
/// store is used with revocation checked offline (<see cref="X509RevocationMode.Offline"/>). Whatever the policy says, nothing is fetched: certificate
/// downloads are disabled and online revocation checking becomes offline checking (FR-SEC-121). Intermediate certificates, time-stamping authorities
/// and trust anchors that are not in the system stores are supplied through <see cref="X509ChainPolicy.ExtraStore"/> and
/// <see cref="X509ChainPolicy.CustomTrustStore"/> with <see cref="X509ChainTrustMode.CustomRootTrust"/>.
/// </para>
/// <para>
/// The chain is evaluated at the time of a valid signature time-stamp whose authority the policy trusts, which is trusted evidence that the signature
/// existed then; without one, at <see cref="VerificationTime"/> (FR-SEC-115). The signing time that the signer claims is never used for this.
/// </para>
/// </remarks>
public sealed record VerificationOptions : OptionsBase
{
    /// <summary>
    /// Gets the trust policy of the caller, or <see langword="null"/> for the system trust store with revocation checked offline. Its
    /// <see cref="X509ChainPolicy.VerificationTime"/> is replaced by the time that FR-SEC-115 chooses, and nothing is fetched whatever it says.
    /// </summary>
    public X509ChainPolicy? ChainPolicy { get; init; }

    /// <summary>
    /// Gets the time at which a signature without a trusted time-stamp is evaluated, and at which the certificates of time-stamping authorities are
    /// evaluated; <see langword="null"/> takes the current time of the operation's <see cref="TimeProvider"/>.
    /// </summary>
    public DateTimeOffset? VerificationTime { get; init; }

    /// <summary>
    /// Gets a value indicating whether signatures that use SHA-1 may verify. SHA-1 is accepted for verification only and always reported as a weak
    /// algorithm (PS3205); when this is <see langword="false"/>, such a signature is invalid (FR-SEC-113). The default is <see langword="true"/>.
    /// </summary>
    public bool AllowSha1 { get; init; } = true;

    /// <summary>Checks the options. Every combination of values is valid, so this never throws.</summary>
    public override void Validate()
    {
    }
}
