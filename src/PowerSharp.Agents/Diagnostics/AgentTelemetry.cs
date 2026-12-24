// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The spans and metrics of a run (FR-AGT-109), with the names of the OpenTelemetry conventions for generative AI: <c>invoke_agent</c> for the run, below it <c>chat</c>
/// for each call of the model and <c>execute_tool</c> for each tool. They go to the source and the meter <see cref="PowerSharpTelemetry.SourceName"/>.
/// </summary>
/// <remarks>
/// What people wrote, what is in a deck, what a model answered and the text of exceptions are not in them, unless <see cref="AgentHostOptions.LogContent"/> is set. A name
/// that a model made up for a tool is content too. The principal is in none of them.
/// </remarks>
internal sealed class AgentTelemetry(AgentHostOptions options, RunContext context)
{
    internal const string DurationName = "gen_ai.client.operation.duration";
    internal const string TokensName = "gen_ai.client.token.usage";

    private const string AgentName = "powersharp.deck_agent";
    private const string OperationKey = "gen_ai.operation.name";
    private const string ProviderKey = "gen_ai.provider.name";
    private const string ModelKey = "gen_ai.request.model";
    private const string AgentKey = "gen_ai.agent.name";
    private const string ErrorKey = "error.type";
    private const string UnknownProvider = "unknown";

    private static readonly Histogram<double> s_duration =
        PowerSharpTelemetry.Meter.CreateHistogram<double>(DurationName, unit: "s", description: "How long an operation of the deck agent took.");

    private static readonly Histogram<long> s_tokens =
        PowerSharpTelemetry.Meter.CreateHistogram<long>(TokensName, unit: "{token}", description: "Tokens that a call of the model used, as the chat client reported them.");

    /// <summary>Starts the span of the run.</summary>
    internal RunSpan StartRun()
    {
        Activity? activity = PowerSharpTelemetry.ActivitySource.StartActivity("invoke_agent " + AgentName, ActivityKind.Internal);
        _ = activity?.SetTag(OperationKey, "invoke_agent")
            .SetTag(AgentKey, AgentName)
            .SetTag("gen_ai.agent.version", MessageText.Invariant(RunInstructions.Version))
            .SetTag("gen_ai.conversation.id", context.ThreadId)
            .SetTag("powersharp.agent.run.id", context.RunId)
            .SetTag("powersharp.agent.workspace.id", context.WorkspaceId)
            .SetTag("powersharp.agent.channel", StateNames.Of(context.Channel));
        return new RunSpan(this, activity);
    }

    /// <summary>Starts the span of a call of the model.</summary>
    internal ModelSpan StartModel(IChatClient client, IReadOnlyList<ChatMessage> messages)
    {
        var metadata = client.GetService(typeof(ChatClientMetadata)) as ChatClientMetadata;
        string? model = metadata?.DefaultModelId;
        string provider = metadata?.ProviderName ?? UnknownProvider;
        Activity? activity = PowerSharpTelemetry.ActivitySource.StartActivity(model is null ? "chat" : "chat " + model, ActivityKind.Client);
        _ = activity?.SetTag(OperationKey, "chat").SetTag(ProviderKey, provider).SetTag(ModelKey, model).SetTag("gen_ai.conversation.id", context.ThreadId).SetTag("gen_ai.output.type", "text");
        if (options.LogContent && activity is { IsAllDataRequested: true })
        {
            _ = activity.SetTag("gen_ai.system_instructions", RunInstructions.Text)
                .SetTag("gen_ai.input.messages", Describe(messages.Where(message => message.Role != ChatRole.System)));
        }

        return new ModelSpan(this, activity, provider, model);
    }

    /// <summary>Starts the span of a tool call.</summary>
    /// <param name="tool">The name of the tool of the run, or <see langword="null"/> when the model wants one that the run does not have.</param>
    /// <param name="call">The call.</param>
    internal ToolSpan StartTool(string? tool, ModelToolCall call)
    {
        string name = tool ?? "unknown";
        Activity? activity = PowerSharpTelemetry.ActivitySource.StartActivity("execute_tool " + name, ActivityKind.Internal);
        _ = activity?.SetTag(OperationKey, "execute_tool").SetTag("gen_ai.tool.name", name).SetTag("gen_ai.tool.type", "function").SetTag("gen_ai.tool.call.id", call.Id);
        if (options.LogContent && activity is { IsAllDataRequested: true })
        {
            _ = activity.SetTag("gen_ai.tool.call.arguments", call.Json);
        }

        return new ToolSpan(this, activity, name);
    }

