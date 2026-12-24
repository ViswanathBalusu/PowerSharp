// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Diagnostics;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-109")]
public sealed class AgentTelemetryTests
{
    private const string Canary = "canary-7f3a";

    [TestMethod]
    public async Task Run_MakesATreeOfSpansWithTheConventionalNames()
    {
        (List<Activity> spans, List<Measurement> measurements, List<AgentEvent> events) = await RunAsync(logContent: false);

        Activity run = spans.Single(span => span.OperationName == "invoke_agent powersharp.deck_agent");
        Activity[] chats = [.. spans.Where(span => span.OperationName == "chat scripted-model")];
        Activity[] tools = [.. spans.Where(span => span.OperationName.StartsWith("execute_tool", StringComparison.Ordinal))];
        Assert.HasCount(2, chats);
        CollectionAssert.AreEquivalent(
            (string[])["execute_tool apply_operations", "execute_tool find_text", "execute_tool unknown"], tools.Select(span => span.OperationName).ToArray());
        Assert.IsTrue(chats.Concat(tools).All(span => span.ParentSpanId == run.SpanId && span.TraceId == run.TraceId));

        Assert.AreEqual("invoke_agent", run.GetTagItem("gen_ai.operation.name"));
        Assert.AreEqual("completed", run.GetTagItem("powersharp.agent.run.state"));
        Assert.AreEqual(((RunStarted)events[0]).ThreadId, run.GetTagItem("gen_ai.conversation.id"));
        Assert.AreEqual(11L, run.GetTagItem("gen_ai.usage.input_tokens"));
        Assert.IsTrue(chats.All(span => span.Kind == ActivityKind.Client && (string?)span.GetTagItem("gen_ai.operation.name") == "chat"
            && (string?)span.GetTagItem("gen_ai.provider.name") == ScriptedChatClient.ProviderName && (string?)span.GetTagItem("gen_ai.request.model") == "scripted-model"));
        Assert.AreEqual(11L, chats[0].GetTagItem("gen_ai.usage.input_tokens"));
        Assert.AreEqual(5L, chats[0].GetTagItem("gen_ai.usage.output_tokens"));

        Activity failed = tools.Single(span => span.OperationName == "execute_tool unknown");
        Assert.AreEqual((ActivityStatusCode.Error, "tool_error"), (failed.Status, (string?)failed.GetTagItem("error.type")));
        Assert.AreEqual(ActivityStatusCode.Unset, run.Status);

        Assert.AreEqual(6, measurements.Count(item => item.Name == "gen_ai.client.operation.duration"));
        CollectionAssert.AreEquivalent(
            (string[])["input 11", "output 5"],
            measurements.Where(item => item.Name == "gen_ai.client.token.usage").Select(item => item.Tags["gen_ai.token.type"] + " " + item.Value).ToArray());
    }

    [TestMethod]
    public async Task Content_IsInNoSpanUnlessTheHostAsksForIt()
    {
        (List<Activity> spans, List<Measurement> measurements, _) = await RunAsync(logContent: false);
        string all = Describe(spans, measurements);
        Assert.DoesNotContain(Canary, all);
        Assert.DoesNotContain(TestHost.Ann.Id, all);

        (spans, measurements, _) = await RunAsync(logContent: true);
        Assert.Contains(Canary + " prompt", Describe(spans, []));
        Assert.Contains(Canary + " answer", Describe(spans, []));
        Assert.Contains(Canary + " deck", Describe(spans, []));
        Assert.DoesNotContain(Canary, Describe([], measurements), "A metric never has content.");
        Assert.DoesNotContain(TestHost.Ann.Id, Describe(spans, measurements));
    }

