// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Reads the requests of A2A 1.0 (ProtoJSON). A member that is <see langword="null"/> is absent and one that nobody knows is skipped, as the specification says; everything else
/// is an error that names the member. The limits of the host on size, depth and strings were checked before.
/// </summary>
internal static class RequestReader
{
    /// <summary>The member of the metadata of a message that is for PowerSharp.</summary>
    internal const string PowerSharp = "powersharp";

    private const int MaxIdLength = 128;
    private const int MaxParts = 100;
    private const int MaxListed = 100;

    private const string TenantName = "tenant";

    internal static SendMessageRequest ReadSend(JsonElement root)
    {
        RequireRoot(root);
        JsonElement message = Get(root, "message", JsonValueKind.Object, "message", "an object") ?? throw Missing("message");
        JsonElement? configuration = Get(root, "configuration", JsonValueKind.Object, "configuration", "an object");
        string? workspace = ReadWorkspace(message, "message.metadata") ?? ReadWorkspace(root, "metadata");
        IReadOnlyList<string> modes = [];
        int? history = null;
        bool isImmediate = false;
        if (configuration is { } settings)
        {
            if (Find(settings, "taskPushNotificationConfig") is not null)
            {
                throw A2AError.PushNotificationNotSupported.Because();
            }

            modes = ReadTexts(settings, "acceptedOutputModes", "configuration.acceptedOutputModes");
            history = ReadLength(settings, "historyLength", "configuration.historyLength");
            isImmediate = ReadFlag(settings, "returnImmediately", "configuration.returnImmediately") ?? false;
        }

        return new SendMessageRequest(ReadMessage(message, workspace), modes, history, isImmediate);
    }

    internal static TaskRequest ReadTask(JsonElement root)
    {
        RequireRoot(root);
        return new TaskRequest(ReadId(root, "id", "id") ?? throw Missing("id"), ReadLength(root, "historyLength", "historyLength"));
    }

    internal static ListTasksRequest ReadList(JsonElement root)
    {
        RequireRoot(root);
        return new ListTasksRequest
        {
            ContextId = ReadText(root, "contextId", "contextId"),
            State = ReadState(ReadText(root, "status", "status")),
            PageSize = ReadPageSize(ReadNumber(root, "pageSize", "pageSize")),
            PageToken = ReadText(root, "pageToken", "pageToken"),
            HistoryLength = ReadLength(root, "historyLength", "historyLength"),
            ChangedSince = ReadTime(ReadText(root, "statusTimestampAfter", "statusTimestampAfter")),
            IncludeArtifacts = ReadFlag(root, "includeArtifacts", "includeArtifacts") ?? false,
        };
    }

    /// <summary>Reads the request from an address: the ID is in the path and the rest in the query.</summary>
    internal static TaskRequest ReadTask(string id, IQueryCollection query)
    {
        RequireNoTenant(query);
        return new TaskRequest(id, RequireLength(QueryNumber(query, "historyLength"), "historyLength"));
    }

    internal static ListTasksRequest ReadList(IQueryCollection query)
    {
        RequireNoTenant(query);
        return new ListTasksRequest
        {
            ContextId = QueryText(query, "contextId"),
            State = ReadState(QueryText(query, "status")),
            PageSize = ReadPageSize(QueryNumber(query, "pageSize")),
            PageToken = QueryText(query, "pageToken"),
            HistoryLength = RequireLength(QueryNumber(query, "historyLength"), "historyLength"),
            ChangedSince = ReadTime(QueryText(query, "statusTimestampAfter")),
            IncludeArtifacts = QueryText(query, "includeArtifacts") switch
            {
                null or "false" => false,
                "true" => true,
                _ => throw Wrong("includeArtifacts", "true or false"),
            },
        };
    }

