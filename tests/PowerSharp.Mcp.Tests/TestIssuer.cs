// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Mcp.Tests;

/// <summary>An issuer of tokens with keys of its own.</summary>
internal sealed class TestIssuer : IDisposable
{
    internal const string Issuer = "https://login.example.com";
    internal const string Resource = "https://slides.example.com/mcp";

    internal RSA Rsa { get; } = RSA.Create(2048);

    internal ECDsa Curve { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>Gets the time that the tokens end, in seconds since 1970.</summary>
    internal static long InAnHour => DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();

    public void Dispose()
    {
        Rsa.Dispose();
        Curve.Dispose();
    }

    internal string Keys(string rsaId = "r1", string curveId = "e1")
    {
        RSAParameters rsa = Rsa.ExportParameters(false);
        ECParameters curve = Curve.ExportParameters(false);
        return "{\"keys\":[{\"kty\":\"RSA\",\"use\":\"sig\",\"kid\":\"" + rsaId + "\",\"n\":\"" + Encode(rsa.Modulus!) + "\",\"e\":\"" + Encode(rsa.Exponent!) + "\"},"
            + "{\"kty\":\"EC\",\"crv\":\"P-256\",\"alg\":\"ES256\",\"kid\":\"" + curveId + "\",\"x\":\"" + Encode(curve.Q.X!) + "\",\"y\":\"" + Encode(curve.Q.Y!) + "\"}]}";
    }

    /// <summary>Makes the settings of an endpoint that takes the tokens of the issuer.</summary>
    /// <param name="keys">Gives the keys that the issuer publishes, or <see langword="null"/> for its own.</param>
    /// <param name="clock">The clock of the check, or <see langword="null"/> for the one of this machine.</param>
    internal McpAuthorizationOptions Authorization(Func<string>? keys = null, TimeProvider? clock = null)
    {
        return new McpAuthorizationOptions
        {
            Resource = new Uri(Resource),
            AuthorizationServers = [new Uri(Issuer)],
            Validator = new JwtTokenValidator(new JwtTokenValidatorOptions { Issuer = Issuer, Audience = Resource, FetchKeys = _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(keys?.Invoke() ?? Keys())), TimeProvider = clock ?? TimeProvider.System }),
        };
    }

    internal static string Claims(string subject = "ann", string scope = "slides:read slides:write slides:export")
    {
        return "{\"iss\":\"" + Issuer + "\",\"aud\":\"" + Resource + "\",\"sub\":\"" + subject + "\",\"scope\":\"" + scope + "\",\"exp\":" + InAnHour + "}";
    }

    internal string Token(string subject = "ann", string scope = "slides:read slides:write slides:export")
    {
        return Sign("""{"alg":"RS256","kid":"r1","typ":"at+jwt"}""", Claims(subject, scope));
    }

    internal string Sign(string header, string claims)
    {
        string signed = Encode(Encoding.UTF8.GetBytes(header)) + "." + Encode(Encoding.UTF8.GetBytes(claims));
        byte[] data = Encoding.ASCII.GetBytes(signed);
        byte[] signature = JsonElement.Parse(header).GetProperty("alg").GetString() switch
        {
            "ES256" => Curve.SignData(data, HashAlgorithmName.SHA256),
            "PS256" => Rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss),
            "RS384" => Rsa.SignData(data, HashAlgorithmName.SHA384, RSASignaturePadding.Pkcs1),
            "HS256" => HMACSHA256.HashData(Rsa.ExportSubjectPublicKeyInfo(), data),
            "none" => [],
            _ => Rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
        };
        return signed + "." + Encode(signature);
    }

    internal static string Encode(byte[] bytes)
    {
        return Base64Url.EncodeToString(bytes);
    }
}
