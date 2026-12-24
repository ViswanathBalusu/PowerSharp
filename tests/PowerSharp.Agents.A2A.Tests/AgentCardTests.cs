// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>What the agent says about itself to everybody.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-251")]
[Requirement("FR-AGT-264")]
[Requirement("FR-AGT-265")]
public sealed class AgentCardTests
{
    private const string Address = "/.well-known/agent-card.json";

    [TestMethod]
    public async Task Card_IsForEverybody_AndIsTheGoldenOne()
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript());
        (JsonElement card, _) = await GetAsync(test);

        // The version of the library is another one in each build.
        JsonNode shown = JsonNode.Parse(card.GetRawText())!;
        Assert.IsNotEmpty(shown["version"]!.GetValue<string>());
        Assert.DoesNotContain("+", shown["version"]!.GetValue<string>());
        shown["version"] = "VERSION";
        Snapshot.Match(shown.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n");
        foreach (string name in (string[])["pushNotifications", "extendedAgentCard"])
        {
            Assert.IsFalse(card.GetProperty("capabilities").GetProperty(name).GetBoolean());
        }

        foreach (string word in (string[])["GRPC", "signatures", "tenant", A2ATest.Ann.Id, test.Workspace])
        {
            Assert.DoesNotContain(word, card.GetRawText());
        }
    }

    [TestMethod]
    public async Task Card_HasStableBytes_AndIsNotSentTwice()
    {
        await using A2ATest first = await A2ATest.CreateAsync(new ChatScript());
        await using A2ATest second = await A2ATest.CreateAsync(new ChatScript());
        (JsonElement card, string tag) = await GetAsync(first);
        (JsonElement other, string otherTag) = await GetAsync(second);
        Assert.AreEqual(card.GetRawText(), other.GetRawText());
        Assert.AreEqual(tag, otherTag);
        foreach (string known in (string[])[tag, "W/" + tag, "\"x\", " + tag, "*"])
        {
            var request = new HttpRequestMessage(HttpMethod.Get, Address);
            _ = request.Headers.TryAddWithoutValidation("If-None-Match", known);
            using HttpResponseMessage response = await first.RequestAsync(request, null);
            Assert.AreEqual(HttpStatusCode.NotModified, response.StatusCode, known);
            Assert.IsEmpty(await response.Content.ReadAsByteArrayAsync());
        }
    }

    [TestMethod]
    public async Task Card_DeclaresHowTheApplicationSignsClientsIn()
    {
        (A2ASecurityScheme Scheme, string Expected)[] table =
        [
            (A2ASecurityScheme.Bearer(), """{"httpAuthSecurityScheme":{"scheme":"Bearer"}}"""),
            (A2ASecurityScheme.Bearer("JWT") with { Description = "Of our identity provider." }, """{"httpAuthSecurityScheme":{"description":"Of our identity provider.","scheme":"Bearer","bearerFormat":"JWT"}}"""),
            (A2ASecurityScheme.Http("Basic"), """{"httpAuthSecurityScheme":{"scheme":"Basic"}}"""),
            (A2ASecurityScheme.KeyInHeader("X-Key"), """{"apiKeySecurityScheme":{"location":"header","name":"X-Key"}}"""),
            (A2ASecurityScheme.OpenIdConnect(new Uri("https://id.example.com/.well-known/openid-configuration")), """{"openIdConnectSecurityScheme":{"openIdConnectUrl":"https://id.example.com/.well-known/openid-configuration"}}"""),
            (A2ASecurityScheme.MutualTls(), """{"mtlsSecurityScheme":{}}"""),
        ];
        foreach ((A2ASecurityScheme scheme, string expected) in table)
        {
            await using A2ATest test = await A2ATest.CreateAsync(
                new ChatScript(), options: A2ATest.Options with { SecuritySchemes = new Dictionary<string, A2ASecurityScheme> { ["main"] = scheme with { Scopes = ["decks"] } } });
            (JsonElement card, _) = await GetAsync(test);
            Assert.IsTrue(JsonElement.DeepEquals(JsonElement.Parse(expected), card.GetProperty("securitySchemes").GetProperty("main")), card.GetProperty("securitySchemes").GetRawText());
            Assert.AreEqual("""[{"schemes":{"main":{"list":["decks"]}}}]""", card.GetProperty("securityRequirements").GetRawText());
        }
    }

    [TestMethod]
    public async Task Card_NamesThePublicAddress_AndOnlyWhatTheAgentCanDo()
    {
        await using A2ATest test = await A2ATest.CreateAsync(
            new ChatScript(),
            options => options with { Tools = options.Tools with { ReadOnly = true, Exclude = ["export_presentation"] } },
            A2ATest.Options with { PublicUrl = new Uri("https://decks.example.com/agent/a2a/"), Name = "Decks", Description = "Ours." });
        (JsonElement card, _) = await GetAsync(test);
        Assert.AreEqual(("Decks", "Ours."), (card.GetProperty("name").GetString(), card.GetProperty("description").GetString()));
        JsonElement[] interfaces = [.. card.GetProperty("supportedInterfaces").EnumerateArray()];
        CollectionAssert.AreEquivalent((string[])["JSONRPC", "HTTP+JSON"], interfaces.Select(item => item.GetProperty("protocolBinding").GetString()).ToArray());
        Assert.IsTrue(interfaces.All(item => item.GetProperty("url").GetString() == "https://decks.example.com/agent/a2a" && item.GetProperty("protocolVersion").GetString() == "1.0"));
        CollectionAssert.AreEqual((string[])["review-deck"], card.GetProperty("skills").EnumerateArray().Select(skill => skill.GetProperty("id").GetString()).ToArray());
        CollectionAssert.AreEqual((string[])["text/plain", InteractionParts.QuestionType], card.GetProperty("defaultOutputModes").EnumerateArray().Select(mode => mode.GetString()).ToArray());
    }

    private static async Task<(JsonElement Card, string Tag)> GetAsync(A2ATest test)
    {
        // Nobody has signed in, and no version is named: the client learns it here.
        using HttpResponseMessage response = await test.RequestAsync(new HttpRequestMessage(HttpMethod.Get, Address), null);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("json", response.Content.Headers.ContentType!.MediaType!);
        var card = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        ProtocolSchema.Instance.AssertValid(card, "AgentCard");
        return (card, response.Headers.ETag!.ToString());
    }
}
