// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-220")]
public sealed class CacheMetadataTests
{
    [TestMethod]
    [DataRow("tools/list", "", true)]
    [DataRow("prompts/list", "", true)]
    [DataRow("resources/templates/list", "", true)]
    [DataRow("resources/read", "\"uri\":\"powersharp://schemas/deck-view\"", true)]
    [DataRow("resources/list", "", false)]
    [DataRow("resources/read", "\"uri\":\"powersharp://decks/{deck}/view\"", false)]
    [DataRow("resources/read", "\"uri\":\"{image}\"", false)]
    public async Task Result_OfEveryCacheableMethod_SaysHowLongAndForWhom(string method, string parameters, bool isPublic)
    {
        await using var client = TestClient.Create();
        if (parameters.Contains('{', StringComparison.Ordinal))
        {
            string deck = await client.BuildAsync();
            JsonElement rendered = await client.CallAsync("render_slide", """{"slide":"slide#1","maxLongEdge":100}""");
            string image = rendered.GetProperty("content").EnumerateArray().Last().GetProperty("uri").GetString()!;
            parameters = parameters.Replace("{deck}", deck, StringComparison.Ordinal).Replace("{image}", image, StringComparison.Ordinal);
        }

        JsonElement result = await client.RequestAsync(method, parameters);
        Assert.AreEqual(isPublic ? "public" : "private", result.GetProperty("cacheScope").GetString());
        Assert.AreEqual(isPublic ? 3_600_000 : 0, result.GetProperty("ttlMs").GetInt64());
    }

    [TestMethod]
    public async Task Discover_HasTheFieldsThatTheSdkSets()
    {
        await using var client = TestClient.Create();
        JsonElement result = await client.RequestAsync("server/discover");
        Assert.AreEqual(JsonValueKind.Number, result.GetProperty("ttlMs").ValueKind);
        Assert.Contains(result.GetProperty("cacheScope").GetString(), (string?[])["public", "private"]);
    }

    [TestMethod]
    [DataRow("tools/list")]
    [DataRow("prompts/list")]
    [DataRow("resources/templates/list")]
    public async Task List_AcrossCallsAndPrincipals_IsTheSame(string method)
    {
        using var server = new PowerSharpMcpServer();
        await using var first = new TestClient(server, owns: false, "first");
        await using var second = new TestClient(server, owns: false, "second");
        string once = (await first.RequestAsync(method)).GetRawText();
        _ = await first.BuildAsync();
        Assert.AreEqual(once, (await first.RequestAsync(method)).GetRawText());
        Assert.AreEqual(once, (await second.RequestAsync(method)).GetRawText());
    }
}
