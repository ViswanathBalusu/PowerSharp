// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Protocol;

namespace PowerSharp.Mcp;

/// <summary>
/// Checks JSON Web Tokens (RFC 7519) of one issuer (FR-AIS-124): the signature with RS256, PS256 or ES256 against the keys of the issuer, the issuer, the
/// audience, the time and the subject. Every other algorithm is refused, <c>none</c> and those with a shared secret above all.
/// </summary>
/// <example>
/// <code>
/// using var http = new HttpClient();
/// var validator = new JwtTokenValidator(new JwtTokenValidatorOptions
/// {
///     Issuer = "https://login.example.com",
///     Audience = "https://slides.example.com/mcp",
///     FetchKeys = async stop => await http.GetByteArrayAsync("https://login.example.com/jwks.json", stop),
/// });
/// </code>
/// </example>
public sealed class JwtTokenValidator : IMcpTokenValidator
{
    private static readonly JsonDocumentOptions s_strict = new() { AllowDuplicateProperties = false, MaxDepth = 16 };

    private readonly JwtTokenValidatorOptions _options;
    private readonly JwksCache _keys;

    /// <summary>Initializes a validator. The keys are fetched with the first token.</summary>
    /// <param name="options">The settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings are invalid.</exception>
    public JwtTokenValidator(JwtTokenValidatorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _keys = new JwksCache(options.FetchKeys, options.KeyLifetime, options.TimeProvider);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The keys of the issuer cannot be fetched.</exception>
    public async ValueTask<McpPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        string[] parts = token.Split('.');
        if (parts.Length != 3 || ReadObject(parts[0]) is not { } header || JoseText.Decode(parts[2]) is not { } signature)
        {
            return null;
        }

        // 'crit' names extensions that a reader must understand, and this one knows none (RFC 7515 section 4.1.11).
        if (TextOf(header, "alg") is not ("RS256" or "PS256" or "ES256") || header.TryGetProperty("crit", out _) || !IsAccessToken(header))
        {
            return null;
        }

        // The claims are read after the signature is checked, not before.
        string algorithm = TextOf(header, "alg")!;
        byte[] signed = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        IReadOnlyList<JsonWebKey> keys = await _keys.FindAsync(TextOf(header, "kid"), cancellationToken).ConfigureAwait(false);
        return keys.Any(key => IsSignedWith(key, algorithm, signed, signature)) && ReadObject(parts[1]) is { } claims ? PrincipalOf(claims) : null;
    }

    private McpPrincipal? PrincipalOf(JsonElement claims)
    {
        double now = (_options.TimeProvider.GetUtcNow() - DateTimeOffset.UnixEpoch).TotalSeconds;
        double skew = _options.ClockSkew.TotalSeconds;
        if (TextOf(claims, "iss") != _options.Issuer
            || !TextsOf(claims, "aud").Contains(_options.Audience, StringComparer.Ordinal)
            || TextOf(claims, _options.SubjectClaim) is not { Length: > 0 } subject
            || !TryGetTime(claims, "exp", out double? expires) || expires is not { } end || now >= end + skew
            || !TryGetTime(claims, "nbf", out double? starts) || now < (starts ?? 0) - skew)
        {
            return null;
        }

        return new McpPrincipal
        {
            // A line break is in no issuer, so no other pair of texts gives the same one.
            Id = _options.Issuer + "\n" + subject,
            Scopes = [.. TextsOf(claims, "scope").Concat(TextsOf(claims, "scp")).SelectMany(static text => text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal)],
            ExpiresAt = end + skew < DateTimeOffset.MaxValue.ToUnixTimeSeconds() ? DateTimeOffset.UnixEpoch.AddSeconds(end + skew) : null,
        };
    }

    // An issuer signs other tokens with the same keys, such as ID tokens and logout tokens, and those that say so are no access tokens (RFC 9068, RFC 8725 section 3.11).
    private static bool IsAccessToken(JsonElement header)
    {
        if (!header.TryGetProperty("typ", out JsonElement type))
        {
            return true;
        }

        return type.ValueKind == JsonValueKind.String && type.GetString()!.ToUpperInvariant() is "JWT" or "AT+JWT" or "APPLICATION/AT+JWT";
    }

    private static bool IsSignedWith(JsonWebKey key, string algorithm, byte[] signed, byte[] signature)
    {
        if (key.Algorithm is { } only && only != algorithm)
        {
            return false;
        }

        try
        {
            if (algorithm == "ES256")
            {
                if (key.Curve is not { } curve || signature.Length != 64)
                {
                    return false;
                }

                using var ec = ECDsa.Create(curve);
                return ec.VerifyData(signed, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }

            if (key.Rsa is not { } parameters)
            {
                return false;
            }

            using var rsa = RSA.Create(parameters);
            return rsa.VerifyData(signed, signature, HashAlgorithmName.SHA256, algorithm == "PS256" ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1);
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException { InnerException: CryptographicException })
        {
            // A key that is none, such as a point beside the curve, which Windows reports as a curve that the platform does not support.
            return false;
        }
    }

    private static JsonElement? ReadObject(string part)
    {
        if (JoseText.Decode(part) is not { } json || !JsonText.IsUnicode(json))
        {
            return null;
        }

        try
        {
            var item = JsonElement.Parse(json, s_strict);
            return item.ValueKind == JsonValueKind.Object ? item : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? TextOf(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static IEnumerable<string> TextsOf(JsonElement item, string name)
    {
        return !item.TryGetProperty(name, out JsonElement value) ? []
            : value.ValueKind == JsonValueKind.String ? [value.GetString()!]
            : value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Where(static part => part.ValueKind == JsonValueKind.String).Select(static part => part.GetString()!)
            : [];
    }

    // A time of another kind makes the token invalid; it is not the same as no time.
    private static bool TryGetTime(JsonElement claims, string name, out double? seconds)
    {
        seconds = null;
        if (!claims.TryGetProperty(name, out JsonElement value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
        {
            return false;
        }

        seconds = number;
        return true;
    }
}
