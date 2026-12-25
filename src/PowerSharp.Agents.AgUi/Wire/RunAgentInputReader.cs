// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Reads a <c>RunAgentInput</c> of AG-UI 1.0 (FR-AGT-201). Every member that the protocol defines is checked, also those that the adapter has no use for; a member that it
/// does not define is skipped, because a later minor version may add some.
/// </summary>
/// <remarks>The JSON has passed the <see cref="JsonInputGuard"/>, so each text in it can be read and there are no two members of one name.</remarks>
internal static class RunAgentInputReader
{
    /// <summary>The version of the protocol that the adapter speaks.</summary>
    internal const string ProtocolVersion = "1.0";

    /// <summary>The member of <c>forwardedProps</c> that is for PowerSharp, and the provider of a file that was uploaded to it.</summary>
    internal const string PowerSharp = "powersharp";

    private const string Major = "1";

    /// <summary>Reads the input.</summary>
    /// <exception cref="AgentHostException">
    /// A member is missing or malformed, or there is too much of something (<c>PSA4110</c>); or the client speaks another major version of the protocol (<c>PSA4113</c>).
    /// </exception>
    internal static RunAgentInput Read(JsonElement root, AgentHostLimits limits)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw AgUiErrors.Malformed(string.Empty, "The request is a JSON object.");
        }

        // The version first: what a client of another version sends may well not look like this one.
        ReadVersion(root);
        string threadId = RequireId(root, "threadId", string.Empty);
        string runId = RequireId(root, "runId", string.Empty);
        _ = ReadText(root, "parentRunId", string.Empty);
        IReadOnlyList<InputMessage> messages = ReadMessages(root, limits);
        return new RunAgentInput(threadId, runId, messages, ReadClient(root), ReadContext(root, limits), ReadResume(root), ReadWorkspace(root)) { WantsA2ui = A2uiActivities.IsWanted(root), Tools = ReadTools(root) };
    }

    // A newer minor version is served, and so is one that nobody can read: the client learns from RUN_STARTED what it gets. Only another major version is another protocol.
    private static void ReadVersion(JsonElement root)
    {
        if (ReadText(root, "protocolVersion", string.Empty) is not { } version)
        {
            return;
        }

        string[] parts = version.Split('.');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && parts[0].TrimStart('0') != Major)
        {
            throw AgUiErrors.UnsupportedVersion();
        }
    }

    private static List<InputMessage> ReadMessages(JsonElement root, AgentHostLimits limits)
    {
        if (!root.TryGetProperty("messages"u8, out JsonElement items) || items.ValueKind != JsonValueKind.Array)
        {
            throw AgUiErrors.Malformed("/messages", "The messages are missing or no array.");
        }

        if (items.GetArrayLength() > limits.MaxRequestMessages)
        {
            throw AgUiErrors.TooLarge("/messages", "The request has more messages than the host allows.");
        }

        var messages = new List<InputMessage>();
        int index = 0;
        foreach (JsonElement item in items.EnumerateArray())
        {
            string pointer = "/messages/" + Text(index++);
            RequireObject(item, pointer);
            string role = RequireText(item, "role", pointer);
            string id = RequireId(item, "id", pointer);
            CheckObject(item, "metadata", pointer);
            _ = ReadText(item, "name", pointer);
            switch (role)
            {
                case "user":
                    messages.Add(new InputMessage(id, InputRole.User, ReadContent(item, pointer)));
                    break;
                case "assistant":
                    _ = ReadText(item, "content", pointer);
                    CheckToolCalls(item, pointer);
                    messages.Add(new InputMessage(id, InputRole.Other, []));
                    break;
                case "tool":
                    string callId = RequireText(item, "toolCallId", pointer);
                    messages.Add(new InputMessage(id, InputRole.Tool, []) { Result = ClientToolMapping.ToResult(id, callId, ReadContent(item, pointer), ReadText(item, "error", pointer)) });
                    break;
                case "system" or "developer":
                    _ = RequireText(item, "content", pointer);
                    messages.Add(new InputMessage(id, InputRole.Other, []));
                    break;
                case "reasoning":
                    // Like those of the next kind, they are what a client shows and not what somebody said (spec 41 section 6.2).
                    _ = RequireText(item, "content", pointer);
                    break;
                case "activity":
                    _ = RequireText(item, "activityType", pointer);
                    RequireObject(Require(item, "content", pointer), pointer + "/content");
                    break;
                default:
                    messages.Add(new InputMessage(id, InputRole.Other, []));
                    break;
            }
        }

        return messages;
    }

    // Text counts, and files that this host has. What else a client sends cannot be used, and the protocol wants such a part skipped and not the run refused.
    private static List<UserInput> ReadContent(JsonElement message, string pointer)
    {
        JsonElement content = Require(message, "content", pointer);
        pointer += "/content";
        if (content.ValueKind == JsonValueKind.String)
        {
            return [new TextInput(content.GetString()!)];
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            throw AgUiErrors.Malformed(pointer, "The content of a message is a text or an array of parts.");
        }

        var parts = new List<UserInput>();
        int index = 0;
        foreach (JsonElement part in content.EnumerateArray())
        {
            string at = pointer + "/" + Text(index++);
            RequireObject(part, at);
            switch (RequireText(part, "type", at))
            {
                case "text":
                    parts.Add(new TextInput(RequireText(part, "text", at)));
                    break;
                case "image" or "document" or "audio" or "video":
                    if (ReadFile(Require(part, "source", at), at + "/source") is { } upload)
                    {
                        parts.Add(new UploadInput(upload));
                    }

                    break;
            }
        }

        return parts;
    }

    private static string? ReadFile(JsonElement source, string pointer)
    {
        RequireObject(source, pointer);
        string type = RequireText(source, "type", pointer);
        string value = RequireText(source, "value", pointer);
        _ = type == "data" ? RequireText(source, "mimeType", pointer) : ReadText(source, "mimeType", pointer);
        return type switch
        {
            "file" => ReadText(source, "provider", pointer) == PowerSharp ? value : null,
            "data" or "url" => null,
            _ => throw AgUiErrors.Malformed(pointer + "/type", "The source of a part is of no known type."),
        };
    }

    private static void CheckToolCalls(JsonElement message, string pointer)
    {
        foreach ((JsonElement call, string at) in ReadArray(message, "toolCalls", pointer))
        {
            _ = RequireText(call, "id", at);
            _ = RequireText(call, "type", at);
            JsonElement function = Require(call, "function", at);
            RequireObject(function, at + "/function");
            _ = RequireText(function, "name", at + "/function");
            _ = RequireText(function, "arguments", at + "/function");
        }
    }

    // Only the form is checked here. Whether the host takes tools of a client, and these ones, it says itself (FR-AGT-107).
    private static List<ClientToolDeclaration> ReadTools(JsonElement root)
    {
        var tools = new List<ClientToolDeclaration>();
        foreach ((JsonElement tool, string pointer) in ReadArray(root, "tools", string.Empty))
        {
            string name = RequireText(tool, "name", pointer);
            string description = RequireText(tool, "description", pointer);
            CheckNotNull(tool, "parameters", pointer);
            CheckObject(tool, "metadata", pointer);
            tools.Add(ClientToolMapping.ToDeclaration(name, description, tool.TryGetProperty("parameters"u8, out JsonElement parameters) ? parameters : null));
        }

        return tools;
    }

    private static List<ClientContextEntry> ReadContext(JsonElement root, AgentHostLimits limits)
    {
        var entries = new List<ClientContextEntry>();
        long bytes = 0;
        foreach ((JsonElement item, string pointer) in ReadArray(root, "context", string.Empty))
        {
            var entry = new ClientContextEntry(RequireText(item, "description", pointer), RequireText(item, "value", pointer));
            bytes += Encoding.UTF8.GetByteCount(entry.Description) + (long)Encoding.UTF8.GetByteCount(entry.Value);
            if (bytes > limits.MaxClientContextBytes)
            {
                throw AgUiErrors.TooLarge("/context", "The context is larger than the host allows.");
            }

            entries.Add(entry);
        }

        return entries;
    }

    // The state is that of the server. All that a client may say in it is what the person looks at.
    private static ClientState? ReadClient(JsonElement root)
    {
        CheckNotNull(root, "state", string.Empty);
        return root.TryGetProperty("state"u8, out JsonElement state) && state.ValueKind == JsonValueKind.Object ? ClientState.FromState(state) : null;
    }

    private static string? ReadWorkspace(JsonElement root)
    {
        CheckNotNull(root, "forwardedProps", string.Empty);
        if (!root.TryGetProperty("forwardedProps"u8, out JsonElement forwarded)
            || forwarded.ValueKind != JsonValueKind.Object
            || !forwarded.TryGetProperty(PowerSharp, out JsonElement own))
        {
            return null;
        }

        const string Pointer = "/forwardedProps/" + PowerSharp;
        RequireObject(own, Pointer);
        return own.TryGetProperty("workspaceId"u8, out _) ? RequireId(own, "workspaceId", Pointer) : null;
    }

    private static List<ResumeEntry> ReadResume(JsonElement root)
    {
        var entries = new List<ResumeEntry>();
        foreach ((JsonElement item, string pointer) in ReadArray(root, "resume", string.Empty))
        {
            string id = RequireId(item, "interruptId", pointer);
            bool isCancelled = RequireText(item, "status", pointer) switch
            {
                "resolved" => false,
                "cancelled" => true,
                _ => throw AgUiErrors.Malformed(pointer + "/status", "An answer is resolved or cancelled."),
            };
            CheckNotNull(item, "payload", pointer);
            CheckObject(item, "metadata", pointer);
            entries.Add(new ResumeEntry(id, isCancelled, item.TryGetProperty("payload"u8, out JsonElement payload) ? payload : null));
        }

        return entries;
    }

    private static List<(JsonElement Item, string Pointer)> ReadArray(JsonElement owner, string name, string pointer)
    {
        pointer += "/" + name;
        var items = new List<(JsonElement, string)>();
        if (owner.TryGetProperty(name, out JsonElement array))
        {
            if (array.ValueKind != JsonValueKind.Array)
            {
                throw AgUiErrors.Malformed(pointer, "The member is an array.");
            }

            foreach (JsonElement item in array.EnumerateArray())
            {
                string at = pointer + "/" + Text(items.Count);
                RequireObject(item, at);
                items.Add((item, at));
            }
        }

        return items;
    }

    private static JsonElement Require(JsonElement owner, string name, string pointer)
    {
        return owner.TryGetProperty(name, out JsonElement value) ? value : throw AgUiErrors.Malformed(pointer + "/" + name, "The member is missing.");
    }

    private static string RequireText(JsonElement owner, string name, string pointer)
    {
        JsonElement value = Require(owner, name, pointer);
        return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw AgUiErrors.Malformed(pointer + "/" + name, "The member is a text.");
    }

    private static string RequireId(JsonElement owner, string name, string pointer)
    {
        string id = RequireText(owner, name, pointer);
        return id.Length > 0 ? id : throw AgUiErrors.Malformed(pointer + "/" + name, "The member is empty.");
    }

    private static string? ReadText(JsonElement owner, string name, string pointer)
    {
        return owner.TryGetProperty(name, out _) ? RequireText(owner, name, pointer) : null;
    }

    private static void RequireObject(JsonElement value, string pointer)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw AgUiErrors.Malformed(pointer, "The value is a JSON object.");
        }
    }

    private static void CheckObject(JsonElement owner, string name, string pointer)
    {
        if (owner.TryGetProperty(name, out JsonElement value))
        {
            RequireObject(value, pointer + "/" + name);
        }
    }

    private static void CheckNotNull(JsonElement owner, string name, string pointer)
    {
        if (owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Null)
        {
            throw AgUiErrors.Malformed(pointer + "/" + name, "The member is not null; it is left out when there is no value.");
        }
    }

    private static string Text(int index)
    {
        return index.ToString(CultureInfo.InvariantCulture);
    }
}
