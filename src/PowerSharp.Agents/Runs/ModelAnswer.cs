// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>One answer of a model, as far as it came.</summary>
internal sealed class ModelAnswer
{
    private const int MaxContents = 10_000;

    private readonly StringBuilder _text = new();
    private readonly PieceJoiner _pieces = new();
    private readonly PieceJoiner _reasoningPieces = new();
    private readonly RedactionBinding? _redaction;
    private readonly RedactionBinding.Restorer? _restorer;
    private readonly RedactionBinding.Restorer? _reasoningRestorer;
    private readonly long _maxBytes;
    private long _bytes;

    internal ModelAnswer(long maxBytes, RedactionBinding? redaction = null)
    {
        _redaction = redaction;
        _restorer = redaction?.CreateRestorer();
        _reasoningRestorer = redaction?.CreateRestorer();
        _maxBytes = maxBytes;
    }

    /// <summary>Gets the ID of its message, which is made with the first text or call.</summary>
    internal string? MessageId { get; set; }

    internal string Text => _text.ToString();

    /// <summary>Gets whether a part of the text was emitted.</summary>
    internal bool HasText => _text.Length > 0;

    internal List<FunctionCallContent> RawCalls { get; } = [];

    /// <summary>Gets or sets the calls after the host has checked them.</summary>
    internal IReadOnlyList<ModelToolCall> Calls { get; set; } = [];

    /// <summary>Gets what the model has to get back of its reasoning.</summary>
    internal List<AIContent> Reasoning { get; private set; } = [];

    /// <summary>Gets the text of the reasoning in the last piece, which may be empty.</summary>
    internal string NewReasoning { get; private set; } = string.Empty;

    /// <summary>Gets or sets the ID of the reasoning that is being told, or <see langword="null"/>.</summary>
    internal string? ReasoningId { get; set; }

    internal UsageDetails? Usage { get; private set; }

    internal string? ModelId { get; private set; }

    internal string? FinishReason { get; private set; }

    /// <summary>Takes the next piece of the answer.</summary>
    /// <returns>The text that can be emitted, which may be empty.</returns>
    /// <exception cref="AgentHostException">The answer is too long (<c>PSA4108</c>).</exception>
    /// <exception cref="ModelErrorException">The model reports an error.</exception>
    internal string Add(ChatResponseUpdate update)
    {
        ModelId = update.ModelId ?? ModelId;
        FinishReason = update.FinishReason?.Value ?? FinishReason;
        var text = new StringBuilder();
        var reasoningText = new StringBuilder();
        foreach (AIContent content in update.Contents)
        {
            switch (content)
            {
                case TextContent piece:
                    Count(piece.Text.Length * 3L);
                    _pieces.Add(piece.Text, text);
                    break;
                case FunctionCallContent call:
                    Count(256 + (call.Name?.Length ?? 0));
                    RawCalls.Add(call);
                    break;
                case TextReasoningContent reasoning:
                    Count(64 + (3L * reasoning.Text.Length) + (reasoning.ProtectedData?.Length ?? 0));
                    Reasoning.Add(reasoning);
                    _reasoningPieces.Add(reasoning.Text, reasoningText);
                    break;
                case UsageContent usage:
                    (Usage ??= new UsageDetails()).Add(usage.Details);
                    break;
                case ErrorContent:
                    // Its text can hold what only the operator may see.
                    throw new ModelErrorException();
                default:
                    // Whatever else a client sends, such as the results of tools that its middleware ran, is not part of the conversation.
                    break;
            }
        }

        NewReasoning = Restore(_reasoningRestorer, reasoningText.ToString());
        string restored = Restore(_restorer, text.ToString());
        _ = _text.Append(restored);
        return restored;
    }

    /// <summary>Ends the answer. What it returns is the last text: a sign for the half of a character whose other half never came.</summary>
    internal string Complete()
    {
        if (Reasoning.Count > 1)
        {
            // It comes in as many pieces as the text does.
            Reasoning = [.. Reasoning.Select(piece => new ChatResponseUpdate(ChatRole.Assistant, [piece])).ToChatResponse().Messages.SelectMany(message => message.Contents)];
        }

        NewReasoning = _reasoningRestorer?.Complete() + _reasoningPieces.Complete();
        string rest = _restorer?.Complete() + _pieces.Complete();
        _ = _text.Append(rest);
        return rest;
    }

    /// <summary>Checks the calls, gives them their IDs and reads their arguments.</summary>
    internal void ReadCalls(RunTranscript transcript, AgentHostOptions options)
    {
        Calls = [.. RawCalls.Select(call => Read(call, transcript, options.Tools.RequestLimits.MaxRequestBytes))];
        Count(Calls.Sum(call => (long)Encoding.UTF8.GetByteCount(call.Json)));
    }

