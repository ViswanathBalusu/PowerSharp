// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>
/// The spans and metrics of the features (spec 39 section 6 rule SAF7, FR-AIS-206, T39.14.07), with the names of the OpenTelemetry conventions for generative AI: a span for the feature, below
/// it <c>chat</c> for each call of the model and <c>embeddings</c> for each call of a generator. They go to the source and the meter <see cref="PowerSharpTelemetry.SourceName"/>.
/// </summary>
/// <remarks>What is in a presentation, what a model answered and the text of exceptions are not in them, unless <see cref="AiFeatureOptions.LogContent"/> is set.</remarks>
internal static class AiTelemetry
{
    internal const string DurationName = "gen_ai.client.operation.duration";
    internal const string TokensName = "gen_ai.client.token.usage";
    internal const string FeatureKey = "powersharp.ai.feature";

    private const string OperationKey = "gen_ai.operation.name";
    private const string ProviderKey = "gen_ai.provider.name";
    private const string ModelKey = "gen_ai.request.model";
    private const string ErrorKey = "error.type";

    /// <summary>Gets how long operations took. The agent host uses the same instrument, because one name stands for one instrument.</summary>
    internal static Histogram<double> Duration { get; } =
        PowerSharpTelemetry.Meter.CreateHistogram<double>(DurationName, unit: "s", description: "How long an operation with a model took.");

    /// <summary>Gets how many tokens calls used.</summary>
    internal static Histogram<long> Tokens { get; } =
        PowerSharpTelemetry.Meter.CreateHistogram<long>(TokensName, unit: "{token}", description: "Tokens that a call of the model used, as the client reported them.");

    /// <summary>Starts the span of a feature.</summary>
    internal static Activity? StartFeature(string feature)
    {
        return PowerSharpTelemetry.ActivitySource.StartActivity("powersharp.ai." + feature, ActivityKind.Internal)?.SetTag(FeatureKey, feature);
    }

    /// <summary>Starts the span of a call of the model.</summary>
    internal static CallSpan StartChat(IChatClient client, IReadOnlyList<ChatMessage> messages, ChatOptions options, bool logContent, TimeProvider clock)
    {
        var metadata = client.GetService(typeof(ChatClientMetadata)) as ChatClientMetadata;
        var span = new CallSpan("chat", metadata?.ProviderName, options.ModelId ?? metadata?.DefaultModelId, logContent, clock);
        _ = span.Activity?.SetTag("gen_ai.output.type", options.ResponseFormat is ChatResponseFormatJson ? "json" : "text");
        if (options.Seed is { } seed)
        {
            _ = span.Activity?.SetTag("gen_ai.request.seed", seed);
        }

        if (logContent && span.Activity is { IsAllDataRequested: true } activity)
        {
            _ = activity.SetTag("gen_ai.system_instructions", Describe(messages.Where(static message => message.Role == ChatRole.System)))
                .SetTag("gen_ai.input.messages", Describe(messages.Where(static message => message.Role != ChatRole.System)));
        }

        return span;
    }

    /// <summary>Starts the span of a call of an embedding generator. It never has content.</summary>
    internal static CallSpan StartEmbeddings(IEmbeddingGenerator<string, Embedding<float>> generator, EmbeddingGenerationOptions? options)
    {
        var metadata = generator.GetService(typeof(EmbeddingGeneratorMetadata)) as EmbeddingGeneratorMetadata;
        var span = new CallSpan("embeddings", metadata?.ProviderName, options?.ModelId ?? metadata?.DefaultModelId, false, TimeProvider.System);
        if ((options?.Dimensions ?? metadata?.DefaultModelDimensions) is { } dimensions)
        {
            _ = span.Activity?.SetTag("gen_ai.embeddings.dimension.count", dimensions);
        }

        return span;
    }

    /// <summary>Notes that an operation failed. The text of the exception is not recorded.</summary>
    internal static string Fail(Activity? activity, Exception exception)
    {
        string error = exception is PowerSharpAiException feature ? feature.Cause.ToString() : exception.GetType().FullName ?? "_OTHER";
        _ = activity?.SetTag(ErrorKey, error).SetStatus(ActivityStatusCode.Error);
        return error;
    }

    // An image is only named: it is large, and content like the text.
    private static string Describe(IEnumerable<ChatMessage> messages)
    {
        var all = new JsonArray();
        foreach (ChatMessage message in messages)
        {
            var parts = new JsonArray();
            foreach (AIContent content in message.Contents)
            {
                JsonObject part = content switch
                {
                    TextContent text => new JsonObject { ["type"] = "text", ["content"] = text.Text },
                    DataContent data => new JsonObject { ["type"] = "blob", ["mime_type"] = data.MediaType },
                    _ => new JsonObject { ["type"] = "other" },
                };
                parts.Add((JsonNode)part);
            }

            all.Add((JsonNode)new JsonObject { ["role"] = message.Role.Value, ["parts"] = parts });
        }

        return ToolJson.Write(all);
    }

    /// <summary>The span of a call.</summary>
    internal sealed class CallSpan : IDisposable
    {
        private readonly string _operation;
        private readonly string _provider;
        private readonly string? _model;
        private readonly bool _logContent;
        private readonly TimeProvider _clock;
        private readonly long _start;
        private string? _error;

        internal CallSpan(string operation, string? provider, string? model, bool logContent, TimeProvider clock)
        {
            _operation = operation;
            _provider = provider ?? "unknown";
            _model = model;
            _logContent = logContent;
            _clock = clock;
            _start = clock.GetTimestamp();
            Activity = PowerSharpTelemetry.ActivitySource.StartActivity(model is null ? operation : operation + " " + model, ActivityKind.Client);
            _ = Activity?.SetTag(OperationKey, operation).SetTag(ProviderKey, _provider).SetTag(ModelKey, model);
        }

        internal Activity? Activity { get; }

        internal void End(ChatResponse response)
        {
            _ = Activity?.SetTag("gen_ai.response.model", response.ModelId);
            if (response.FinishReason is { } reason)
            {
                _ = Activity?.SetTag("gen_ai.response.finish_reasons", (string[])[reason.Value]);
            }

            End(response.Usage);
            if (_logContent && Activity is { IsAllDataRequested: true })
            {
                _ = Activity.SetTag("gen_ai.output.messages", Describe(response.Messages));
            }
        }

        internal void End(UsageDetails? usage)
        {
            Record(usage?.InputTokenCount, "input", "gen_ai.usage.input_tokens");
            Record(usage?.OutputTokenCount, "output", "gen_ai.usage.output_tokens");
        }

        internal void Fail(Exception exception)
        {
            _error = AiTelemetry.Fail(Activity, exception);
        }

        public void Dispose()
        {
            if (Duration.Enabled)
            {
                TagList tags = GetTags();
                if (_error is not null)
                {
                    tags.Add(ErrorKey, _error);
                }

                Duration.Record(_clock.GetElapsedTime(_start).TotalSeconds, tags);
            }

            Activity?.Dispose();
        }

        private TagList GetTags()
        {
            var tags = new TagList { { OperationKey, _operation }, { ProviderKey, _provider } };
            if (_model is not null)
            {
                tags.Add(ModelKey, _model);
            }

            return tags;
        }

        private void Record(long? tokens, string type, string key)
        {
            if (tokens is >= 0)
            {
                _ = Activity?.SetTag(key, tokens);
                TagList tags = GetTags();
                tags.Add("gen_ai.token.type", type);
                Tokens.Record(tokens.Value, tags);
            }
        }
    }
}
