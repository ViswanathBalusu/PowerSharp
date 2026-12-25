// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>The results that the host gives to calls that no tool has answered.</summary>
internal static class HostResults
{
    internal const string NotExecuted = """{"status":"notExecuted","note":"The run ended before the tool was called."}""";
    internal const string Interrupted = """{"status":"interrupted","note":"The run ended while the tool was at work. Look at the deck before you rely on what it did."}""";
    internal const string Unanswered = """{"status":"notExecuted","note":"The run ended before the person answered. Nothing was changed by this call."}""";
    internal const string BrokenOff = """{"status":"interrupted","note":"The host ended before the tool had a result. Look at the deck before you rely on what it did."}""";
    internal const string NoClientResult = """{"status":"notExecuted","note":"The client gave no result for this call, and the person went on with a new message."}""";

    /// <summary>Makes the result of a change that the person declined.</summary>
    /// <param name="comment">What the person said about it, or <see langword="null"/>. It is data for the model like every result.</param>
    internal static ToolOutcome Declined(string? comment)
    {
        return Decline("The person declined this change, and it was not made. Do not try it in another way; ask what the person wants instead.", comment);
    }

    /// <summary>Makes the result of a call that the model planned to follow a change that the person declined.</summary>
    internal static ToolOutcome DeclinedBefore(string? comment)
    {
        return Decline("This call was not executed, because the person declined a change before it in the same answer.", comment);
    }

    private static ToolOutcome Decline(string note, string? comment)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = AgentUiStateJson.Encoder }))
        {
            writer.WriteStartObject();
            writer.WriteString("status"u8, "declined"u8);
            writer.WriteString("code"u8, ToolError.ApprovalRefused);
            writer.WriteString("note"u8, note);
            if (!string.IsNullOrWhiteSpace(comment))
            {
                writer.WriteString("comment"u8, comment);
            }

            writer.WriteEndObject();
        }

        return new ToolOutcome(Encoding.UTF8.GetString(buffer.WrittenSpan)) { IsError = true, IsStructured = false, ErrorCode = ToolError.ApprovalRefused };
    }
}
