// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-216")]
public sealed class CapabilitiesTests
{
    [TestMethod]
    public async Task Document_OfAHostWithTheDefaults_IsTheGoldenOne()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        using HttpResponseMessage response = await GetAsync(test);
        string text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, text);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.IsTrue(response.Headers.CacheControl?.NoStore);
        Snapshot.Match(JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n", "defaults");
    }

    [TestMethod]
    public async Task Document_NamesTheToolsThatTheModelGets()
    {
        AIFunction own = AIFunctionFactory.Create(() => "sunny", "weather_of_today", "Tells the weather.");
        IReadOnlyList<string> offered = [];
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.Expect(request => offered = [.. request.Options!.Tools!.Select(tool => tool.Name)]).Respond("Hello.")),
            options => options with { ExtraTools = [own] });
        _ = await test.StreamAsync(test.Input("Hi"));
        string[] named = [.. (await ReadAsync(test)).GetProperty("tools").EnumerateArray().Select(item => item.GetString()!)];
        Assert.Contains("weather_of_today", named);
        CollectionAssert.AreEqual(offered.Order(StringComparer.Ordinal).ToArray(), named);
    }

    [TestMethod]
    public async Task Features_AreThoseThatAreOn()
    {
        await using AgUiTest off = await AgUiTest.CreateAsync(new ChatScript());
        CollectionAssert.AreEqual((string[])["a2ui"], await FeaturesAsync(off));
        await using AgUiTest on = await AgUiTest.CreateAsync(new ChatScript(), options => options with { Reasoning = ReasoningPolicy.Forwarded });
        CollectionAssert.AreEqual((string[])["a2ui", "reasoning"], await FeaturesAsync(on));
        await using AgUiTest tools = await AgUiTest.CreateAsync(new ChatScript(), options => options with { AllowClientTools = true });
        CollectionAssert.AreEqual((string[])["a2ui", "clientTools"], await FeaturesAsync(tools));

        static async Task<string[]> FeaturesAsync(AgUiTest test)
        {
            return [.. (await ReadAsync(test)).GetProperty("features").EnumerateArray().Select(item => item.GetString()!)];
        }
    }

    [TestMethod]
    public async Task Limits_AreThoseOfTheHost()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript(), options => options with
        {
            Limits = options.Limits with { MaxRequestBytes = 123_456, InteractionTimeout = TimeSpan.FromMinutes(2) },
            Budget = options.Budget with { MaxToolCalls = 7 },
        });
        JsonElement limits = (await ReadAsync(test)).GetProperty("limits");
        Assert.AreEqual(123_456, limits.GetProperty("requestBytes").GetInt64());
        Assert.AreEqual(120_000, limits.GetProperty("interactionMilliseconds").GetInt64());
        Assert.AreEqual(7, limits.GetProperty("toolCallsPerRun").GetInt32());
    }

    [TestMethod]
    [Requirement("SR-AGT-030")]
    public async Task Request_WithoutAPrincipal_Is401()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        foreach (ClaimsPrincipal? user in (ClaimsPrincipal?[])[null, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "ann-subject")]))])
        {
            using HttpResponseMessage response = await GetAsync(test, user, isUserGiven: true);
            JsonElement problem = await AgUiTest.ReadProblemAsync(response, HttpStatusCode.Unauthorized);
            Assert.DoesNotContain("apply_operations", problem.GetRawText());
        }
    }

    [TestMethod]
    [DataRow("/", "/capabilities")]
    [DataRow("/agent/", "/agent/capabilities")]
    [DataRow("/a/{tenant}", "/a/one/capabilities")]
    public async Task Route_IsNextToThatOfTheRuns(string pattern, string path)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript(), map: (application, host) => application.MapPowerSharpAgUi(pattern, host));
        using HttpResponseMessage response = await GetAsync(test, path: path);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonElement> ReadAsync(AgUiTest test)
    {
        using HttpResponseMessage response = await GetAsync(test);
        return JsonElement.Parse(await response.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> GetAsync(
        AgUiTest test, ClaimsPrincipal? user = null, bool isUserGiven = false, string path = AgUiTest.Pattern + "/capabilities")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        ClaimsPrincipal? asking = isUserGiven ? user : InMemoryHttpServer.SignedIn(AgUiTest.Ann.Id);
        if (asking is not null)
        {
            request.Options.Set(InMemoryHttpServer.User, asking);
        }

        return test.Server.Client.SendAsync(request).WaitAsync(AgUiTest.Patience);
    }
}
