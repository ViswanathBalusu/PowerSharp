// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Ai.RedTeam;

/// <summary>No test of this project may reach another machine (T41.03.09, TR-AGT-001): the hosts and servers that it starts are in memory or listen on this one, and no model is a real one.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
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
