// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// Loads a recorded conversation (the JSON format of <c>Recordings/RecordingFormat.md</c>) into a <see cref="ChatScript"/> (T39.16.04,
/// TR-AIS-005, TR-AIS-001): each recorded turn becomes a scripted turn with the request assertions of the file and the recorded
/// response, chunks or failure. A recording is data: loading it never calls a model, touches the network or reads anything but the file.
/// </summary>
/// <remarks>
/// Every problem in a file is a <see cref="FormatException"/> whose message names the source and the place in the document, for example
/// <c>turns[1].response.messages[0].contents[2].type</c>. Unknown properties are rejected, so a misspelled assertion is an error and not a silently missing check.
/// </remarks>
public static class RecordingReader
{
    /// <summary>The value of the <c>format</c> property of a recording file.</summary>
    public const string FormatName = "powersharp.chat-recording";

    /// <summary>The version of the format that this reader understands (the <c>version</c> property).</summary>
    public const int CurrentVersion = 1;

    /// <summary>Loads a recording file into a script.</summary>
    /// <param name="path">The path of the JSON file.</param>
    /// <returns>The script that replays the recording.</returns>
    /// <exception cref="FormatException">The file is not a valid recording.</exception>
    public static ChatScript Load(string path)
    {
        return LoadRecording(path).Script;
    }

    /// <summary>Parses the text of a recording into a script.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="source">What the messages call the text, for example a file name.</param>
    /// <returns>The script that replays the recording.</returns>
    /// <exception cref="FormatException">The text is not a valid recording.</exception>
    public static ChatScript Parse(string json, string? source = null)
    {
        return ParseRecording(json, source).Script;
    }

    /// <summary>Loads a recording file with its metadata.</summary>
    /// <param name="path">The path of the JSON file.</param>
    /// <returns>The script and the facts that the file states about itself.</returns>
    /// <exception cref="FormatException">The file is not a valid recording.</exception>
    public static ChatRecording LoadRecording(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return ParseRecording(File.ReadAllText(path, Encoding.UTF8), path);
    }

