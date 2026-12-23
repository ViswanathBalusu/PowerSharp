// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-001")]
public sealed class SmokeTests
{
    /// <summary>Compiles the paths that every test uses once, so that the first tests do not pay for them out of their own time limit.</summary>
    [AssemblyInitialize]
    public static async Task WarmUpAsync(TestContext context)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.RequestAsync("tools/list");
        _ = await client.BuildAsync();
        _ = await client.UseAsync("describe_presentation");
        _ = await client.UseAsync("render_slide", """{"slide":"slide#1","maxLongEdge":64}""");
        _ = await client.UseAsync("lint_presentation");
        _ = await client.UseAsync("save_presentation", """{"path":"warm.pptx"}""");
        _ = await client.UseAsync("open_presentation", """{"path":"warm.pptx"}""");
        await using (TestClient asking = Client.ElicitationTests.Asking())
        {
            const string Delete = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";
            _ = await asking.BuildAsync();
            _ = await Client.ElicitationTests.RetryAsync(asking, "apply_operations", Delete, await asking.CallAsync("apply_operations", Delete), "approval", """{"action":"accept","content":{"approve":true}}""");
        }

        using (var session = new PowerSharp.Ai.PresentationSession())
        {
            _ = await TestClient.BuildAsync(session);
        }

        await using HttpTestServer server = await HttpTestServer.StartAsync();
        _ = await server.UseAsync("create_presentation");
        context.CancellationToken.ThrowIfCancellationRequested();
    }

    [TestMethod]
    public void AssemblyMarker_OwnTestProject_IsReachableAndInternal()
    {
        Assert.AreEqual("PowerSharp.Mcp", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
