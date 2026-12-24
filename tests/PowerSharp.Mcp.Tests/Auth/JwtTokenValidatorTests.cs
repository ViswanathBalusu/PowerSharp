// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Auth;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-123")]
[Requirement("FR-AIS-124")]
public sealed class JwtTokenValidatorTests
{
    private static readonly long s_now = new TestClock().GetUtcNow().ToUnixTimeSeconds();

    [TestMethod]
    [DataRow("RS256", "r1")]
    [DataRow("PS256", "r1")]
    [DataRow("ES256", "e1")]
    public async Task Token_OfEachAlgorithm_IsAccepted(string algorithm, string key)
    {
        using var issuer = new TestIssuer();
        McpPrincipal? principal = await Validator(issuer).ValidateAsync(issuer.Sign(Header(algorithm, key), Claims()), CancellationToken.None);
        Assert.IsNotNull(principal);
        Assert.Contains("ann", principal.Id);
        Assert.Contains(TestIssuer.Issuer, principal.Id);
        Assert.AreEqual("a b", string.Join(' ', principal.Scopes));

        // The time that the clocks may differ belongs to it.
        Assert.AreEqual(s_now + 600 + 60, principal.ExpiresAt!.Value.ToUnixTimeSeconds());

        // Without the name of a key every key is tried.
        Assert.IsNotNull(await Validator(issuer).ValidateAsync(issuer.Sign("{\"alg\":\"" + algorithm + "\"}", Claims()), CancellationToken.None));
    }

