// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Http;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-364")]
public sealed class HealthTests
{
    [TestMethod]
    public async Task Ready_NeedsAModelAndSaysNothingElse()
    {
        await using (TestServer without = await TestServer.StartAsync())
        {
            Assert.AreEqual("""{"status":"ok"}""", (await without.CallAsync(HttpMethod.Get, "/healthz", token: string.Empty)).GetRawText());
            Assert.AreEqual(
                """{"status":"notReady","missing":"model"}""", (await without.CallAsync(HttpMethod.Get, "/readyz", expected: HttpStatusCode.ServiceUnavailable, token: string.Empty)).GetRawText());
        }

        await using TestServer with = await TestServer.StartAsync(new ChatScript().CreateClient());
        Assert.AreEqual("""{"status":"ready"}""", (await with.CallAsync(HttpMethod.Get, "/readyz", token: string.Empty)).GetRawText());
        Assert.IsFalse(Directory.EnumerateFiles(with.Options.DataRoot, ".ready-*").Any());
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task DataRoot_ThatCannotBeWritten_IsNotReady()
    {
        if (Environment.UserName == "root")
        {
            Assert.Inconclusive("This account can write everywhere.");
        }

        await using TestServer server = await TestServer.StartAsync(new ChatScript().CreateClient());
        _ = await server.CallAsync(HttpMethod.Get, "/readyz", token: string.Empty);
        UnixFileMode mode = File.GetUnixFileMode(server.Options.DataRoot);
        File.SetUnixFileMode(server.Options.DataRoot, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            server.Clock.Advance(TimeSpan.FromSeconds(5));
            string answer = (await server.CallAsync(HttpMethod.Get, "/readyz", expected: HttpStatusCode.ServiceUnavailable, token: string.Empty)).GetRawText();
            Assert.AreEqual("""{"status":"notReady","missing":"stores"}""", answer);
            _ = await server.CallAsync(HttpMethod.Get, "/healthz", token: string.Empty);
        }
        finally
        {
            File.SetUnixFileMode(server.Options.DataRoot, mode);
        }

        // Somebody who asks often does not make the server write often.
        _ = await server.CallAsync(HttpMethod.Get, "/readyz", expected: HttpStatusCode.ServiceUnavailable, token: string.Empty);
        server.Clock.Advance(TimeSpan.FromSeconds(5));
        _ = await server.CallAsync(HttpMethod.Get, "/readyz", token: string.Empty);
    }
}
