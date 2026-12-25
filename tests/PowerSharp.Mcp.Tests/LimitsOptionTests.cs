// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests;

/// <summary>The limits preset of the server (T05.12.02): strict unless the host says otherwise, and named in the server info.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-132")]
[Requirement("FR-DIA-314")]
public sealed class LimitsOptionTests
{
    public static IEnumerable<(ResourceLimits Limits, string Name)> Presets =>
    [
        (ResourceLimits.Untrusted, "untrusted"),
        (ResourceLimits.Server, "server"),
        (ResourceLimits.TrustedDesktop, "trusted-desktop"),
        (ResourceLimits.Untrusted with { MaxInputBytes = 5_000, MaxDuration = TimeSpan.FromSeconds(5) }, "untrusted"),
        (ResourceLimits.Untrusted with { MaxSlides = 7 }, "custom"),
    ];

    [TestMethod]
    public async Task ServerInfo_OfADefaultServer_NamesTheUntrustedPreset()
    {
        var options = new PowerSharpMcpServerOptions();
        Assert.AreEqual(ResourceLimits.Untrusted with { MaxInputBytes = options.Session.Limits.MaxInputBytes }, options.Session.Limits);
        Assert.AreEqual(TimeSpan.FromSeconds(60), options.Session.Limits.MaxDuration);
        Assert.AreEqual("Limits for the content of files: untrusted.", await DescribeAsync(options));
    }

    [TestMethod]
    [DynamicData(nameof(Presets))]
    public async Task ServerInfo_WithLimitsOfTheHost_NamesTheirPreset(ResourceLimits limits, string name)
    {
        Assert.AreEqual("Limits for the content of files: " + name + ".", await DescribeAsync(new PowerSharpMcpServerOptions { Session = new PresentationSessionOptions { Limits = limits } }));
    }

    [TestMethod]
    public async Task Tools_HaveNoParameterForTheLimits()
    {
        await using var client = TestClient.Create();
        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");
        foreach (JsonElement tool in tools.EnumerateArray().Where(static tool => tool.GetProperty("inputSchema").TryGetProperty("properties", out _)))
        {
            foreach (JsonProperty parameter in tool.GetProperty("inputSchema").GetProperty("properties").EnumerateObject())
            {
                Assert.DoesNotContain("limits", parameter.Name, StringComparison.OrdinalIgnoreCase, tool.GetProperty("name").GetString());
            }
        }
    }

    private static async Task<string?> DescribeAsync(PowerSharpMcpServerOptions options)
    {
        await using var client = TestClient.Create(options);
        JsonElement result = await client.RequestAsync("server/discover");
        return result.GetProperty("_meta").GetProperty("io.modelcontextprotocol/serverInfo").GetProperty("description").GetString();
    }
}
