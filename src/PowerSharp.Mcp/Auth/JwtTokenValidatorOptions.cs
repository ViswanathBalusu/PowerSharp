// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>The settings of a <see cref="JwtTokenValidator"/>.</summary>
public sealed record JwtTokenValidatorOptions : OptionsBase
{
    /// <summary>Gets the issuer: the <c>iss</c> claim must be exactly this text.</summary>
    public required string Issuer { get; init; }

    /// <summary>Gets the audience: the <c>aud</c> claim must name exactly this text. It is the URI of <see cref="McpAuthorizationOptions.Resource"/> (RFC 8707).</summary>
    public required string Audience { get; init; }

    /// <summary>
    /// Gets the claim that names the subject, <c>sub</c> by default. Another one, such as <c>oid</c>, must be a text that the issuer gives to one subject only and that a person
    /// cannot choose: a name or an e-mail address is no such text. A token without the claim is not valid.
    /// </summary>
    public string SubjectClaim { get; init; } = "sub";

    /// <summary>
    /// Gets what fetches the JSON Web Key Set of the issuer (its <c>jwks_uri</c>) as UTF-8 JSON. The library has no HTTP client of its own, so the host does
    /// it, for example with <c>HttpClient.GetByteArrayAsync</c> over https. It is called seldom: the keys are kept for <see cref="KeyLifetime"/>.
    /// </summary>
    public required Func<CancellationToken, ValueTask<ReadOnlyMemory<byte>>> FetchKeys { get; init; }

    /// <summary>Gets how long fetched keys are used before they are fetched again, one hour by default. A token with an unknown key causes an earlier fetch, at most once a minute.</summary>
    public TimeSpan KeyLifetime { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Gets how far the clocks of the issuer and of this machine may differ, one minute by default.</summary>
    public TimeSpan ClockSkew { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets the clock.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(FetchKeys, nameof(FetchKeys));
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        if (string.IsNullOrEmpty(Issuer))
        {
            ThrowInvalid(nameof(Issuer), "Issuer takes the text of the 'iss' claim.");
        }

        if (string.IsNullOrEmpty(Audience))
        {
            ThrowInvalid(nameof(Audience), "Audience takes the URI of the resource.");
        }

        if (string.IsNullOrWhiteSpace(SubjectClaim))
        {
            ThrowInvalid(nameof(SubjectClaim), "SubjectClaim takes the name of a claim.");
        }

        if (KeyLifetime < TimeSpan.FromMinutes(1) || KeyLifetime > TimeSpan.FromDays(1))
        {
            ThrowInvalid(nameof(KeyLifetime), "KeyLifetime must be between one minute and one day.");
        }

        if (ClockSkew < TimeSpan.Zero || ClockSkew > TimeSpan.FromMinutes(10))
        {
            ThrowInvalid(nameof(ClockSkew), "ClockSkew must be between zero and ten minutes.");
        }
    }
}