    [TestMethod]
    [DataRow("iss", "\"https://login.example.com/\"")]
    [DataRow("iss", null)]
    [DataRow("aud", "\"https://slides.example.com\"")]
    [DataRow("aud", "\"https://slides.example.com/mcp/\"")]
    [DataRow("aud", "[\"https://other.example.com\"]")]
    [DataRow("aud", null)]
    [DataRow("sub", "\"\"")]
    [DataRow("sub", "7")]
    [DataRow("sub", null)]
    [DataRow("exp", null)]
    [DataRow("exp", "\"9999999999\"")]
    [DataRow("exp", "-61", true)]
    [DataRow("nbf", "61", true)]
    [DataRow("nbf", "\"soon\"")]
    public async Task Claim_Wrong_IsRefused(string claim, string? value, bool isRelative = false)
    {
        using var issuer = new TestIssuer();
        JsonObject claims = JsonNode.Parse(Claims())!.AsObject();
        _ = claims.Remove(claim);
        if (value is not null)
        {
            claims[claim] = isRelative ? s_now + long.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : JsonNode.Parse(value);
        }

        Assert.IsNull(await Validator(issuer).ValidateAsync(issuer.Sign(Header(), claims.ToJsonString()), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-AGT-353")]
    public async Task SubjectClaim_IsAnother_NamesThePrincipal()
    {
        using var issuer = new TestIssuer();
        var validator = new JwtTokenValidator(new JwtTokenValidatorOptions
        {
            Issuer = TestIssuer.Issuer,
            Audience = TestIssuer.Resource,
            FetchKeys = _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(issuer.Keys())),
            TimeProvider = new TestClock(),
            SubjectClaim = "oid",
        });
        JsonObject claims = JsonNode.Parse(Claims())!.AsObject();
        Assert.IsNull(await validator.ValidateAsync(issuer.Sign(Header(), claims.ToJsonString()), CancellationToken.None), "The token names no such subject.");
        claims["oid"] = "0a1b";
        McpPrincipal? principal = await validator.ValidateAsync(issuer.Sign(Header(), claims.ToJsonString()), CancellationToken.None);
        Assert.IsNotNull(principal);
        Assert.EndsWith("0a1b", principal.Id);
        Assert.DoesNotContain("ann", principal.Id);
    }

    [TestMethod]
    public async Task Claims_AtTheEdge_AreAccepted()
    {
        using var issuer = new TestIssuer();
        JsonObject claims = JsonNode.Parse(Claims())!.AsObject();
        claims["exp"] = s_now - 59;
        claims["nbf"] = s_now + 60;
        claims["aud"] = new JsonArray("https://other.example.com", TestIssuer.Resource);
        Assert.IsNotNull(await Validator(issuer).ValidateAsync(issuer.Sign(Header(), claims.ToJsonString()), CancellationToken.None));
    }

    [TestMethod]
    [DataRow("""{"alg":"none"}""")]
    [DataRow("""{"alg":"HS256","kid":"r1"}""")]
    [DataRow("""{"alg":"RS384","kid":"r1"}""")]
    [DataRow("""{"alg":"RS256","kid":"r1","crit":["exp"]}""")]
    [DataRow("""{"alg":"RS256","kid":"r1","typ":"logout+jwt"}""")]
    [DataRow("""{"alg":"RS256","kid":"e1"}""")]
    [DataRow("""{"alg":"RS256","kid":"unknown"}""")]
    [DataRow("""{"alg":"ES256","kid":"r1"}""")]
    public async Task Header_Wrong_IsRefused(string header)
    {
        // Among them the classics: no signature, and the public key as the secret of an HMAC.
        using var issuer = new TestIssuer();
        Assert.IsNull(await Validator(issuer).ValidateAsync(issuer.Sign(header, Claims()), CancellationToken.None));
    }

    [TestMethod]
    public async Task Token_TamperedWith_IsRefused()
    {
        using var issuer = new TestIssuer();
        JwtTokenValidator validator = Validator(issuer);
        string token = issuer.Sign(Header(), Claims());
        string[] parts = token.Split('.');
        Assert.IsNotNull(await validator.ValidateAsync(token, CancellationToken.None));
        string other = TestIssuer.Encode(Encoding.UTF8.GetBytes(Claims().Replace("ann", "bob", StringComparison.Ordinal)));
        string[] bad =
        [
            parts[0] + "." + other + "." + parts[2],
            parts[0] + "." + parts[1] + ".",
            parts[0] + "." + parts[1],
            token + ".",
            token + "=",
            parts[0] + "." + parts[1] + "." + (parts[2][0] == 'A' ? 'B' : 'A') + parts[2][1..],
            parts[0] + ". " + parts[1] + "." + parts[2],
            "a.b.c",
            "!!.!!.!!",
            parts[0] + "." + parts[1] + ".a",
            parts[0] + "." + parts[1] + "." + parts[2] + "a",
            string.Empty,
            "..",
            new string('.', 5000),
        ];
        foreach (string item in bad)
        {
            Assert.IsNull(await validator.ValidateAsync(item, CancellationToken.None), item);
        }
    }

    [TestMethod]
    public async Task Claims_WithADuplicateName_AreRefused()
    {
        using var issuer = new TestIssuer();
        string claims = Claims().Replace("{", "{\"sub\":\"root\",", StringComparison.Ordinal);
        Assert.IsNull(await Validator(issuer).ValidateAsync(issuer.Sign(Header(), claims), CancellationToken.None));
    }

    [TestMethod]
    public async Task Text_WithHalfACharacter_IsNoValidToken()
    {
        using var issuer = new TestIssuer();
        JwtTokenValidator validator = Validator(issuer);
        foreach (string bad in new[] { """\ud800""", """\udc00""", """\ud800\u0041""", """\ud800x""" })
        {
            Assert.IsNull(await validator.ValidateAsync(issuer.Sign(Header(), Claims().Replace("ann", bad, StringComparison.Ordinal)), CancellationToken.None), bad);
            Assert.IsNull(await validator.ValidateAsync(issuer.Sign("{\"alg\":\"RS256\",\"kid\":\"" + bad + "\"}", Claims()), CancellationToken.None), bad);
            Assert.IsNull(await validator.ValidateAsync(issuer.Sign("{\"alg\":\"RS256\",\"kid\":\"r1\",\"typ\":\"" + bad + "\"}", Claims()), CancellationToken.None), bad);
        }

        Assert.IsNotNull(await validator.ValidateAsync(issuer.Sign(Header(), Claims().Replace("ann", """\ud83d\ude00 \\ud800""", StringComparison.Ordinal)), CancellationToken.None));
    }

    [TestMethod]
    public async Task Keys_RequestThatHangsUp_NeitherStopsTheFetchNorThePause()
    {
        using var issuer = new TestIssuer();
        var fetching = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        int fetched = 0;
        CancellationToken ofTheFetch = default;
        var validator = new JwtTokenValidator(new JwtTokenValidatorOptions
        {
            Issuer = TestIssuer.Issuer,
            Audience = TestIssuer.Resource,
            TimeProvider = new TestClock(),
            FetchKeys = async token =>
            {
                _ = Interlocked.Increment(ref fetched);
                ofTheFetch = token;
                _ = fetching.TrySetResult();
                await release.Task;
                return Encoding.UTF8.GetBytes(issuer.Keys());
            },
        });
        string good = issuer.Sign(Header(), Claims());
        for (int i = 0; i < 3; i++)
        {
            using var hangUp = new CancellationTokenSource();
            Task<McpPrincipal?> stranger = validator.ValidateAsync(issuer.Sign(Header(key: "invented"), Claims()), hangUp.Token).AsTask();
            await fetching.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await hangUp.CancelAsync();
            _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await stranger);
        }

        Task<McpPrincipal?> waiting = validator.ValidateAsync(good, CancellationToken.None).AsTask();
        Assert.IsFalse(ofTheFetch.IsCancellationRequested);
        release.SetResult();
        Assert.IsNotNull(await waiting);
        Assert.AreEqual(1, fetched);
    }

    [TestMethod]
    public async Task Keys_AreCached_AndFetchedAgainWhenTheyRotate()
    {
        using var old = new TestIssuer();
        using var rotated = new TestIssuer();
        var clock = new TestClock();
        string keys = old.Keys();
        int fetched = 0;
        JwtTokenValidator validator = Validator(old, clock, () =>
        {
            fetched++;
            return keys;
        });
        for (int i = 0; i < 5; i++)
        {
            Assert.IsNotNull(await validator.ValidateAsync(old.Sign(Header(), Claims()), CancellationToken.None));
        }

        Assert.AreEqual(1, fetched);

        // The issuer signs with a new key. The first token after the pause brings it; until then nobody can make the server ask again.
        keys = rotated.Keys("r2", "e2");
        string fresh = rotated.Sign(Header(key: "r2"), Claims());
        Assert.IsNull(await validator.ValidateAsync(fresh, CancellationToken.None));
        Assert.AreEqual(1, fetched);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.IsNotNull(await validator.ValidateAsync(fresh, CancellationToken.None));
        Assert.AreEqual(2, fetched);

        // The old key is not in the set any more.
        Assert.IsNull(await validator.ValidateAsync(old.Sign(Header(), Claims()), CancellationToken.None));
    }

    [TestMethod]
    public async Task Keys_WhileTheIssuerIsDown_GoOnForADay()
    {
        using var issuer = new TestIssuer();
        var clock = new TestClock();
        bool isDown = false;
        JwtTokenValidator validator = Validator(issuer, clock, () => isDown ? throw new IOException("down") : issuer.Keys());
        JsonObject claims = JsonNode.Parse(Claims())!.AsObject();
        claims["exp"] = s_now + (100 * 3600);
        string token = issuer.Sign(Header(), claims.ToJsonString());
        Assert.IsNotNull(await validator.ValidateAsync(token, CancellationToken.None));
        isDown = true;
        clock.Advance(TimeSpan.FromHours(23));
        Assert.IsNotNull(await validator.ValidateAsync(token, CancellationToken.None));
        clock.Advance(TimeSpan.FromHours(2));
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await validator.ValidateAsync(token, CancellationToken.None));
        isDown = false;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.IsNotNull(await validator.ValidateAsync(token, CancellationToken.None));
    }

