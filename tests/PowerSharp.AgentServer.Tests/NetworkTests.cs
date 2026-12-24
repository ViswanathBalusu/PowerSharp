// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>No test of this project may reach another machine (T41.03.09, TR-AGT-001): the servers that it starts listen on this one, and their models are scripted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-001")]
public sealed class NetworkTests
{
    private static readonly NetworkGuard s_network = new();

    [GlobalTestCleanup]
    public static void VerifyNetwork(TestContext context)
    {
        _ = context;
        s_network.Verify();
    }

    [AssemblyCleanup]
    public static void EndGuard()
    {
        s_network.Dispose();
    }

    [TestMethod]
    public async Task Guard_SeesTheNamesThatAreLookedUp()
    {
        int before = s_network.Seen;
        _ = await System.Net.Dns.GetHostAddressesAsync("localhost");

        Assert.IsGreaterThan(before, s_network.Seen);
    }
}
