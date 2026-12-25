// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentServer.Tests;

/// <summary>Runs the server once before the tests, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class WarmUp
{
    [AssemblyInitialize]
    public static async Task RunAsync(TestContext context)
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        _ = await World.CreateAsync(server);
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
