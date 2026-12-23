// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Sandbox;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-131")]
public sealed class SessionLimitsTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheRequirement()
    {
        PowerSharpMcpServerOptions options = PowerSharpMcpServerOptions.Default;
        Assert.AreEqual(8, options.Session.MaxOpenDecks);
        Assert.AreEqual(536_870_912, options.Session.Limits.MaxInputBytes);
        Assert.AreEqual(16_000_000, options.Tools.MaxRenderPixels);
        Assert.AreEqual(TimeSpan.FromSeconds(60), options.CallTimeout);
        Assert.AreEqual(TimeSpan.FromMinutes(30), options.DeckIdleTimeout);
    }

    [TestMethod]
    public void Options_DurationsThatMeanNothing_AreRefused()
    {
        foreach (TimeSpan value in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-5), TimeSpan.MaxValue })
        {
            Assert.AreEqual("CallTimeout", Assert.ThrowsExactly<ArgumentException>(() => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { CallTimeout = value })).ParamName);
            Assert.AreEqual("DeckIdleTimeout", Assert.ThrowsExactly<ArgumentException>(() => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { DeckIdleTimeout = value })).ParamName);
        }

        new PowerSharpMcpServer(new PowerSharpMcpServerOptions { CallTimeout = Timeout.InfiniteTimeSpan, DeckIdleTimeout = Timeout.InfiniteTimeSpan }).Dispose();
    }

    [TestMethod]
    public async Task OpenDecks_AreCountedForEachPrincipal()
    {
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Session = new PresentationSessionOptions { MaxOpenDecks = 2 } });
        await using var first = new TestClient(server, owns: false, "first");
        await using var firstAgain = new TestClient(server, owns: false, "first");
        await using var second = new TestClient(server, owns: false, "second");
        _ = await first.UseAsync("create_presentation");
        string deck = (await firstAgain.UseAsync("create_presentation")).GetProperty("deck").GetString()!;
        _ = await first.FailAsync("create_presentation", "{}", "PSA0501");
        _ = await second.UseAsync("create_presentation");
        _ = await first.UseAsync("close_presentation", "{\"deck\":\"" + deck + "\"}");
        _ = await first.UseAsync("create_presentation");
    }

    [TestMethod]
    public async Task File_AboveTheLimit_IsNotRead()
    {
        using var folder = new TestFolder();
        await File.WriteAllBytesAsync(folder.File("big.pptx"), new byte[2049]);
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions
        {
            AllowedRoots = [folder.Path],
            Session = new PresentationSessionOptions { Limits = ResourceLimits.Untrusted with { MaxInputBytes = 2048 } },
        });
        JsonElement error = await client.FailAsync("open_presentation", """{"path":"big.pptx"}""", "PSA0505");
        Assert.AreEqual("2048 bytes", error.GetProperty("expected")[0].GetString());
    }

    [TestMethod]
    public async Task Render_AskedForMore_StaysBelowThePixelLimit()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { MaxRenderPixels = 20_000 } });
        _ = await client.BuildAsync();
        foreach ((string tool, string arguments) in new[] { ("render_slide", """{"slide":"slide#1","maxLongEdge":8192}"""), ("render_contact_sheet", """{"maxLongEdge":8192}""") })
        {
            JsonElement result = await client.CallAsync(tool, arguments);
            byte[] png = result.GetProperty("content")[0].GetProperty("data").GetBytesFromBase64();

            // Width and height are the first two numbers of the IHDR chunk.
            long pixels = (long)System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)) * System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
            Assert.IsLessThanOrEqualTo(20_000, pixels, tool);
        }
    }

    [TestMethod]
    public async Task Call_OutOfTime_FailsWithAToolErrorAndTheServerGoesOn()
    {
        var started = new TaskCompletionSource();
        var clock = new TestClock();
        AIFunction slow = AIFunctionFactory.Create(
            async (CancellationToken token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
            "slow",
            "Never ends.");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { CallTimeout = TimeSpan.FromSeconds(5), TimeProvider = clock, Tools = new ToolsetOptions { AdditionalTools = [slow] } });
        int id = await client.SendAsync("tools/call", "\"name\":\"slow\",\"arguments\":{}");
        await started.Task;
        clock.Advance(TimeSpan.FromSeconds(5));

        JsonElement result = (await client.ResponseAsync(id)).GetProperty("result");
        Assert.IsTrue(result.GetProperty("isError").GetBoolean());
        JsonElement error = JsonElement.Parse(TestClient.TextOf(result)).GetProperty("error");
        Assert.AreEqual("PSA0507", error.GetProperty("code").GetString());
        Assert.AreEqual("5 seconds", error.GetProperty("expected")[0].GetString());
        _ = await client.UseAsync("list_open_presentations");
    }

    [TestMethod]
    public async Task Run_ToolThatComputes_DoesNotHoldTheCaller()
    {
        // The tool never waits. The caller has to get its thread back, or it could not read the message that cancels the call.
        using var stop = new CancellationTokenSource();
        var watch = new Stopwatch();
        ValueTask<ToolOutcome> call = new SessionLimits(Timeout.InfiniteTimeSpan, TimeProvider.System).RunAsync(
            static token =>
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                }
            },
            stop.Token);
        Assert.IsFalse(call.IsCompleted);
        watch.Start();
        await stop.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await call);
        Assert.IsLessThan(TimeSpan.FromSeconds(5), watch.Elapsed);
    }
}
