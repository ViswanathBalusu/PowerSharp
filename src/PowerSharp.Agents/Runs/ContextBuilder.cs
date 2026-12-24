// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Lays out what a model gets with each call (spec 41 section 6.5): the instructions, the thread within its budget, one block of data about the deck, the message of the
/// person, and what the run did so far. The tools go with the options of the call. It is the one place where text gets to a model.
/// </summary>
/// <remarks>
/// <para>
/// What comes from the deck, an upload, the client or a tool is JSON inside <c>&lt;document_content&gt;</c>, and no text in it can end that block (FR-AGT-502). Nothing here
/// decides anything: the tools, the approvals, the budget, the principal and the origin are set elsewhere, from the settings of the host and the authenticated request.
/// </para>
/// <para>
/// The block about the deck is made once, when the run begins. So each request of a run begins with the whole request before it, as long as the thread fits its budget, and
/// a prompt cache can use it. The model learns of later changes from the results of its tools, and of those of others by <c>PSA3801</c>.
/// </para>
/// </remarks>
internal sealed class ContextBuilder
{
    private const string NotExecuted = """{"status":"notExecuted","note":"The run ended before the tool was called."}""";

    private readonly RunTranscript _transcript;
    private readonly HistoryBudget _budget;
    private readonly AIContent[] _data;

    /// <param name="transcript">The conversation.</param>
    /// <param name="budget">How much of it goes to the model.</param>
    /// <param name="tokens">Estimates tokens.</param>
    /// <param name="data">The JSON about the deck.</param>
    /// <param name="attachments">The files that came with the request, or <see langword="null"/>. They follow the block about the deck.</param>
    internal ContextBuilder(RunTranscript transcript, ContextBudget budget, ITokenEstimator tokens, string data, IReadOnlyList<AIContent>? attachments = null)
    {
        _transcript = transcript;
        _budget = new HistoryBudget(budget.HistoryTokens, tokens);
        _data = [new TextContent(PromptData.OfJson(data)), .. attachments ?? []];
    }

    /// <summary>Makes the messages of the next call.</summary>
    internal List<ChatMessage> Build()
    {
        var messages = new List<ChatMessage> { new(ChatRole.System, RunInstructions.Text) };
        foreach (ContextTurn item in _budget.Fit(_transcript.Turns, _transcript.Current))
        {
            if (item.Turn.User is { } user)
            {
                messages.Add(ReferenceEquals(item.Turn, _transcript.Current)
                    ? new ChatMessage(ChatRole.User, [.. _data, new TextContent(user.Text)])
                    : new ChatMessage(ChatRole.User, user.Text));
            }
            else
            {
                AddAnswer(messages, item);
            }
        }

        return messages;
    }

    /// <summary>Reads what the model learns about the deck at the beginning of a run.</summary>
    /// <param name="access">The workspace, which the caller has the lock of.</param>
    /// <param name="options">The settings of the host.</param>
    /// <param name="client">What the person looks at.</param>
    /// <param name="clientContext">What the application of the client says.</param>
    /// <param name="uploads">The files of the workspace.</param>
    /// <param name="message">The message of the person.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The JSON, and the version of the deck that it describes.</returns>
    internal static async ValueTask<(string Data, long Version)> ReadDeckAsync(
        WorkspaceAccess access,
        AgentHostOptions options,
        ClientState? client,
        IReadOnlyList<ClientContextEntry> clientContext,
        IReadOnlyList<StoredFile> uploads,
        UserMessage message,
        CancellationToken cancellationToken)
    {
        return await access.ReadAsync(presentation => Describe(presentation, options, client, clientContext, uploads, message.Uploads), cancellationToken).ConfigureAwait(false);
    }

