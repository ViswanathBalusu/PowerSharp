// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-200")]
[Requirement("FR-AGT-214")]
public sealed class SseWriterTests
{
    [TestMethod]
    public async Task Event_IsOneDataFieldAndAnEmptyLine()
    {
        using var body = new FlushCounter();
        var writer = new SseWriter(body);
        await writer.WriteAsync(new TextMessageContentEvent("m", "One\r\ntwo \u2028 \"three\" <é> 😀"), CancellationToken.None);
        await writer.WriteHeartbeatAsync(CancellationToken.None);
        await writer.WriteAsync(new RunStartedEvent("t", "r", "1.0"), CancellationToken.None);
        string text = Encoding.UTF8.GetString(body.ToArray());
        string[] lines = text.Split('\n');
        Assert.HasCount(7, lines);
        Assert.StartsWith("""data: {"type":"TEXT_MESSAGE_CONTENT","messageId":"m","delta":"One\r\ntwo """, lines[0]);
        Assert.AreEqual("One\r\ntwo \u2028 \"three\" <é> 😀", JsonElement.Parse(lines[0]["data: ".Length..]).GetProperty("delta").GetString());
        CollectionAssert.AreEqual(
            (string[])["", ": keep-alive", "", """data: {"type":"RUN_STARTED","threadId":"t","runId":"r","protocolVersion":"1.0"}""", "", ""], lines[1..]);
        Assert.AreEqual(3, body.Flushes, "Each event leaves at once.");
    }

    [TestMethod]
    public async Task Answer_HasTheHeadersOfAStream()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Respond("Hello."));
        using HttpResponseMessage response = await test.SendAsync(test.Input("Hi").ToJsonString());
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType?.ToString());
        Assert.IsTrue(response.Headers.CacheControl!.NoCache && response.Headers.CacheControl.NoStore);
        Assert.AreEqual("no", Assert.ContainsSingle(response.Headers.GetValues("X-Accel-Buffering")));
        _ = await response.Content.ReadAsStringAsync();
    }

    [TestMethod]
    public async Task Compression_OfTheApplication_LeavesTheStreamAlone()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Respond("Hello."),
            map: (application, host) =>
            {
                _ = application.UseResponseCompression();
                _ = application.MapPowerSharpAgUi(AgUiTest.Pattern, host);
                _ = application.MapGet("/packed", () => Results.Text(new string('a', 10_000), "text/event-stream"));
            },
            services: services => services.AddResponseCompression(options => options.MimeTypes = ["text/event-stream"]).AddLogging());
        test.Server.Client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip");
        using HttpResponseMessage other = await test.Server.Client.GetAsync("/packed");
        Assert.Contains("gzip", other.Content.Headers.ContentEncoding, "The middleware works.");
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        Assert.AreEqual("success", stream.Outcome);
    }

    private sealed class FlushCounter : MemoryStream
    {
        internal int Flushes { get; private set; }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            Flushes++;
            return Task.CompletedTask;
        }
    }
}
