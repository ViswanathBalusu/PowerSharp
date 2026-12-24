// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Configuration;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-353")]
[Requirement("FR-AGT-361")]
public sealed class ServerOptionsReaderTests
{
    private const string Canary = "CANARY-51c0";

    private static readonly string[] s_bearer =
    [
        "Authentication:Mode=bearer", "Authentication:Issuer=https://login.example.com", "Authentication:Audience=https://slides.example.com",
        "Authentication:KeysAddress=https://login.example.com/keys", "PublicAddress=https://slides.example.com",
    ];

    [TestMethod]
    public void NoSettings_AreLoopbackWithoutModelAndDoors()
    {
        ServerOptions options = Read();
        Assert.AreEqual(AuthenticationMode.Loopback, options.Mode);
        Assert.IsTrue(options.Addresses.Single().IsLoopback);
        Assert.IsNull(options.Model);
        Assert.IsFalse(options.LogContent);
        Assert.IsEmpty(options.AllowedOrigins);
        CollectionAssert.AreEquivalent((string[])["localhost", "127.0.0.1", "[::1]"], options.AllowedHosts.ToArray());
        Assert.AreEqual(TimeSpan.FromSeconds(20), options.ShutdownTimeout);
        Assert.AreEqual((2, 8, 50), (options.Limits.RunsPerPrincipal, options.Limits.StreamsPerPrincipal, options.Limits.WorkspacesPerPrincipal));
    }

    [TestMethod]
    [DataRow("http://0.0.0.0:5180")]
    [DataRow("http://*:5180")]
    [DataRow("http://+:5180")]
    [DataRow("http://[::]:5180")]
    [DataRow("http://192.168.1.5:5180")]
    [DataRow("http://127.0.0.1:5180;http://10.0.0.1:5180")]
    public void AddressOfOtherMachines_NeedsBearerTokensAndTls(string urls)
    {
        Assert.Contains("bearer", Fails("Urls=" + urls).Message);
        Assert.Contains("encrypted", Fails([.. s_bearer, "Urls=" + urls]).Message);
        ServerOptions options = Read([.. s_bearer, "Urls=" + urls, "Tls:TerminatedByProxy=true"]);
        Assert.AreEqual(AuthenticationMode.Bearer, options.Mode);
        CollectionAssert.AreEqual((string[])["slides.example.com"], options.AllowedHosts.ToArray(), "A server for others is not known as localhost.");
    }

    [TestMethod]
    [DataRow("http://127.0.0.1:5180")]
    [DataRow("http://127.8.9.1:1")]
    [DataRow("http://[::1]:5180")]
    [DataRow("http://localhost:5180")]
    public void AddressOfThisMachine_IsLoopback(string urls)
    {
        Assert.IsTrue(Read("Urls=" + urls).Addresses.Single().IsLoopback);
    }

    [TestMethod]
    [DataRow("Urls=http://example.com:80")]
    [DataRow("Urls=http://localhost.example.com:80")]
    [DataRow("Urls=ftp://127.0.0.1:5180")]
    [DataRow("Urls=http://user:CANARY-51c0@127.0.0.1:5180")]
    [DataRow("Urls=http://127.0.0.1:5180/CANARY-51c0")]
    [DataRow("Urls=https://127.0.0.1:5180")]
    [DataRow("Tls:Certificate=CANARY-51c0")]
    [DataRow("AllowedOrigins=*")]
    [DataRow("AllowedOrigins=http://localhost:5173/CANARY-51c0")]
    [DataRow("AllowedHosts=*")]
    [DataRow("AllowedHosts=*.example.com")]
    [DataRow("Authentication:Mode=none")]
    [DataRow("Authentication:Issuer=CANARY-51c0")]
    [DataRow("Authentication:Mode=bearer")]
    [DataRow("Authentikation:Mode=CANARY-51c0")]
    [DataRow("Model:Keey=CANARY-51c0")]
    [DataRow("Limits:Runs=0")]
    [DataRow("Limits:Runs=-1")]
    [DataRow("Limits:Runs=CANARY-51c0")]
    [DataRow("LogContent=CANARY-51c0")]
    [DataRow("Doors:A2A=CANARY-51c0")]
    [DataRow("Doors:Mcp=true")]
    [DataRow("ShutdownTimeoutSeconds=0")]
    public void Setting_Wrong_IsAnErrorWithoutItsValue(string setting)
    {
        Assert.DoesNotContain(Canary, Fails(setting).Message);
    }