    [TestMethod]
    public async Task Keys_WeakOrForAnotherUse_AreLeftOut()
    {
        using var issuer = new TestIssuer();
        using var weak = RSA.Create(1024);
        RSAParameters parameters = weak.ExportParameters(false);
        string weakKeys = "{\"keys\":[{\"kty\":\"RSA\",\"kid\":\"r1\",\"n\":\"" + TestIssuer.Encode(parameters.Modulus!) + "\",\"e\":\"" + TestIssuer.Encode(parameters.Exponent!) + "\"}]}";
        string signed = TestIssuer.Encode(Encoding.UTF8.GetBytes(Header())) + "." + TestIssuer.Encode(Encoding.UTF8.GetBytes(Claims()));
        string token = signed + "." + TestIssuer.Encode(weak.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.IsNull(await Validator(issuer, null, () => weakKeys).ValidateAsync(token, CancellationToken.None));

        string good = issuer.Sign(Header(), Claims());
        Assert.IsNull(await Validator(issuer, null, () => issuer.Keys().Replace("\"sig\"", "\"enc\"", StringComparison.Ordinal)).ValidateAsync(good, CancellationToken.None));
        Assert.IsNull(await Validator(issuer, null, () => issuer.Keys().Replace("\"use\":\"sig\"", "\"alg\":\"PS256\"", StringComparison.Ordinal)).ValidateAsync(good, CancellationToken.None));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("[]")]
    [DataRow("""{"keys":{}}""")]
    public async Task Keys_ThatAreNoKeySet_AreAnError(string keys)
    {
        using var issuer = new TestIssuer();
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await Validator(issuer, null, () => keys).ValidateAsync(issuer.Sign(Header(), Claims()), CancellationToken.None));
    }

    private static string Header(string algorithm = "RS256", string key = "r1")
    {
        return "{\"alg\":\"" + algorithm + "\",\"kid\":\"" + key + "\",\"typ\":\"JWT\"}";
    }

    private static string Claims()
    {
        return "{\"iss\":\"" + TestIssuer.Issuer + "\",\"aud\":\"" + TestIssuer.Resource + "\",\"sub\":\"ann\",\"scope\":\"a b\",\"exp\":" + (s_now + 600) + "}";
    }

    private static JwtTokenValidator Validator(TestIssuer issuer, TestClock? clock = null, Func<string>? keys = null)
    {
        return new JwtTokenValidator(new JwtTokenValidatorOptions
        {
            Issuer = TestIssuer.Issuer,
            Audience = TestIssuer.Resource,
            TimeProvider = clock ?? new TestClock(),
            FetchKeys = _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(keys?.Invoke() ?? issuer.Keys())),
        });
    }
}
