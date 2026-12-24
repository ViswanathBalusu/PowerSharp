// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Agents;

/// <summary>
/// Makes answers of the actions of a renderer (FR-AGT-303). An action comes from outside like every answer: this reads it strictly, and what it makes is checked by the host like a
/// native answer, so that a surface opens no second way to approve something (FR-AGT-142).
/// </summary>
internal static class SurfaceActionConverter
{
    private const string Action = "action";

    // Everything that A2UI 1.0 allows in an action. The last three say nothing to the host.
    private static readonly string[] s_members = ["name", "surfaceId", "sourceComponentId", "timestamp", "context", "userMessage", "catalogId", "metadata"];

    internal static InteractionResponse Convert(JsonElement message, IReadOnlyList<Interaction> open)
    {
        RequireMembers(message, string.Empty, ["version", Action]);
        if (RequireText(message, "version", string.Empty) != A2uiSurface.Version)
        {
            throw Wrong("/version", "The version of A2UI is 1.0.");
        }

        JsonElement action = Require(message, Action, string.Empty);
        const string Pointer = "/" + Action;
        RequireMembers(action, Pointer, s_members);
        string name = RequireText(action, "name", Pointer);
        string surface = RequireText(action, "surfaceId", Pointer);
        _ = RequireText(action, "sourceComponentId", Pointer);
        if (!DateTimeOffset.TryParse(RequireText(action, "timestamp", Pointer), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
        {
            throw Wrong(Pointer + "/timestamp", "The time is not in the form of ISO 8601.");
        }

        JsonElement context = Require(action, "context", Pointer);
        const string ContextPointer = Pointer + "/context";
        bool isAnswer = name switch
        {
            A2uiMessage.Resolve => true,
            A2uiMessage.Cancel => false,
            _ => throw Wrong(Pointer + "/name", "The surfaces of this host have the actions powersharp.resolve and powersharp.cancel."),
        };
        RequireMembers(context, ContextPointer, isAnswer ? [A2uiMessage.InteractionId, A2uiMessage.Response] : [A2uiMessage.InteractionId]);
        string id = RequireText(context, A2uiMessage.InteractionId, ContextPointer);
        if (id != surface)
        {
            throw Wrong(ContextPointer + "/" + A2uiMessage.InteractionId, "The action is for another interaction than its surface.");
        }

        // The run and its owner were found before. A question of somebody else is not among these, and is as unknown as one that never was.
        Interaction interaction = open.FirstOrDefault(item => item.Id == id) ?? throw HostErrors.InteractionUnknown();
        return isAnswer
            ? new InteractionResponse(id, InteractionStatus.Resolved, ReadValues(interaction, Require(context, A2uiMessage.Response, ContextPointer)))
            : new InteractionResponse(id, InteractionStatus.Cancelled);
    }

    internal static JsonElement ReadValues(Interaction interaction, JsonElement response)
    {
        if (interaction.Payload is not InputPayload input || response.ValueKind != JsonValueKind.Object)
        {
            return response;
        }

        // A member that is there twice stays wrong: the schema decides about the last one, and nothing is lost that somebody could have hidden.
        var values = new JsonObject();
        foreach (JsonProperty member in response.EnumerateObject())
        {
            InputField? field = input.Fields.FirstOrDefault(item => item.Name == member.Name);
            if (field is null)
            {
                values[member.Name] = ToNode(member.Value);
            }
            else if (ReadValue(field, member.Value) is { } value)
            {
                values[member.Name] = ToNode(value);
            }
            else
            {
                _ = values.Remove(member.Name);
            }
        }

        return A2uiMessage.ToElement(values);
    }

    // An input that somebody left empty or emptied again is no value.
    private static JsonElement? ReadValue(InputField field, JsonElement value)
    {
        switch (field.Type)
        {
            case InputFieldType.Number or InputFieldType.Integer when value.ValueKind == JsonValueKind.String:
                string text = value.GetString()!.Trim();
                return text.Length == 0 ? null : ReadNumber(text) ?? value;
            case InputFieldType.Enum when value.ValueKind == JsonValueKind.Array:
                return value.GetArrayLength() switch
                {
                    0 => null,
                    1 => ReadOption(field, value[0]) ?? value,
                    _ => value,
                };
            case InputFieldType.String when !field.Required && value.ValueKind == JsonValueKind.String && value.ValueEquals(string.Empty):
                return null;
            default:
                return value;
        }
    }

    // The number of the answer is the one of JSON, whatever a language writes.
    private static JsonElement? ReadNumber(string text)
    {
        if (text.Length > 64 || !(char.IsAsciiDigit(text[0]) || text[0] == '-'))
        {
            return null;
        }

        try
        {
            return JsonElement.Parse(text) is { ValueKind: JsonValueKind.Number } number ? number : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? ReadOption(InputField field, JsonElement option)
    {
        if (option.ValueKind != JsonValueKind.String || field.Values is not { } values)
        {
            return null;
        }

        for (int i = 0; i < values.Count; i++)
        {
            if (option.ValueEquals(InteractionSurfaces.OptionPrefix + i.ToString(CultureInfo.InvariantCulture)))
            {
                return A2uiMessage.ToElement(JsonValue.Create(values[i]));
            }
        }

        return null;
    }

    private static JsonNode? ToNode(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.Object => JsonObject.Create(value),
            JsonValueKind.Array => JsonArray.Create(value),
            _ => JsonValue.Create(value),
        };
    }

    private static JsonElement Require(JsonElement owner, string name, string pointer)
    {
        return owner.TryGetProperty(name, out JsonElement value) ? value : throw Wrong(pointer + "/" + name, "The member is missing.");
    }

    private static string RequireText(JsonElement owner, string name, string pointer)
    {
        return Require(owner, name, pointer) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text
            ? text
            : throw Wrong(pointer + "/" + name, "The member is a text that is not empty.");
    }

    private static void RequireMembers(JsonElement value, string pointer, ReadOnlySpan<string> known)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Wrong(pointer, "An object is needed here.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty member in value.EnumerateObject())
        {
            // The name comes from outside and is not repeated.
            if (!known.Contains(member.Name) || !seen.Add(member.Name))
            {
                throw Wrong(pointer, "The object has a member that does not belong there, or one twice.");
            }
        }
    }

    private static AgentHostException Wrong(string pointer, string detail)
    {
        return HostErrors.InvalidResponse(detail, pointer);
    }
}