    [TestMethod]
    public async Task Failure_HasItsKindAndNotItsText()
    {
        using var listener = new Listener();
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.Throw(new TimeoutException(Canary))), options => options with { Budget = options.Budget with { MaxModelRetries = 0 } }));
        List<AgentEvent> events = await test.RunAsync();
        List<Activity> spans = listener.SpansOf(events[0].RunId);
        Assert.AreEqual("System.TimeoutException", spans.Single(span => span.OperationName.StartsWith("chat", StringComparison.Ordinal)).GetTagItem("error.type"));
        Assert.AreEqual("PSA4109", spans.Single(span => span.OperationName.StartsWith("invoke_agent", StringComparison.Ordinal)).GetTagItem("error.type"));
        Assert.DoesNotContain(Canary, Describe(spans, []));
    }

    private static async Task<(List<Activity> Spans, List<Measurement> Measurements, List<AgentEvent> Events)> RunAsync(bool logContent)
    {
        using var listener = new Listener();
        var usage = new UsageContent(new UsageDetails { InputTokenCount = 11, OutputTokenCount = 5 });
        await using RunTest test = await RunTest.CreateAsync(
            new AgentTestHost(
                new ChatScript()
                    .Turn(turn => turn.RespondWithContents(
                        new TextContent(Canary + " answer"),
                        RunTest.Call("a", "find_text", "{\"query\":\"" + Canary + "\"}"),
                        RunTest.Apply("b", RunTest.SetTitle("slide:256", Canary + " new")),
                        RunTest.Call("c", Canary),
                        usage))
                    .Respond(Canary),
                options => options with { LogContent = logContent }),
            Canary + " deck");
        List<AgentEvent> events = await test.RunAsync(Canary + " prompt");
        RunTest.AssertCompleted(events);
        await test.AssertFreeAsync();
        await test.DisposeAsync();
        return (listener.SpansOf(events[0].RunId), listener.MeasurementsOfThisTest(), events);
    }

    private static string Describe(List<Activity> spans, List<Measurement> measurements)
    {
        return string.Join('\n', spans.Select(span => span.OperationName + " " + span.DisplayName + " " + span.StatusDescription + " " + string.Join(", ", span.TagObjects.Select(tag => tag.Key + "=" + tag.Value))
                + string.Concat(span.Events.Select(item => item.Name + string.Join(", ", item.Tags)))))
            + string.Join('\n', measurements.Select(item => item.Name + string.Join(", ", item.Tags)));
    }

    private sealed record Measurement(string Name, double Value, Dictionary<string, object?> Tags);

    /// <summary>Listens to one test. Others run at the same time: spans are told apart by the trace that the test starts, measurements by the flow of the test.</summary>
    private sealed class Listener : IDisposable
    {
        private static readonly AsyncLocal<Listener?> s_current = new();

        private readonly ConcurrentQueue<Activity> _spans = new();
        private readonly ConcurrentQueue<Measurement> _measurements = new();
        private readonly ActivityListener _activities;
        private readonly MeterListener _meters = new();
        private readonly Activity _root = new("test");

        internal Listener()
        {
            s_current.Value = this;
            _ = _root.SetIdFormat(ActivityIdFormat.W3C).Start();
            _activities = new ActivityListener
            {
                ShouldListenTo = source => source.Name == PowerSharpTelemetry.SourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = _spans.Enqueue,
            };
            ActivitySource.AddActivityListener(_activities);
            _meters.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName && instrument.Name.StartsWith("gen_ai.", StringComparison.Ordinal))
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Note(instrument, value, tags));
            _meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Note(instrument, value, tags));
            _meters.Start();
        }

        internal List<Activity> SpansOf(string runId)
        {
            Activity run = _spans.Single(span => span.TraceId == _root.TraceId && (string?)span.GetTagItem("powersharp.agent.run.id") == runId && span.OperationName.StartsWith("invoke", StringComparison.Ordinal));
            return [.. _spans.Where(span => span.TraceId == run.TraceId && span.OperationName.Split(' ')[0] is "invoke_agent" or "chat" or "execute_tool")];
        }

        internal List<Measurement> MeasurementsOfThisTest()
        {
            return [.. _measurements];
        }

        public void Dispose()
        {
            _root.Dispose();
            _activities.Dispose();
            _meters.Dispose();
        }

        private void Note(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            if (s_current.Value == this)
            {
                _measurements.Enqueue(new Measurement(instrument.Name, value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
            }
        }
    }
}