    /// <summary>Parses the text of a recording with its metadata.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="source">What the messages call the text, for example a file name.</param>
    /// <returns>The script and the facts that the text states about itself.</returns>
    /// <exception cref="FormatException">The text is not a valid recording.</exception>
    public static ChatRecording ParseRecording(string json, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        string label = source ?? "(recording)";
        RecordingDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, RecordingJsonContext.Default.RecordingDocument);
        }
        catch (JsonException exception)
        {
            throw Error(label, exception.Path ?? "$", exception.Message, exception);
        }

        if (document is null)
        {
            throw Error(label, "$", "the document is empty or null");
        }

        return Build(document, label);
    }

    private static ChatRecording Build(RecordingDocument document, string label)
    {
        if (!string.Equals(document.Format, FormatName, StringComparison.Ordinal))
        {
            throw Error(label, "format", $"expected \"{FormatName}\" but it is {(document.Format is null ? "missing" : "\"" + document.Format + "\"")}");
        }

        if (document.Version != CurrentVersion)
        {
            throw Error(label, "version", $"expected {CurrentVersion} but it is {(document.Version is { } version ? version.ToString(CultureInfo.InvariantCulture) : "missing")}");
        }

        if (document.Turns is not { Count: > 0 } turns)
        {
            throw Error(label, "turns", "a recording needs at least one turn");
        }

        var script = new ChatScript();
        for (int i = 0; i < turns.Count; i++)
        {
            string path = string.Create(CultureInfo.InvariantCulture, $"turns[{i}]");
            RecordingTurn recorded = turns[i] ?? throw Error(label, path, "the turn is null");
            var turn = new ChatTurn();
            BuildTurn(turn, recorded, label, path);
            script.Add(turn);
        }

        return new ChatRecording(script, document.Name, document.Description, document.Model?.Provider, document.Model?.Id);
    }

    private static void BuildTurn(ChatTurn turn, RecordingTurn recorded, string label, string path)
    {
        if (recorded.Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw Error(label, path + ".name", "the name is empty");
            }

            turn.Named(name);
        }

        if (recorded.Request is { } request)
        {
            ApplyRequest(turn, request, label, path + ".request");
        }

        RecordingFailure? failure = recorded.Failure;
        RecordingResponse? response = recorded.Response;
        string? failureKind = failure is null ? null : failure.Kind ?? throw Error(label, path + ".failure.kind", "the failure needs a kind: \"throw\" or \"cancel\"");
        switch (failureKind)
        {
            case null:
                if (response is null)
                {
                    throw Error(label, path, "a turn needs a response or a failure");
                }

                ApplyResponse(turn, response, label, path + ".response");
                break;

            case "cancel" or "throw" when failure!.AfterChunks is null:
                if (response is not null)
                {
                    throw Error(label, path, "a failure without afterChunks replaces the response; remove the response or add afterChunks");
                }

                if (failureKind == "cancel")
                {
                    turn.Cancel();
                }
                else
                {
                    turn.Throw(new InvalidOperationException(failure.Message ?? "The recorded model call failed."));
                }

                break;

            case "throw":
                if (response is null)
                {
                    throw Error(label, path + ".failure.afterChunks", "a failure after chunks needs the response whose chunks are delivered first");
                }

                ApplyResponse(turn, response, label, path + ".response");
                if (failure!.AfterChunks < 0)
                {
                    throw Error(label, path + ".failure.afterChunks", "the number of chunks cannot be negative");
                }

                turn.ThrowAfterChunks(failure.AfterChunks!.Value, new InvalidOperationException(failure.Message ?? "The recorded model call failed."));
                break;

            case "cancel":
                throw Error(label, path + ".failure.afterChunks", "a cancel failure cannot have afterChunks; use kind \"throw\"");

            default:
                throw Error(label, path + ".failure.kind", $"unknown failure kind \"{failureKind}\" (expected \"throw\" or \"cancel\")");
        }
    }

    private static void ApplyRequest(ChatTurn turn, RecordingRequest request, string label, string path)
    {
        if (request.Streaming is { } streaming)
        {
            _ = streaming ? turn.ExpectStreaming() : turn.ExpectNonStreaming();
        }

        if (request.MessageCount is { } count)
        {
            turn.ExpectMessageCount(count);
        }

        if (request.Roles is { } roles)
        {
            turn.ExpectRoles([.. roles.Select(static role => new ChatRole(role))]);
        }

        if (request.LastMessage is { } last)
        {
            if (last.Role is null || last.Text is null)
            {
                throw Error(label, path + ".lastMessage", "lastMessage needs a role and a text");
            }

            turn.ExpectMessage(^1, new ChatRole(last.Role), last.Text);
        }

        if (request.LastMessageContains is { } contains)
        {
            if (contains.Length == 0)
            {
                throw Error(label, path + ".lastMessageContains", "the text is empty");
            }

            turn.ExpectMessageContains(^1, contains);
        }

        if (request.Tools is { } tools)
        {
            turn.ExpectTools([.. tools]);
        }

        if (request.ToolsInclude is { } toolsInclude)
        {
            turn.ExpectToolsInclude([.. toolsInclude]);
        }

        if (request.NoTools == true)
        {
            turn.ExpectNoTools();
        }

        if (request.ModelId is { } modelId)
        {
            turn.ExpectModelId(modelId);
        }

        ApplyResponseFormat(turn, request, label, path);
    }

    private static void ApplyResponseFormat(ChatTurn turn, RecordingRequest request, string label, string path)
    {
        if (request.ResponseFormat is null)
        {
            if (request.SchemaName is not null)
            {
                throw Error(label, path + ".schemaName", "schemaName needs responseFormat \"jsonSchema\"");
            }

            return;
        }

        switch (request.ResponseFormat)
        {
            case "none":
                turn.ExpectNoResponseFormat();
                break;
            case "text":
                turn.ExpectTextResponseFormat();
                break;
            case "json":
                turn.ExpectJsonResponseFormat();
                break;
            case "jsonSchema":
                turn.ExpectJsonSchema(request.SchemaName);
                break;
            default:
                throw Error(label, path + ".responseFormat", $"unknown response format \"{request.ResponseFormat}\" (expected none, text, json or jsonSchema)");
        }

        if (request.SchemaName is not null && request.ResponseFormat != "jsonSchema")
        {
            throw Error(label, path + ".schemaName", "schemaName needs responseFormat \"jsonSchema\"");
        }
    }

    private static void ApplyResponse(ChatTurn turn, RecordingResponse response, string label, string path)
    {
        if (response.Text is not null && response.Messages is not null)
        {
            throw Error(label, path, "give either text or messages, not both");
        }

        if (response.Text is null && response.Messages is null && response.Chunks is null)
        {
            throw Error(label, path, "a response needs text, messages or chunks");
        }

        if (response.Chunks is { } chunks)
        {
            turn.StreamText([.. chunks]);
        }

        if (response.Text is null && response.Messages is null)
        {
            return;
        }

        // The messages are validated now and rebuilt for every request, so that clients that replay the same script share no instance.
        List<RecordingMessage> messages = response.Messages ?? [new RecordingMessage { Text = response.Text }];
        if (messages.Count == 0)
        {
            throw Error(label, path + ".messages", "messages cannot be empty");
        }

        _ = BuildMessages(messages, label, path + ".messages");
        ChatFinishReason? finishReason = ParseFinishReason(response.FinishReason);
        RecordingUsage? recordedUsage = response.Usage;
        turn.Respond(_ =>
        {
            List<ChatMessage> built = BuildMessages(messages, label, path + ".messages");
            bool hasCalls = built.Any(static message => message.Contents.OfType<FunctionCallContent>().Any());
            return new ChatResponse(built)
            {
                FinishReason = finishReason ?? (hasCalls ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop),
                Usage = recordedUsage is null
                    ? null
                    : new UsageDetails { InputTokenCount = recordedUsage.InputTokens, OutputTokenCount = recordedUsage.OutputTokens, TotalTokenCount = recordedUsage.TotalTokens },
            };
        });
    }

    private static List<ChatMessage> BuildMessages(List<RecordingMessage> messages, string label, string path)
    {
        List<ChatMessage> built = [];
        for (int i = 0; i < messages.Count; i++)
        {
            string messagePath = string.Create(CultureInfo.InvariantCulture, $"{path}[{i}]");
            RecordingMessage message = messages[i] ?? throw Error(label, messagePath, "the message is null");
            if (message.Text is not null && message.Contents is not null)
            {
                throw Error(label, messagePath, "give either text or contents, not both");
            }

            if (message.Text is null && message.Contents is null)
            {
                throw Error(label, messagePath, "a message needs text or contents");
            }

            ChatRole role = message.Role is { Length: > 0 } roleName ? new ChatRole(roleName) : ChatRole.Assistant;
            if (message.Text is { } text)
            {
                built.Add(new ChatMessage(role, text));
                continue;
            }

            List<AIContent> contents = [];
            for (int j = 0; j < message.Contents!.Count; j++)
            {
                string contentPath = string.Create(CultureInfo.InvariantCulture, $"{messagePath}.contents[{j}]");
                contents.Add(BuildContent(message.Contents[j] ?? throw Error(label, contentPath, "the content is null"), label, contentPath));
            }

            built.Add(new ChatMessage(role, contents));
        }

        return built;
    }

    private static AIContent BuildContent(RecordingContent content, string label, string path)
    {
        switch (content.Type)
        {
            case "text":
                return new TextContent(content.Text ?? throw Error(label, path + ".text", "a text content needs text"));

            case "functionCall":
                string name = content.Name is { Length: > 0 } callName ? callName : throw Error(label, path + ".name", "a functionCall needs a name");
                string callId = content.CallId is { Length: > 0 } id ? id : throw Error(label, path + ".callId", "a functionCall needs a callId");
                Dictionary<string, object?>? arguments = content.Arguments is null
                    ? null
                    : content.Arguments.ToDictionary(static pair => pair.Key, static pair => (object?)pair.Value.Clone(), StringComparer.Ordinal);
                return new FunctionCallContent(callId, name, arguments);

            case null:
                throw Error(label, path + ".type", "a content needs a type: \"text\" or \"functionCall\"");

            default:
                throw Error(label, path + ".type", $"unknown content type \"{content.Type}\" (expected \"text\" or \"functionCall\")");
        }
    }

    private static ChatFinishReason? ParseFinishReason(string? value)
    {
        return value switch
        {
            null => null,
            "stop" => ChatFinishReason.Stop,
            "length" => ChatFinishReason.Length,
            "tool_calls" => ChatFinishReason.ToolCalls,
            "content_filter" => ChatFinishReason.ContentFilter,
            _ => new ChatFinishReason(value),
        };
    }

    private static FormatException Error(string label, string path, string message, Exception? inner = null)
    {
        return new FormatException(string.Create(CultureInfo.InvariantCulture, $"Recording '{label}' at {path}: {message}"), inner);
    }
}
