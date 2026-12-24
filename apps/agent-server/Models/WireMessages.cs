// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;

namespace PowerSharp.AgentServer.Models;

/// <summary>Writes a conversation in the chat-completions format.</summary>
internal static class WireMessages
{
    private static readonly JsonTypeInfo<IDictionary<string, object?>> s_arguments =
        (JsonTypeInfo<IDictionary<string, object?>>)new JsonSerializerOptions(AIJsonUtilities.DefaultOptions) { WriteIndented = false }.GetTypeInfo(typeof(IDictionary<string, object?>));

    internal static List<WireMessage> Of(IEnumerable<ChatMessage> messages)
    {
        var result = new List<WireMessage>();

        // The result of a tool is text in this format. Its pictures follow as a message of the user, when all results of the answer are there.
        var pictures = new List<WirePart>();
        foreach (ChatMessage message in messages)
        {
            if (message.Role == ChatRole.Tool)
            {
                AddResults(message, result, pictures);
                continue;
            }

            Flush(result, pictures);
            result.Add(message.Role == ChatRole.Assistant ? Answer(message) : new WireMessage(message.Role == ChatRole.System ? "system" : "user", ContentOf(message.Contents)));
        }

        Flush(result, pictures);
        return result;
    }

    private static void AddResults(ChatMessage message, List<WireMessage> result, List<WirePart> pictures)
    {
        foreach (FunctionResultContent item in message.Contents.OfType<FunctionResultContent>())
        {
            string text = item.Result switch
            {
                null => string.Empty,
                string plain => plain,
                JsonElement json => json.GetRawText(),
                IEnumerable<AIContent> contents => string.Concat(contents.OfType<TextContent>().Select(content => content.Text)),
                _ => throw new NotSupportedException("The result of a tool has a type that the client cannot send."),
            };
            result.Add(new WireMessage("tool", Text(text)) { ToolCallId = item.CallId });
            if (item.Result is IEnumerable<AIContent> parts && parts.OfType<DataContent>().ToArray() is { Length: > 0 } images)
            {
                pictures.Add(new WirePart("text") { Text = "Pictures of the result of the tool call " + item.CallId + ":" });
                pictures.AddRange(images.Select(Picture));
            }
        }
    }

    private static void Flush(List<WireMessage> result, List<WirePart> pictures)
    {
        if (pictures.Count > 0)
        {
            result.Add(new WireMessage("user", Parts([.. pictures])));
            pictures.Clear();
        }
    }

    private static WireMessage Answer(ChatMessage message)
    {
        WireToolCall[] calls =
        [
            .. message.Contents.OfType<FunctionCallContent>().Select(call => new WireToolCall(
                call.CallId, new WireCalledFunction(call.Name, call.Arguments is null ? "{}" : JsonSerializer.Serialize(call.Arguments, s_arguments)))),
        ];
        string text = message.Text;
        return new WireMessage("assistant", text.Length == 0 && calls.Length > 0 ? null : Text(text)) { ToolCalls = calls.Length == 0 ? null : calls };
    }

    private static JsonElement ContentOf(IList<AIContent> contents)
    {
        if (!contents.Any(content => content is DataContent))
        {
            return Text(string.Concat(contents.OfType<TextContent>().Select(content => content.Text)));
        }

        var parts = new List<WirePart>();
        foreach (AIContent content in contents)
        {
            switch (content)
            {
                case TextContent text:
                    parts.Add(new WirePart("text") { Text = text.Text });
                    break;
                case DataContent image:
                    parts.Add(Picture(image));
                    break;
            }
        }

        return Parts(parts);
    }

    private static WirePart Picture(DataContent image)
    {
        return new WirePart("image_url") { ImageUrl = new WireImage(image.Uri) };
    }

    private static JsonElement Text(string text)
    {
        return JsonSerializer.SerializeToElement(text, OpenAiWireJsonContext.Default.String);
    }

    private static JsonElement Parts(IReadOnlyList<WirePart> parts)
    {
        return JsonSerializer.SerializeToElement(parts, OpenAiWireJsonContext.Default.IReadOnlyListWirePart);
    }
}
