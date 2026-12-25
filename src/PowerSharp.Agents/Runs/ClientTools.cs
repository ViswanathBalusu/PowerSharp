// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The tools that a client brings, and the results that it gives (FR-AGT-107). Both are words of somebody whom the host does not know: a tool can neither take the place of one of the host nor
/// make the host do anything, and a result counts only for a call of the thread that waits for it.
/// </summary>
internal sealed class ClientTools(AgentHostOptions options)
{
    private const int MaxNameLength = 64;
    private const int MaxDescriptionLength = 4_000;
    private const string ToolsPointer = "/clientTools";
    private const string ResultsPointer = "/clientToolResults";

    // What a call gets as its name when the model wrote one that cannot be one.
    private const string UnknownTool = "unknown_tool";

    private readonly Lazy<HashSet<string>> _taken = new(
        () => new HashSet<string>(options.GetTakenToolNames().Append(UnknownTool), StringComparer.OrdinalIgnoreCase), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Checks the tools of a request.</summary>
    /// <exception cref="AgentHostException">The host takes none, or one of them is not valid or has the name of another tool (<c>PSA4110</c>).</exception>
    internal IReadOnlyList<ClientTool> Read(IReadOnlyList<ClientToolDeclaration>? declarations)
    {
        if (declarations is null or { Count: 0 })
        {
            return [];
        }

        RequireAllowed(ToolsPointer);
        if (declarations.Count > options.Limits.MaxClientTools)
        {
            throw HostErrors.TooLarge("The client has more tools than the host allows.", ToolsPointer);
        }

        var tools = new List<ClientTool>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        for (int i = 0; i < declarations.Count; i++)
        {
            string pointer = ToolsPointer + "/" + i.ToString(CultureInfo.InvariantCulture);
            if (declarations[i] is not { Name: { } name, Description: { } description, Parameters: var parameters } || !IsToolName(name))
            {
                throw HostErrors.Rejected("The name of a tool of the client has 1 to 64 letters, digits, '-' and '_'.", pointer + "/name");
            }

            if (_taken.Value.Contains(name))
            {
                throw HostErrors.Rejected("The name '" + name + "' belongs to a tool of the host.", pointer + "/name");
            }

            if (!names.Add(name))
            {
                throw HostErrors.Rejected("Two tools of the client have the name '" + name + "'.", pointer + "/name");
            }

            if (string.IsNullOrWhiteSpace(description) || description.Length > MaxDescriptionLength || !HostText.IsWellFormed(description))
            {
                throw HostErrors.Rejected("The description of a tool of the client has 1 to 4,000 characters.", pointer + "/description");
            }

            JsonSchemaValidator validator = ReadSchema(parameters, pointer + "/parameters", ref bytes);
            bytes += Encoding.UTF8.GetByteCount(description);
            if (bytes > options.Limits.MaxClientToolBytes)
            {
                throw HostErrors.TooLarge("The tools of the client are larger than the host allows.", ToolsPointer);
            }

            tools.Add(new ClientTool(name, description, parameters.Clone(), validator));
        }

        return tools;
    }

    /// <summary>
    /// Makes the messages with the results of a request, and with one for each call that waits and that the person leaves behind with a new message. Every call in a thread has a result before
    /// the conversation goes on.
    /// </summary>
    /// <param name="present">The messages of the thread, after a person went back in it.</param>
    /// <param name="results">The results of the client.</param>
    /// <param name="hasMessage">Whether the person says something new.</param>
    /// <param name="runId">The run that the messages begin.</param>
    /// <param name="idOf">Gives a message the ID that the client wants, or one of its own.</param>
    /// <param name="now">The time.</param>
    /// <exception cref="AgentHostException">A result is for no call that waits in this thread, or a call without one is left (<c>PSA4110</c>).</exception>
    internal IReadOnlyList<ThreadMessage> Answer(
        IReadOnlyList<ThreadMessage> present, IReadOnlyList<ClientToolResult> results, bool hasMessage, string runId, Func<string?, string> idOf, DateTimeOffset now)
    {
        if (results.Count > 0)
        {
            RequireAllowed(ResultsPointer);
        }

        List<string> pending = FindPending(present);
        var messages = new List<ThreadMessage>();
        for (int i = 0; i < results.Count; i++)
        {
            string pointer = ResultsPointer + "/" + i.ToString(CultureInfo.InvariantCulture);
            if (results[i] is not { ToolCallId: { } callId, Result: { } text } || !HostText.IsWellFormed(text))
            {
                throw HostErrors.Rejected("A result of a tool of the client has the ID of its call and a text.", pointer);
            }

            if (!pending.Remove(callId))
            {
                throw HostErrors.Rejected("No call with this ID waits for a result in the conversation.", pointer + "/toolCallId");
            }

            messages.Add(new ToolResultMessage(idOf(results[i].MessageId), now, runId, callId, ToJson(text, results[i].IsError, pointer), results[i].IsError));
        }

        if (pending.Count > 0 && !hasMessage)
        {
            throw HostErrors.Rejected("Every call that waits for the client needs a result before the conversation can go on without a new message.", ResultsPointer);
        }

        messages.AddRange(pending.Select(callId => new ToolResultMessage(idOf(null), now, runId, callId, HostResults.NoClientResult, IsError: true)));
        return messages;
    }

    /// <summary>
    /// Finds the calls that wait for the client: those of the last answer of the model that the host handed to the client, that have no result and that nobody has gone on after. A call that got
    /// a result which a person went back behind does not wait again.
    /// </summary>
    private static List<string> FindPending(IReadOnlyList<ThreadMessage> present)
    {
        ThreadMessage? last = present.LastOrDefault(message => !message.IsDetached && message is UserMessage or AssistantMessage);
        if (last is not AssistantMessage { IsDetached: false } answer)
        {
            return [];
        }

        var answered = new HashSet<string>(present.OfType<ToolResultMessage>().Select(message => message.ToolCallId), StringComparer.Ordinal);
        return [.. answer.ToolCalls.Where(call => call.IsClientCall && !answered.Contains(call.Id)).Select(call => call.Id)];
    }

    private static bool IsToolName(string name)
    {
        return name.Length is > 0 and <= MaxNameLength && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    private JsonSchemaValidator ReadSchema(JsonElement schema, string pointer, ref long bytes)
    {
        if (schema.ValueKind != JsonValueKind.Object
            || !schema.TryGetProperty("type"u8, out JsonElement type) || type.ValueKind != JsonValueKind.String || !type.ValueEquals("object"u8))
        {
            throw HostErrors.Rejected("The parameters of a tool of the client are a JSON Schema whose type is 'object'.", pointer);
        }

        // The size before the work: a schema is compiled only when the host would take it.
        bytes += Encoding.UTF8.GetByteCount(schema.GetRawText());
        if (bytes > options.Limits.MaxClientToolBytes)
        {
            throw HostErrors.TooLarge("The tools of the client are larger than the host allows.", ToolsPointer);
        }

        if (!HostText.IsWithinDepth(schema, options.Limits.MaxJsonDepth))
        {
            throw HostErrors.Rejected("The JSON Schema of a tool of the client nests too deeply.", pointer);
        }

        try
        {
            return JsonSchemaValidator.Create(schema);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw HostErrors.Rejected("The JSON Schema of a tool of the client is not valid, or has a keyword that the host cannot check.", pointer, exception);
        }
    }

    // JSON of its own around the text: whatever the client writes is one string in it, so it can neither look like a result of the host nor end the block of data that it stands in.
    private string ToJson(string text, bool isError, string pointer)
    {
        if (Encoding.UTF8.GetByteCount(text) > options.Limits.MaxClientToolResultBytes)
        {
            throw HostErrors.TooLarge("The result of a tool of the client is larger than the host allows.", pointer + "/result");
        }

        string json = ToolJson.Write(writer =>
        {
            writer.WriteString("status", isError ? "error" : "ok");
            writer.WriteString("from", "client");
            writer.WriteString("result", text);
        });
        return options.Tools.Tokens.Count(json) <= options.Tools.MaxResultTokens
            ? json
            : throw HostErrors.TooLarge("The result of a tool of the client is larger than the host allows.", pointer + "/result");
    }

    private void RequireAllowed(string pointer)
    {
        if (!options.AllowClientTools)
        {
            throw HostErrors.Rejected("The host takes no tools of a client.", pointer);
        }
    }
}

/// <summary>A tool of the client in a run: what the model is told of it, and the check of the arguments. Nothing can call it.</summary>
internal sealed class ClientTool(string name, string description, JsonElement schema, JsonSchemaValidator validator) : AIFunctionDeclaration
{
    public override string Name => name;

    public override string Description => description;

    public override JsonElement JsonSchema => schema;

    /// <summary>Gets what is wrong with the arguments of a call, or <see langword="null"/>.</summary>
    internal ToolError? Check(ModelToolCall call)
    {
        return call.Error ?? HostTool.Check(validator, JsonElement.Parse(call.Json));
    }
}