    /// <summary>Checks the body of an operation that has all it needs in its address.</summary>
    internal static void RequireRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw A2AError.InvalidParams.Because("The request is an object.");
        }

        if (ReadText(root, TenantName, TenantName) is not null)
        {
            throw NoTenants();
        }
    }

    internal static void RequireNoTenant(IQueryCollection query)
    {
        if (QueryText(query, TenantName) is not null)
        {
            throw NoTenants();
        }
    }

    /// <summary>Reads the answer that a <c>data</c> part has to a question.</summary>
    internal static InteractionResponse ReadResponse(InputPart part)
    {
        string field = part.Field + ".data";
        JsonElement data = part.Value.ValueKind == JsonValueKind.Object ? part.Value : throw Wrong(field, "an object");
        string id = ReadId(data, "interactionId", field + ".interactionId") ?? throw Missing(field + ".interactionId");
        InteractionStatus status = ReadText(data, "status", field + ".status") switch
        {
            "resolved" => InteractionStatus.Resolved,
            "cancelled" => InteractionStatus.Cancelled,
            null => throw Missing(field + ".status"),
            _ => throw Wrong(field + ".status", "resolved or cancelled"),
        };
        return new InteractionResponse(id, status, Find(data, "payload"));
    }

    private static InputMessage ReadMessage(JsonElement message, string? workspace)
    {
        string id = ReadId(message, "messageId", "message.messageId") ?? throw Missing("message.messageId");
        string role = ReadText(message, "role", "message.role") ?? throw Missing("message.role");
        if (role != WireMessage.User)
        {
            throw Wrong("message.role", WireMessage.User);
        }

        JsonElement parts = Get(message, "parts", JsonValueKind.Array, "message.parts", "an array") ?? throw Missing("message.parts");
        int count = parts.GetArrayLength();
        if (count is 0 or > MaxParts)
        {
            throw Wrong("message.parts", "1 to 100 parts");
        }

        return new InputMessage(
            id,
            ReadId(message, "contextId", "message.contextId"),
            ReadId(message, "taskId", "message.taskId"),
            [.. parts.EnumerateArray().Select(ReadPart)],
            ReadTexts(message, "referenceTaskIds", "message.referenceTaskIds"),
            workspace)
        { CanShowA2ui = A2uiParts.CanShow(message) };
    }

    private static InputPart ReadPart(JsonElement part, int index)
    {
        string field = "message.parts[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        if (part.ValueKind != JsonValueKind.Object)
        {
            throw Wrong(field, "an object");
        }

        InputPart? read = null;
        string? mediaType = ReadText(part, "mediaType", field + ".mediaType");
        string? filename = ReadText(part, "filename", field + ".filename");
        string? mimeType = Get(part, "metadata", JsonValueKind.Object, field + ".metadata", "an object") is { } metadata
            && metadata.TryGetProperty(A2uiParts.MimeType, out JsonElement mark) && mark.ValueKind == JsonValueKind.String
            ? mark.GetString()
            : null;
        foreach ((string name, PartKind kind) in (ReadOnlySpan<(string, PartKind)>)[("text", PartKind.Text), ("raw", PartKind.Raw), ("url", PartKind.Url), ("data", PartKind.Data)])
        {
            if (Find(part, name) is not { } value)
            {
                continue;
            }

            if (kind != PartKind.Data && value.ValueKind != JsonValueKind.String)
            {
                throw Wrong(field + "." + name, "a string");
            }

            read = read is null ? new InputPart(kind, value, field, mediaType, filename) { MimeType = mimeType } : throw Wrong(field, "exactly one of text, raw, url and data");
        }

        return read ?? throw Wrong(field, "exactly one of text, raw, url and data");
    }

    private static string? ReadWorkspace(JsonElement owner, string field)
    {
        return Get(owner, "metadata", JsonValueKind.Object, field, "an object") is { } metadata
            && Get(metadata, PowerSharp, JsonValueKind.Object, field + "." + PowerSharp, "an object") is { } own
            ? ReadId(own, "workspaceId", field + "." + PowerSharp + ".workspaceId")
            : null;
    }

    private static JsonElement? Find(JsonElement owner, string name)
    {
        return owner.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null ? value : null;
    }

    private static JsonElement? Get(JsonElement owner, string name, JsonValueKind kind, string field, string wanted)
    {
        return Find(owner, name) is not { } value ? null : value.ValueKind == kind ? value : throw Wrong(field, wanted);
    }

    // An empty string is the default of a field in ProtoJSON, and so the same as none.
    private static string? ReadText(JsonElement owner, string name, string field)
    {
        return Get(owner, name, JsonValueKind.String, field, "a string")?.GetString() is { Length: > 0 } text ? text : null;
    }

    private static string? ReadId(JsonElement owner, string name, string field)
    {
        return ReadText(owner, name, field) is not { } id ? null : id.Length <= MaxIdLength ? id : throw Wrong(field, "at most 128 characters");
    }

    private static List<string> ReadTexts(JsonElement owner, string name, string field)
    {
        var texts = new List<string>();
        if (Get(owner, name, JsonValueKind.Array, field, "an array") is { } items)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                texts.Add(item.ValueKind == JsonValueKind.String && texts.Count < MaxListed ? item.GetString()! : throw Wrong(field, "at most 100 strings"));
            }
        }

        return texts;
    }

    private static bool? ReadFlag(JsonElement owner, string name, string field)
    {
        return Find(owner, name)?.ValueKind switch
        {
            null => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Wrong(field, "true or false"),
        };
    }

    private static int? ReadNumber(JsonElement owner, string name, string field)
    {
        return Get(owner, name, JsonValueKind.Number, field, "a whole number") is not { } value ? null : value.TryGetInt32(out int number) ? number : throw Wrong(field, "a whole number");
    }

    private static int? ReadLength(JsonElement owner, string name, string field)
    {
        return RequireLength(ReadNumber(owner, name, field), field);
    }

    private static int? RequireLength(int? length, string field)
    {
        return length is < 0 ? throw Wrong(field, "0 or more") : length;
    }

    private static int ReadPageSize(int? size)
    {
        return size switch
        {
            null => ListTasksRequest.DefaultPageSize,
            >= 1 and <= ListTasksRequest.MaxPageSize => size.Value,
            _ => throw Wrong("pageSize", "1 to 100"),
        };
    }

    private static string? ReadState(string? state)
    {
        return state is null or TaskStates.Unspecified ? null : TaskStates.IsKnown(state) ? state : throw Wrong("status", "a state of a task");
    }

    private static DateTimeOffset? ReadTime(string? text)
    {
        return text is null ? null
            : text.Length <= 40 && text.Contains('T', StringComparison.Ordinal)
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
            ? time
            : throw Wrong("statusTimestampAfter", "a time such as 2026-01-31T09:30:00Z");
    }

    private static string? QueryText(IQueryCollection query, string name)
    {
        StringValues values = query[name];
        return values.Count switch
        {
            0 => null,
            1 => string.IsNullOrEmpty(values[0]) ? null : values[0],
            _ => throw Wrong(name, "one value"),
        };
    }

    private static int? QueryNumber(IQueryCollection query, string name)
    {
        return QueryText(query, name) is not { } text ? null
            : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number
            : throw Wrong(name, "a whole number");
    }

    private static A2AException NoTenants()
    {
        return A2AError.InvalidParams.Because("This agent has no tenants.", TenantName);
    }

    private static A2AException Missing(string field)
    {
        return A2AError.InvalidParams.Because("A required member is missing.", field);
    }

    private static A2AException Wrong(string field, string wanted)
    {
        return A2AError.InvalidParams.Because("The member has a wrong value. Expected: " + wanted + ".", field);
    }
}