    // The value can be longer than its placeholder, which a model can write as often as it wants.
    private string Restore(RedactionBinding.Restorer? restorer, string text)
    {
        if (restorer is null)
        {
            return text;
        }

        string restored = restorer.Add(text);
        Count(Math.Max(0, restored.Length - text.Length) * 3L);
        return restored;
    }

    private ModelToolCall Read(FunctionCallContent call, RunTranscript transcript, long maxBytes)
    {
        string id = transcript.TakeCallId(call.CallId);

        // A name that cannot be one of a tool is not repeated: it goes back to the model as part of the conversation, and services refuse one with other characters.
        string name = HostText.IsName(call.Name) ? call.Name : "unknown_tool";
        if (call.Exception is not null)
        {
            return new ModelToolCall(id, name, "{}", new Dictionary<string, object?>(), ToolError.Argument(string.Empty, "The arguments are not a JSON object."));
        }

        try
        {
            JsonElement json = ToolJson.ReadArguments(call.Arguments ?? new Dictionary<string, object?>(), maxBytes);
            json = _redaction?.Restore(json) ?? json;
            var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (JsonProperty member in json.EnumerateObject())
            {
                arguments[member.Name] = member.Value;
            }

            return new ModelToolCall(id, name, json.GetRawText(), arguments, null);
        }
        catch (ToolFailureException failure)
        {
            return new ModelToolCall(id, name, "{}", new Dictionary<string, object?>(), failure.Error);
        }
        catch (Exception exception) when (exception is ArgumentException or JsonException or InvalidOperationException or ObjectDisposedException)
        {
            // Text with half a character, or JSON whose document is gone.
            return new ModelToolCall(id, name, "{}", new Dictionary<string, object?>(), ToolError.Of(PsaCodes.SchemaViolation, "The arguments cannot be read."));
        }
    }

    private void Count(long bytes)
    {
        _bytes += bytes;
        if (_bytes > _maxBytes || RawCalls.Count + Reasoning.Count > MaxContents)
        {
            throw HostErrors.Budget("The model has written a longer answer than the host allows.");
        }
    }

    // Joins the halves of a character that a client cut in two, and replaces a half that stays alone.
    private sealed class PieceJoiner
    {
        private char? _half;

        internal void Add(string piece, StringBuilder text)
        {
            foreach (char c in piece)
            {
                if (_half is { } high)
                {
                    _half = null;
                    if (char.IsLowSurrogate(c))
                    {
                        _ = text.Append(high).Append(c);
                        continue;
                    }

                    _ = text.Append('\uFFFD');
                }

                if (char.IsHighSurrogate(c))
                {
                    _half = c;
                }
                else
                {
                    _ = text.Append(char.IsLowSurrogate(c) ? '\uFFFD' : c);
                }
            }
        }

        internal string Complete()
        {
            bool isTorn = _half is not null;
            _half = null;
            return isTorn ? "\uFFFD" : string.Empty;
        }
    }
}

/// <summary>A chat client reported an error as a part of an answer.</summary>
internal sealed class ModelErrorException() : Exception("The model reported an error.");

/// <summary>
/// Reads the stream of a chat client. A client that does not react to a cancellation, or blocks its thread, does not hold up the run: the run goes on without it, and
/// the stream is closed when the client comes back.
/// </summary>
internal sealed class ModelStream(IAsyncEnumerator<ChatResponseUpdate> updates) : IAsyncDisposable
{
    private Task<bool>? _pending;

    internal ChatResponseUpdate Current => updates.Current;

    internal static async ValueTask<ModelStream> OpenAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, ChatOptions options, CancellationToken cancellationToken)
    {
        // Even making the stream is code of the client, which can block or throw.
        IAsyncEnumerator<ChatResponseUpdate> updates = await Task.Run(
            () => client.GetStreamingResponseAsync(messages, options, cancellationToken).GetAsyncEnumerator(cancellationToken), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        return new ModelStream(updates);
    }

    internal async ValueTask<bool> MoveNextAsync(CancellationToken cancellationToken)
    {
        _pending = Task.Run(() => updates.MoveNextAsync().AsTask(), CancellationToken.None);
        bool hasNext = await _pending.WaitAsync(cancellationToken).ConfigureAwait(false);
        _pending = null;
        return hasNext;
    }

    public ValueTask DisposeAsync()
    {
        // The answer is complete or given up. Nothing that happens while the client cleans up matters to the run.
        _ = CloseAsync(_pending);
        return ValueTask.CompletedTask;
    }

    private async Task CloseAsync(Task? pending)
    {
        try
        {
            if (pending is not null)
            {
                await pending.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
            }

            await Task.Run(() => updates.DisposeAsync().AsTask()).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Nobody waits for it.
        }
    }
}