    private static (string Data, long Version) Describe(
        Presentation presentation,
        AgentHostOptions options,
        ClientState? client,
        IReadOnlyList<ClientContextEntry> clientContext,
        IReadOnlyList<StoredFile> uploads,
        IReadOnlyList<string> sent)
    {
        (ElementRef? slide, IReadOnlyList<ElementRef> selection) = ClientStateValidator.Resolve(presentation, client);
        ITokenEstimator tokens = options.Tools.Tokens;
        var outline = new DescribeOptions(DetailLevel.Outline, IncludeNotes: false, IncludeHidden: true) { MaxTokens = options.Context.OutlineTokens, Tokens = tokens };
        var root = new JsonObject
        {
            ["version"] = presentation.Version,
            ["outline"] = ToolJson.Read(presentation.Describe(outline).ToJson()),
        };
        if (slide is not null)
        {
            var content = new DescribeOptions(DetailLevel.Content, [slide], IncludeNotes: true, IncludeHidden: true) { MaxTokens = options.Context.CurrentSlideTokens, Tokens = tokens };
            root["currentSlide"] = slide.ToString();
            root["currentSlideContent"] = ToolJson.Read(presentation.Describe(content).ToJson());
        }

        root["selection"] = new JsonArray([.. selection.Select(item => (JsonNode)item.ToString())]);
        root["attachments"] = new JsonArray(
            [
                .. uploads.OrderBy(file => file.CreatedAt).ThenBy(file => file.Id, StringComparer.Ordinal)
                    .Select(file => (JsonNode)Describe(file, sent.Contains(file.Id, StringComparer.Ordinal))),
            ]);
        ClientContext.AddTo(root, clientContext, options.Context.ClientContextTokens, tokens);
        return (ToolJson.Write(root), presentation.Version);
    }

    private static JsonObject Describe(StoredFile file, bool isSentNow)
    {
        var facts = new JsonObject { ["id"] = file.Id, ["name"] = file.Name, ["mediaType"] = file.MediaType, ["size"] = file.Size, ["sentNow"] = isSentNow };
        if (UploadRecord.TypeOf(file.MediaType) == UploadType.Deck)
        {
            facts["deck"] = AttachedDecks.HandleOf(file).ToString();
            if (file.Check is { WasRepaired: true } check)
            {
                // The model should not take what is there for the whole deck.
                facts["repaired"] = "The file was damaged. Content may be missing.";
                facts["issues"] = new JsonArray([.. check.Issues.Select(issue => (JsonNode)(issue.Code + " " + issue.Name))]);
            }
        }

        return facts;
    }

    private static void AddAnswer(List<ChatMessage> messages, ContextTurn item)
    {
        AssistantMessage answer = item.Turn.Assistant!;
        var contents = new List<AIContent>(item.Turn.Reasoning);
        if (answer.Text.Length > 0)
        {
            contents.Add(new TextContent(answer.Text));
        }

        contents.AddRange(answer.ToolCalls.Select(call => new FunctionCallContent(call.Id, call.Name, ReadArguments(call.Arguments))));
        if (contents.Count == 0)
        {
            return;
        }

        messages.Add(new ChatMessage(ChatRole.Assistant, contents));
        if (answer.ToolCalls.Count > 0)
        {
            // Every call gets an answer: a model does not accept a call without one.
            messages.Add(new ChatMessage(ChatRole.Tool, [.. answer.ToolCalls.Select(call => ToContent(item, call))]));
        }
    }

    private static FunctionResultContent ToContent(ContextTurn item, ThreadToolCall call)
    {
        if (item.Turn.ResultOf(call.Id) is not { } result)
        {
            return new FunctionResultContent(call.Id, PromptData.OfJson(NotExecuted));
        }

        string text = PromptData.OfJson(item.IsShortened ? HistoryBudget.Shorten(result) : result.Result);
        return !item.IsShortened && item.Turn.Images.TryGetValue(call.Id, out IReadOnlyList<DataContent>? images)
            ? new FunctionResultContent(call.Id, (AIContent[])[.. images, new TextContent(text)])
            : new FunctionResultContent(call.Id, text);
    }

    private static Dictionary<string, object?> ReadArguments(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = ToolJson.MaxArgumentDepth });
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (JsonProperty member in document.RootElement.EnumerateObject())
        {
            arguments[member.Name] = member.Value.Clone();
        }

        return arguments;
    }
}
