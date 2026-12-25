// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>Files that several tests need.</summary>
internal static class Fixtures
{
    private static readonly string[] s_roots = ["decks"];

    /// <summary>Writes a configuration for a server that other machines can reach, with a certificate made for the test and the keys of an issuer.</summary>
    /// <returns>The path of the configuration.</returns>
    internal static string WriteRemoteConfiguration(TestTempDirectory directory, string password, bool passwordFile)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=slides.example.com", key, HashAlgorithmName.SHA256);
        using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        _ = directory.WriteAllBytes("server.pfx", certificate.Export(X509ContentType.Pkcs12, password));
        _ = directory.WriteAllText("keys.json", """{"keys":[]}""");
        _ = directory.WriteAllText("password.txt", password + "\n");
        _ = Directory.CreateDirectory(directory.GetPath("decks"));
        return directory.WriteAllText(
            "server.json",
            JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["transport"] = "http",
                ["allowedRoots"] = s_roots,
                ["http"] = new Dictionary<string, object>
                {
                    ["bind"] = "0.0.0.0",
                    ["port"] = 0,
                    ["certificate"] = "server.pfx",
                    [passwordFile ? "certificatePasswordFile" : "path"] = passwordFile ? "password.txt" : "/mcp",
                    ["authorization"] = new Dictionary<string, object> { ["resource"] = "https://slides.example.com/mcp", ["issuer"] = "https://login.example.com", ["keysFile"] = "keys.json" },
                },
            }));
    }
}
