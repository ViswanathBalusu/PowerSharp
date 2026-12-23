// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Security;

/// <summary>The security rows of spec 39 together, against one server that runs on both transports at the same time (NFR-NFR-179).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("NFR-NFR-179")]
[Requirement("FR-AIS-132")]
public sealed class McpSecurityConformanceTests
{
    [TestMethod]
    public async Task Server_OnBothTransports_KeepsItsBounds()
    {
        using var folder = new TestFolder();
        using var issuer = new TestIssuer();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        await File.WriteAllTextAsync(folder.File("secret.pptx"), "MARKER");
        await File.WriteAllBytesAsync(folder.File("allowed/big.pptx"), new byte[5_000_000]);
        var http = new McpHttpOptions { Authorization = issuer.Authorization() };
        var options = new PowerSharpMcpServerOptions
        {
            AllowedRoots = [folder.File("allowed")],
            Session = new PresentationSessionOptions { MaxOpenDecks = 2, Limits = ResourceLimits.Untrusted with { MaxInputBytes = 4_000_000 } },
        };
        using var server = new PowerSharpMcpServer(options);

        // Start-up: no authorization, no address that others reach.
        _ = await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await server.StartHttpAsync(new McpHttpOptions { Endpoint = new IPEndPoint(IPAddress.Any, 0) }));

        await using HttpTestServer remote = await HttpTestServer.StartAsync(server, http);
        await using var local = new TestClient(server, owns: false);

        // Authorization: no token, the wrong audience, the wrong scope.
        _ = await remote.SendAsync(remote.Call("list_open_presentations"), HttpStatusCode.Unauthorized);
        string elsewhere = issuer.Sign("""{"alg":"RS256","kid":"r1"}""", TestIssuer.Claims().Replace(TestIssuer.Resource, "https://other.example.com/mcp", StringComparison.Ordinal));
        _ = await remote.SendAsync(remote.Call("list_open_presentations", token: elsewhere), HttpStatusCode.Unauthorized);
        _ = await remote.SendAsync(remote.Call("create_presentation", token: issuer.Token(scope: "slides:read")), HttpStatusCode.Forbidden);

        // Isolation: three principals, and each deck answers only to its own.
        string ann = issuer.Token("ann");
        string bob = issuer.Token("bob");
        string deckOfAnn = (await remote.UseAsync("create_presentation", token: ann)).GetProperty("deck").GetString()!;
        string deckOfBob = (await remote.UseAsync("create_presentation", token: bob)).GetProperty("deck").GetString()!;
        string deckOfLocal = (await local.UseAsync("create_presentation")).GetProperty("deck").GetString()!;
        foreach (string deck in new[] { deckOfAnn, deckOfBob, deckOfLocal })
        {
            Assert.IsGreaterThanOrEqualTo(16, Convert.FromHexString(deck["deck-".Length..]).Length);
            string arguments = "{\"deck\":\"" + deck + "\"}";
            Assert.AreEqual(deck != deckOfAnn, Failed(await remote.SendAsync(remote.Call("describe_presentation", arguments, ann), HttpStatusCode.OK)));
            Assert.AreEqual(deck != deckOfBob, Failed(await remote.SendAsync(remote.Call("describe_presentation", arguments, bob), HttpStatusCode.OK)));
            Assert.AreEqual(deck != deckOfLocal, Failed(await local.CallAsync("describe_presentation", arguments)));
        }

        // Sandbox and limits, the same on both transports.
        foreach ((string tool, string arguments, string code) in new[]
        {
            ("open_presentation", """{"path":"../secret.pptx"}""", "PSA0503"),
            ("open_presentation", "{\"path\":" + JsonSerializer.Serialize(folder.File("secret.pptx")) + "}", "PSA0503"),
            ("save_presentation", """{"path":"../secret.pptx","overwrite":true}""", "PSA0503"),
            ("open_presentation", """{"path":"big.pptx"}""", "PSA0505"),
        })
        {
            Assert.Contains(code, (await local.CallAsync(tool, arguments)).ToString());
            string answer = (await remote.SendAsync(remote.Call(tool, arguments, ann), HttpStatusCode.OK)).ToString();
            Assert.Contains(code, answer);
            Assert.DoesNotContain("MARKER", answer);
        }

        Assert.AreEqual("MARKER", await File.ReadAllTextAsync(folder.File("secret.pptx")));
        _ = await local.UseAsync("create_presentation");
        _ = await local.FailAsync("create_presentation", "{}", "PSA0501");
        _ = await remote.UseAsync("create_presentation", token: ann);
        Assert.IsTrue(Failed(await remote.SendAsync(remote.Call("create_presentation", token: ann), HttpStatusCode.OK)));
        _ = await remote.UseAsync("create_presentation", token: bob);
    }

    [TestMethod]
    public void Handles_ComeFromTheCryptographicGeneratorOnly()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Join(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository was not found.");
        }

        string source = File.ReadAllText(Path.Join(root, "src", "PowerSharp.Ai", "Sessions", "DeckHandle.cs"));
        Assert.Contains("RandomNumberGenerator.", source);
        foreach (string project in new[] { "PowerSharp.Ai", "PowerSharp.Mcp" })
        {
            foreach (string file in Directory.GetFiles(Path.Join(root, "src", project), "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                foreach (string weak in new[] { "new Random(", "Random.Shared", "Guid.NewGuid", "Guid.CreateVersion7" })
                {
                    Assert.DoesNotContain(weak, text, file);
                }
            }
        }
    }

    private static bool Failed(JsonElement answer)
    {
        JsonElement result = answer.TryGetProperty("result", out JsonElement inner) ? inner : answer;
        return result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean();
    }
}
