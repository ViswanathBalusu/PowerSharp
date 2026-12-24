// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.AgentServer.Auth;

namespace PowerSharp.AgentServer.Tests.Auth;

/// <summary>An issuer of tokens with a key of its own, and the settings of a server that believes it.</summary>
internal sealed class TestIssuer : IDisposable
{
    internal const string Issuer = "https://login.example.com";
    internal const string Audience = "https://slides.example.com";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    internal static BearerOptions Options { get; } = new()
    {
        Issuer = Issuer,
        Audience = Audience,
        KeysAddress = new Uri(Issuer + "/keys"),
        Authority = new Uri(Issuer),
        ClientId = "web-app",
        ReadScope = "slides:read",
        WriteScope = "slides:write",
        ExportScope = "slides:export",
    };

    internal Task<TestServer> StartAsync(Func<ServerOptions, ServerOptions>? configure = null, Microsoft.Extensions.AI.IChatClient? model = null)
    {
        return TestServer.StartAsync(
            model,
            options =>
            {
                options = options with { Bearer = Options, PublicAddress = new Uri(Audience), AllowedHosts = ["localhost"] };
                return configure?.Invoke(options) ?? options;
            },
            services => Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, new KeySetClient(Options.KeysAddress, new Keys(this))),
            hasFakeTokens: false);
    }

    internal string Token(DateTimeOffset now, string subject = "ann", string scope = "slides:read slides:write slides:export", Action<JsonObject>? change = null)
    {
        var claims = new JsonObject
        {
            ["iss"] = Issuer,
            ["aud"] = Audience,
            ["sub"] = subject,
            ["exp"] = now.ToUnixTimeSeconds() + 600,
            ["scope"] = scope,
        };
        change?.Invoke(claims);
        string signed = Encode("""{"alg":"ES256","kid":"e1","typ":"at+jwt"}""") + "." + Encode(claims.ToJsonString());
        return signed + "." + Base64Url.EncodeToString(_key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256));
    }

    public void Dispose()
    {
        _key.Dispose();
    }

    private static string Encode(string json)
    {
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));
    }

    private sealed class Keys(TestIssuer owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(Options.KeysAddress, request.RequestUri);
            ECParameters key = owner._key.ExportParameters(false);
            string json = "{\"keys\":[{\"kty\":\"EC\",\"crv\":\"P-256\",\"kid\":\"e1\",\"alg\":\"ES256\",\"use\":\"sig\",\"x\":\"" + Base64Url.EncodeToString(key.Q.X) + "\",\"y\":\"" + Base64Url.EncodeToString(key.Q.Y) + "\"}]}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
