// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Telemetry;

/// <summary>SAF7: spans and metrics have the conventional names, and content only when the caller asks for it (T39.14.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-206")]
public sealed class AiTelemetryTests
{
    private const string Canary = "canary-51c0";

    [TestMethod]
    public async Task Feature_HasASpan_WithTheCallsBelowIt()
    {
        using var listener = new Listener("telemetry-model-1");
        await AskAsync(listener, logContent: false, answer: Canary);
        Activity[] spans = listener.Spans;

        Activity feature = spans.Single(static span => span.OperationName == "powersharp.ai.ask");
        Activity chat = spans.Single(static span => span.OperationName == "chat telemetry-model-1");
        Activity[] embeddings = [.. spans.Where(static span => span.OperationName == "embeddings " + ScriptedEmbeddingGenerator.DefaultModelId)];
        Assert.HasCount(2, embeddings, "The chunks and the question.");
        Assert.HasCount(4, spans);
        Assert.IsTrue(embeddings.Append(chat).All(span => span.ParentSpanId == feature.SpanId && span.Kind == ActivityKind.Client));
        Assert.AreEqual("chat", chat.GetTagItem("gen_ai.operation.name"));
        Assert.AreEqual(ScriptedChatClient.ProviderName, chat.GetTagItem("gen_ai.provider.name"));
        Assert.AreEqual("telemetry-model-1", chat.GetTagItem("gen_ai.request.model"));
        Assert.AreEqual("real-model", chat.GetTagItem("gen_ai.response.model"));
        Assert.AreEqual("json", chat.GetTagItem("gen_ai.output.type"));
        Assert.AreEqual(11L, chat.GetTagItem("gen_ai.usage.input_tokens"));
        Assert.AreEqual(5L, chat.GetTagItem("gen_ai.usage.output_tokens"));
        Assert.AreEqual("embeddings", embeddings[0].GetTagItem("gen_ai.operation.name"));
        CollectionAssert.AreEquivalent(
            (string[])["gen_ai.client.operation.duration", "gen_ai.client.token.usage input 11", "gen_ai.client.token.usage output 5"], listener.Measurements);
    }

    [TestMethod]
    public async Task Content_IsRecordedOnlyWhenTheCallerAsksForIt()
    {
        using (var listener = new Listener("telemetry-model-2"))
        {
            await AskAsync(listener, logContent: false, Canary + " answer");
            Assert.DoesNotContain(Canary, Describe(listener));
        }

        using (var listener = new Listener("telemetry-model-3"))
        {
            await AskAsync(listener, logContent: true, Canary + " answer");
            string all = Describe(listener);
            Assert.Contains(Canary + " deck", all);
            Assert.Contains(Canary + " question", all);
            Assert.Contains(Canary + " answer", all);
        }
    }

    [TestMethod]
    public async Task Failure_HasItsKind_AndNotItsText()
    {
        using var listener = new Listener("telemetry-model-4");
        using Presentation deck = Deck();
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn.Throw(new TimeoutException(Canary))).CreateClient("telemetry-model-4");
        using (listener.StartRoot())
        {
            _ = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client }));
        }

        Activity chat = listener.Spans.Single(static span => span.OperationName.StartsWith("chat", StringComparison.Ordinal));
        Assert.AreEqual((ActivityStatusCode.Error, "System.TimeoutException"), (chat.Status, (string?)chat.GetTagItem("error.type")));
        Assert.AreEqual("System.TimeoutException", listener.Spans.Single(static span => span.OperationName == "powersharp.ai.summarize").GetTagItem("error.type"));
        Assert.DoesNotContain(Canary, Describe(listener));
    }

    private static async Task AskAsync(Listener listener, bool logContent, string answer)
    {
        using Presentation deck = Deck();
        using var generator = new ScriptedEmbeddingGenerator();
        string json = "{\"found\":true,\"statements\":[{\"text\":\"" + answer + "\",\"refs\":[]}]}";
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn.Respond(new ChatResponse(new ChatMessage(ChatRole.Assistant, json))
        {
            ModelId = "real-model",
            Usage = new UsageDetails { InputTokenCount = 11, OutputTokenCount = 5 },
        })).CreateClient(listener.Model);
        using (listener.StartRoot())
        {
            _ = await PresentationAssistant.AskAsync(deck, Canary + " question", new AskOptions { Client = client, EmbeddingGenerator = generator, LogContent = logContent });
        }
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText(Canary + " deck");
        return deck;
    }

    private static string Describe(Listener listener)
    {
        return string.Join('\n', listener.Spans.Select(static span =>
            span.DisplayName + " " + span.StatusDescription + " " + string.Join(' ', span.TagObjects.Select(static tag => tag.Key + "=" + tag.Value)) + string.Join(' ', span.Events.Select(static item => item.Name))));
    }

    // Hears only what belongs to its own root span or model, because other tests run at the same time.
    private sealed class Listener : IDisposable
    {
        private readonly ActivitySource _source = new("PowerSharp.Ai.Tests.Telemetry");
        private readonly ConcurrentQueue<Activity> _spans = new();
        private readonly ConcurrentQueue<string> _measurements = new();
        private readonly ActivityListener _activities;
        private readonly MeterListener _meters = new();
        private ActivityTraceId _trace;

        public Listener(string model)
        {
            Model = model;
            _activities = new ActivityListener
            {
                ShouldListenTo = source => source.Name == PowerSharpTelemetry.SourceName || ReferenceEquals(source, _source),
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = _spans.Enqueue,
            };
            ActivitySource.AddActivityListener(_activities);
            _meters.InstrumentPublished = static (instrument, meters) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName && instrument.Name.StartsWith("gen_ai.", StringComparison.Ordinal))
                {
                    meters.EnableMeasurementEvents(instrument);
                }
            };
            _meters.SetMeasurementEventCallback<double>((instrument, _, tags, _) => Add(instrument, null, tags));
            _meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
            _meters.Start();
        }

        public string Model { get; }

        public Activity[] Spans => [.. _spans.Where(span => span.TraceId == _trace && span.Source.Name == PowerSharpTelemetry.SourceName && !span.OperationName.StartsWith("powersharp.font", StringComparison.Ordinal))];

        public string[] Measurements => [.. _measurements];

        public Activity StartRoot()
        {
            Activity root = _source.StartActivity("test")!;
            _trace = root.TraceId;
            return root;
        }

        public void Dispose()
        {
            _activities.Dispose();
            _meters.Dispose();
            _source.Dispose();
        }

        private void Add(Instrument instrument, long? value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            Dictionary<string, object?> all = tags.ToArray().ToDictionary(static tag => tag.Key, static tag => tag.Value);
            if (Equals(all.GetValueOrDefault("gen_ai.request.model"), Model))
            {
                _measurements.Enqueue(value is null ? instrument.Name : string.Create(CultureInfo.InvariantCulture, $"{instrument.Name} {all["gen_ai.token.type"]} {value}"));
            }
        }
    }
}
