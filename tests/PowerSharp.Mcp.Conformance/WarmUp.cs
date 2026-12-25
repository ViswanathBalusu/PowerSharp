// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;

namespace PowerSharp.Mcp.Conformance;

/// <summary>Runs a server and a client over each transport once before the tests, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class WarmUp
{
    [AssemblyInitialize]
    public static async Task RunAsync(TestContext context)
    {
        foreach (bool isHttp in new[] { false, true })
        {
            await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
            await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { Elicitation = true });
            _ = await McpTestHost.BuildAsync(client);
            _ = await client.UseAsync("apply_operations", McpTestHost.DeleteSecond, static _ => McpTestClient.Accept);
            Assert.AreEqual(1, await McpTestHost.SlidesAsync(client));
        }

        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