    private static string Describe(IEnumerable<ChatMessage> messages)
    {
        var all = new JsonArray();
        foreach (ChatMessage message in messages)
        {
            var parts = new JsonArray();
            foreach (AIContent content in message.Contents)
            {
                JsonObject? part = content switch
                {
                    TextContent text => new JsonObject { ["type"] = "text", ["content"] = text.Text },
                    FunctionCallContent call => new JsonObject { ["type"] = "tool_call", ["id"] = call.CallId, ["name"] = call.Name },
                    FunctionResultContent result => new JsonObject { ["type"] = "tool_call_response", ["id"] = result.CallId, ["response"] = result.Result as string },
                    _ => null,
                };
                if (part is not null)
                {
                    parts.Add((JsonNode)part);
                }
            }

            all.Add((JsonNode)new JsonObject { ["role"] = message.Role.Value, ["parts"] = parts });
        }

        return ToolJson.Write(all);
    }

    private static string ErrorOf(Exception exception)
    {
        return exception is AgentHostException host ? host.Code.ToString() : exception.GetType().FullName ?? "_OTHER";
    }

    /// <summary>What the three kinds of spans share.</summary>
    internal abstract class Span(AgentTelemetry owner, Activity? activity) : IDisposable
    {
        private readonly long _start = owner.Clock.GetTimestamp();
        private bool _isEnded;

        private protected Activity? Activity { get; } = activity;

        private protected AgentTelemetry Owner { get; } = owner;

        private protected string? Error { get; private set; }

        /// <summary>Notes that the operation failed. The text of the exception is not recorded.</summary>
        internal void Fail(Exception exception)
        {
            Fail(ErrorOf(exception));
        }

        internal void Fail(string error)
        {
            Error = error;
            _ = Activity?.SetTag(ErrorKey, error).SetStatus(ActivityStatusCode.Error);
        }

        /// <summary>Ends the span. Only the first call counts.</summary>
        public void Dispose()
        {
            if (_isEnded)
            {
                return;
            }

            _isEnded = true;
            if (s_duration.Enabled)
            {
                TagList tags = GetTags();
                if (Error is not null)
                {
                    tags.Add(ErrorKey, Error);
                }

                s_duration.Record(Owner.Clock.GetElapsedTime(_start).TotalSeconds, tags);
            }

            Activity?.Dispose();
        }

        private protected abstract TagList GetTags();
    }

    private TimeProvider Clock => options.TimeProvider;

    /// <summary>The span of a run.</summary>
    internal sealed class RunSpan(AgentTelemetry owner, Activity? activity) : Span(owner, activity)
    {
        internal void End(RunState state, RunUsage usage)
        {
            _ = Activity?.SetTag("powersharp.agent.run.state", StateNames.Of(state));
            if (usage.InputTokens > 0 || usage.OutputTokens > 0)
            {
                _ = Activity?.SetTag("gen_ai.usage.input_tokens", usage.InputTokens).SetTag("gen_ai.usage.output_tokens", usage.OutputTokens);
            }
        }

        private protected override TagList GetTags()
        {
            return new TagList { { OperationKey, "invoke_agent" }, { AgentKey, AgentName } };
        }
    }

    /// <summary>The span of a call of the model.</summary>
    internal sealed class ModelSpan(AgentTelemetry owner, Activity? activity, string provider, string? model) : Span(owner, activity)
    {
        internal void End(ModelAnswer answer)
        {
            _ = Activity?.SetTag("gen_ai.response.model", answer.ModelId);
            if (answer.FinishReason is { } reason)
            {
                _ = Activity?.SetTag("gen_ai.response.finish_reasons", (string[])[reason]);
            }

            Record(answer.Usage?.InputTokenCount, "input", "gen_ai.usage.input_tokens");
            Record(answer.Usage?.OutputTokenCount, "output", "gen_ai.usage.output_tokens");
            if (Owner.LogsContent && Activity is { IsAllDataRequested: true })
            {
                var contents = new List<AIContent> { new TextContent(answer.Text) };
                contents.AddRange(answer.Calls.Select(call => new FunctionCallContent(call.Id, call.Name)));
                _ = Activity.SetTag("gen_ai.output.messages", Describe([new ChatMessage(ChatRole.Assistant, contents)]));
            }
        }

        private protected override TagList GetTags()
        {
            var tags = new TagList { { OperationKey, "chat" }, { ProviderKey, provider } };
            if (model is not null)
            {
                tags.Add(ModelKey, model);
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
                s_tokens.Record(tokens.Value, tags);
            }
        }
    }

    /// <summary>The span of a tool call.</summary>
    internal sealed class ToolSpan(AgentTelemetry owner, Activity? activity, string tool) : Span(owner, activity)
    {
        internal void End(ToolOutcome outcome)
        {
            if (outcome.IsError)
            {
                Fail("tool_error");
            }

            if (Owner.LogsContent && Activity is { IsAllDataRequested: true })
            {
                _ = Activity.SetTag("gen_ai.tool.call.result", outcome.Json);
            }
        }

        private protected override TagList GetTags()
        {
            return new TagList { { OperationKey, "execute_tool" }, { "gen_ai.tool.name", tool } };
        }
    }

    private bool LogsContent => options.LogContent;
}