    [TestMethod]
    [Requirement("FR-AGT-359")]
    public void Model_NeedsAddressNameAndKey()
    {
        string[] all = ["Model:Address=https://models.example.com/v1", "Model:Name=m", "Model:Key=" + Canary];
        ServerOptions options = Read(all);
        Assert.AreEqual(Canary, options.Model!.Key.Reveal());
        Assert.DoesNotContain(Canary, options.ToString());
        for (int i = 0; i < all.Length; i++)
        {
            string[] rest = [.. all.Where((_, index) => index != i)];
            ServerConfigurationException exception = Fails(rest);
            Assert.Contains("'" + all[i].Split('=')[0] + "' is missing", exception.Message);
            Assert.DoesNotContain(Canary, exception.Message);
        }

        Assert.Contains("https", Fails(["Model:Address=http://models.example.com", .. all[1..]]).Message);
        Assert.IsNotNull(Read(["Model:Address=http://127.0.0.1:8080/v1", .. all[1..]]).Model);
        Assert.DoesNotContain(Canary, Fails([.. all[..2], "Model:Key=" + Canary + "\n more"]).Message);
    }

    [TestMethod]
    [DataRow("Authentication:KeysAddress=http://login.example.com/keys")]
    [DataRow("Authentication:Authority=http://login.example.com")]
    [DataRow("Authentication:ReadScope=a b")]
    [DataRow("PublicAddress=https://slides.example.com/app")]
    public void BearerSetting_Unsafe_IsAnError(string setting)
    {
        _ = Fails([.. s_bearer.Where(item => !item.StartsWith(setting.Split('=')[0], StringComparison.Ordinal)), setting]);
    }

    [TestMethod]
    public void DataRoot_InsideTheWebRoot_IsAnError()
    {
        using var root = new TestTempDirectory();
        _ = Fails("WebRoot=" + root.Path, "DataRoot=" + root.GetPath("data"));
        _ = Fails("WebRoot=" + root.Path, "DataRoot=" + root.Path);
        _ = Read("WebRoot=" + root.GetPath("web"), "DataRoot=" + root.GetPath("web-data"));
    }

    [TestMethod]
    [DataRow("--key")]
    [DataRow("--Model:Key=CANARY-51c0")]
    [DataRow("CANARY-51c0")]
    [DataRow("--urls")]
    public void CommandLine_SwitchThatIsNone_IsAnErrorThatRepeatsNothing(string argument)
    {
        Assert.DoesNotContain(Canary, Assert.ThrowsExactly<ServerConfigurationException>(() => ServerConfiguration.Read([argument])).Message);
    }

    [TestMethod]
    public void CommandLine_AndFile_AreReadInOrder()
    {
        using var root = new TestTempDirectory();
        string file = root.WriteAllText("settings.json", """{"Urls":"http://127.0.0.1:1","AllowedOrigins":["http://localhost:5173","http://localhost:5174"],"Limits":{"Runs":3}}""");
        ServerOptions options = ServerOptionsReader.Read(ServerConfiguration.Read(["--config", file, "--urls=http://127.0.0.1:2", "--data", root.GetPath("data")]));
        Assert.AreEqual(2, options.Addresses.Single().Port);
        Assert.AreEqual(3, options.Limits.Runs);
        Assert.HasCount(2, options.AllowedOrigins);
        Assert.AreEqual(root.GetPath("data"), options.DataRoot);
        string broken = root.WriteAllText("broken.json", "{\"Model\":{\"Key\":\"" + Canary + "\"");
        Assert.DoesNotContain(Canary, Assert.ThrowsExactly<ServerConfigurationException>(() => ServerConfiguration.Read(["--config", broken])).Message);
    }

    private static ServerConfigurationException Fails(params string[] settings)
    {
        return Assert.ThrowsExactly<ServerConfigurationException>(() => Read(settings));
    }

    private static ServerOptions Read(params string[] settings)
    {
        return ServerOptionsReader.Read(new ConfigurationBuilder().AddInMemoryCollection(
            settings.Select(setting => setting.Split('=', 2)).Select(parts => KeyValuePair.Create(parts[0], (string?)parts[1]))).Build());
    }
}
