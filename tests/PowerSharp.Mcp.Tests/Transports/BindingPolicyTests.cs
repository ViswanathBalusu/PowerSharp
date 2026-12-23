// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using PowerSharp.Mcp.Transports;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-122")]
public sealed class BindingPolicyTests
{
    [TestMethod]
    public void Default_IsLoopback()
    {
        Assert.AreEqual(IPAddress.Loopback, McpHttpOptions.Default.Endpoint.Address);
        McpHttpOptions.Default.Validate();
    }

    [TestMethod]
    [DataRow("127.0.0.1", true)]
    [DataRow("127.9.9.9", true)]
    [DataRow("::1", true)]
    [DataRow("::ffff:127.0.0.1", true)]
    [DataRow("0.0.0.0", false)]
    [DataRow("::", false)]
    [DataRow("192.168.1.5", false)]
    [DataRow("10.0.0.1", false)]
    public async Task Address_ThatOthersReach_NeedsAuthorization(string text, bool isLoopback)
    {
        var address = IPAddress.Parse(text);
        Assert.AreEqual(isLoopback, BindingPolicy.Allows(address, hasAuthorization: false, isEncrypted: true));
        Assert.AreEqual(isLoopback, BindingPolicy.Allows(address, hasAuthorization: true, isEncrypted: false));
        Assert.IsTrue(BindingPolicy.Allows(address, hasAuthorization: true, isEncrypted: true));
        var options = new McpHttpOptions { Endpoint = new IPEndPoint(address, 0) };
        using var issuer = new TestIssuer();
        McpHttpOptions authorized = options with { Authorization = issuer.Authorization() };
        (authorized with { TlsTerminatedByProxy = true }).Validate();
        if (isLoopback)
        {
            authorized.Validate();
        }
        else
        {
            Assert.Contains("TlsTerminatedByProxy", Assert.ThrowsExactly<ArgumentException>(authorized.Validate).Message);

            // The start fails before a port is opened.
            using var server = new PowerSharpMcpServer();
            ArgumentException refusal = await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await server.StartHttpAsync(options));
            Assert.AreEqual("Endpoint", refusal.ParamName);
        }
    }

    [TestMethod]
    public void HostNames_OfOtherMachines_NeedAuthorization()
    {
        var options = new McpHttpOptions { AllowedHosts = ["slides.example.com"] };
        Assert.AreEqual("AllowedHosts", Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
        using var issuer = new TestIssuer();
        (options with { Authorization = issuer.Authorization() }).Validate();
    }

    [TestMethod]
    [DataRow("*")]
    [DataRow("https://app.example.com/")]
    [DataRow("app.example.com")]
    public void Origins_ThatAreNone_AreRefused(string origin)
    {
        var options = new McpHttpOptions { AllowedOrigins = [origin] };
        Assert.AreEqual("AllowedOrigins", Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
    }
}
