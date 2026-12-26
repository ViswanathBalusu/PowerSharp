// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Lets the model ask the person (FR-AGT-139, FR-AGT-900): for the values of a few fields, or for one of a few options. A question for a secret is refused, because its answer
/// would go to the model and into the thread.
/// </summary>
internal sealed class AskUserTool(InteractionGate gate) : HostTool(s_definition.Value)
{
    internal const int MaxFields = 8;

    private const int MaxTitleLength = 200;
    private const int MaxMessageLength = 2_000;
    private const int MaxLabelLength = 200;

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        ReservedToolNames.AskUser,
        "Ask the user",
        "Asks the user a question and waits for the answer. Give fields for values to fill in, or options to choose one from. Ask only what you need and cannot find in the deck; never ask for passwords, keys, tokens or payment data. Example: {\"title\":\"Who is the audience?\",\"options\":[{\"id\":\"board\",\"label\":\"The board\"},{\"id\":\"team\",\"label\":\"The team\"}]}",
        ToolSchemas.Input(
            """
            "title": { "type": "string", "minLength": 1, "maxLength": 200, "description": "The question, in one line." },
            "message": { "type": "string", "maxLength": 2000, "description": "What the user should know to answer." },
            "fields": {
              "type": "array", "minItems": 1, "maxItems": 8, "description": "The values to fill in.",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string", "pattern": "^[A-Za-z][A-Za-z0-9_]{0,63}$", "description": "The name of the value in the answer." },
                  "label": { "type": "string", "minLength": 1, "maxLength": 200, "description": "What the user sees." },
                  "type": { "type": "string", "enum": ["string", "number", "integer", "boolean", "enum"] },
                  "values": { "type": "array", "minItems": 2, "maxItems": 50, "items": { "type": "string", "minLength": 1, "maxLength": 200 }, "description": "The values of an enum." },
                  "format": { "type": "string", "description": "The form of a string: email, uri, date, time or date-time." },
                  "required": { "type": "boolean", "default": false }
                },
                "required": ["name", "label", "type"],
                "additionalProperties": false
              }
            },
            "options": {
              "type": "array", "minItems": 2, "maxItems": 8, "description": "The options to choose one from.",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string", "pattern": "^[A-Za-z0-9_.-]{1,64}$" },
                  "label": { "type": "string", "minLength": 1, "maxLength": 200, "description": "What the user sees." }
                },
                "required": ["id", "label"],
                "additionalProperties": false
              }
            }
            """,
            "\"title\""),
        ToolSchemas.Output(
            """
            "status": { "type": "string", "enum": ["answered", "cancelled"] },
            "answers": { "type": "object", "description": "The values by the names of the fields, or choice with the ID of the option." }
            """,
            "\"status\""),
        new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: false, OpenWorld: false)));

    private protected override async ValueTask<ToolOutcome> RunAsync(string callId, JsonElement arguments, CancellationToken cancellationToken)
    {
        string title = ReadText(arguments, "title", string.Empty, MaxTitleLength);
        string? message = arguments.TryGetProperty("message"u8, out JsonElement text) ? HostText.ToPlainText(text.GetString(), MaxMessageLength) : null;
        bool hasFields = arguments.TryGetProperty("fields"u8, out JsonElement fields);
        if (hasFields == arguments.TryGetProperty("options"u8, out JsonElement options))
        {
            throw new ToolFailureException(ToolError.Argument(string.Empty, "Give either fields or options."));
        }

        RefuseSecret(SecretPatterns.IsDemand(title), "/title");
        RefuseSecret(message is not null && SecretPatterns.IsDemand(message), "/message");
        Question question = hasFields ? AskFields(title, message, fields) : AskOptions(title, message, options);
        (_, InteractionResponse response) = await gate.AskAsync(question, callId, cancellationToken).ConfigureAwait(false);
        return new ToolOutcome(Write(response.Status == InteractionStatus.Resolved ? response.Payload : null));
    }

    private static Question AskFields(string title, string? message, JsonElement items)
    {
        var fields = new List<InputField>();
        foreach (JsonElement item in items.EnumerateArray())
        {
            string pointer = "/fields/" + fields.Count.ToString(CultureInfo.InvariantCulture);
            string name = item.GetProperty("name"u8).GetString()!;
            string label = ReadText(item, "label", pointer, MaxLabelLength);
            InputFieldType type = Enum.Parse<InputFieldType>(item.GetProperty("type"u8).GetString()!, ignoreCase: true);
            string? format = item.TryGetProperty("format"u8, out JsonElement form) ? form.GetString() : null;
            string[]? values = item.TryGetProperty("values"u8, out JsonElement list) ? [.. list.EnumerateArray().Select(static value => value.GetString()!)] : null;
            RefuseSecret(SecretPatterns.IsSecretName(name), pointer + "/name");
            RefuseSecret(SecretPatterns.IsSecretName(label) || SecretPatterns.IsDemand(label), pointer + "/label");
            RefuseSecret(format is not null && !SecretPatterns.IsAllowedFormat(format), pointer + "/format");
            if (fields.Exists(field => field.Name == name))
            {
                throw new ToolFailureException(ToolError.Argument(pointer + "/name", "Two fields have the same name."));
            }

            if ((type == InputFieldType.Enum) != (values is not null) || (values is not null && values.Distinct(StringComparer.Ordinal).Count() != values.Length))
            {
                throw new ToolFailureException(ToolError.Argument(pointer + "/values", "An enum, and nothing else, has values, and they differ."));
            }

            if (format is not null && type != InputFieldType.String)
            {
                throw new ToolFailureException(ToolError.Argument(pointer + "/format", "Only a string has a format."));
            }

            fields.Add(new InputField(name, label, type, item.TryGetProperty("required"u8, out JsonElement required) && required.GetBoolean())
            {
                Values = values is null ? null : Array.AsReadOnly(values),
                Format = format,
            });
        }

        return new Question(InteractionKind.Input, title, message, ResponseSchemas.Input(fields), new InputPayload(fields.AsReadOnly()));
    }

    private static Question AskOptions(string title, string? message, JsonElement items)
    {
        var options = new List<ChoiceOption>();
        foreach (JsonElement item in items.EnumerateArray())
        {
            string pointer = "/options/" + options.Count.ToString(CultureInfo.InvariantCulture);
            string id = item.GetProperty("id"u8).GetString()!;
            string label = ReadText(item, "label", pointer, MaxLabelLength);
            RefuseSecret(SecretPatterns.IsDemand(label), pointer + "/label");
            if (options.Exists(option => option.Id == id))
            {
                throw new ToolFailureException(ToolError.Argument(pointer + "/id", "Two options have the same ID."));
            }

            options.Add(new ChoiceOption(id, label));
        }

        return new Question(InteractionKind.Choice, title, message, ResponseSchemas.Choice(options), new ChoicePayload(options.AsReadOnly()));
    }

    private static string ReadText(JsonElement owner, string member, string pointer, int maxLength)
    {
        return HostText.ToPlainText(owner.GetProperty(member).GetString(), maxLength)?.ReplaceLineEndings(" ")
            ?? throw new ToolFailureException(ToolError.Argument(pointer + "/" + member, "The text has nothing to show."));
    }

    private static void RefuseSecret(bool isSecret, string pointer)
    {
        if (isSecret)
        {
            throw new ToolFailureException(new ToolError(AgentHostCodes.InteractionResponseInvalid, "A question must not ask for passwords, keys, tokens or payment data.")
            {
                Pointer = pointer,
                Hint = "Leave this out. Tell the user to enter such data where it belongs, outside of this conversation.",
            });
        }
    }

    private static string Write(JsonElement? answers)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = AgentUiStateJson.Encoder }))
        {
            writer.WriteStartObject();
            writer.WriteString("status"u8, answers is null ? "cancelled"u8 : "answered"u8);
            if (answers is { } values)
            {
                writer.WritePropertyName("answers"u8);
                values.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
