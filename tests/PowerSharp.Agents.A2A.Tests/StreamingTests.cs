// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>The streams of tasks. <see cref="A2AStream"/> checks each event and their order as well.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-255")]
[Requirement("FR-AGT-510")]
public sealed class StreamingTests
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(250);

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task Stream_BeginsWithTheTask_AndEndsWithItsState(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(new ChatScript().Respond("Hello."));
        IReadOnlyList<JsonElement> events = await test.StreamAsync(way, "SendStreamingMessage", test.Message("Hi"));
        CollectionAssert.AreEqual((string[])[TaskStates.Submitted, TaskStates.Working, TaskStates.Working, TaskStates.Completed], events.Select(A2AStream.StateOf).ToArray());
        JsonElement task = events[0].GetProperty("task");
        Assert.AreEqual("client-message-1", Assert.ContainsSingle(task.GetProperty("history").EnumerateArray()).GetProperty("messageId").GetString());
        Assert.AreEqual("Hello.", A2AStream.TextOf(events[2]));
        JsonElement last = events[^1].GetProperty("statusUpdate");
        Assert.AreEqual("Hello.", A2ATest.TextOf(last));

        // The piece had the ID that the message has in the thread, so a client replaces the one with the other.
        Assert.AreEqual(IdOfMessage(events[2]), IdOfMessage(events[^1]));
        Assert.IsTrue(JsonElement.DeepEquals(last.GetProperty("status"), (await test.GetAsync(A2ATest.IdOf(task))).GetProperty("status")));
    }

    [TestMethod]
    public async Task Text_ComesAsAFewUpdates_WithAllOfItSoFar()
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model));
        await using A2AStream stream = await test.OpenAsync(Way.Http, "SendStreamingMessage", test.Message("Hi"));
        model.Say("word 0 ");
        Assert.AreEqual("word 0 ", A2AStream.TextOf(await stream.UntilAsync(item => A2AStream.TextOf(item) is not null)));

        // The clock stands still, so the next hundred words wait. The timer tells that the first of them has come.
        int timers = test.Kit.Clock.ActiveTimerCount;
        string all = "word 0 " + string.Concat(Enumerable.Range(1, 100).Select(i => "word " + i + " "));
        for (int i = 1; i <= 100; i++)
        {
            model.Say("word " + i + " ");
        }

        Assert.IsTrue(await Task.Run(() => SpinWait.SpinUntil(() => test.Kit.Clock.ActiveTimerCount > timers, A2ATest.Patience)));
        test.Kit.Clock.Advance(s_interval);
        string second = A2AStream.TextOf((await stream.NextAsync())!.Value)!;
        Assert.StartsWith("word 0 word 1 ", second);
        Assert.StartsWith(second, all);

        model.Finish();
        JsonElement last = (await stream.ReadToEndAsync())[^1];
        Assert.AreEqual(all.TrimEnd(), A2ATest.TextOf(last.GetProperty("statusUpdate")).TrimEnd());
        Assert.HasCount(2, stream.Events.Where(item => A2AStream.TextOf(item) is not null), "There was time for one update more, and no other.");
    }

    [TestMethod]
    public void Coalescer_GivesTheWholeText_NeverMoreOftenThanAllowed()
    {
        var clock = new TestClock();
        var text = new TextCoalescer(s_interval, clock);
        Assert.IsNull(text.Wait);
        Assert.IsFalse(text.TryTake(out _, out _));
        text.Begin("a");
        text.Add("a", "One");
        AssertTake("a", "One");
        text.Add("a", " two");
        Assert.AreEqual(s_interval, text.Wait);
        AssertNothing();
        clock.Advance(s_interval - TimeSpan.FromTicks(1));
        AssertNothing();
        clock.Advance(TimeSpan.FromTicks(1));
        AssertTake("a", "One two");
        Assert.IsNull(text.Wait);

        // The end of one message waits as well, and comes before the next message.
        text.Add("a", " three");
        text.Begin("b");
        text.Add("b", "Four");
        AssertNothing();
        clock.Advance(s_interval);
        AssertTake("a", "One two three");
        AssertNothing();
        clock.Advance(s_interval);
        AssertTake("b", "Four");
        clock.Advance(s_interval);
        AssertNothing();

        // What the client has already is no news, but it is in the text when more comes. A message whose beginning is unknown is not told.
        text.Begin("c");
        text.Add("c", "Five", isNews: false);
        AssertNothing();
        text.Add("z", "?");
        AssertNothing();
        text.Add("c", " six");
        AssertTake("c", "Five six");
        clock.Advance(s_interval);
        text.Add("c", new string('x', TextCoalescer.MaxLength));
        AssertNothing();
        text.Add("c", "x");
        AssertNothing();

        void AssertTake(string id, string expected)
        {
            Assert.IsTrue(text.TryTake(out string? foundId, out string? found));
            Assert.AreEqual((id, expected), (foundId, found));
        }

        void AssertNothing()
        {
            Assert.IsFalse(text.TryTake(out _, out _));
        }
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task Stream_ClosesInEachState_ThatEndsOrWaits(Way way)
    {
        await using A2ATest test = await A2ATest.CreateAsync(
            A2ATest.Delete().Turn(turn => turn.WaitForCancellation()), options => options with { Budget = options.Budget with { MaxModelCalls = 1 } });
        IReadOnlyList<JsonElement> asked = await test.StreamAsync(way, "SendStreamingMessage", test.Message("Delete it."));
        Assert.AreEqual(TaskStates.InputRequired, A2AStream.StateOf(asked[^1]));
        string id = A2ATest.IdOf(asked[0].GetProperty("task"));

        // Whoever subscribes to a task that waits gets the question, and the stream is over.
        JsonElement only = Assert.ContainsSingle(await test.StreamAsync(way, "SubscribeToTask", A2ATest.Task(id)));
        Assert.IsTrue(JsonElement.DeepEquals(asked[^1].GetProperty("statusUpdate").GetProperty("status"), only.GetProperty("task").GetProperty("status")));

        // The answer needs one more call of the model than the budget has.
        IReadOnlyList<JsonElement> failed = await test.StreamAsync(
            way, "SendStreamingMessage", test.Message([A2ATest.Answer(A2ATest.QuestionOf(only.GetProperty("task")), """{"approved":true}""")], taskId: id));
        CollectionAssert.AreEqual((string[])[TaskStates.Working, TaskStates.Failed], failed.Select(A2AStream.StateOf).ToArray());
        Assert.AreEqual("PSA4108", failed[^1].GetProperty("statusUpdate").GetProperty("status").GetProperty("message").GetProperty("metadata").GetProperty("powersharp").GetProperty("code").GetString());

        await using A2AStream stream = await test.OpenAsync(way, "SendStreamingMessage", test.Message("Again."));
        string other = A2ATest.IdOf((await stream.NextAsync())!.Value.GetProperty("task"));
        _ = await test.CallAsync(way, "CancelTask", A2ATest.Task(other));
        Assert.AreEqual(TaskStates.Canceled, A2AStream.StateOf((await stream.ReadToEndAsync())[^1]));
    }

    [TestMethod]
    [DataRow(Way.Http)]
    [DataRow(Way.Rpc)]
    public async Task SecondSubscriber_GetsTheRestAndTheSameEnd(Way way)
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model));
        await using A2AStream first = await test.OpenAsync(way, "SendStreamingMessage", test.Message("Hi"));
        model.Say("One ");
        Assert.AreEqual("One ", A2AStream.TextOf(await first.UntilAsync(item => A2AStream.TextOf(item) is not null)));
        string id = A2ATest.IdOf(first.Events[0].GetProperty("task"));

        await using A2AStream second = await test.OpenAsync(way, "SubscribeToTask", A2ATest.Task(id));
        Assert.AreEqual(TaskStates.Working, A2AStream.StateOf((await second.NextAsync())!.Value));
        model.Say("two");
        Assert.AreEqual("One two", A2AStream.TextOf((await second.NextAsync())!.Value), "It has what was said before.");
        model.Finish();
        JsonElement end = (await first.ReadToEndAsync())[^1];
        Assert.AreEqual(TaskStates.Completed, A2AStream.StateOf(end));
        Assert.IsTrue(JsonElement.DeepEquals(end, (await second.ReadToEndAsync())[^1]));
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("POST")]
    public async Task Subscribe_TakesBothMethods(string method)
    {
        // The definition says GET and the table of the specification POST.
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete());
        string id = A2ATest.IdOf(await test.SendAsync(test.Message("Delete it.")));
        using HttpResponseMessage response = await test.RequestAsync(
            new HttpRequestMessage(new HttpMethod(method), A2ATest.BasePath + "/tasks/" + id + ":subscribe") { Headers = { { "A2A-Version", "1.0" } } }, A2ATest.Ann);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType?.MediaType);
    }

    [TestMethod]
    public async Task SlowSubscriber_IsLetGo_AndTheTaskGoesOn()
    {
        // The server holds 4 KB for the client and the host 20 events. The first piece is larger than that, so the stream waits for the client.
        string large = new('x', 60_000);
        string[] chunks = [large, .. Enumerable.Range(0, 2_000).Select(i => " " + i)];
        await using A2ATest test = await A2ATest.CreateAsync(
            new ChatScript().Turn(turn => turn.StreamText(chunks)), options => options with { Limits = AgentHostLimits.Default with { MaxQueuedEvents = 20 } }, bufferSize: 4 * 1024);
        await using A2AStream stream = await test.OpenAsync(Way.Http, "SendStreamingMessage", test.Message("Tell me everything."));
        string id = A2ATest.IdOf((await stream.NextAsync())!.Value.GetProperty("task"));
        JsonElement task = await test.WaitForAsync(id, TaskStates.Completed);
        IReadOnlyList<JsonElement> events = await stream.ReadToEndAsync();
        Assert.AreEqual(TaskStates.Working, A2AStream.StateOf(events[^1]), "It ends without the end of the task, so the client knows that it missed something.");
        Assert.AreEqual(string.Concat(chunks), A2ATest.TextOf(task));
    }

    [TestMethod]
    [DataRow(15)]
    [DataRow(5)]
    public async Task SilentStream_HasACommentForEachInterval(int seconds)
    {
        var model = new PacedChatClient();
        await using A2ATest test = await A2ATest.CreateAsync(new AgentTestHost(model), A2ATest.Options with { HeartbeatInterval = TimeSpan.FromSeconds(seconds) });
        await using A2AStream stream = await test.OpenAsync(Way.Http, "SendStreamingMessage", test.Message("Hi"));
        _ = await stream.UntilAsync(item => A2AStream.StateOf(item) == TaskStates.Working);
        for (int i = 1; i <= 3; i++)
        {
            test.Kit.Clock.Advance(TimeSpan.FromSeconds(seconds));
            _ = await stream.NextAsync();
            Assert.AreEqual(i, stream.Comments);
        }

        model.Finish();
        Assert.AreEqual(TaskStates.Completed, A2AStream.StateOf((await stream.ReadToEndAsync())[^1]));
        Assert.AreEqual(3, stream.Comments);
    }

    private static string? IdOfMessage(JsonElement item)
    {
        return A2AStream.StatusOf(item)!.Value.GetProperty("message").GetProperty("messageId").GetString();
    }
}
