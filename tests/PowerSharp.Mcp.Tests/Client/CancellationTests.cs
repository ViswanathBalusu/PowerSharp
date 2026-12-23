// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Client;

/// <summary>Both signals of a cancellation, <c>notifications/cancelled</c> and the end of the response stream, against a batch that takes long.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-116")]
public sealed class CancellationTests
{
    public required TestContext TestContext { get; init; }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Signal_StopsTheBatchWithin200Milliseconds_TakesItBackAndIsNotAnswered(bool isHttp)
    {
        // On a loaded computer a run can go wrong in two ways that say nothing about the code: the batch is over before the signal arrives, or the signal is
        // late. When the signal has no effect, or always a late one, every run goes wrong.
        TimeSpan best = TimeSpan.MaxValue;
        for (int run = 0; run < 10 && best >= TimeSpan.FromMilliseconds(200); run++)
        {
            TimeSpan time = await MeasureAsync(isHttp) ?? TimeSpan.MaxValue;
            best = time < best ? time : best;
        }

        TestContext.WriteLine("From the signal to the free deck: " + best);
        Assert.IsLessThan(TimeSpan.FromMilliseconds(200), best);
    }

    // Gives nothing when the batch was over before the signal.
    private static async Task<TimeSpan?> MeasureAsync(bool isHttp)
    {
        using var session = new PresentationSession();
        DeckHandle deck = await TestClient.BuildAsync(session);
        long version = await session.ReadAsync(deck, static presentation => presentation.Version);
        long after;
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Sessions = new Provider(session) });
        var watch = new Stopwatch();
        if (isHttp)
        {
            var reply = new Reply();
            using var closed = new CancellationTokenSource();
            byte[] body = Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":" + LongCall() + "}");
            Task call = server.Core.RunAsync(server.Application, new McpHttpRequest("p", "tools/call", "apply_operations", body, "2026-07-28", false), reply, closed.Token);
            await reply.SecondEvent.WaitAsync(TimeSpan.FromSeconds(60));
            watch.Start();
            await closed.CancelAsync();
            after = await session.ReadAsync(deck, static presentation => presentation.Version);
            watch.Stop();
            if (after != version)
            {
                return null;
            }

            _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await call);
            Assert.IsFalse(reply.IsAnswered);
        }
        else
        {
            await using var client = new TestClient(server, owns: false);
            await client.WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/call\",\"params\":" + LongCall() + "}");
            _ = await client.NotificationAsync("notifications/progress");
            _ = await client.NotificationAsync("notifications/progress");
            watch.Start();
            await client.WriteAsync("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":700}}""");
            after = await session.ReadAsync(deck, static presentation => presentation.Version);
            watch.Stop();
            if (after != version)
            {
                return null;
            }

            _ = await client.UseAsync("list_open_presentations");
            Assert.IsFalse(client.HasResponse(700), "A cancelled call must not be answered.");
        }

        Assert.AreEqual(2, await session.ReadAsync(deck, static presentation => presentation.Slides.Count));
        return watch.Elapsed;
    }

    // Hundreds of slides, which are more work than the signal needs to arrive.
    private static string LongCall()
    {
        var text = new StringBuilder("{\"name\":\"apply_operations\",\"arguments\":{\"ops\":[");
        for (int i = 0; i < 400; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{(i == 0 ? "" : ",")}{{\"op\":\"duplicateSlide\",\"slide\":\"slide#1\"}}");
        }

        return text.Append("]},").Append(TestClient.Meta.Replace("\"_meta\":{", "\"_meta\":{\"progressToken\":1,", StringComparison.Ordinal)).Append('}').ToString();
    }

    private sealed class Reply : IMcpHttpReply
    {
        private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _events;

        internal Task SecondEvent => _second.Task;

        internal bool IsAnswered { get; private set; }

        public Task WriteSingleAsync(ReadOnlyMemory<byte> message, int? errorCode, CancellationToken cancellationToken)
        {
            IsAnswered = true;
            return Task.CompletedTask;
        }

        public Task WriteEventAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
        {
            IsAnswered |= JsonElement.Parse(message.Span).TryGetProperty("id", out _);
            if (++_events == 2)
            {
                _second.SetResult();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class Provider(PresentationSession session) : IPresentationSessionProvider
    {
        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(session);
        }
    }
}
